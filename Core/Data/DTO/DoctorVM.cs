using Core.Utils;
using System.ComponentModel.DataAnnotations;

namespace Core.Data.DTO
{
    /// <summary>Doctor profile form (admin).</summary>
    public class DoctorVM
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Full name is required")]
        [StringLength(100, MinimumLength = 3, ErrorMessage = "Use at least 3 characters")]
        [Display(Name = "Full name")]
        public string FullName { get; set; } = "Dr. ";

        [EmailAddress(ErrorMessage = "Enter a valid email address")]
        [StringLength(256)]
        public string? Email { get; set; }

        [PkMobile]
        public string? Phone { get; set; }

        [StringLength(20)]
        [Display(Name = "PMDC registration no.")]
        public string? PmdcNumber { get; set; }

        [StringLength(100)]
        public string? Qualifications { get; set; }

        [StringLength(30)]
        public string? Room { get; set; }

        [Range(0, 60, ErrorMessage = "Use 0–60 years")]
        [Display(Name = "Experience (years)")]
        public int? ExperienceYears { get; set; }

        [StringLength(100)]
        public string? Languages { get; set; }

        [Range(0, 1_000_000, ErrorMessage = "Enter a fee in PKR")]
        [Display(Name = "OPD fee")]
        public decimal FeeOpd { get; set; }

        [Range(0, 1_000_000, ErrorMessage = "Enter a fee in PKR")]
        [Display(Name = "Emergency fee")]
        public decimal? FeeEmergency { get; set; }

        [Range(0, 1_000_000, ErrorMessage = "Enter a fee in PKR")]
        [Display(Name = "Follow-up fee")]
        public decimal FeeFollowUp { get; set; }

        [Range(10, 60, ErrorMessage = "Choose 15, 20 or 30 minutes")]
        [Display(Name = "Slot length")]
        public int SlotMinutes { get; set; } = 30;

        public bool IsOnLeave { get; set; }
        public bool IsOnCall { get; set; }

        [Required(ErrorMessage = "Choose at least one specialization")]
        [MinLength(1, ErrorMessage = "Choose at least one specialization")]
        public List<int> SpecializationIds { get; set; } = [];

        /// <summary>Which of the chosen specializations is shown first.</summary>
        public int? PrimarySpecializationId { get; set; }

        public string? UserId { get; set; }
    }

    /// <summary>A doctor in lists and the directory detail card.</summary>
    public class DoctorCardVM
    {
        public int Id { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string? Email { get; set; }
        public string? Phone { get; set; }
        public string? PmdcNumber { get; set; }
        public string? Qualifications { get; set; }
        public string? Room { get; set; }
        public int? ExperienceYears { get; set; }
        public string? Languages { get; set; }
        public decimal FeeOpd { get; set; }
        public decimal? FeeEmergency { get; set; }
        public decimal FeeFollowUp { get; set; }
        public int SlotMinutes { get; set; }
        public bool IsOnLeave { get; set; }
        public bool IsOnCall { get; set; }
        public string? UserId { get; set; }
        /// <summary>Specializations, primary first.</summary>
        public List<string> Specializations { get; set; } = [];
        public string PrimarySpecialization => Specializations.FirstOrDefault() ?? string.Empty;
        /// <summary>Duty label: On duty, On call, Until 3 PM, Off today, On leave.</summary>
        public string Duty { get; set; } = "On duty";
        /// <summary>Badge style key: duty, call, later, off, leave.</summary>
        public string DutyKind { get; set; } = "duty";

        /// <summary>"MBBS, FCPS · Room 4 · 12 years · Urdu, English, Punjabi".</summary>
        public string Meta => string.Join(" · ", new[]
        {
            Qualifications, Room, ExperienceYears is null ? null : $"{ExperienceYears} year{(ExperienceYears == 1 ? "" : "s")}", Languages
        }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    /// <summary>Doctors artboard: specialization pills, doctor list, selected doctor.</summary>
    public class DoctorDirectoryVM
    {
        public string Spec { get; set; } = "All";
        public List<string> Specs { get; set; } = [];
        public List<DoctorCardVM> Doctors { get; set; } = [];
        public DoctorCardVM? Selected { get; set; }
        public int TotalDoctors { get; set; }
        public int TotalSpecializations { get; set; }
        public int OnDutyNow { get; set; }
        /// <summary>Weekly availability grid for the selected doctor (filled by the scheduling module).</summary>
        public AvailabilityVM? Availability { get; set; }
    }

    public class SpecializationVM
    {
        public int Id { get; set; }

        [Required(ErrorMessage = "Enter a name")]
        [StringLength(60, MinimumLength = 2, ErrorMessage = "Use 2–60 characters")]
        public string Name { get; set; } = string.Empty;

        public int DoctorCount { get; set; }
    }
}
