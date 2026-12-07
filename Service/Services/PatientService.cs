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
    public class PatientService(IMapper mapper, IUnitOfWork unitOfWork, ILogger<PatientService> logger) : IPatientService
    {
        public string UserId { get; set; } = string.Empty;
        private readonly ResultModel _resultModel = new();
        private readonly IMapper _mapper = mapper;
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly ILogger<PatientService> _logger = logger;

        private IQueryable<Patient> Active => _unitOfWork.PatientRepository.Query().Where(p => p.DeletedOn == null);

        /// <summary>
        /// Name / MR contains the text; CNIC and phone match on digits, so "35202-1234567-1",
        /// "3520212345671", "0300 1234567" and "+92 300 1234567" all work.
        /// </summary>
        private static IQueryable<Patient> ApplySearch(IQueryable<Patient> query, string? q)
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
                        Sex = p.Sex
                    })
                    .ToListAsync();

                var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                _resultModel.Data = new PatientListVM
                {
                    Filter = filter,
                    Rows = rows,
                    Total = total,
                    Registered = await Active.CountAsync(),
                    AddedThisMonth = await Active.CountAsync(p => p.CreatedOn >= monthStart)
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
                _resultModel.Data = new PatientProfileVM { Patient = _mapper.Map<PatientVM>(patient) };
                _resultModel.Success = true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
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
