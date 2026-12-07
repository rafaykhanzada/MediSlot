using Core.Data.DTO;
using Core.Utils;

namespace Service.IServices
{
    public interface ISpecializationService
    {
        string UserId { get; set; }

        /// <summary>All specializations with their doctor counts.</summary>
        Task<List<SpecializationVM>> List();

        Task<ResultModel> Add(string name);

        /// <summary>Removes a specialization. Refused while doctors are assigned to it.</summary>
        Task<ResultModel> Remove(int id);
    }
}
