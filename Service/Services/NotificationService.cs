using Core.Constants;
using Core.Data.DTO;
using Core.Data.Entities;
using Core.Utils;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Service.IServices;
using Service.Notifications;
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
    /// Notification centre (Notifications artboard): reading, read state and event publishing. Booking, status changes,
    /// reschedules, payments and reminders (1 hour before; 6 PM the day before; or "Send reminder now") are published
    /// to the <see cref="IAppointmentEventPublisher"/>; the subscribed notifiers (OBSERVER pattern) write the patient's
    /// and the doctor's notifications and the console log. Read state is per user.
    /// In-app delivery only: the "SMS" channel label records what would be texted; no SMS gateway exists yet.
    /// </summary>
    public class NotificationService(IUnitOfWork unitOfWork, IAppointmentEventPublisher events, ILogger<NotificationService> logger) : INotificationService
    {
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly IAppointmentEventPublisher _events = events;
        private readonly ILogger<NotificationService> _logger = logger;

        /// <summary>The panel and the unread count look this many days back.</summary>
        public const int WindowDays = 14;
        private const int MaxItems = 100;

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

        // ------------------------------------------------------------------ Events (OBSERVER: published to the subscribed notifiers)

        /// <summary>The facts every notifier needs about one appointment.</summary>
        private Task<AppointmentSnapshot?> SnapshotAsync(int appointmentId) =>
            _unitOfWork.AppointmentRepository.Query().Where(a => a.Id == appointmentId).Select(a => new AppointmentSnapshot
            {
                Id = a.Id,
                Number = a.Number,
                Start = a.Start,
                Type = a.Type,
                Status = a.Status,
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

        /// <summary>Best effort: a failure is logged and never undoes the change that caused the event.</summary>
        private async Task<int> PublishAsync(int appointmentId, Func<AppointmentSnapshot, Task<AppointmentNews>> news, string what)
        {
            try
            {
                var a = await SnapshotAsync(appointmentId);
                return a == null ? 0 : await _events.PublishAsync(await news(a));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Notification for {What} failed", what);
                return 0;
            }
        }

        public Task AppointmentBookedAsync(int appointmentId) =>
            PublishAsync(appointmentId, a => Task.FromResult(new AppointmentNews { Kind = NewsKind.Booked, Appointment = a }), $"booking {appointmentId}");

        public Task AppointmentStatusChangedAsync(int appointmentId, string from, string to) =>
            PublishAsync(appointmentId, async a => new AppointmentNews
            {
                Kind = NewsKind.StatusChanged, Appointment = a, From = from, To = to,
                Bill = to == AppointmentStatus.Completed
                    ? await _unitOfWork.InvoiceRepository.Query().Where(i => i.AppointmentId == appointmentId)
                        .Select(i => new BillInfo(i.Id, i.Number, i.Total, false, 0, null)).FirstOrDefaultAsync()
                    : null
            }, $"appointment {appointmentId} → {to}");

        public Task AppointmentRescheduledAsync(int appointmentId, DateTime from) =>
            PublishAsync(appointmentId, a => Task.FromResult(new AppointmentNews { Kind = NewsKind.Rescheduled, Appointment = a, PreviousStart = from }),
                $"reschedule {appointmentId}");

        public async Task InvoicePaidAsync(int invoiceId, decimal amount, string method)
        {
            try
            {
                var inv = await _unitOfWork.InvoiceRepository.Query().Where(i => i.Id == invoiceId)
                    .Select(i => new { i.Number, i.AppointmentId, i.Status, i.Total }).FirstOrDefaultAsync();
                if (inv == null) return;
                var bill = new BillInfo(invoiceId, inv.Number, inv.Total, inv.Status == InvoiceStatus.Paid, amount, method);
                await PublishAsync(inv.AppointmentId, a => Task.FromResult(new AppointmentNews { Kind = NewsKind.PaymentReceived, Appointment = a, Bill = bill }),
                    $"invoice {invoiceId} payment");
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
                created += await PublishAsync(s.Id, async a => new AppointmentNews
                {
                    Kind = NewsKind.ReminderHourBefore, Appointment = a, At = now, Key = key,
                    BookedAfter = await _unitOfWork.AppointmentRepository.Query()
                        .CountAsync(x => x.DoctorId == a.DoctorId && x.DeletedOn == null && x.Start.Date == a.Start.Date && x.Start > a.Start
                                         && (x.Status == AppointmentStatus.Requested || x.Status == AppointmentStatus.Confirmed || x.Status == AppointmentStatus.CheckedIn))
                }, $"reminder {key}");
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
                    created += await PublishAsync(s.Id, a => Task.FromResult(new AppointmentNews { Kind = NewsKind.ReminderDayBefore, Appointment = a, At = now, Key = key }),
                        $"reminder {key}");
                }
            }
            return created;
        }

        public async Task<ResultModel> SendReminderNowAsync(int appointmentId, DateTime now)
        {
            var result = new ResultModel();
            var a = await SnapshotAsync(appointmentId);
            if (a == null)
            {
                result.Message = MessageString.NotFound;
                return result;
            }
            if (a.Status is not (AppointmentStatus.Requested or AppointmentStatus.Confirmed) || a.Start <= now)
            {
                result.Message = "Reminders are only sent for upcoming appointments that are Requested or Confirmed.";
                return result;
            }
            var sent = await _events.PublishAsync(new AppointmentNews { Kind = NewsKind.ReminderNow, Appointment = a, At = now });
            result.Success = sent > 0;
            result.Data = sent;
            result.Message = sent > 0 ? $"Reminder sent to {a.Patient} and {a.Doctor}." : MessageString.ServerError;
            return result;
        }
    }
}
