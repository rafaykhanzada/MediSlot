using Core.Constants;
using Core.Data.Entities;
using Core.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Service.Services
{
    public partial class DemoDataSeeder
    {
        // ------------------------------------------------------------------ Notifications (Notifications artboard)

        /// <summary>
        /// Notifications for the last three days of seeded activity (status changes and reminders), worded like
        /// <see cref="NotificationService"/>. Anything older than 90 minutes starts as read for every staff and doctor
        /// account, so the unread count shows only recent activity.
        /// </summary>
        private async Task SeedNotificationsAsync()
        {
            if (await _db.Notification.AnyAsync()) return;

            var now = DateTime.Now;
            var from = now.AddDays(-3);
            var appts = await _db.Appointment
                .Where(a => a.DeletedOn == null && (a.Events.Any(e => e.At >= from && e.At <= now) || (a.Start >= from && a.Start <= now.AddHours(1))))
                .Select(a => new
                {
                    a.Id, a.Start, a.Type, a.Note, a.CancelReason, a.QueueNumber, a.Status, a.ConfirmedAt, a.CreatedOn, a.RemindHourBefore, a.RemindDayBefore,
                    a.PatientId, Patient = a.Patient!.FullName, a.DoctorId, Doctor = a.Doctor!.FullName, a.Doctor.Room,
                    Spec = a.Doctor.Specializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization!.Name).FirstOrDefault(),
                    Total = _db.Invoice.Where(i => i.AppointmentId == a.Id).Select(i => (decimal?)i.Total).FirstOrDefault(),
                    Events = a.Events.Where(e => e.At >= from && e.At <= now).OrderBy(e => e.At).Select(e => new { e.At, e.ToStatus, e.Actor }).ToList()
                })
                .ToListAsync();
            if (appts.Count == 0) return;

            var clinic = Config.config?["Clinic:Name"] ?? "City Care Clinic";
            var list = new List<Notification>();
            foreach (var a in appts)
            {
                var doctorShort = string.Join(' ', a.Doctor.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2));
                var when = $"{a.Start.ToString("ddd d MMM", Fmt.Culture)}, {Fmt.Time(a.Start)}";
                var where = string.Join(", ", new[] { clinic, a.Room }.Where(s => !string.IsNullOrEmpty(s)));
                var type = AppointmentType.Label(a.Type);

                Notification P(DateTime at, string kind, string icon, string title, string body, string channel = "SMS + App") => new()
                {
                    At = at, Type = kind, Icon = icon, Title = title, Body = body, Audience = NotificationAudience.Patient,
                    AudienceName = "Patient · " + a.Patient, Channel = channel, PatientId = a.PatientId, DoctorId = a.DoctorId,
                    AppointmentId = a.Id, CreatedOn = at, IsActive = true
                };
                Notification D(DateTime at, string kind, string icon, string title, string body) => new()
                {
                    At = at, Type = kind, Icon = icon, Title = title, Body = body, Audience = NotificationAudience.Doctor,
                    AudienceName = "Doctor · " + a.Doctor, Channel = "App", PatientId = a.PatientId, DoctorId = a.DoctorId,
                    AppointmentId = a.Id, CreatedOn = at, IsActive = true
                };

                var previous = AppointmentStatus.Requested;
                foreach (var e in a.Events)
                {
                    var actor = string.IsNullOrEmpty(e.Actor) ? "the front desk" : e.Actor.Split(" · ")[0];
                    switch (e.ToStatus)
                    {
                        case AppointmentStatus.Requested:
                            list.Add(P(e.At, NotificationType.Status, "booked", $"Appointment requested with {doctorShort} · {when}",
                                $"{type}{(a.Spec == null ? "" : " · " + a.Spec)} · {where}. You'll get a confirmation shortly."));
                            list.Add(D(e.At, NotificationType.Status, "booked", $"New booking: {a.Patient} ({type}) · {when}",
                                $"Booked by {actor}{(string.IsNullOrEmpty(a.Note) ? "" : " · " + a.Note)}."));
                            break;
                        case AppointmentStatus.Confirmed:
                            list.Add(P(e.At, NotificationType.Status, "confirm", $"Appointment confirmed · {doctorShort}, {when}", $"{where}. Reminders 1 day and 1 hour before."));
                            break;
                        case AppointmentStatus.CheckedIn:
                            list.Add(D(e.At, NotificationType.Status, "checkin", $"{a.Patient} checked in · Confirmed → Checked-in",
                                $"Added to {a.Doctor}’s queue{(a.QueueNumber is int q ? $" at position {q}" : "")} · by {actor}."));
                            break;
                        case AppointmentStatus.Cancelled:
                            var reason = string.IsNullOrEmpty(a.CancelReason) ? "" : $"Reason: {a.CancelReason.TrimEnd('.')}. ";
                            list.Add(P(e.At, NotificationType.Status, "cancel", $"{a.Patient}’s {Fmt.Time(a.Start)} appointment cancelled", $"{reason}Slot released for {a.Doctor}.", "SMS"));
                            list.Add(D(e.At, NotificationType.Status, "cancel", $"{a.Patient}’s {Fmt.Time(a.Start)} appointment cancelled", $"{reason}{when} · by {actor}."));
                            break;
                        case AppointmentStatus.NoShow:
                            list.Add(D(e.At, NotificationType.Status, "noshow", $"{a.Patient} marked No-show",
                                previous == AppointmentStatus.CheckedIn
                                    ? $"{Fmt.Time(a.Start)} {type.ToLowerInvariant()} with {a.Doctor} · called, but the patient had left."
                                    : $"{Fmt.Time(a.Start)} {type.ToLowerInvariant()} with {a.Doctor} · 15 min grace period passed."));
                            break;
                        case AppointmentStatus.Completed:
                            list.Add(P(e.At, NotificationType.Status, "done", a.Total is decimal t ? $"Visit completed · bill {Fmt.Money(t)} generated" : "Visit completed",
                                $"{a.Patient} · {a.Doctor}{(a.Spec == null ? "" : $" ({a.Spec})")} {type.ToLowerInvariant()}."));
                            break;
                    }
                    previous = e.ToStatus;
                }

                // Reminders that would have gone out for confirmed visits in the window.
                var confirmed = a.ConfirmedAt;
                var hourAt = a.Start.AddMinutes(-60);
                if (a.RemindHourBefore && confirmed < hourAt && hourAt >= from && hourAt <= now
                    && a.Status is not (AppointmentStatus.Requested or AppointmentStatus.Cancelled))
                {
                    var key = $"rem1h:{a.Id}:{a.Start:yyyyMMddHHmm}";
                    var pr = P(hourAt, NotificationType.Reminder, "reminder", $"Reminder: Appointment with {doctorShort} at {Fmt.Time(a.Start)} in 1 hour", $"Sent to {a.Patient} · {where}.");
                    pr.Key = key;
                    var dr = D(hourAt, NotificationType.Reminder, "reminder", $"Reminder: {a.Patient} ({type}) at {Fmt.Time(a.Start)} in 1 hour",
                        $"{(string.IsNullOrEmpty(a.Note) ? "No booking note" : a.Note)}.");
                    dr.Key = key + ":d";
                    list.Add(pr);
                    list.Add(dr);
                }
                var dayAt = a.Start.Date.AddDays(-1).AddHours(18);
                if (a.RemindDayBefore && confirmed < dayAt && a.CreatedOn < dayAt && dayAt >= from && dayAt <= now
                    && a.Status is not (AppointmentStatus.Requested or AppointmentStatus.Cancelled))
                {
                    var rd = P(dayAt, NotificationType.Reminder, "reminder", $"Reminder: Appointment with {doctorShort} tomorrow at {Fmt.Time(a.Start)}", $"Sent to {a.Patient} · {where}.");
                    rd.Key = $"rem1d:{a.Id}:{a.Start:yyyyMMddHHmm}";
                    list.Add(rd);
                }
            }

            _db.Notification.AddRange(list);
            await _db.SaveChangesAsync();

            // Older items start as read for every staff and doctor account.
            var readBefore = now.AddMinutes(-90);
            var userIds = new List<string>();
            foreach (var role in new[] { ApplicationRole.Admin, ApplicationRole.Receptionist, ApplicationRole.Doctor })
                userIds.AddRange((await _userManager.GetUsersInRoleAsync(role)).Select(u => u.Id));
            var old = list.Where(n => n.At < readBefore).Select(n => n.Id).ToList();
            foreach (var userId in userIds.Distinct())
                _db.NotificationRead.AddRange(old.Select(id => new NotificationRead { NotificationId = id, UserId = userId, ReadAt = now }));
            await _db.SaveChangesAsync();
            _logger.LogInformation("Seeded {Count} demo notifications.", list.Count);
        }
    }
}
