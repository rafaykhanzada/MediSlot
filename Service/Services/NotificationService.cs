using Core.Constants;
using Core.Data.DTO;
using Core.Data.Entities;
using Core.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Service.IServices;
using UnitofWork;

namespace Service.Services
{
    /// <summary>What a signed-in user may see in the notification centre.</summary>
    public sealed record NotificationScope(bool All, int? DoctorId, int? PatientId)
    {
        public static readonly NotificationScope None = new(false, null, null);
        public bool IsNone => !All && DoctorId == null && PatientId == null;
    }

    /// <summary>
    /// Notification centre (Notifications artboard). Notifications are written when appointments are booked,
    /// confirmed, checked in, cancelled, marked No-show, rescheduled or completed, when a bill is paid, and by the
    /// reminder worker (1 hour before; 6 PM the day before). Read state is per user.
    /// In-app delivery only: the "SMS" channel label records what would be texted; no SMS gateway exists yet.
    /// </summary>
    public class NotificationService(IUnitOfWork unitOfWork, ILogger<NotificationService> logger) : INotificationService
    {
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly ILogger<NotificationService> _logger = logger;

        /// <summary>The panel and the unread count look this many days back.</summary>
        public const int WindowDays = 14;
        private const int MaxItems = 100;
        private const string PatientChannel = "SMS + App";

        private static string Clinic => Brand.Short;

        // ------------------------------------------------------------------ Reading

        public async Task<NotificationScope> ScopeAsync(string? userId, IEnumerable<string> roles)
        {
            if (string.IsNullOrEmpty(userId)) return NotificationScope.None;
            var set = roles.ToHashSet();
            if (set.Contains(ApplicationRole.Admin) || set.Contains(ApplicationRole.Receptionist)) return new(true, null, null);
            if (set.Contains(ApplicationRole.Doctor))
            {
                var doctorId = await _unitOfWork.DoctorRepository.Query().Where(d => d.UserId == userId && d.DeletedOn == null).Select(d => (int?)d.Id).FirstOrDefaultAsync();
                return doctorId == null ? NotificationScope.None : new(false, doctorId, null);
            }
            if (set.Contains(ApplicationRole.Patient))
            {
                var patientId = await _unitOfWork.PatientRepository.Query().Where(p => p.UserId == userId && p.DeletedOn == null).Select(p => (int?)p.Id).FirstOrDefaultAsync();
                return patientId == null ? NotificationScope.None : new(false, null, patientId);
            }
            // Legacy User / Guest roles get the reception view (see DECISIONS: roles).
            return new(true, null, null);
        }

        private IQueryable<Notification> Visible(NotificationScope scope, DateTime now)
        {
            var from = now.AddDays(-WindowDays);
            var q = _unitOfWork.NotificationRepository.Query().Where(n => n.DeletedOn == null && n.At >= from && n.At <= now.AddMinutes(1));
            if (scope.All) return q;
            if (scope.DoctorId is int d) return q.Where(n => n.Audience == NotificationAudience.Doctor && n.DoctorId == d);
            if (scope.PatientId is int p) return q.Where(n => n.Audience == NotificationAudience.Patient && n.PatientId == p);
            return q.Where(n => false);
        }

        public async Task<int> UnreadCount(string userId, NotificationScope scope, DateTime now)
        {
            if (scope.IsNone) return 0;
            return await Visible(scope, now).CountAsync(n => !n.Reads.Any(r => r.UserId == userId));
        }

        public async Task<NotificationListVM> List(string userId, NotificationScope scope, NotificationFilterVM filter, DateTime now)
        {
            filter.Tab = filter.Tab is NotificationType.Reminder or NotificationType.Status ? filter.Tab : "all";
            filter.Who = scope.All && filter.Who is NotificationAudience.Patient or NotificationAudience.Doctor ? filter.Who : "all";
            var vm = new NotificationListVM { Filter = filter, ShowAudience = scope.All, WindowDays = WindowDays };
            if (scope.IsNone) return vm;

            var visible = Visible(scope, now);
            var who = filter.Who == "all" ? visible : visible.Where(n => n.Audience == filter.Who);
            vm.Counts = new Dictionary<string, int>
            {
                ["all"] = await who.CountAsync(),
                [NotificationType.Reminder] = await who.CountAsync(n => n.Type == NotificationType.Reminder),
                [NotificationType.Status] = await who.CountAsync(n => n.Type == NotificationType.Status)
            };
            vm.UnreadCount = await visible.CountAsync(n => !n.Reads.Any(r => r.UserId == userId));

            var q = who;
            if (filter.Tab != "all") q = q.Where(n => n.Type == filter.Tab);
            if (filter.Unread) q = q.Where(n => !n.Reads.Any(r => r.UserId == userId));
            vm.Items = await q.OrderByDescending(n => n.At).ThenByDescending(n => n.Id).Take(MaxItems)
                .Select(n => new NotificationItemVM
                {
                    Id = n.Id,
                    At = n.At,
                    Type = n.Type,
                    Icon = n.Icon,
                    Title = n.Title,
                    Body = n.Body,
                    Audience = n.Audience,
                    AudienceName = n.AudienceName,
                    Channel = n.Channel,
                    Unread = !n.Reads.Any(r => r.UserId == userId),
                    AppointmentId = n.AppointmentId,
                    InvoiceId = n.InvoiceId,
                    PatientId = n.PatientId,
                    DoctorId = n.DoctorId,
                    Seen = n.Reads.Any(r => r.UserId == (n.Audience == NotificationAudience.Patient ? n.Patient!.UserId : n.Doctor!.UserId))
                }).ToListAsync();
            return vm;
        }

        public async Task<bool> ToggleRead(int id, string userId, NotificationScope scope, DateTime now)
        {
            if (!await Visible(scope, now).AnyAsync(n => n.Id == id)) return false;
            try
            {
                var read = await _unitOfWork.NotificationReadRepository.Tracked().FirstOrDefaultAsync(r => r.NotificationId == id && r.UserId == userId);
                if (read != null) _unitOfWork.NotificationReadRepository.Delete(read);
                else _unitOfWork.NotificationReadRepository.Insert(new NotificationRead { NotificationId = id, UserId = userId, ReadAt = now });
                await _unitOfWork.CompleteAsync();
                return true;
            }
            catch (DbUpdateException ex)
            {
                // Double click: the other request already toggled it.
                _logger.LogInformation(ex, "Notification {Id} read toggle raced", id);
                _unitOfWork.ClearChanges();
                return true;
            }
        }

        public async Task<int> MarkAllRead(string userId, NotificationScope scope, DateTime now)
        {
            if (scope.IsNone) return 0;
            var ids = await Visible(scope, now).Where(n => !n.Reads.Any(r => r.UserId == userId)).Select(n => n.Id).ToListAsync();
            if (ids.Count == 0) return 0;
            try
            {
                _unitOfWork.NotificationReadRepository.InsertAll(ids.Select(id => new NotificationRead { NotificationId = id, UserId = userId, ReadAt = now }));
                await _unitOfWork.CompleteAsync();
            }
            catch (DbUpdateException ex)
            {
                _logger.LogInformation(ex, "Mark all read raced for {User}", userId);
                _unitOfWork.ClearChanges();
            }
            return ids.Count;
        }

        // ------------------------------------------------------------------ Events

        private sealed class Info
        {
            public int Id { get; init; }
            public DateTime Start { get; init; }
            public string Type { get; init; } = string.Empty;
            public string? Note { get; init; }
            public string? CancelReason { get; init; }
            public int? QueueNumber { get; init; }
            public int PatientId { get; init; }
            public string Patient { get; init; } = string.Empty;
            public int DoctorId { get; init; }
            public string Doctor { get; init; } = string.Empty;
            public string? Spec { get; init; }
            public string? Room { get; init; }
            public string? Actor { get; init; }

            public string DoctorShort => string.Join(' ', Doctor.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2));
            public string When => $"{Start.ToString("ddd d MMM", Fmt.Culture)}, {Fmt.Time(Start)}";
            public string ActorName => string.IsNullOrEmpty(Actor) ? "the front desk" : Actor.Split(" · ")[0];
            public string Where => string.Join(", ", new[] { Clinic, Room }.Where(s => !string.IsNullOrEmpty(s)));
        }

        private Task<Info?> InfoAsync(int appointmentId) =>
            _unitOfWork.AppointmentRepository.Query().Where(a => a.Id == appointmentId).Select(a => new Info
            {
                Id = a.Id,
                Start = a.Start,
                Type = a.Type,
                Note = a.Note,
                CancelReason = a.CancelReason,
                QueueNumber = a.QueueNumber,
                PatientId = a.PatientId,
                Patient = a.Patient!.FullName,
                DoctorId = a.DoctorId,
                Doctor = a.Doctor!.FullName,
                Spec = a.Doctor.Specializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization!.Name).FirstOrDefault(),
                Room = a.Doctor.Room,
                Actor = a.Events.OrderByDescending(e => e.At).ThenByDescending(e => e.Id).Select(e => e.Actor).FirstOrDefault()
            }).FirstOrDefaultAsync();

        private static Notification ForPatient(Info a, DateTime at, string type, string icon, string title, string? body, string channel = PatientChannel) => new()
        {
            At = at, Type = type, Icon = icon, Title = Cut(title, 200), Body = Cut(body, 300),
            Audience = NotificationAudience.Patient, AudienceName = "Patient · " + a.Patient, Channel = channel,
            PatientId = a.PatientId, DoctorId = a.DoctorId, AppointmentId = a.Id, CreatedOn = at, IsActive = true
        };

        private static Notification ForDoctor(Info a, DateTime at, string type, string icon, string title, string? body) => new()
        {
            At = at, Type = type, Icon = icon, Title = Cut(title, 200), Body = Cut(body, 300),
            Audience = NotificationAudience.Doctor, AudienceName = "Doctor · " + a.Doctor, Channel = "App",
            PatientId = a.PatientId, DoctorId = a.DoctorId, AppointmentId = a.Id, CreatedOn = at, IsActive = true
        };

        [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(s))]
        private static string? Cut(string? s, int max) => s == null || s.Length <= max ? s : s[..(max - 1)] + "…";

        private async Task SaveAsync(IEnumerable<Notification> items, string what)
        {
            try
            {
                _unitOfWork.NotificationRepository.InsertAll(items);
                await _unitOfWork.CompleteAsync();
            }
            catch (Exception ex)
            {
                // A missing notification must never undo the booking / status change that caused it.
                _logger.LogError(ex, "Could not write notifications for {What}", what);
                _unitOfWork.ClearChanges();
            }
        }

        public async Task AppointmentBookedAsync(int appointmentId)
        {
            try
            {
                var a = await InfoAsync(appointmentId);
                if (a == null) return;
                var now = DateTime.Now;
                await SaveAsync(
                [
                    ForPatient(a, now, NotificationType.Status, "booked", $"Appointment requested with {a.DoctorShort} · {a.When}",
                        $"{AppointmentType.Label(a.Type)}{(a.Spec == null ? "" : " · " + a.Spec)} · {a.Where}. You'll get a confirmation shortly."),
                    ForDoctor(a, now, NotificationType.Status, "booked", $"New booking: {a.Patient} ({AppointmentType.Label(a.Type)}) · {a.When}",
                        $"Booked by {a.ActorName}{(string.IsNullOrEmpty(a.Note) ? "" : " · " + a.Note)}.")
                ], $"booking {appointmentId}");
            }
            catch (Exception ex) { _logger.LogError(ex, "Booking notification failed for {Id}", appointmentId); }
        }

        public async Task AppointmentStatusChangedAsync(int appointmentId, string from, string to)
        {
            try
            {
                var a = await InfoAsync(appointmentId);
                if (a == null) return;
                var now = DateTime.Now;
                var list = new List<Notification>();
                var fromLabel = AppointmentService.StatusLabel(from);
                switch (to)
                {
                    case AppointmentStatus.Confirmed:
                        list.Add(ForPatient(a, now, NotificationType.Status, "confirm", $"Appointment confirmed · {a.DoctorShort}, {a.When}",
                            $"{a.Where}. Reminders 1 day and 1 hour before."));
                        break;
                    case AppointmentStatus.CheckedIn:
                        list.Add(ForDoctor(a, now, NotificationType.Status, "checkin", $"{a.Patient} checked in · {fromLabel} → Checked-in",
                            $"Added to {a.Doctor}’s queue{(a.QueueNumber is int q ? $" at position {q}" : "")} · by {a.ActorName}."));
                        break;
                    case AppointmentStatus.Cancelled:
                        var reason = string.IsNullOrEmpty(a.CancelReason) ? "" : $"Reason: {a.CancelReason.TrimEnd('.')}. ";
                        var refund = from is AppointmentStatus.CheckedIn or AppointmentStatus.InConsultation ? " Fee paid at check-in will be refunded." : "";
                        list.Add(ForPatient(a, now, NotificationType.Status, "cancel", $"{a.Patient}’s {Fmt.Time(a.Start)} appointment cancelled",
                            $"{reason}Slot released for {a.Doctor}.{refund}", "SMS"));
                        list.Add(ForDoctor(a, now, NotificationType.Status, "cancel", $"{a.Patient}’s {Fmt.Time(a.Start)} appointment cancelled",
                            $"{reason}{a.When} · by {a.ActorName}."));
                        break;
                    case AppointmentStatus.NoShow:
                        list.Add(ForDoctor(a, now, NotificationType.Status, "noshow", $"{a.Patient} marked No-show",
                            from == AppointmentStatus.CheckedIn
                                ? $"{Fmt.Time(a.Start)} {AppointmentType.Label(a.Type).ToLowerInvariant()} with {a.Doctor} · called, but the patient had left."
                                : $"{Fmt.Time(a.Start)} {AppointmentType.Label(a.Type).ToLowerInvariant()} with {a.Doctor} · 15 min grace period passed."));
                        break;
                    case AppointmentStatus.Completed:
                        var bill = await _unitOfWork.InvoiceRepository.Query().Where(i => i.AppointmentId == appointmentId)
                            .Select(i => new { i.Id, i.Total }).FirstOrDefaultAsync();
                        var n = ForPatient(a, now, NotificationType.Status, "done",
                            bill == null ? "Visit completed" : $"Visit completed · bill {Fmt.Money(bill.Total)} generated",
                            $"{a.Patient} · {a.Doctor}{(a.Spec == null ? "" : $" ({a.Spec})")} {AppointmentType.Label(a.Type).ToLowerInvariant()}.");
                        n.InvoiceId = bill?.Id;
                        list.Add(n);
                        break;
                }
                if (list.Count > 0) await SaveAsync(list, $"appointment {appointmentId} → {to}");
            }
            catch (Exception ex) { _logger.LogError(ex, "Status notification failed for {Id}", appointmentId); }
        }

        public async Task AppointmentRescheduledAsync(int appointmentId, DateTime from)
        {
            try
            {
                var a = await InfoAsync(appointmentId);
                if (a == null) return;
                var now = DateTime.Now;
                var was = $"{from.ToString("ddd d MMM", Fmt.Culture)}, {Fmt.Time(from)}";
                await SaveAsync(
                [
                    ForPatient(a, now, NotificationType.Status, "resched", $"Appointment moved to {a.When}", $"With {a.Doctor} · was {was}. {a.Where}."),
                    ForDoctor(a, now, NotificationType.Status, "resched", $"{a.Patient} moved to {a.When}", $"Was {was} · by {a.ActorName}.")
                ], $"reschedule {appointmentId}");
            }
            catch (Exception ex) { _logger.LogError(ex, "Reschedule notification failed for {Id}", appointmentId); }
        }

        public async Task InvoicePaidAsync(int invoiceId, decimal amount, string method)
        {
            try
            {
                var inv = await _unitOfWork.InvoiceRepository.Query().Where(i => i.Id == invoiceId)
                    .Select(i => new { i.Number, i.AppointmentId, i.Status }).FirstOrDefaultAsync();
                if (inv == null) return;
                var a = await InfoAsync(inv.AppointmentId);
                if (a == null) return;
                var now = DateTime.Now;
                var n = ForPatient(a, now, NotificationType.Status, "paid",
                    inv.Status == InvoiceStatus.Paid ? $"Payment received · {inv.Number} paid in full" : $"Payment received · {inv.Number}",
                    $"{Fmt.Money(amount)} by {PaymentMethod.Label(method).ToLowerInvariant()} · {a.Doctor}, {a.Start.ToString("d MMM", Fmt.Culture)}. Thank you.");
                n.InvoiceId = invoiceId;
                await SaveAsync([n], $"invoice {invoiceId} payment");
            }
            catch (Exception ex) { _logger.LogError(ex, "Payment notification failed for {Id}", invoiceId); }
        }

        // ------------------------------------------------------------------ Reminders

        public async Task<int> SendDueRemindersAsync(DateTime now)
        {
            var created = 0;
            var live = _unitOfWork.AppointmentRepository.Query().Where(a => a.DeletedOn == null && a.Status == AppointmentStatus.Confirmed);

            // 1 hour before: patient (SMS + App) and doctor (App).
            var soon = await live.Where(a => a.RemindHourBefore && a.Start > now && a.Start <= now.AddMinutes(60))
                .Select(a => new { a.Id, a.Start }).ToListAsync();
            foreach (var s in soon)
            {
                var key = $"rem1h:{s.Id}:{s.Start:yyyyMMddHHmm}";
                if (await _unitOfWork.NotificationRepository.Query().AnyAsync(n => n.Key == key)) continue;
                var a = await InfoAsync(s.Id);
                if (a == null) continue;
                var after = await _unitOfWork.AppointmentRepository.Query()
                    .CountAsync(x => x.DoctorId == a.DoctorId && x.DeletedOn == null && x.Start.Date == a.Start.Date && x.Start > a.Start
                                     && (x.Status == AppointmentStatus.Requested || x.Status == AppointmentStatus.Confirmed || x.Status == AppointmentStatus.CheckedIn));
                var patient = ForPatient(a, now, NotificationType.Reminder, "reminder", $"Reminder: Appointment with {a.DoctorShort} at {Fmt.Time(a.Start)} in 1 hour",
                    $"Sent to {a.Patient} · {a.Where}.");
                patient.Key = key;
                var doctor = ForDoctor(a, now, NotificationType.Reminder, "reminder", $"Reminder: {a.Patient} ({AppointmentType.Label(a.Type)}) at {Fmt.Time(a.Start)} in 1 hour",
                    $"{(string.IsNullOrEmpty(a.Note) ? "No booking note" : a.Note)}. {(after == 0 ? "Last booking of the day." : $"{after} more booked after {Fmt.Time(a.Start)}.")}");
                doctor.Key = key + ":d";
                if (await TrySaveReminderAsync([patient, doctor])) created += 2;
            }

            // 1 day before: the 6 PM batch for tomorrow's confirmed appointments (confirmed before the batch).
            if (now.Hour >= 18)
            {
                var batch = now.Date.AddHours(18);
                var tomorrow = now.Date.AddDays(1);
                var next = await live.Where(a => a.RemindDayBefore && a.Start >= tomorrow && a.Start < tomorrow.AddDays(1)
                                                 && a.CreatedOn < batch && a.ConfirmedAt < batch)
                    .Select(a => new { a.Id, a.Start }).ToListAsync();
                foreach (var s in next)
                {
                    var key = $"rem1d:{s.Id}:{s.Start:yyyyMMddHHmm}";
                    if (await _unitOfWork.NotificationRepository.Query().AnyAsync(n => n.Key == key)) continue;
                    var a = await InfoAsync(s.Id);
                    if (a == null) continue;
                    var patient = ForPatient(a, now, NotificationType.Reminder, "reminder", $"Reminder: Appointment with {a.DoctorShort} tomorrow at {Fmt.Time(a.Start)}",
                        $"Sent to {a.Patient} · {a.Where}.");
                    patient.Key = key;
                    if (await TrySaveReminderAsync([patient])) created++;
                }
            }
            return created;
        }

        private async Task<bool> TrySaveReminderAsync(IEnumerable<Notification> items)
        {
            try
            {
                _unitOfWork.NotificationRepository.InsertAll(items);
                await _unitOfWork.CompleteAsync();
                return true;
            }
            catch (DbUpdateException ex)
            {
                // The unique Key index: another run created it first.
                _logger.LogInformation(ex, "Reminder already created");
                _unitOfWork.ClearChanges();
                return false;
            }
        }
    }
}
