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
    public class SpecializationService(IUnitOfWork unitOfWork, ILogger<SpecializationService> logger) : ISpecializationService
    {
        public string UserId { get; set; } = string.Empty;
        private readonly ResultModel _resultModel = new();
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly ILogger<SpecializationService> _logger = logger;

        public Task<List<SpecializationVM>> List() =>
            _unitOfWork.SpecializationRepository.Query()
                .Where(s => s.DeletedOn == null)
                .OrderBy(s => s.Name)
                .Select(s => new SpecializationVM
                {
                    Id = s.Id,
                    Name = s.Name,
                    DoctorCount = s.Doctors.Count(d => d.Doctor!.DeletedOn == null)
                })
                .ToListAsync();

        public async Task<ResultModel> Add(string name)
        {
            try
            {
                var clean = string.Join(' ', (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries));
                if (clean.Length is < 2 or > 60)
                {
                    _resultModel.Message = "Enter a specialization name (2–60 characters).";
                    return _resultModel;
                }
                if (await _unitOfWork.SpecializationRepository.Query().AnyAsync(s => s.DeletedOn == null && s.Name == clean))
                {
                    _resultModel.Message = $"{clean} is already in the list.";
                    return _resultModel;
                }
                _unitOfWork.SpecializationRepository.Insert(new Specialization
                {
                    Name = clean,
                    CreatedOn = DateTime.Now,
                    CreatedBy = UserId,
                    IsActive = true
                });
                await _unitOfWork.CompleteAsync();
                _resultModel.Success = true;
                _resultModel.Message = $"{clean} was added.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }

        public async Task<ResultModel> Remove(int id)
        {
            try
            {
                var spec = await _unitOfWork.SpecializationRepository.Tracked()
                    .FirstOrDefaultAsync(s => s.Id == id && s.DeletedOn == null);
                if (spec == null)
                {
                    _resultModel.Message = MessageString.NotFound;
                    return _resultModel;
                }
                if (await _unitOfWork.SpecializationRepository.Query().AnyAsync(s => s.Id == id && s.Doctors.Any(d => d.Doctor!.DeletedOn == null)))
                {
                    _resultModel.Message = $"Reassign doctors before removing {spec.Name}.";
                    return _resultModel;
                }
                _unitOfWork.SpecializationRepository.SoftDelete(spec, UserId);
                await _unitOfWork.CompleteAsync();
                _resultModel.Success = true;
                _resultModel.Message = $"{spec.Name} was removed.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, LogString.Error);
                _resultModel.Message = MessageString.ServerError;
            }
            return _resultModel;
        }
    }
}
