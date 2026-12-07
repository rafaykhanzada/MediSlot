using Core.Data.DTO;
using Core.Utils;

namespace Service.IServices
{
    public interface IStaffService
    {
        string UserId { get; set; }

        /// <summary>Staff table for a role tab (all, doctor, receptionist, admin), with tab counts.</summary>
        Task<ResultModel> List(string? tab);

        /// <summary>Edit form for a receptionist / admin; Data is a <see cref="StaffFormVM"/>. For doctors Data is the doctor id (int).</summary>
        Task<ResultModel> Get(string id);

        /// <summary>Creates the sign-in account (no password yet) and, for doctors, the doctor profile. Data is a <see cref="StaffInviteVM"/>.</summary>
        Task<ResultModel> Invite(StaffFormVM model);

        /// <summary>Updates a receptionist / admin (name, email, mobile, role, desk).</summary>
        Task<ResultModel> Update(StaffFormVM model);

        /// <summary>Deactivates or reactivates an account. Refuses the signed-in user and the last active admin.</summary>
        Task<ResultModel> SetActive(string id, bool active);

        /// <summary>New invite token for an account that has not set a password yet. Data is a <see cref="StaffInviteVM"/>.</summary>
        Task<ResultModel> RenewInvite(string id);

        /// <summary>Copies name / email / mobile from a doctor profile to its sign-in account.</summary>
        Task SyncDoctorAccount(int doctorId);
    }
}
