using Core.Constants;
using Core.Data.DTO;
using Core.Data.Entities;
using Core.Domain.Factories;
using Core.Domain.ValueObjects;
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
                DueBills = (await OutstandingAsync(p.Id)).Count,
                Lang = lang == "ur" ? "ur" : "en"
            };
        }

        // ------------------------------------------------------------------ Screens

        private IQueryable<Appointment> Mine(int patientId) =>
            _unitOfWork.AppointmentRepository.Query().Where(a => a.PatientId == patientId && a.DeletedOn == null);

        private IQueryable<PortalAppointmentVM> AsCards(IQueryable<Appointment> q)
        {
            var invoices = _unitOfWork.InvoiceRepository.Query();
            return q.Select(a => new PortalAppointmentVM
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
            CanCancel = a.Status == AppointmentStatus.Requested || a.Status == AppointmentStatus.Confirmed,
            InvoiceId = invoices.Where(i => i.AppointmentId == a.Id).Select(i => (int?)i.Id).FirstOrDefault(),
            BillTotal = invoices.Where(i => i.AppointmentId == a.Id).Select(i => (decimal?)i.Total).FirstOrDefault(),
            BillStatus = invoices.Where(i => i.AppointmentId == a.Id).Select(i => i.Status).FirstOrDefault()
        });
        }

        /// <summary>
        /// Upcoming and in-progress appointments. A visit that is checked in or with the doctor stays listed even
        /// when it runs past its slot, so the patient never loses sight of it (or its bill) before it completes.
        /// </summary>
        private IQueryable<Appointment> Current(int patientId, DateTime now) =>
            Mine(patientId).Where(a => Upcoming.Contains(a.Status) &&
                (a.End >= now.AddMinutes(-30) || a.Status == AppointmentStatus.CheckedIn || a.Status == AppointmentStatus.InConsultation));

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
            var upcoming = Current(shell.PatientId, now).OrderBy(a => a.Start);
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
            vm.Upcoming = await AsCards(Current(shell.PatientId, now).OrderBy(a => a.Start)).ToListAsync();
            // Every past visit: a cap here used to hide older visits, and with them their bills.
            vm.Past = await AsVisits(Mine(shell.PatientId).Where(a => Past.Contains(a.Status)).OrderByDescending(a => a.Start)).ToListAsync();
            (vm.Outstanding, vm.OutstandingCount) = await OutstandingAsync(shell.PatientId);
            return vm;
        }

        public async Task<bool> OwnsInvoice(int patientId, int invoiceId) =>
            await _unitOfWork.InvoiceRepository.Query().AnyAsync(i => i.Id == invoiceId && i.PatientId == patientId);

        public async Task<string> ReminderLanguage(string userId) =>
            await _unitOfWork.PatientRepository.Query().Where(p => p.UserId == userId && p.DeletedOn == null)
                .Select(p => p.ReminderLanguage).FirstOrDefaultAsync() ?? "en";

        public async Task SetReminderLanguage(string userId, string lang)
        {
            var patient = await _unitOfWork.PatientRepository.Tracked().FirstOrDefaultAsync(p => p.UserId == userId && p.DeletedOn == null);
            if (patient == null || patient.ReminderLanguage == lang) return;
            patient.ReminderLanguage = lang;
            patient.UpdatedOn = DateTime.Now;
            await _unitOfWork.CompleteAsync();
        }

        public async Task<bool> OwnsAppointment(int patientId, int appointmentId) =>
            await Mine(patientId).AnyAsync(a => a.Id == appointmentId);

        public async Task<PortalProfileVM?> Profile(PortalShellVM shell)
        {
            var vm = await _unitOfWork.PatientRepository.Query().Where(p => p.Id == shell.PatientId && p.DeletedOn == null)
                .Select(p => new PortalProfileVM
                {
                    MrNumber = p.MrNumber,
                    FullName = p.FullName,
                    UrduName = p.UrduName,
                    FatherName = p.FatherName,
                    Cnic = p.Cnic,
                    DateOfBirth = p.DateOfBirth,
                    Sex = p.Sex,
                    BloodGroup = p.BloodGroup,
                    Phone = p.Phone,
                    Address = p.Address,
                    City = p.City,
                    EmergencyContactName = p.EmergencyContactName,
                    EmergencyContactPhone = p.EmergencyContactPhone,
                    Allergies = p.Allergies,
                    Conditions = p.Conditions,
                    ReminderLanguage = p.ReminderLanguage
                }).FirstOrDefaultAsync();
            if (vm == null) return null;
            vm.Shell = shell;
            vm.Contact = new PortalContactVM
            {
                Phone = vm.Phone, Address = vm.Address, City = vm.City,
                EmergencyContactName = vm.EmergencyContactName, EmergencyContactPhone = vm.EmergencyContactPhone,
                ReminderLanguage = vm.ReminderLanguage
            };
            return vm;
        }

        /// <summary>
        /// Saves the patient's own contact details. Returns field errors (empty when saved). The mobile number is also a
        /// portal sign-in, so it must be valid and not be another portal patient's sign-in.
        /// </summary>
        public async Task<Dictionary<string, string>> UpdateContact(int patientId, PortalContactVM form)
        {
            var errors = new Dictionary<string, string>();
            static string? Clean(string? v, int max) => string.IsNullOrWhiteSpace(v) ? null : v.Trim()[..Math.Min(v.Trim().Length, max)];

            string? phone = null, emergency = null;
            if (string.IsNullOrWhiteSpace(form.Phone)) errors["Contact.Phone"] = "Enter your mobile number.";
            else if (!PhoneNumber.IsValid(form.Phone)) errors["Contact.Phone"] = PhoneNumber.FormatHint;
            else phone = Fmt.Phone(form.Phone);
            if (!string.IsNullOrWhiteSpace(form.EmergencyContactPhone))
            {
                if (!PhoneNumber.IsValid(form.EmergencyContactPhone)) errors["Contact.EmergencyContactPhone"] = PhoneNumber.FormatHint;
                else emergency = Fmt.Phone(form.EmergencyContactPhone);
            }
            if (phone != null)
            {
                var digits = Fmt.PhoneDigits(phone);
                var others = await _unitOfWork.PatientRepository.Query()
                    .Where(p => p.Id != patientId && p.DeletedOn == null && p.UserId != null).Select(p => p.Phone).ToListAsync();
                if (others.Any(o => Fmt.PhoneDigits(o) == digits))
                    errors["Contact.Phone"] = "This number is already used to sign in by another patient. Ask the reception desk for help.";
            }
            if (errors.Count > 0) return errors;

            var patient = await _unitOfWork.PatientRepository.Tracked().FirstOrDefaultAsync(p => p.Id == patientId && p.DeletedOn == null);
            if (patient == null) { errors[""] = "Your record could not be found. Please contact the clinic."; return errors; }
            patient.Phone = phone!;
            patient.Address = Clean(form.Address, 200);
            patient.City = Clean(form.City, 50);
            patient.EmergencyContactName = Clean(form.EmergencyContactName, 100);
            patient.EmergencyContactPhone = emergency;
            patient.ReminderLanguage = form.ReminderLanguage == "ur" ? "ur" : "en";
            patient.UpdatedOn = DateTime.Now;
            patient.UpdatedBy = patient.UserId;

            // Keep the sign-in account's phone in step with the record.
            if (patient.UserId != null && await _userManager.FindByIdAsync(patient.UserId) is { } user && user.PhoneNumber != phone)
            {
                user.PhoneNumber = phone;
                user.UpdatedOn = DateTime.Now;
                await _userManager.UpdateAsync(user);
            }
            await _unitOfWork.CompleteAsync();
            return errors;
        }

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
                    // Patients sign in with CNIC or mobile; the factory gives them the placeholder e-mail Identity needs.
                    user = UserFactory.CreateAccount(AccountKind.Patient, userName, patient.FullName, phone: patient.Phone, createdBy: UserId);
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
