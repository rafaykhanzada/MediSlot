using Core.Utils;
using System.ComponentModel.DataAnnotations;

namespace Core.Data.DTO
{
    /// <summary>Add / edit staff member form (Admin › Staff &amp; settings).</summary>
    public class StaffFormVM
    {
        /// <summary>Identity user id; empty when adding.</summary>
        public string? Id { get; set; }

        /// <summary>doctor, receptionist or admin.</summary>
        [Required(ErrorMessage = "Choose a role")]
        [RegularExpression("^(doctor|receptionist|admin)$", ErrorMessage = "Choose a role")]
        public string Role { get; set; } = "doctor";

        [Required(ErrorMessage = "Full name is required")]
        [StringLength(100, MinimumLength = 3, ErrorMessage = "Use at least 3 characters")]
        [Display(Name = "Full name")]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Work email is required")]
        [EmailAddress(ErrorMessage = "Enter a valid email address")]
        [StringLength(256)]
        [Display(Name = "Work email")]
        public string Email { get; set; } = string.Empty;

        [PkMobile]
        public string? Phone { get; set; }

        // Doctor extras
        [Display(Name = "Specialization")]
        public int? SpecializationId { get; set; }

        [StringLength(20)]
        [Display(Name = "PMDC registration no.")]
        public string? PmdcNumber { get; set; }

        [Range(0, 1_000_000, ErrorMessage = "Enter a fee in PKR")]
        public decimal FeeOpd { get; set; } = 2000;

        [Range(0, 1_000_000, ErrorMessage = "Enter a fee in PKR")]
        public decimal? FeeEmergency { get; set; } = 4000;

        [Range(0, 1_000_000, ErrorMessage = "Enter a fee in PKR")]
        public decimal FeeFollowUp { get; set; } = 1000;

        // Receptionist extra
        [StringLength(60)]
        public string? Desk { get; set; }
    }

    /// <summary>One row of the staff table.</summary>
    public class StaffRowVM
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? UserName { get; set; }
        /// <summary>doctor, receptionist, admin.</summary>
        public string Role { get; set; } = string.Empty;
        public string RoleLabel => StaffRoles.Label(Role);
        /// <summary>Specialization (doctors), desk (receptionists) or "Clinic administration".</summary>
        public string Area { get; set; } = string.Empty;
        /// <summary>Active, On leave, Invited, Inactive.</summary>
        public string Status { get; set; } = "Active";
        /// <summary>CSS key: active, leave, invited, inactive.</summary>
        public string StatusKey { get; set; } = "active";
        public string Avatar { get; set; } = "ms-avatar--teal";
        public int? DoctorId { get; set; }
        public bool IsSelf { get; set; }
        public bool IsActive { get; set; }
        public bool IsInvited { get; set; }
    }

    /// <summary>Staff &amp; settings page.</summary>
    public class StaffPageVM
    {
        /// <summary>all, doctor, receptionist, admin.</summary>
        public string Tab { get; set; } = "all";
        public Dictionary<string, int> Counts { get; set; } = [];
        public List<StaffRowVM> Rows { get; set; } = [];
        public StaffFormVM Form { get; set; } = new();
        public List<SpecializationVM> Specializations { get; set; } = [];
    }

    /// <summary>Result of creating an invite: who, and the link that lets them set a password.</summary>
    public record StaffInviteVM(string UserId, string Name, string Token);

    /// <summary>Set-password page reached from an invite link.</summary>
    public class SetPasswordVM
    {
        [Required]
        public string UserId { get; set; } = string.Empty;

        [Required]
        public string Token { get; set; } = string.Empty;

        public string? Name { get; set; }
        public string? UserName { get; set; }

        [Required(ErrorMessage = "Choose a password")]
        [StringLength(100, MinimumLength = 8, ErrorMessage = "Use at least 8 characters")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Type the password again")]
        [Compare(nameof(Password), ErrorMessage = "The passwords don't match")]
        [DataType(DataType.Password)]
        [Display(Name = "Confirm password")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }

    public static class StaffRoles
    {
        public static readonly string[] Keys = ["doctor", "receptionist", "admin"];

        public static readonly string[] Desks = ["Counter 1 · Main reception", "Counter 2 · OPD", "Emergency desk"];

        public static string Label(string key) => key switch
        {
            "doctor" => "Doctor",
            "receptionist" => "Receptionist",
            "admin" => "Admin",
            _ => key
        };
    }
}
