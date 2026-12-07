using Core.Utils;

namespace Service.IServices
{
    /// <summary>
    /// Seeds the roles in <c>ApplicationRole</c> and a default admin user at startup.
    /// </summary>
    public interface ISeedService
    {
        Task<ResultModel> SeedAsync();
    }
}
