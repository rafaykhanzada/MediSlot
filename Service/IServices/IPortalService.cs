using Core.Data.DTO;
using Core.Data.Entities;
using Core.Utils;

namespace Service.IServices
{
    public interface IPortalService
    {
        string UserId { get; set; }

        /// <summary>The active Patient-role login for a CNIC or mobile number, if any.</summary>
        Task<User?> FindLoginAsync(string? login);
        Task<int?> PatientIdForUser(string userId);
        Task<PortalShellVM?> Shell(string userId, string lang, DateTime now);

        Task<PortalHomeVM> Home(PortalShellVM shell, string userId, DateTime now);
        Task<PortalVisitsVM> Visits(PortalShellVM shell, DateTime now);
        Task<bool> OwnsInvoice(int patientId, int invoiceId);

        Task<PortalAccessVM> Access(int patientId);
        Task<ResultModel> Invite(int patientId);
    }
}
