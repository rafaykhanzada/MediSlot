using Core.Data.Common;
using System.ComponentModel.DataAnnotations;

namespace Core.Data.Entities
{
    /// <summary>A registered clinic patient (Patients · PatientForm · PatientProfile artboards).</summary>
    public class Patient : HasIdDate
    {
        /// <summary>Medical record number, e.g. MR-2026-00412. Assigned on save, unique.</summary>
        [MaxLength(20)]
        public string MrNumber { get; set; } = string.Empty;

        [MaxLength(100)]
        public string FullName { get; set; } = string.Empty;

        /// <summary>Name in Urdu script, shown next to the name on the profile.</summary>
        [MaxLength(100)]
        public string? UrduName { get; set; }

        /// <summary>Father / husband name as written on the CNIC.</summary>
        [MaxLength(100)]
        public string? FatherName { get; set; }

        /// <summary>CNIC in 12345-1234567-1 format. Unique among patients.</summary>
        [MaxLength(15)]
        public string Cnic { get; set; } = string.Empty;

        public DateTime? DateOfBirth { get; set; }

        /// <summary>F, M or O.</summary>
        [MaxLength(1)]
        public string Sex { get; set; } = "F";

        [MaxLength(3)]
        public string? BloodGroup { get; set; }

        /// <summary>Mobile in +92 3XX XXXXXXX format.</summary>
        [MaxLength(16)]
        public string Phone { get; set; } = string.Empty;

        [MaxLength(50)]
        public string? City { get; set; }

        [MaxLength(200)]
        public string? Address { get; set; }

        [MaxLength(100)]
        public string? EmergencyContactName { get; set; }

        [MaxLength(16)]
        public string? EmergencyContactPhone { get; set; }

        /// <summary>"en" or "ur".</summary>
        [MaxLength(2)]
        public string ReminderLanguage { get; set; } = "en";

        public bool RemindBySms { get; set; } = true;
        public bool RemindByApp { get; set; } = true;
        public bool RemindByWhatsApp { get; set; }

        /// <summary>Comma-separated allergies, shown as red clinical flags.</summary>
        [MaxLength(200)]
        public string? Allergies { get; set; }

        /// <summary>Comma-separated chronic conditions, shown as grey clinical flags.</summary>
        [MaxLength(200)]
        public string? Conditions { get; set; }

        /// <summary>Patient-portal login (Identity user in the Patient role), if the patient has one.</summary>
        [MaxLength(450)]
        public string? UserId { get; set; }
    }
}
