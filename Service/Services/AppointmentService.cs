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
    /// <summary>Booking (with the double-booking guard), appointment lifecycle and lists.</summary>
    public partial class AppointmentService(
        IUnitOfWork unitOfWork,
        IScheduleService scheduleService,
        IDoctorService doctorService,
        IBillingService billingService,
        INotificationService notificationService,
        UserManager<User> userManager,
        ILogger<AppointmentService> logger) : IAppointmentService
    {
        public string UserId { get; set; } = string.Empty;
        private readonly ResultModel _resultModel = new();
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly IScheduleService _scheduleService = scheduleService;
        private readonly IDoctorService _doctorService = doctorService;
        private readonly INotificationService _notificationService = notificationService;
        private readonly IBillingService _billingService = billingService;
        private readonly UserManager<User> _userManager = userManager;
        private readonly ILogger<AppointmentService> _logger = logger;

        /// <summary>Message used when a slot was taken between picking and confirming.</summary>
        public const string SlotTaken = "slot-taken";

        private IQueryable<Appointment> Live => _unitOfWork.AppointmentRepository.Query().Where(a => a.DeletedOn == null);

        private static readonly BookingTypeVM[] TypeCards =
        [
            new() { Key = AppointmentType.Opd, Label = "OPD", Short = "Outpatient consultation", Description = "Scheduled outpatient consultation with a specialist.", Icon = "doctor", Shortcut = 1 },
            new() { Key = AppointmentType.Emergency, Label = "Emergency", Short = "Seen as soon as possible", Description = "Urgent case. On-call doctors first; jumps the queue.", Icon = "zap", Shortcut = 2 },
            new() { Key = AppointmentType.FollowUp, Label = "Follow-up", Short = "Review of a previous visit", Description = "Review within 30 days of a previous visit at a reduced fee.", Icon = "repeat", Shortcut = 3 }
        ];

        public static decimal? FeeFor(DoctorCardVM d, string type) => type switch
        {
            AppointmentType.Emergency => d.FeeEmergency,
            AppointmentType.FollowUp => d.FeeFollowUp,
            _ => d.FeeOpd
        };

        // ------------------------------------------------------------------ Booking wizard

        public async Task<BookingVM> Booking(BookingQueryVM q, DateTime now)
        {
            var vm = new BookingVM { Query = q };

            // Resolve what has been chosen so far; drop anything that is no longer valid.
            if (q.PatientId is int pid)
                vm.Patient = (await PatientRows(_unitOfWork.PatientRepository.Query().Where(p => p.Id == pid && p.DeletedOn == null), now)).FirstOrDefault();
            if (vm.Patient == null) q.PatientId = null;

            vm.Type = TypeCards.FirstOrDefault(t => t.Key == q.Type);
            if (vm.Type == null) q.Type = null;

            var directory = (DoctorDirectoryVM)(await _doctorService.GetDirectory(null, null)).Data ?? new DoctorDirectoryVM();
            var all = directory.Doctors;
            if (q.DoctorId is int did)
            {
                var card = all.FirstOrDefault(d => d.Id == did);
                var fee = card == null ? null : FeeFor(card, q.Type ?? AppointmentType.Opd);
                if (card != null && !card.IsOnLeave && fee != null)
                    vm.Doctor = new BookingDoctorVM { Card = card, Fee = fee };
            }
            if (vm.Doctor == null) { q.DoctorId = null; q.Time = null; }

            if (vm.Doctor != null && q.Start is DateTime start)
            {
                var slots = await _scheduleService.Slots(vm.Doctor.Card.Id, start.Date, now);
                var slot = slots.FirstOrDefault(s => s.Start == start);
                if (slot == null) q.Time = null;
                else
                {
                    vm.Start = slot.Start;
                    vm.End = slot.End;
                    if (slot.State != "free")
                    {
                        // Taken (or passed) since it was picked: the review step shows the conflict variant.
                        vm.Conflict = true;
                        vm.Alternatives = Nearest(slots, start);
                    }
                }
            }

            vm.Fee = vm.Doctor?.Fee;
            vm.MaxReach = vm.Patient == null ? 1 : vm.Type == null ? 2 : vm.Doctor == null ? 3 : vm.Start == null ? 4 : 5;
            vm.Step = Math.Clamp(q.Step ?? vm.MaxReach, 1, vm.MaxReach);

            switch (vm.Step)
            {
                case 1:
                    vm.Patients = await SearchPatients(q.Q, now);
                    break;
                case 2:
                    vm.Types = TypeCards.Select(t => new BookingTypeVM
                    {
                        Key = t.Key, Label = t.Label, Short = t.Short, Description = t.Description, Icon = t.Icon, Shortcut = t.Shortcut,
                        FeeRange = FeeRange(all.Where(d => !d.IsOnLeave).Select(d => FeeFor(d, t.Key)))
                    }).ToList();
                    break;
                case 3:
                    var type = q.Type ?? AppointmentType.Opd;
                    vm.Specs = directory.Specs;
                    var list = string.IsNullOrEmpty(q.Spec) || q.Spec == "All" || !directory.Specs.Contains(q.Spec)
                        ? all : all.Where(d => d.Specializations.Contains(q.Spec)).ToList();
                    if (!directory.Specs.Contains(q.Spec ?? "")) q.Spec = "All";
                    var next = await _scheduleService.NextFree(list.Select(d => d.Id), now);
                    vm.Doctors = list.Select(d =>
                    {
                        var fee = FeeFor(d, type);
                        var label = d.IsOnLeave ? "On leave"
                            : fee == null ? "No emergency cover"
                            : type == AppointmentType.Emergency && d.IsOnCall ? "On call now"
                            : next.GetValueOrDefault(d.Id) is DateTime n ? "Next: " + NextLabel(n, now)
                            : "No free slots this week";
                        return new BookingDoctorVM { Card = d, Fee = fee, Next = label, Disabled = d.IsOnLeave || fee == null };
                    })
                    .OrderBy(d => d.Disabled)
                    .ThenByDescending(d => type == AppointmentType.Emergency && d.Card.IsOnCall)
                    .ToList();
                    break;
                case 4:
                    var doctorId = vm.Doctor!.Card.Id;
                    vm.Dates = await _scheduleService.Dates(doctorId, now.Date, now);
                    var picked = q.Date?.Date;
                    vm.Date = picked != null && vm.Dates.Any(d => d.Date == picked) ? picked.Value
                        : vm.Dates.FirstOrDefault(d => d.Free > 0)?.Date ?? vm.Dates[0].Date;
                    vm.Periods = await _scheduleService.Periods(doctorId, vm.Date, now);
                    break;
            }
            return vm;
        }

        /// <summary>Up to two free slots closest to the requested time.</summary>
        private static List<DateTime> Nearest(List<SlotVM> slots, DateTime wanted) =>
            slots.Where(s => s.State == "free" && s.Start != wanted)
                 .OrderBy(s => Math.Abs((s.Start - wanted).TotalMinutes)).ThenBy(s => s.Start)
                 .Take(2).Select(s => s.Start).OrderBy(s => s).ToList();

        private static string NextLabel(DateTime when, DateTime now) =>
            when.Date == now.Date ? $"today {Fmt.Time(when)}"
            : when.Date == now.Date.AddDays(1) ? $"tomorrow {Fmt.Time(when)}"
            : $"{when:ddd} {Fmt.Time(when)}";

        private static string FeeRange(IEnumerable<decimal?> fees)
        {
            var list = fees.Where(f => f is > 0).Select(f => f!.Value).ToList();
            if (list.Count == 0) return "—";
            var (min, max) = (list.Min(), list.Max());
            return min == max ? Fmt.Money(min) : $"{Fmt.Money(min)} – {max:#,0}";
        }

        /// <summary>Step 1: matches for the search, or today's and recent patients.</summary>
        private async Task<List<BookingPatientVM>> SearchPatients(string? q, DateTime now)
        {
            var patients = _unitOfWork.PatientRepository.Query().Where(p => p.DeletedOn == null);
            if (!string.IsNullOrWhiteSpace(q))
                return await PatientRows(PatientService.ApplySearch(patients, q).OrderBy(p => p.FullName).Take(5), now);

            var today = now.Date;
            var todayIds = await Live.Where(a => a.Start >= today && a.Start < today.AddDays(1) && a.Status != AppointmentStatus.Cancelled)
                .OrderBy(a => a.Start).Select(a => a.PatientId).Distinct().Take(3).ToListAsync();
            var recentIds = await Live.Where(a => a.Start < today && a.Status == AppointmentStatus.Completed)
                .OrderByDescending(a => a.Start).Select(a => a.PatientId).Take(20).ToListAsync();
            var ids = todayIds.Concat(recentIds).Distinct().Take(5).ToList();
            var rows = await PatientRows(patients.Where(p => ids.Contains(p.Id)), now);
            return rows.OrderBy(r => ids.IndexOf(r.Id)).ToList();
        }

        private async Task<List<BookingPatientVM>> PatientRows(IQueryable<Patient> patients, DateTime now)
        {
            var today = now.Date;
            var tomorrow = today.AddDays(1);
            var appts = _unitOfWork.AppointmentRepository.Query();
            var rows = await patients.Select(p => new
            {
                p.Id, p.FullName, p.MrNumber, p.Cnic, p.Phone,
                Today = appts.Any(a => a.PatientId == p.Id && a.DeletedOn == null && a.Start >= today && a.Start < tomorrow && a.Status != AppointmentStatus.Cancelled),
                Last = appts.Where(a => a.PatientId == p.Id && a.DeletedOn == null && a.Status == AppointmentStatus.Completed && a.Start < today)
                        .OrderByDescending(a => a.Start).Select(a => (DateTime?)a.Start).FirstOrDefault()
            }).ToListAsync();
            return rows.Select(r => new BookingPatientVM
            {
                Id = r.Id,
                Name = r.FullName,
                MrNumber = r.MrNumber,
                Cnic = r.Cnic,
                Phone = r.Phone,
                Last = r.Today ? "Here today" : r.Last is DateTime l ? $"Last visit {l:d MMM}" : "New patient"
            }).ToList();
        }

        public async Task<ResultModel> Book(BookingFormVM model, DateTime now)
        {
            try
            {
                var patient = await _unitOfWork.PatientRepository.Query().Where(p => p.Id == model.PatientId && p.DeletedOn == null)
                    .Select(p => new { p.Id, p.FullName }).FirstOrDefaultAsync();
                var doctor = await _doctorService.GetCard(model.DoctorId);
                if (patient == null || doctor == null || !AppointmentType.All.Contains(model.Type))
                {
                    _resultModel.Message = "Some booking details are missing. Start again from the first step.";
                    return _resultModel;
                }
                if (doctor.IsOnLeave)
                {
                    _resultModel.Message = $"{doctor.FullName} is on leave.";
                    return _resultModel;
                }
                var fee = FeeFor(doctor, model.Type);
                if (fee == null)
                {
                    _resultModel.Message = $"{doctor.FullName} doesn't take emergency appointments.";
                    return _resultModel;
                }
                var actor = await ActorAsync();

                var outcome = await _unitOfWork.InTransactionAsync(async () =>
                {
                    // Re-check inside the serializable transaction: the slot must exist and be free right now.
                    var slots = await _scheduleService.Slots(doctor.Id, model.Start.Date, now);
                    var slot = slots.FirstOrDefault(s => s.Start == model.Start);
                    if (slot == null) return new BookOutcome(0, $"{Fmt.Time(model.Start)} isn't in {doctor.FullName}'s hours.", null);
                    if (slot.State != "free") return new BookOutcome(0, SlotTaken, Nearest(slots, model.Start));

                    var clash = await Live.Where(a => a.PatientId == patient.Id && a.Status != AppointmentStatus.Cancelled && a.Start < slot.End && a.End > slot.Start)
                        .Select(a => new { a.Start, Doctor = a.Doctor!.FullName }).FirstOrDefaultAsync();
                    if (clash != null)
                        return new BookOutcome(0, $"{patient.FullName} already has an appointment at {Fmt.Time(clash.Start)} with {clash.Doctor}.", null);

                    var number = (await _unitOfWork.AppointmentRepository.Query().MaxAsync(a => (int?)a.Number) ?? 2000) + 1;
                    var appt = new Appointment
                    {
                        Number = number,
                        PatientId = patient.Id,
                        DoctorId = doctor.Id,
                        Start = slot.Start,
                        End = slot.End,
                        Type = model.Type,
                        Status = AppointmentStatus.Requested,
                        Fee = fee.Value,
                        Note = string.IsNullOrWhiteSpace(model.Note) ? null : model.Note.Trim(),
                        RemindHourBefore = model.RemindHourBefore,
                        RemindDayBefore = model.RemindDayBefore,
                        Source = model.Source == "portal" ? "portal" : "desk",
                        CreatedOn = DateTime.Now,
                        CreatedBy = UserId,
                        IsActive = true
                    };
                    var where = model.Source == "portal" ? "Requested from the patient portal" : "Booked at front desk";
                    appt.Events.Add(new AppointmentEvent
                    {
                        At = DateTime.Now,
                        ToStatus = AppointmentStatus.Requested,
                        Title = "Requested",
                        Note = $"{where} · {AppointmentType.Label(model.Type)} · {doctor.FullName} · {Fmt.Time(slot.Start)}" + (model.SendSms ? " · confirmation SMS queued" : ""),
                        ActorId = UserId,
                        Actor = actor
                    });
                    _unitOfWork.AppointmentRepository.Insert(appt);
                    await _unitOfWork.CompleteAsync();
                    return new BookOutcome(appt.Id, null, null);
                });

                if (outcome.Id > 0)
                {
                    _resultModel.Success = true;
                    _resultModel.Data = outcome.Id;
                    _resultModel.Message = "Appointment booked.";
                    await OnBookedAsync(outcome.Id);
                }
                else
                {
                    _resultModel.Message = outcome.Error;
                    _resultModel.Data = outcome.Alternatives ?? [];
                }
            }
            catch (DbUpdateException ex)
            {
                // The unique slot index (or a deadlock between two bookings) caught a race: report it as taken.
                _logger.LogWarning(ex, "Booking clash for doctor {Doctor} at {Start}", model.DoctorId, model.Start);
                _unitOfWork.ClearChanges();
                var slots = await _scheduleService.Slots(model.DoctorId, model.Start.Date, now);
                _resultModel.Message = SlotTaken;
                _resultModel.Data = Nearest(slots, model.Start);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        private sealed record BookOutcome(int Id, string? Error, List<DateTime>? Alternatives);

        /// <summary>Side effects after a booking: notify the patient and the doctor.</summary>
        private Task OnBookedAsync(int appointmentId) => _notificationService.AppointmentBookedAsync(appointmentId);

        // ------------------------------------------------------------------ Reads

        public static IQueryable<AppointmentSummaryVM> Summaries(IQueryable<Appointment> query) => query.Select(a => new AppointmentSummaryVM
        {
            Id = a.Id,
            Number = "APT-" + a.Number,
            Start = a.Start,
            End = a.End,
            Status = a.Status,
            Type = a.Type,
            PatientId = a.PatientId,
            PatientName = a.Patient!.FullName,
            PatientMr = a.Patient.MrNumber,
            PatientPhone = a.Patient.Phone,
            DoctorId = a.DoctorId,
            DoctorName = a.Doctor!.FullName,
            Specialization = a.Doctor.Specializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization!.Name).FirstOrDefault(),
            Room = a.Doctor.Room,
            Note = a.Note,
            CheckedInAt = a.CheckedInAt,
            QueueNumber = a.QueueNumber,
            Fee = a.Fee
        });

        public async Task<AppointmentSummaryVM?> Summary(int id) => await Summaries(Live.Where(a => a.Id == id)).FirstOrDefaultAsync();

        /// <summary>"Rabia Saleem · Reception", "Dr. Ayesha Khan · Cardiology", "Ahmed Raza · Patient portal".</summary>
        private async Task<string> ActorAsync()
        {
            if (string.IsNullOrEmpty(UserId)) return "System";
            var user = await _userManager.FindByIdAsync(UserId);
            if (user == null) return "System";
            var name = user.Name ?? user.UserName ?? "Staff";
            var roles = await _userManager.GetRolesAsync(user);
            if (roles.Contains(ApplicationRole.Doctor) && !roles.Contains(ApplicationRole.Admin))
            {
                var spec = (await _doctorService.GetByUser(user.Id))?.PrimarySpecialization;
                return string.IsNullOrEmpty(spec) ? name : $"{name} · {spec}";
            }
            if (roles.Contains(ApplicationRole.Patient)) return $"{name} · Patient portal";
            if (roles.Contains(ApplicationRole.Receptionist))
                return $"{name} · " + (user.Desk == null || user.Desk.Contains("Main reception") ? "Reception" : user.Desk.Split(" · ")[0]);
            return $"{name} · Admin";
        }
    }
}
