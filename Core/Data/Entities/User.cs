using Microsoft.AspNetCore.Identity;

namespace Core.Data.Entities
{
    public class User:IdentityUser
    {
        public string? Code { get; set; }
        public string? Name { get; set; }
        public string? UserType { get; set; }
        public string? AuthType { get; set; }
        public string? Image { get; set; }
        public DateTime? CreatedOn { get; set; }
        public DateTime? UpdatedOn { get; set; }
        public DateTime? DeletedOn { get; set; }
        public string? CreatedBy { get; set; }
        public string? UpdatedBy { get; set; }
        public string? DeletedBy { get; set; }
        public bool IsActive { get; set; }
        public string? FcmToken { get; set; }

        /// <summary>Front-desk counter for receptionists ("Counter 1 · Main reception"); free text for admins.</summary>
        [System.ComponentModel.DataAnnotations.MaxLength(60)]
        public string? Desk { get; set; }
    }
}
