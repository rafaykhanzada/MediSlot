using Core.Data.DTO;
using Core.Utils;

namespace Service.IServices
{
    public interface IPatientService
    {
        string UserId { get; set; }

        /// <summary>Patients table: search, filters and paging. Data = <see cref="PatientListVM"/>.</summary>
        Task<ResultModel> GetList(PatientFilterVM filter);

        /// <summary>Data = <see cref="PatientVM"/>.</summary>
        Task<ResultModel> Get(int id);

        /// <summary>Data = <see cref="PatientProfileVM"/>.</summary>
        Task<ResultModel> GetProfile(int id);

        /// <summary>Creates or updates a patient. Data = the saved <see cref="PatientVM"/>.</summary>
        Task<ResultModel> CreateOrUpdate(PatientVM model);

        Task<ResultModel> Delete(int id);

        /// <summary>Live duplicate check on the form: is this CNIC already registered (to another patient)?</summary>
        Task<DuplicateCheckVM> CheckCnic(string? cnic, int excludeId);

        /// <summary>Patient picker (booking): top matches by name, CNIC, phone or MR number.</summary>
        Task<List<OptionVM>> Lookup(string? q, int take = 8);
    }
}
