using Core.Utils;
using System.ComponentModel.DataAnnotations;

namespace Core.Data.DTO
{
    /// <summary>Register / edit patient form (PatientForm artboard).</summary>
    public class PatientVM
    {
        public int Id { get; set; }

        public string? MrNumber { get; set; }

        [Required(ErrorMessage = "Full name is required")]
        [StringLength(100, MinimumLength = 3, ErrorMessage = "Use letters only, at least 3 characters")]
        [RegularExpression(@"^\s*[A-Za-z .'-]+\s*$", ErrorMessage = "Use letters only, at least 3 characters")]
        [Display(Name = "Full name")]
        public string FullName { get; set; } = string.Empty;

        [StringLength(100)]
        [Display(Name = "Name in Urdu")]
        public string? UrduName { get; set; }

        [StringLength(100)]
        [Display(Name = "Father / husband name")]
        public string? FatherName { get; set; }

        [Required(ErrorMessage = "CNIC is required")]
        [Cnic]
        [Display(Name = "CNIC")]
        public string Cnic { get; set; } = string.Empty;

        [DataType(DataType.Date)]
        [NotFuture(ErrorMessage = "Date of birth can't be in the future")]
        [Display(Name = "Date of birth")]
        public DateTime? DateOfBirth { get; set; }

        [Required(ErrorMessage = "Choose the patient's sex")]
        [RegularExpression("^[FMO]$", ErrorMessage = "Choose the patient's sex")]
        public string Sex { get; set; } = "F";

        [StringLength(3)]
        [Display(Name = "Blood group")]
        public string? BloodGroup { get; set; }

        [Required(ErrorMessage = "Mobile is required")]
        [PkMobile]
        [Display(Name = "Mobile")]
        public string Phone { get; set; } = string.Empty;

        [StringLength(50)]
        public string? City { get; set; } = "Karachi";

        [StringLength(200)]
        public string? Address { get; set; }

        [StringLength(100)]
        [Display(Name = "Emergency contact")]
        public string? EmergencyContactName { get; set; }

        [PkMobile]
        [Display(Name = "Emergency phone")]
        public string? EmergencyContactPhone { get; set; }

        [RegularExpression("^(en|ur)$")]
        public string ReminderLanguage { get; set; } = "en";

        public bool RemindBySms { get; set; } = true;
        public bool RemindByApp { get; set; } = true;
        public bool RemindByWhatsApp { get; set; }

        [StringLength(200)]
        public string? Allergies { get; set; }

        [StringLength(200)]
        [Display(Name = "Conditions")]
        public string? Conditions { get; set; }

        public bool IsActive { get; set; } = true;
        public DateTime? CreatedOn { get; set; }
        public string? UserId { get; set; }
    }

    /// <summary>One row of the Patients table.</summary>
    public class PatientListItemVM
    {
        public int Id { get; set; }
        public string MrNumber { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Cnic { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public DateTime? DateOfBirth { get; set; }
        public string Sex { get; set; } = string.Empty;
        public DateTime? LastVisit { get; set; }
        public int? NextAppointmentId { get; set; }
        public DateTime? NextAppointment { get; set; }
        public string? NextStatus { get; set; }
    }

    /// <summary>Query string of the Patients list (search, filters, paging).</summary>
    public class PatientFilterVM
    {
        /// <summary>Name, CNIC (with or without dashes), phone (+92 or 03…) or MR number.</summary>
        public string? Q { get; set; }
        /// <summary>all, F or M.</summary>
        public string? Gender { get; set; }
        /// <summary>any, 30d, 6m or never.</summary>
        public string? Visit { get; set; }
        public int? DoctorId { get; set; }
        /// <summary>1-based page number.</summary>
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    public class PatientListVM
    {
        public PatientFilterVM Filter { get; set; } = new();
        public List<PatientListItemVM> Rows { get; set; } = [];
        public int Total { get; set; }
        public int Registered { get; set; }
        public int AddedThisMonth { get; set; }
        public List<OptionVM> Doctors { get; set; } = [];
        public int TotalPages => (int)Math.Ceiling(Total / (double)Math.Max(Filter.PageSize, 1));
    }

    /// <summary>Patient profile (PatientProfile artboard).</summary>
    public class PatientProfileVM
    {
        public PatientVM Patient { get; set; } = new();
        public AppointmentSummaryVM? NextAppointment { get; set; }
        public List<AppointmentSummaryVM> History { get; set; } = [];
        public List<VisitRecordVM> Visits { get; set; } = [];
        public List<InvoiceSummaryVM> Bills { get; set; } = [];
    }

    /// <summary>Result of the live duplicate-CNIC check on the patient form.</summary>
    public class DuplicateCheckVM
    {
        public bool Found { get; set; }
        public int Id { get; set; }
        public string? Name { get; set; }
        public string? MrNumber { get; set; }
    }

    /// <summary>A value/label pair for selects.</summary>
    public class OptionVM
    {
        public OptionVM() { }
        public OptionVM(int id, string label, string? note = null) { Id = id; Label = label; Note = note; }
        public int Id { get; set; }
        public string Label { get; set; } = string.Empty;
        public string? Note { get; set; }
    }
}
