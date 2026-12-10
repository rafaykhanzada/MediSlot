using Core.Data.Common;
using Core.Domain.People;
using Core.Domain.States;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Core.Data.Entities
{
    /// <summary>
    /// A doctor's clinic profile (Doctors artboard). Linked to a staff login in the Doctor role.
    /// INHERITANCE: a <see cref="Staff"/> member; overrides the display name ("Dr." title), the work area (specialty)
    /// and the moves a doctor may make (start, complete or mark No-show — for their own patients).
    /// </summary>
    public class Doctor : Staff
    {
        public override string Name => FullName;
        public override string RoleName => "Doctor";

        public override string DisplayName =>
            FullName.StartsWith("Dr", StringComparison.OrdinalIgnoreCase) ? FullName : "Dr. " + FullName;

        /// <summary>The primary specialization (when loaded), otherwise the room.</summary>
        public override string WorkArea =>
            Specializations.OrderByDescending(s => s.IsPrimary).Select(s => s.Specialization?.Name).FirstOrDefault(n => n != null)
            ?? Room ?? string.Empty;

        public override bool CanPerform(string toStatus, AppointmentState current) =>
            toStatus is AppointmentStatus.InConsultation or AppointmentStatus.Completed or AppointmentStatus.NoShow;

        public override string PermissionHint => "You can only start, complete or mark No-show for your own patients.";

        /// <summary>Display name including the title, e.g. "Dr. Ayesha Khan".</summary>
        [MaxLength(100)]
        public string FullName { get; set; } = string.Empty;

        [MaxLength(256)]
        public string? Email { get; set; }

        [MaxLength(16)]
        public string? Phone { get; set; }

        /// <summary>PMDC registration number, e.g. 12345-P.</summary>
        [MaxLength(20)]
        public string? PmdcNumber { get; set; }

        /// <summary>e.g. "MBBS, FCPS".</summary>
        [MaxLength(100)]
        public string? Qualifications { get; set; }

        /// <summary>e.g. "Room 4" or "ER".</summary>
        [MaxLength(30)]
        public string? Room { get; set; }

        public int? ExperienceYears { get; set; }

        /// <summary>e.g. "Urdu, English, Punjabi".</summary>
        [MaxLength(100)]
        public string? Languages { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal FeeOpd { get; set; }

        /// <summary>Null when the doctor doesn't take emergencies ("Not offered").</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal? FeeEmergency { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal FeeFollowUp { get; set; }

        /// <summary>Appointment slot length in minutes: 15, 20 or 30.</summary>
        public int SlotMinutes { get; set; } = 30;

        public bool IsOnLeave { get; set; }

        /// <summary>On call for emergencies outside clinic hours.</summary>
        public bool IsOnCall { get; set; }

        /// <summary>Staff login (Identity user in the Doctor role).</summary>
        [MaxLength(450)]
        public string? UserId { get; set; }

        public ICollection<DoctorSpecialization> Specializations { get; set; } = [];
    }

    /// <summary>Doctor ↔ specialization (many-to-many). The primary one is shown in lists.</summary>
    public class DoctorSpecialization
    {
        public int DoctorId { get; set; }
        public Doctor? Doctor { get; set; }
        public int SpecializationId { get; set; }
        public Specialization? Specialization { get; set; }
        public bool IsPrimary { get; set; }
    }
}
