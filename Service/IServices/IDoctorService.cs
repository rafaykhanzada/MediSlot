using Core.Data.DTO;
using Core.Utils;

namespace Service.IServices
{
    public interface IDoctorService
    {
        string UserId { get; set; }

        /// <summary>Doctors artboard. Data = <see cref="DoctorDirectoryVM"/>.</summary>
        Task<ResultModel> GetDirectory(string? spec, int? id);

        /// <summary>Data = <see cref="DoctorVM"/>.</summary>
        Task<ResultModel> Get(int id);

        Task<DoctorCardVM?> GetCard(int id);

        /// <summary>The doctor profile linked to a staff login.</summary>
        Task<DoctorCardVM?> GetByUser(string userId);

        /// <summary>Creates or updates a doctor. Data = doctor id.</summary>
        Task<ResultModel> Save(DoctorVM model);

        /// <summary>Doctors for selects (Note = primary specialization).</summary>
        Task<List<OptionVM>> Options(int? specializationId = null);
    }
}
