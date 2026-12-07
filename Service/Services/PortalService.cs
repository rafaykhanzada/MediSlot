using Core.Constants;
using Core.Data.DTO;
using Core.Data.Entities;
using Core.Utils;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Service.IServices;
using UnitofWork;

namespace Service.Services
{
    /// <summary>
    /// Patient portal (PortalMobile artboard): sign-in lookup, home, visits &amp; bills, alerts,
    /// and the front desk's "portal access" invite on the patient profile.
    /// </summary>
    public class PortalService(IUnitOfWork unitOfWork, UserManager<User> userManager, INotificationService notificationService, ILogger<PortalService> logger) : IPortalService
    {
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly UserManager<User> _userManager = userManager;
        private readonly INotificationService _notificationService = notificationService;
        private readonly ILogger<PortalService> _logger = logger;

        public string UserId { get; set; } = string.Empty;

        private static readonly string[] Upcoming = [AppointmentStatus.Requested, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn, AppointmentStatus.InConsultation];
        private static readonly string[] Past = [AppointmentStatus.Completed, AppointmentStatus.NoShow, AppointmentStatus.Cancelled];

        // ------------------------------------------------------------------ Sign-in

        public async Task<User?> FindLoginAsync(string? login)
        {
            var digits = Fmt.Digits(login);
            if (digits.Length < 10) return null;
            var phone = Fmt.PhoneDigits(login);
            var rows = await _unitOfWork.PatientRepository.Query()
                .Where(p => p.DeletedOn == null && p.UserId != null)
                .Select(p => new { p.UserId, p.Cnic, p.Phone })
                .ToListAsync();
            // CNIC (13 digits, with or without dashes) or mobile (+92 / 03… forms).
            var match = rows.FirstOrDefault(p => Fmt.Digits(p.Cnic) == digits)
                        ?? rows.FirstOrDefault(p => !string.IsNullOrEmpty(phone) && Fmt.PhoneDigits(p.Phone) == phone);
            if (match?.UserId == null) return null;
            var user = await _userManager.FindByIdAsync(match.UserId);
            if (user == null || !user.IsActive || user.DeletedOn != null) return null;
            return await _userManager.IsInRoleAsync(user, ApplicationRole.Patient) ? user : null;
        }

        public Task<int?> PatientIdForUser(string userId) =>
            _unitOfWork.PatientRepository.Query().Where(p => p.UserId == userId && p.DeletedOn == null).Select(p => (int?)p.Id).FirstOrDefaultAsync();

        public async Task<PortalShellVM?> Shell(string userId, string lang, DateTime now)
        {
            var p = await _unitOfWork.PatientRepository.Query().Where(x => x.UserId == userId && x.DeletedOn == null)
                .Select(x => new { x.Id, x.FullName, x.UrduName }).FirstOrDefaultAsync();
            if (p == null) return null;
            var scope = new NotificationScope(false, null, p.Id);
            return new PortalShellVM
            {
                PatientId = p.Id,
                FullName = p.FullName,
                FirstName = p.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? p.FullName,
                UrduName = p.UrduName,
                Unread = await _notificationService.UnreadCount(userId, scope, now),
                Lang = lang == "ur" ? "ur" : "en"
            };
        }

        // ------------------------------------------------------------------ Screens

        private IQueryable<Appointment> Mine(int patientId) =>
            _unitOfWork.AppointmentRepository.Query().Where(a => a.PatientId == patientId && a.DeletedOn == null);

        private static IQueryable<PortalAppointmentVM> AsCards(IQueryable<Appointment> q) => q.Select(a => new PortalAppointmentVM
        {
            Id = a.Id,
            Code = "APT-" + a.Number,
            Start = a.Start,
            Status = a.Status,
            Type = a.Type,
            Doctor = a.Doctor!.FullName,
            Spec = a.Doctor.Specializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization!.Name).FirstOrDefault(),
            Room = a.Doctor.Room,
            Fee = a.Fee,
            CanCancel = a.Status == AppointmentStatus.Requested || a.Status == AppointmentStatus.Confirmed
        });

        private IQueryable<PortalVisitVM> AsVisits(IQueryable<Appointment> q)
        {
            var records = _unitOfWork.VisitRecordRepository.Query();
            var invoices = _unitOfWork.InvoiceRepository.Query();
            return q.Select(a => new PortalVisitVM
            {
                AppointmentId = a.Id,
                Start = a.Start,
                Status = a.Status,
                Type = a.Type,
                Doctor = a.Doctor!.FullName,
                Spec = a.Doctor.Specializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization!.Name).FirstOrDefault(),
                Note = a.Status == AppointmentStatus.NoShow ? "Missed appointment"
                     : a.Status == AppointmentStatus.Cancelled ? "Cancelled" + (a.CancelReason != null ? " · " + a.CancelReason : "")
                     : records.Where(r => r.AppointmentId == a.Id).Select(r => r.Diagnosis + (r.FollowUp != null ? " · Follow-up: " + r.FollowUp : "")).FirstOrDefault() ?? "Visit completed",
                InvoiceId = invoices.Where(i => i.AppointmentId == a.Id).Select(i => (int?)i.Id).FirstOrDefault(),
                BillTotal = invoices.Where(i => i.AppointmentId == a.Id).Select(i => (decimal?)i.Total).FirstOrDefault(),
                BillBalance = invoices.Where(i => i.AppointmentId == a.Id && i.Status != InvoiceStatus.Void).Select(i => (decimal?)(i.Total - i.Paid)).FirstOrDefault(),
                BillStatus = invoices.Where(i => i.AppointmentId == a.Id).Select(i => i.Status).FirstOrDefault()
            });
        }

        private async Task<(decimal Amount, int Count)> OutstandingAsync(int patientId)
        {
            var open = _unitOfWork.InvoiceRepository.Query().Where(i => i.PatientId == patientId && (i.Status == InvoiceStatus.Unpaid || i.Status == InvoiceStatus.Partial));
            return (await open.SumAsync(i => (decimal?)(i.Total - i.Paid)) ?? 0, await open.CountAsync());
        }

        public async Task<PortalHomeVM> Home(PortalShellVM shell, string userId, DateTime now)
        {
            var vm = new PortalHomeVM { Shell = shell };
            var upcoming = Mine(shell.PatientId).Where(a => Upcoming.Contains(a.Status) && a.End >= now.AddMinutes(-30)).OrderBy(a => a.Start);
            vm.Next = await AsCards(upcoming).FirstOrDefaultAsync();
            vm.MoreUpcoming = Math.Max(0, await upcoming.CountAsync() - 1);

            var list = await _notificationService.List(userId, new NotificationScope(false, null, shell.PatientId), new NotificationFilterVM(), now);
            vm.Reminders = list.Items.Where(n => n.Type == NotificationType.Reminder || n.Icon == "confirm")
                .Take(2)
                .Select(n => new PortalReminderVM { Title = n.Title, Urdu = Urdu(n), At = n.At, Channel = n.Channel, Unread = n.Unread })
                .ToList();

            vm.LastVisit = await AsVisits(Mine(shell.PatientId).Where(a => a.Status == AppointmentStatus.Completed).OrderByDescending(a => a.Start)).FirstOrDefaultAsync();
            vm.Outstanding = (await OutstandingAsync(shell.PatientId)).Amount;
            return vm;
        }

        /// <summary>Urdu wording for the portal's reminder cards (reminders are sent in Urdu when chosen).</summary>
        private static string? Urdu(NotificationItemVM n)
        {
            if (n.Icon == "confirm") return "آپ کی ملاقات کی تصدیق ہو گئی ہے";
            if (n.Type != NotificationType.Reminder) return null;
            var time = System.Text.RegularExpressions.Regex.Match(n.Title, @"\d{1,2}:\d{2}").Value;
            var doctor = System.Text.RegularExpressions.Regex.Match(n.Title, @"with (Dr\. \S+)").Groups[1].Value;
            var who = string.IsNullOrEmpty(doctor) ? "ڈاکٹر" : doctor;
            return n.Title.Contains("tomorrow")
                ? $"یاد دہانی: {who} کے ساتھ کل {time} بجے ملاقات"
                : $"یاد دہانی: {who} کے ساتھ آج {time} بجے ملاقات";
        }

        public async Task<PortalVisitsVM> Visits(PortalShellVM shell, DateTime now)
        {
            var vm = new PortalVisitsVM { Shell = shell };
            vm.Upcoming = await AsCards(Mine(shell.PatientId).Where(a => Upcoming.Contains(a.Status) && a.End >= now.AddMinutes(-30)).OrderBy(a => a.Start)).ToListAsync();
            vm.Past = await AsVisits(Mine(shell.PatientId).Where(a => Past.Contains(a.Status) && a.Start <= now.AddDays(30)).OrderByDescending(a => a.Start).Take(30)).ToListAsync();
            (vm.Outstanding, vm.OutstandingCount) = await OutstandingAsync(shell.PatientId);
            return vm;
        }

        public async Task<bool> OwnsInvoice(int patientId, int invoiceId) =>
            await _unitOfWork.InvoiceRepository.Query().AnyAsync(i => i.Id == invoiceId && i.PatientId == patientId);

        // ------------------------------------------------------------------ Front desk: portal access

        public async Task<PortalAccessVM> Access(int patientId)
        {
            var userId = await _unitOfWork.PatientRepository.Query().Where(p => p.Id == patientId).Select(p => p.UserId).FirstOrDefaultAsync();
            if (string.IsNullOrEmpty(userId)) return new PortalAccessVM();
            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return new PortalAccessVM();
            return new PortalAccessVM
            {
                UserName = user.UserName,
                State = !user.IsActive ? "inactive" : await _userManager.HasPasswordAsync(user) ? "active" : "invited"
            };
        }

        /// <summary>Creates the patient's portal login if needed and returns a set-password token (no SMS: staff pass the link on).</summary>
        public async Task<ResultModel> Invite(int patientId)
        {
            var result = new ResultModel();
            User? created = null;
            try
            {
                var patient = await _unitOfWork.PatientRepository.Tracked().FirstOrDefaultAsync(p => p.Id == patientId && p.DeletedOn == null);
                if (patient == null)
                {
                    result.Message = MessageString.NotFound;
                    return result;
                }
                var user = string.IsNullOrEmpty(patient.UserId) ? null : await _userManager.FindByIdAsync(patient.UserId);
                if (user == null)
                {
                    var userName = patient.MrNumber.ToLowerInvariant();
                    if (await _userManager.FindByNameAsync(userName) != null) userName += "-" + patient.Id;
                    user = new User
                    {
                        UserName = userName,
                        // Patients sign in with CNIC or mobile; the address is a non-deliverable placeholder Identity needs.
                        Email = $"{userName}@portal.medislot.invalid",
                        EmailConfirmed = false,
                        Name = patient.FullName,
                        PhoneNumber = patient.Phone,
                        CreatedOn = DateTime.Now,
                        CreatedBy = UserId,
                        IsActive = true
                    };
                    var create = await _userManager.CreateAsync(user);
                    if (!create.Succeeded)
                    {
                        result.Message = string.Join(" ", create.Errors.Select(e => e.Description));
                        return result;
                    }
                    created = user;
                    await _userManager.AddToRoleAsync(user, ApplicationRole.Patient);
                    patient.UserId = user.Id;
                    patient.UpdatedOn = DateTime.Now;
                    patient.UpdatedBy = UserId;
                    await _unitOfWork.CompleteAsync();
                }
                else if (!user.IsActive)
                {
                    result.Message = "This patient's portal access is switched off.";
                    return result;
                }

                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                result.Data = new PortalInviteVM(user.Id, patient.FullName, token);
                result.Success = true;
                result.Message = $"Portal invite ready for {patient.FullName}.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                result.Message = MessageString.ServerError;
                if (created != null) await _userManager.DeleteAsync(created);
            }
            return result;
        }
    }
}
