using AutoMapper;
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
    public class PatientService(IMapper mapper, IUnitOfWork unitOfWork, IBillingService billingService, ILogger<PatientService> logger) : IPatientService
    {
        public string UserId { get; set; } = string.Empty;
        private readonly ResultModel _resultModel = new();
        private readonly IMapper _mapper = mapper;
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly ILogger<PatientService> _logger = logger;
        private readonly IBillingService _billingService = billingService;

        private IQueryable<Patient> Active => _unitOfWork.PatientRepository.Query().Where(p => p.DeletedOn == null);

        /// <summary>
        /// Name / MR contains the text; CNIC and phone match on digits, so "35202-1234567-1",
        /// "3520212345671", "0300 1234567" and "+92 300 1234567" all work.
        /// </summary>
        internal static IQueryable<Patient> ApplySearch(IQueryable<Patient> query, string? q)
        {
            if (string.IsNullOrWhiteSpace(q)) return query;
            var text = q.Trim();
            var digits = Fmt.Digits(text);
            var phoneDigits = Fmt.PhoneDigits(text);
            if (digits.Length >= 3)
            {
                return query.Where(p =>
                    p.FullName.Contains(text) ||
                    p.MrNumber.Contains(text) ||
                    p.Cnic.Replace("-", "").Contains(digits) ||
                    p.Phone.Replace(" ", "").Replace("+", "").Contains(digits) ||
                    p.Phone.Replace(" ", "").Replace("+", "").Contains(phoneDigits));
            }
            return query.Where(p => p.FullName.Contains(text) || p.MrNumber.Contains(text));
        }

        public async Task<ResultModel> GetList(PatientFilterVM filter)
        {
            try
            {
                filter.Page = Math.Max(filter.Page, 1);
                filter.PageSize = filter.PageSize is < 1 or > 100 ? 10 : filter.PageSize;

                var query = ApplySearch(Active, filter.Q);
                if (filter.Gender is "F" or "M")
                    query = query.Where(p => p.Sex == filter.Gender);

                var now = DateTime.Now;
                var appts = _unitOfWork.AppointmentRepository.Query().Where(a => a.DeletedOn == null);
                var visits = appts.Where(a => a.Status == AppointmentStatus.Completed);
                switch (filter.Visit)
                {
                    case "30d":
                        var d30 = now.AddDays(-30);
                        query = query.Where(p => visits.Any(a => a.PatientId == p.Id && a.Start >= d30));
                        break;
                    case "6m":
                        var m6 = now.AddMonths(-6);
                        query = query.Where(p => visits.Any(a => a.PatientId == p.Id && a.Start >= m6));
                        break;
                    case "never":
                        query = query.Where(p => !visits.Any(a => a.PatientId == p.Id));
                        break;
                }
                if (filter.DoctorId is int did)
                    query = query.Where(p => appts.Any(a => a.PatientId == p.Id && a.DoctorId == did && a.Status != AppointmentStatus.Cancelled));
                var upcoming = appts.Where(a => a.Start >= now && AppointmentStatus.Open.Contains(a.Status));

                var total = await query.CountAsync();
                var rows = await query
                    .OrderBy(p => p.FullName)
                    .Skip((filter.Page - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .Select(p => new PatientListItemVM
                    {
                        Id = p.Id,
                        MrNumber = p.MrNumber,
                        FullName = p.FullName,
                        Cnic = p.Cnic,
                        Phone = p.Phone,
                        DateOfBirth = p.DateOfBirth,
                        Sex = p.Sex,
                        LastVisit = visits.Where(a => a.PatientId == p.Id && a.Start < now).Max(a => (DateTime?)a.Start),
                        NextAppointmentId = upcoming.Where(a => a.PatientId == p.Id).OrderBy(a => a.Start).Select(a => (int?)a.Id).FirstOrDefault(),
                        NextAppointment = upcoming.Where(a => a.PatientId == p.Id).OrderBy(a => a.Start).Select(a => (DateTime?)a.Start).FirstOrDefault(),
                        NextStatus = upcoming.Where(a => a.PatientId == p.Id).OrderBy(a => a.Start).Select(a => a.Status).FirstOrDefault()
                    })
                    .ToListAsync();

                var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                _resultModel.Data = new PatientListVM
                {
                    Filter = filter,
                    Rows = rows,
                    Total = total,
                    Registered = await Active.CountAsync(),
                    AddedThisMonth = await Active.CountAsync(p => p.CreatedOn >= monthStart),
                    Doctors = await _unitOfWork.DoctorRepository.Query().Where(d => d.DeletedOn == null && d.IsActive)
                        .OrderBy(d => d.FullName).Select(d => new OptionVM(d.Id, d.FullName, null)).ToListAsync()
                };
                _resultModel.Success = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task<ResultModel> Get(int id)
        {
            try
            {
                var patient = await Active.FirstOrDefaultAsync(p => p.Id == id);
                if (patient == null)
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                _resultModel.Data = _mapper.Map<PatientVM>(patient);
                _resultModel.Success = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task<ResultModel> GetProfile(int id)
        {
            try
            {
                var patient = await Active.FirstOrDefaultAsync(p => p.Id == id);
                if (patient == null)
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                var now = DateTime.Now;
                var mine = _unitOfWork.AppointmentRepository.Query().Where(a => a.PatientId == id && a.DeletedOn == null);
                var history = await AppointmentService.Summaries(mine).OrderByDescending(a => a.Start).ToListAsync();
                _resultModel.Data = new PatientProfileVM
                {
                    Patient = _mapper.Map<PatientVM>(patient),
                    History = history,
                    NextAppointment = history.Where(a => a.Start >= now.AddMinutes(-30) && AppointmentStatus.Open.Contains(a.Status))
                                             .OrderBy(a => a.Start).FirstOrDefault(),
                    Visits = await VisitsAsync(mine),
                    Bills = await _billingService.ForPatient(id)
                };
                _resultModel.Success = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        /// <summary>Completed consultations, newest first, with the doctor's diagnosis, prescription and follow-up.</summary>
        protected virtual async Task<List<VisitRecordVM>> VisitsAsync(IQueryable<Appointment> mine)
        {
            var records = _unitOfWork.VisitRecordRepository.Query();
            var invoices = _unitOfWork.InvoiceRepository.Query();
            var rows = await mine.Where(a => a.Status == AppointmentStatus.Completed).OrderByDescending(a => a.Start)
                .Select(a => new
                {
                    a.Id, a.Type, a.Start,
                    Doctor = a.Doctor!.FullName,
                    Record = records.Where(r => r.AppointmentId == a.Id).Select(r => new
                    {
                        r.Diagnosis, r.FollowUp,
                        Medicines = r.Medicines.OrderBy(m => m.Sort).Select(m => m.Name).ToList()
                    }).FirstOrDefault(),
                    InvoiceId = invoices.Where(i => i.AppointmentId == a.Id).Select(i => (int?)i.Id).FirstOrDefault()
                }).ToListAsync();
            return rows.Select(r => new VisitRecordVM
            {
                AppointmentId = r.Id,
                Title = (r.Type == AppointmentType.Emergency ? "Emergency" : r.Type == AppointmentType.FollowUp ? "Follow-up" : "OPD consultation") + " · " + r.Doctor,
                When = r.Start,
                Diagnosis = string.IsNullOrEmpty(r.Record?.Diagnosis) ? null : r.Record.Diagnosis.Replace(";", ","),
                Prescription = r.Record == null || r.Record.Medicines.Count == 0 ? null : string.Join(", ", r.Record.Medicines),
                FollowUp = r.Record?.FollowUp,
                InvoiceId = r.InvoiceId
            }).ToList();
        }

        public async Task<ResultModel> CreateOrUpdate(PatientVM model)
        {
            try
            {
                Normalise(model);

                var duplicate = await CheckCnic(model.Cnic, model.Id);
                if (duplicate.Found)
                {
                    _resultModel.Message = $"This CNIC is already registered to {duplicate.Name} ({duplicate.MrNumber}).";
                    _resultModel.Data = duplicate;
                    return _resultModel;
                }

                Patient entity;
                if (model.Id == 0)
                {
                    entity = _mapper.Map<Patient>(model);
                    entity.Id = 0;
                    entity.MrNumber = await _unitOfWork.PatientRepository.NextMrNumberAsync(DateTime.Today.Year);
                    entity.CreatedOn = DateTime.Now;
                    entity.CreatedBy = UserId;
                    entity.IsActive = true;
                    entity.UserId = null;
                    _unitOfWork.PatientRepository.Insert(entity);
                }
                else
                {
                    entity = await _unitOfWork.PatientRepository.Tracked().FirstOrDefaultAsync(p => p.Id == model.Id && p.DeletedOn == null)
                             ?? throw new KeyNotFoundException();
                    var mr = entity.MrNumber;
                    var created = (entity.CreatedOn, entity.CreatedBy, entity.UserId);
                    _mapper.Map(model, entity);
                    entity.MrNumber = mr;
                    (entity.CreatedOn, entity.CreatedBy, entity.UserId) = created;
                    entity.IsActive = true;
                    entity.UpdatedOn = DateTime.Now;
                    entity.UpdatedBy = UserId;
                }

                var records = await _unitOfWork.CompleteAsync();
                _resultModel.Success = records > 0;
                _resultModel.Message = records > 0
                    ? (model.Id == 0 ? $"{entity.FullName} registered as {entity.MrNumber}." : $"{entity.FullName}'s details were updated.")
                    : MessageString.CreateError;
                _resultModel.Data = _mapper.Map<PatientVM>(entity);
            }
            catch (KeyNotFoundException)
            {
                _resultModel.Message = MessageString.NotFound;
            }
            catch (DbUpdateException ex)
            {
                // The filtered unique index on CNIC catches a duplicate saved between the check and the insert.
                _logger.LogWarning(ex, "Patient save rejected by the database");
                _resultModel.Message = "This CNIC is already registered to another patient.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task<ResultModel> Delete(int id)
        {
            try
            {
                var patient = await _unitOfWork.PatientRepository.Tracked().FirstOrDefaultAsync(p => p.Id == id && p.DeletedOn == null);
                if (patient == null)
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                _unitOfWork.PatientRepository.SoftDelete(patient, UserId);
                var records = await _unitOfWork.CompleteAsync();
                _resultModel.Success = records > 0;
                _resultModel.Message = records > 0 ? MessageString.Deleted : MessageString.DeleteError;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task<DuplicateCheckVM> CheckCnic(string? cnic, int excludeId)
        {
            if (!Fmt.IsCnic(cnic)) return new DuplicateCheckVM();
            var formatted = Fmt.Cnic(cnic);
            var match = await Active
                .Where(p => p.Cnic == formatted && p.Id != excludeId)
                .Select(p => new DuplicateCheckVM { Found = true, Id = p.Id, Name = p.FullName, MrNumber = p.MrNumber })
                .FirstOrDefaultAsync();
            return match ?? new DuplicateCheckVM();
        }

        public async Task<List<OptionVM>> Lookup(string? q, int take = 8)
        {
            if (string.IsNullOrWhiteSpace(q)) return [];
            return await ApplySearch(Active, q)
                .OrderBy(p => p.FullName)
                .Take(take)
                .Select(p => new OptionVM(p.Id, p.FullName, p.MrNumber + " · " + p.Phone))
                .ToListAsync();
        }

        private static void Normalise(PatientVM model)
        {
            model.FullName = string.Join(' ', model.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            model.Cnic = Fmt.Cnic(model.Cnic);
            model.Phone = Fmt.Phone(model.Phone);
            model.EmergencyContactPhone = string.IsNullOrWhiteSpace(model.EmergencyContactPhone) ? null : Fmt.Phone(model.EmergencyContactPhone);
            model.UrduName = Clean(model.UrduName);
            model.FatherName = Clean(model.FatherName);
            model.BloodGroup = Clean(model.BloodGroup)?.ToUpperInvariant();
            model.City = Clean(model.City);
            model.Address = Clean(model.Address);
            model.EmergencyContactName = Clean(model.EmergencyContactName);
            model.Allergies = Clean(model.Allergies);
            model.Conditions = Clean(model.Conditions);
            if (model.ReminderLanguage is not ("en" or "ur")) model.ReminderLanguage = "en";
        }

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
