using Core.Constants;
using Core.Data.DTO;
using Core.Data.Entities;
using Core.Domain.Factories;
using Core.Domain.People;
using Core.Domain.States;
using Core.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Service.Services
{
    /// <summary>
    /// Who is acting: front desk (admin / reception) may move any appointment;
    /// a doctor only their own, and only to In consultation, Completed or No-show.
    /// </summary>
    /// <summary>Who is acting: front desk (any appointment), a doctor (their own), or a patient in the portal (their own, cancel only).</summary>
    public sealed record ActorScope(bool FrontDesk, int? DoctorId, int? PatientId = null);

    public partial class AppointmentService
    {
        /// <summary>Message used when an action came from a page showing an older status.</summary>
        public const string Stale = "stale";

        public static readonly string[] CancelReasons = ["Patient request", "Doctor unavailable", "Duplicate booking", "Other"];

        private static readonly string[] Main = [AppointmentStatus.Requested, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn, AppointmentStatus.Completed];


        /// <summary>The state class's label ("Checked-in", "No-show").</summary>
        public static string StatusLabel(string? key) => AppointmentStates.IsKnown(key) ? AppointmentStates.For(key).Label : key ?? string.Empty;

        /// <summary>Button wording for a move ("Complete rejected").</summary>
        private static string ActionLabel(string to) => to switch
        {
            AppointmentStatus.Confirmed => "Confirm",
            AppointmentStatus.CheckedIn => "Check-in",
            AppointmentStatus.InConsultation => "Start visit",
            AppointmentStatus.Completed => "Complete",
            AppointmentStatus.Cancelled => "Cancel",
            AppointmentStatus.NoShow => "No-show",
            "reschedule" => "Reschedule",
            _ => to
        };

        /// <summary>"Cannot complete a Cancelled appointment."</summary>
        public static string Verb(string to) => to switch
        {
            AppointmentStatus.Confirmed => "confirm",
            AppointmentStatus.CheckedIn => "check in",
            AppointmentStatus.InConsultation => "start a visit for",
            AppointmentStatus.Completed => "complete",
            AppointmentStatus.Cancelled => "cancel",
            AppointmentStatus.NoShow => "mark as No-show",
            "reschedule" => "reschedule",
            _ => to
        };

        /// <summary>"Asma Javed (Counter 2) cancelled this appointment".</summary>
        public static string Past(string status) => status switch
        {
            AppointmentStatus.Confirmed => "confirmed",
            AppointmentStatus.CheckedIn => "checked in",
            AppointmentStatus.InConsultation => "started the visit for",
            AppointmentStatus.Completed => "completed",
            AppointmentStatus.Cancelled => "cancelled",
            AppointmentStatus.NoShow => "marked as No-show",
            _ => "changed"
        };

        public static string AllowedText(string status)
        {
            var next = AppointmentStates.IsKnown(status) ? AppointmentStates.For(status).AllowedNext : [];
            return next.Count == 0 ? "none" : string.Join(" · ", next.Select(StatusLabel));
        }

        // ------------------------------------------------------------------ Detail

        public async Task<AppointmentDetailVM?> Detail(int id, DateTime now)
        {
            var vm = await Live.Where(a => a.Id == id).Select(a => new AppointmentDetailVM
            {
                Id = a.Id,
                Code = "APT-" + a.Number,
                Status = a.Status,
                Type = a.Type,
                Start = a.Start,
                End = a.End,
                Fee = a.Fee,
                Note = a.Note,
                Source = a.Source,
                RemindHourBefore = a.RemindHourBefore,
                RemindDayBefore = a.RemindDayBefore,
                CreatedOn = a.CreatedOn ?? a.Start,
                CancelledAt = a.CancelledAt,
                CancelReason = a.CancelReason,
                QueueNumber = a.QueueNumber,
                PatientId = a.PatientId,
                PatientName = a.Patient!.FullName,
                Cnic = a.Patient.Cnic,
                Phone = a.Patient.Phone,
                Mr = a.Patient.MrNumber,
                DoctorId = a.DoctorId,
                DoctorUserId = a.Doctor!.UserId,
                DoctorName = a.Doctor.FullName,
                Specialization = a.Doctor.Specializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization!.Name).FirstOrDefault(),
                Room = a.Doctor.Room,
                RowVersion = Convert.ToBase64String(a.RowVersion),
                Events = a.Events.OrderByDescending(e => e.At).ThenByDescending(e => e.Id).Select(e => new AppointmentEventVM
                {
                    At = e.At, ToStatus = e.ToStatus, Title = e.Title, Note = e.Note, Actor = e.Actor
                }).ToList()
            }).FirstOrDefaultAsync();
            if (vm == null) return null;

            vm.Cnic = Fmt.Cnic(vm.Cnic);
            vm.Phone = Fmt.Phone(vm.Phone);
            vm.LoadedAt = now;
            vm.Allowed = [.. AppointmentStates.For(vm.Status).AllowedNext];
            vm.GracePassed = now >= vm.Start.AddMinutes(15);
            vm.Stepper = Stepper(vm.Status, vm.Events);
            vm.Reminders = Reminders(vm, now);

            if (vm.CanReschedule)
            {
                vm.RescheduleDate = vm.Start.Date >= now.Date ? vm.Start.Date : now.Date;
                vm.RescheduleSlots = (await _scheduleService.Slots(vm.DoctorId, vm.RescheduleDate, now, vm.Id))
                    .Where(s => s.State != "past").ToList();
            }

            vm.NextId = await Live.Where(a => a.DoctorId == vm.DoctorId && a.Start.Date == vm.Start.Date && a.Start > vm.Start
                                              && AppointmentStatus.Open.Contains(a.Status))
                .OrderBy(a => a.Start).Select(a => (int?)a.Id).FirstOrDefaultAsync();
            return vm;
        }

        /// <summary>Requested → Confirmed → Checked-in → Completed, with skipped steps after a cancellation / no-show.</summary>
        private static List<StepVM> Stepper(string status, List<AppointmentEventVM> events)
        {
            var ended = status is AppointmentStatus.Cancelled or AppointmentStatus.NoShow;
            var timeOf = new Dictionary<string, DateTime>();
            foreach (var e in events.AsEnumerable().Reverse())
            {
                var key = e.ToStatus == AppointmentStatus.InConsultation ? null : e.ToStatus;
                if (key != null && !timeOf.ContainsKey(key)) timeOf[key] = e.At;
            }
            int IndexOf(string s) => s == AppointmentStatus.InConsultation ? 2 : Array.IndexOf(Main, s);
            var reached = ended
                ? events.Select(e => IndexOf(e.ToStatus)).Where(i => i >= 0).DefaultIfEmpty(0).Max()
                : IndexOf(status);

            return Main.Select((key, i) =>
            {
                var done = i <= reached;
                var current = !ended && i == reached;
                var skipped = ended && i > reached;
                return new StepVM
                {
                    Number = i + 1,
                    Key = key,
                    Label = key == AppointmentStatus.CheckedIn && status == AppointmentStatus.InConsultation ? "In consultation" : StatusLabel(key),
                    State = current ? "current" : done ? "done" : skipped ? "skipped" : "todo",
                    Time = timeOf.TryGetValue(key, out var at) ? Fmt.Time(at) : skipped ? "Skipped" : "—",
                    LineDone = i < reached,
                    Last = i == Main.Length - 1
                };
            }).ToList();
        }

        /// <summary>Reminder lines: 1 hour before (sent on confirmation when that is already inside the hour) and 1 day before (6 PM batch).</summary>
        private static List<ReminderLineVM> Reminders(AppointmentDetailVM a, DateTime now)
        {
            var confirmedAt = a.Events.Where(e => e.ToStatus == AppointmentStatus.Confirmed).Select(e => (DateTime?)e.At).LastOrDefault();
            if (a.Status == AppointmentStatus.Requested)
                return [new() { Title = "Waiting for confirmation", Meta = "Reminders are scheduled once confirmed", State = "waiting" }];

            var to = $"{a.PatientName} (SMS + app) · {a.DoctorName} (app)";
            var stoppedAt = a.IsEnded ? a.CancelledAt ?? a.Events.FirstOrDefault()?.At : null;
            var why = a.Status == AppointmentStatus.NoShow ? "Marked as No-show" : "Appointment cancelled";
            var lines = new List<ReminderLineVM>();

            // 1 day before: the 6 PM batch the evening before.
            var dayAt = a.Start.Date.AddDays(-1).AddHours(18);
            if (!a.RemindDayBefore) lines.Add(new() { Title = "1 day before · off", Meta = "Turned off at booking", State = "skipped" });
            else if (a.CreatedOn >= dayAt || confirmedAt >= dayAt)
                lines.Add(new() { Title = "1 day before · skipped", Meta = a.CreatedOn.Date == a.Start.Date ? "Booked same day" : "Confirmed after the 6 PM batch", State = "skipped" });
            else if (stoppedAt != null && stoppedAt < dayAt) lines.Add(new() { Title = "1 day before · cancelled", Meta = why, State = "skipped" });
            else if (dayAt <= now) lines.Add(new() { Title = $"1 day before · sent {Fmt.Time(dayAt)}", Meta = to, State = "sent" });
            else lines.Add(new() { Title = $"1 day before · {dayAt:ddd d MMM}, 6:00 PM", Meta = "Day-before SMS batch", State = "scheduled" });

            // 1 hour before: sent straight away when the appointment is confirmed inside the hour.
            var hourAt = a.Start.AddHours(-1);
            var sendAt = confirmedAt > hourAt ? confirmedAt.Value : hourAt;
            if (!a.RemindHourBefore) lines.Insert(0, new() { Title = "1 hour before · off", Meta = "Turned off at booking", State = "skipped" });
            else if (stoppedAt != null && stoppedAt < sendAt) lines.Insert(0, new() { Title = "1 hour before · cancelled", Meta = why, State = "skipped" });
            else if (sendAt <= now) lines.Insert(0, new() { Title = $"1 hour before · sent {Fmt.Time(sendAt)}", Meta = to, State = "sent" });
            else lines.Insert(0, new() { Title = $"1 hour before · {Fmt.Time(sendAt)}", Meta = "SMS + app · scheduled", State = "scheduled" });
            return lines;
        }

        // ------------------------------------------------------------------ Transitions

        public async Task<ResultModel> Transition(TransitionFormVM model, ActorScope scope, DateTime now)
        {
            try
            {
                var appt = await _unitOfWork.AppointmentRepository.Tracked()
                    .Include(a => a.Patient).Include(a => a.Doctor)
                    .FirstOrDefaultAsync(a => a.Id == model.Id && a.DeletedOn == null);
                if (appt == null)
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                var to = model.To;
                if (!AppointmentStates.IsKnown(to))
                {
                    _resultModel.Message = "Unknown status.";
                    return _resultModel;
                }

                // POLYMORPHISM: the acting Person (Receptionist / Administrator / Doctor / Patient) decides what it may do.
                var person = await PersonActingOnAsync(appt, scope);
                if (person == null || !person.CanPerform(to, appt.State))
                {
                    _resultModel.Message = person?.PermissionHint ?? RefusalFor(scope);
                    return _resultModel;
                }

                var actor = await ActorAsync();
                var seen = string.IsNullOrEmpty(model.Seen) ? appt.Status : model.Seen;
                if (appt.Status != seen)
                    return await RejectAsync(appt, to, seen, actor);

                // STATE PATTERN: the current state decides whether the move is legal.
                if (!appt.State.CanMoveTo(to))
                {
                    _resultModel.Message = $"Cannot {Verb(to)} a {StatusLabel(appt.Status)} appointment. Allowed transitions from {StatusLabel(appt.Status)}: {AllowedText(appt.Status)}.";
                    return _resultModel;
                }

                var refusal = await RefusalAsync(appt, to, model, now);
                if (refusal != null)
                {
                    _resultModel.Message = refusal;
                    return _resultModel;
                }

                var from = appt.Status;
                var note = await ApplyAsync(appt, to, model, now);
                appt.MoveTo(to);
                appt.UpdatedOn = now;
                appt.UpdatedBy = UserId;
                appt.Events.Add(new AppointmentEvent { At = now, ToStatus = to, Title = StatusLabel(to), Note = note, ActorId = UserId, Actor = actor });

                try
                {
                    await _unitOfWork.CompleteAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    // Someone else changed it between our read and our write: treat like a stale page.
                    _unitOfWork.ClearChanges();
                    var fresh = await _unitOfWork.AppointmentRepository.Tracked().FirstAsync(a => a.Id == model.Id);
                    return await RejectAsync(fresh, to, from, actor);
                }

                await OnStatusChangedAsync(appt.Id, from, to);
                _resultModel.Success = true;
                _resultModel.Data = appt.Id;
                _resultModel.Message = SuccessText(appt, to);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        /// <summary>
        /// The person acting on this appointment: the front-desk staff member (from UserFactory), the appointment's own
        /// doctor, or the appointment's own patient. Null when the signed-in user has no part in it.
        /// </summary>
        private async Task<Person?> PersonActingOnAsync(Appointment appt, ActorScope scope)
        {
            if (scope.FrontDesk)
            {
                var user = string.IsNullOrEmpty(UserId) ? null : await _userManager.FindByIdAsync(UserId);
                return user == null ? null : UserFactory.CreateStaffMember(user, await _userManager.GetRolesAsync(user));
            }
            if (scope.DoctorId is int own) return appt.DoctorId == own ? appt.Doctor : null;
            if (scope.PatientId is int me) return appt.PatientId == me ? appt.Patient : null;
            return null;
        }

        /// <summary>The refusal when nobody (or someone else's doctor / patient) acts on the appointment.</summary>
        private static string RefusalFor(ActorScope scope) =>
            scope.DoctorId != null ? "You can only start, complete or mark No-show for your own patients."
            : scope.PatientId != null ? "You can cancel your own appointments until you check in. Please call the clinic for anything else."
            : "You don't have permission to change this appointment.";

        /// <summary>Business rules on top of the state classes. Returns the reason the move is refused, or null.</summary>
        private async Task<string?> RefusalAsync(Appointment appt, string to, TransitionFormVM model, DateTime now)
        {
            switch (to)
            {
                case AppointmentStatus.Confirmed when appt.End <= now:
                    return "This appointment's time has passed. Book a new one instead.";
                case AppointmentStatus.CheckedIn when appt.Start.Date != now.Date:
                    return appt.Start.Date > now.Date
                        ? $"Check-in opens on the day of the appointment ({appt.Start:ddd d MMM})."
                        : "Check-in is only possible on the day of the appointment.";
                case AppointmentStatus.NoShow when appt.Status == AppointmentStatus.Confirmed && now < appt.Start.AddMinutes(15):
                    return $"The 15-minute grace period ends at {Fmt.Time(appt.Start.AddMinutes(15))}. Mark No-show after that.";
                case AppointmentStatus.Cancelled when string.IsNullOrWhiteSpace(model.Reason):
                    return "Pick a reason for the cancellation.";
                case AppointmentStatus.InConsultation:
                    var busy = await Live.Where(a => a.DoctorId == appt.DoctorId && a.Id != appt.Id && a.Status == AppointmentStatus.InConsultation)
                        .Select(a => a.Patient!.FullName).FirstOrDefaultAsync();
                    return busy == null ? null : $"Finish the current visit ({busy}) first.";
                default:
                    return null;
            }
        }

        /// <summary>Stamps the timestamps for the new status and returns the activity-log note.</summary>
        private async Task<string> ApplyAsync(Appointment appt, string to, TransitionFormVM model, DateTime now)
        {
            switch (to)
            {
                case AppointmentStatus.Confirmed:
                    appt.ConfirmedAt = now;
                    return appt.RemindHourBefore || appt.RemindDayBefore
                        ? "Confirmed with patient · reminders scheduled"
                        : "Confirmed with patient";
                case AppointmentStatus.CheckedIn:
                    appt.CheckedInAt = now;
                    var day = appt.Start.Date;
                    var last = await _unitOfWork.AppointmentRepository.Query()
                        .Where(a => a.DoctorId == appt.DoctorId && a.Start >= day && a.Start < day.AddDays(1))
                        .MaxAsync(a => a.QueueNumber) ?? 0;
                    appt.QueueNumber = last + 1;
                    return $"Arrived at front desk · fee {Fmt.Money(appt.Fee)} collected · queue #{appt.QueueNumber}";
                case AppointmentStatus.InConsultation:
                    appt.ConsultStartedAt = now;
                    return string.IsNullOrEmpty(appt.Doctor?.Room) ? "Visit started" : $"Visit started · {appt.Doctor.Room}";
                case AppointmentStatus.Completed:
                    appt.CompletedAt = now;
                    appt.ConsultStartedAt ??= now;
                    return string.IsNullOrWhiteSpace(model.Note) ? "Visit completed" : "Visit completed · " + model.Note.Trim();
                case AppointmentStatus.Cancelled:
                    appt.CancelledAt = now;
                    var reason = model.Reason!.Trim();
                    appt.CancelReason = reason.Length > 100 ? reason[..100] : reason;
                    var extra = string.IsNullOrWhiteSpace(model.Note) ? "" : " · " + model.Note.Trim();
                    var refund = appt.CheckedInAt != null ? $" · {Fmt.Money(appt.Fee)} refund due" : "";
                    return Clip($"Reason: {appt.CancelReason}{extra} · slot released{refund}");
                case AppointmentStatus.NoShow:
                    appt.CompletedAt = null;
                    return appt.Status == AppointmentStatus.CheckedIn
                        ? "Called for consultation · patient had left the waiting area"
                        : "15-minute grace period passed · patient did not arrive";
                default:
                    return StatusLabel(to);
            }
        }

        private static string Clip(string s) => s.Length > 300 ? s[..300] : s;

        private static string SuccessText(Appointment a, string to) => to switch
        {
            AppointmentStatus.Confirmed => $"Appointment confirmed. Reminders scheduled for {a.Patient?.FullName} and {a.Doctor?.FullName}.",
            AppointmentStatus.CheckedIn => $"Checked in. {a.Patient?.FullName} is #{a.QueueNumber} in {a.Doctor?.FullName}'s queue.",
            AppointmentStatus.InConsultation => $"Visit started with {a.Patient?.FullName}.",
            AppointmentStatus.Completed => $"Visit completed for {a.Patient?.FullName}.",
            AppointmentStatus.Cancelled => $"Appointment cancelled. The {Fmt.Time(a.Start)} slot is free again.",
            AppointmentStatus.NoShow => $"Marked as No-show. Recorded on {a.Patient?.FullName}'s history.",
            _ => "Status updated."
        };

        /// <summary>The page showed an older status: nothing changes, the attempt is logged and explained.</summary>
        private async Task<ResultModel> RejectAsync(Appointment appt, string to, string seen, string actor)
        {
            var current = appt.Status;
            var last = await _unitOfWork.AppointmentEventRepository.Query()
                .Where(e => e.AppointmentId == appt.Id && e.ToStatus == current)
                .OrderByDescending(e => e.At).Select(e => new { e.At, e.Actor }).FirstOrDefaultAsync();
            var who = last?.Actor is string a && a.Contains(" · ") ? $"{a.Split(" · ")[0]} ({a.Split(" · ")[1]})" : last?.Actor ?? "Someone";
            var reason = current == AppointmentStatus.Cancelled && !string.IsNullOrEmpty(appt.CancelReason) ? $": “{appt.CancelReason}.”" : ".";
            var when = last == null ? "" : $" at {Fmt.Time(last.At)}";

            _unitOfWork.AppointmentEventRepository.Insert(new AppointmentEvent
            {
                AppointmentId = appt.Id,
                At = DateTime.Now,
                ToStatus = "rejected",
                Title = $"{ActionLabel(to)} rejected",
                Note = $"Server status was {StatusLabel(current)} · no change made",
                ActorId = UserId,
                Actor = actor
            });
            await _unitOfWork.CompleteAsync();
            _logger.LogInformation("Stale transition on appointment {Id}: page showed {Seen}, server {Current}, attempted {To}", appt.Id, seen, current, to);

            _resultModel.Success = false;
            _resultModel.Message = Stale;
            _resultModel.Data = new BlockedTransitionVM
            {
                Attempted = to,
                Seen = seen,
                Current = current,
                Message = $"Cannot {Verb(to)} a {StatusLabel(current)} appointment. Allowed transitions from {StatusLabel(current)}: {AllowedText(current)}.",
                Explanation = $"{who} {Past(current)} this appointment{when}{reason} Your screen was showing an older status. Nothing was changed and the attempt was logged."
            };
            return _resultModel;
        }

        // ------------------------------------------------------------------ Reschedule

        public async Task<ResultModel> Reschedule(RescheduleFormVM model, ActorScope scope, DateTime now)
        {
            try
            {
                if (!scope.FrontDesk)
                {
                    _resultModel.Message = "Only reception can reschedule appointments.";
                    return _resultModel;
                }
                var actor = await ActorAsync();
                var outcome = await _unitOfWork.InTransactionAsync(async () =>
                {
                    var appt = await _unitOfWork.AppointmentRepository.Tracked().FirstOrDefaultAsync(a => a.Id == model.Id && a.DeletedOn == null);
                    if (appt == null) return (Error: MessageString.NotFound, Blocked: (Appointment?)null, From: default(DateTime));
                    if (!string.IsNullOrEmpty(model.Seen) && appt.Status != model.Seen) return (Error: Stale, Blocked: appt, From: appt.Start);
                    if (appt.Status is not (AppointmentStatus.Requested or AppointmentStatus.Confirmed))
                        return (Error: $"A {StatusLabel(appt.Status)} appointment can't be rescheduled.", Blocked: null, From: appt.Start);

                    var slots = await _scheduleService.Slots(appt.DoctorId, model.Start.Date, now, appt.Id);
                    var slot = slots.FirstOrDefault(s => s.Start == model.Start);
                    if (slot == null || slot.State != "free")
                        return (Error: $"{Fmt.Time(model.Start)} is no longer free. Pick another time.", Blocked: null, From: appt.Start);

                    var from = appt.Start;
                    var sameDay = from.Date == slot.Start.Date;
                    appt.Start = slot.Start;
                    appt.End = slot.End;
                    appt.UpdatedOn = now;
                    appt.UpdatedBy = UserId;
                    appt.Events.Add(new AppointmentEvent
                    {
                        At = now,
                        ToStatus = appt.Status,
                        Title = $"{StatusLabel(appt.Status)} (rescheduled)",
                        Note = sameDay
                            ? $"Moved {Fmt.Time(from)} → {Fmt.Time(slot.Start)} · reminders re-timed"
                            : $"Moved {from:ddd d MMM}, {Fmt.Time(from)} → {slot.Start:ddd d MMM}, {Fmt.Time(slot.Start)} · reminders re-timed",
                        ActorId = UserId,
                        Actor = actor
                    });
                    await _unitOfWork.CompleteAsync();
                    return (Error: (string?)null, Blocked: (Appointment?)null, From: from);
                });

                if (outcome.Error == Stale && outcome.Blocked != null)
                    return await RejectAsync(outcome.Blocked, "reschedule", model.Seen, actor);
                if (outcome.Error != null)
                {
                    _resultModel.Message = outcome.Error;
                    return _resultModel;
                }
                await OnRescheduledAsync(model.Id, outcome.From);
                _resultModel.Success = true;
                _resultModel.Data = model.Id;
                _resultModel.Message = $"Rescheduled to {Fmt.Time(model.Start)}. Patient and doctor notified.";
            }
            catch (DbUpdateException ex)
            {
                _logger.LogWarning(ex, "Reschedule clash for appointment {Id} at {Start}", model.Id, model.Start);
                _unitOfWork.ClearChanges();
                _resultModel.Message = $"{Fmt.Time(model.Start)} was just taken. Pick another time.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        /// <summary>Side effects after a status change: the bill (check-in, completion, cancellation after check-in) and notifications.</summary>
        private async Task OnStatusChangedAsync(int appointmentId, string from, string to)
        {
            try
            {
                _billingService.UserId = UserId;
                switch (to)
                {
                    case AppointmentStatus.CheckedIn:
                        await _billingService.OpenAtCheckInAsync(appointmentId);
                        break;
                    case AppointmentStatus.Completed:
                        await _billingService.FinaliseAsync(appointmentId);
                        break;
                    case AppointmentStatus.Cancelled or AppointmentStatus.NoShow when from is AppointmentStatus.CheckedIn or AppointmentStatus.InConsultation:
                        await _billingService.VoidAsync(appointmentId, (to == AppointmentStatus.Cancelled ? "Cancelled" : "No-show") + " after check-in · refund due");
                        break;
                }
            }
            catch (Exception ex)
            {
                // The status change is saved; a billing hiccup must not undo it. The bill is re-created on the next visit to the bill page.
                _logger.LogError(ex, "Billing side effect failed for appointment {Id} ({From} → {To})", appointmentId, from, to);
            }
            // After billing, so the completion notice can quote the bill total.
            await _notificationService.AppointmentStatusChangedAsync(appointmentId, from, to);
        }

        /// <summary>Side effects after a reschedule: notify the patient and the doctor.</summary>
        private Task OnRescheduledAsync(int appointmentId, DateTime from) => _notificationService.AppointmentRescheduledAsync(appointmentId, from);
    }
}
