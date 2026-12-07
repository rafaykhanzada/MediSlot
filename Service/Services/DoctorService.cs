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
    public class DoctorService(IUnitOfWork unitOfWork, ILogger<DoctorService> logger) : IDoctorService
    {
        public string UserId { get; set; } = string.Empty;
        private readonly ResultModel _resultModel = new();
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly ILogger<DoctorService> _logger = logger;

        private IQueryable<Doctor> Active => _unitOfWork.DoctorRepository.Query().Where(d => d.DeletedOn == null && d.IsActive);

        /// <summary>Projects doctors to cards with their specializations (primary first).</summary>
        private static IQueryable<DoctorCardVM> Cards(IQueryable<Doctor> query) => query.Select(d => new DoctorCardVM
        {
            Id = d.Id,
            FullName = d.FullName,
            Email = d.Email,
            Phone = d.Phone,
            PmdcNumber = d.PmdcNumber,
            Qualifications = d.Qualifications,
            Room = d.Room,
            ExperienceYears = d.ExperienceYears,
            Languages = d.Languages,
            FeeOpd = d.FeeOpd,
            FeeEmergency = d.FeeEmergency,
            FeeFollowUp = d.FeeFollowUp,
            SlotMinutes = d.SlotMinutes,
            IsOnLeave = d.IsOnLeave,
            IsOnCall = d.IsOnCall,
            UserId = d.UserId,
            Specializations = d.Specializations
                .Where(s => s.Specialization!.DeletedOn == null)
                .OrderByDescending(s => s.IsPrimary).ThenBy(s => s.Specialization!.Name)
                .Select(s => s.Specialization!.Name).ToList()
        });

        public async Task<ResultModel> GetDirectory(string? spec, int? id)
        {
            try
            {
                var all = await Cards(Active).OrderBy(d => d.FullName).ToListAsync();
                await ApplyDutyAsync(all);

                var specs = await _unitOfWork.SpecializationRepository.Query()
                    .Where(s => s.DeletedOn == null && s.Doctors.Any(d => d.Doctor!.DeletedOn == null))
                    .OrderBy(s => s.Name).Select(s => s.Name).ToListAsync();

                var current = string.IsNullOrWhiteSpace(spec) || !specs.Contains(spec) ? "All" : spec;
                var list = current == "All" ? all : all.Where(d => d.Specializations.Contains(current)).ToList();

                _resultModel.Data = new DoctorDirectoryVM
                {
                    Spec = current,
                    Specs = ["All", .. specs],
                    Doctors = list,
                    Selected = list.FirstOrDefault(d => d.Id == id) ?? list.FirstOrDefault(),
                    TotalDoctors = all.Count,
                    TotalSpecializations = await _unitOfWork.SpecializationRepository.Query().CountAsync(s => s.DeletedOn == null),
                    OnDutyNow = all.Count(d => d.DutyKind is "duty" or "until")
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

        public async Task<DoctorCardVM?> GetCard(int id)
        {
            var card = await Cards(Active.Where(d => d.Id == id)).FirstOrDefaultAsync();
            if (card != null) await ApplyDutyAsync([card]);
            return card;
        }

        public async Task<DoctorCardVM?> GetByUser(string userId)
        {
            var card = await Cards(Active.Where(d => d.UserId == userId)).FirstOrDefaultAsync();
            if (card != null) await ApplyDutyAsync([card]);
            return card;
        }

        public async Task<ResultModel> Get(int id)
        {
            try
            {
                var d = await Active.Include(x => x.Specializations).FirstOrDefaultAsync(x => x.Id == id);
                if (d == null)
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                _resultModel.Data = new DoctorVM
                {
                    Id = d.Id,
                    FullName = d.FullName,
                    Email = d.Email,
                    Phone = d.Phone,
                    PmdcNumber = d.PmdcNumber,
                    Qualifications = d.Qualifications,
                    Room = d.Room,
                    ExperienceYears = d.ExperienceYears,
                    Languages = d.Languages,
                    FeeOpd = d.FeeOpd,
                    FeeEmergency = d.FeeEmergency,
                    FeeFollowUp = d.FeeFollowUp,
                    SlotMinutes = d.SlotMinutes,
                    IsOnLeave = d.IsOnLeave,
                    IsOnCall = d.IsOnCall,
                    UserId = d.UserId,
                    SpecializationIds = d.Specializations.Select(s => s.SpecializationId).ToList(),
                    PrimarySpecializationId = d.Specializations.Where(s => s.IsPrimary).Select(s => (int?)s.SpecializationId).FirstOrDefault()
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

        public async Task<ResultModel> Save(DoctorVM model)
        {
            try
            {
                var specIds = model.SpecializationIds.Distinct().ToList();
                var validSpecs = await _unitOfWork.SpecializationRepository.Query()
                    .Where(s => specIds.Contains(s.Id) && s.DeletedOn == null).Select(s => s.Id).ToListAsync();
                if (validSpecs.Count == 0)
                {
                    _resultModel.Message = "Choose at least one specialization.";
                    return _resultModel;
                }
                var primary = model.PrimarySpecializationId is int p && validSpecs.Contains(p) ? p : validSpecs[0];

                Doctor entity;
                if (model.Id == 0)
                {
                    entity = new Doctor { CreatedOn = DateTime.Now, CreatedBy = UserId, IsActive = true, UserId = model.UserId };
                    _unitOfWork.DoctorRepository.Insert(entity);
                }
                else
                {
                    entity = await _unitOfWork.DoctorRepository.Tracked().Include(d => d.Specializations)
                                 .FirstOrDefaultAsync(d => d.Id == model.Id && d.DeletedOn == null)
                             ?? throw new KeyNotFoundException();
                    entity.UpdatedOn = DateTime.Now;
                    entity.UpdatedBy = UserId;
                }

                entity.FullName = model.FullName.Trim();
                entity.Email = string.IsNullOrWhiteSpace(model.Email) ? null : model.Email.Trim();
                entity.Phone = string.IsNullOrWhiteSpace(model.Phone) ? null : Fmt.Phone(model.Phone);
                entity.PmdcNumber = model.PmdcNumber?.Trim();
                entity.Qualifications = model.Qualifications?.Trim();
                entity.Room = model.Room?.Trim();
                entity.ExperienceYears = model.ExperienceYears;
                entity.Languages = model.Languages?.Trim();
                entity.FeeOpd = model.FeeOpd;
                entity.FeeEmergency = model.FeeEmergency is > 0 ? model.FeeEmergency : null;
                entity.FeeFollowUp = model.FeeFollowUp;
                entity.SlotMinutes = model.SlotMinutes is 15 or 20 or 30 ? model.SlotMinutes : 30;
                entity.IsOnLeave = model.IsOnLeave;
                entity.IsOnCall = model.IsOnCall;

                entity.Specializations.Clear();
                foreach (var id in validSpecs)
                    entity.Specializations.Add(new DoctorSpecialization { SpecializationId = id, IsPrimary = id == primary });

                await _unitOfWork.CompleteAsync();
                _resultModel.Success = true;
                _resultModel.Message = model.Id == 0 ? $"{entity.FullName} was added." : $"{entity.FullName}'s profile was updated.";
                _resultModel.Data = entity.Id;
            }
            catch (KeyNotFoundException)
            {
                _resultModel.Message = MessageString.NotFound;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task<List<OptionVM>> Options(int? specializationId = null)
        {
            var q = Active;
            if (specializationId is int sid) q = q.Where(d => d.Specializations.Any(s => s.SpecializationId == sid));
            var cards = await Cards(q).OrderBy(d => d.FullName).ToListAsync();
            return cards.Select(c => new OptionVM(c.Id, c.FullName, c.PrimarySpecialization)).ToList();
        }

        /// <summary>
        /// Duty badge from the profile flags and today's open hours: On leave, On call, On duty,
        /// "Until 1 PM" (last open block ends within two hours), "From 4 PM", "Off today".
        /// </summary>
        private async Task ApplyDutyAsync(List<DoctorCardVM> cards)
        {
            var now = DateTime.Now;
            var ids = cards.Select(c => c.Id).ToList();
            var day = ClinicHours.DayOf(now);
            var rows = await _unitOfWork.DoctorScheduleRepository.Query()
                .Where(s => ids.Contains(s.DoctorId) && s.Day == day).Select(s => new { s.DoctorId, s.Hour }).ToListAsync();
            foreach (var c in cards)
            {
                var hours = rows.Where(r => r.DoctorId == c.Id).Select(r => r.Hour).ToHashSet();
                if (c.IsOnLeave) { (c.Duty, c.DutyKind) = ("On leave", "leave"); continue; }
                if (c.IsOnCall) { (c.Duty, c.DutyKind) = ("On call", "call"); continue; }
                if (hours.Contains(now.Hour))
                {
                    var end = now.Hour;
                    while (hours.Contains(end)) end++;
                    var later = hours.Any(h => h > end);
                    var endsAt = now.Date.AddHours(end);
                    (c.Duty, c.DutyKind) = !later && endsAt - now <= TimeSpan.FromHours(2)
                        ? ($"Until {Fmt.Time(endsAt)}", "until")
                        : ("On duty", "duty");
                    continue;
                }
                var next = hours.Where(h => h > now.Hour).OrderBy(h => h).Cast<int?>().FirstOrDefault();
                (c.Duty, c.DutyKind) = next is int n ? ($"From {Fmt.Time(now.Date.AddHours(n))}", "later") : ("Off today", "off");
            }
        }
    }
}
