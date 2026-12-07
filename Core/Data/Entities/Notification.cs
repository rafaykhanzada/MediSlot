using Core.Data.Common;
using System.ComponentModel.DataAnnotations;

namespace Core.Data.Entities
{
    /// <summary>
    /// One alert in the notification centre (Notifications artboard): a reminder or a status update about an
    /// appointment or a bill, addressed to the patient or to the doctor. Staff see every notification;
    /// doctors see their own; patients see theirs in the portal.
    /// </summary>
    public class Notification : HasIdDate
    {
        public DateTime At { get; set; }

        /// <summary>reminder or status (the panel's tabs).</summary>
        [MaxLength(10)]
        public string Type { get; set; } = NotificationType.Status;

        /// <summary>reminder, booked, confirm, checkin, cancel, noshow, done, resched, paid.</summary>
        [MaxLength(12)]
        public string Icon { get; set; } = "reminder";

        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(300)]
        public string? Body { get; set; }

        /// <summary>patient or doctor.</summary>
        [MaxLength(10)]
        public string Audience { get; set; } = NotificationAudience.Patient;

        /// <summary>"Patient · Ahmed Raza", "Doctor · Dr. Ayesha Khan".</summary>
        [MaxLength(140)]
        public string AudienceName { get; set; } = string.Empty;

        /// <summary>"SMS + App", "App", "SMS".</summary>
        [MaxLength(20)]
        public string Channel { get; set; } = "App";

        public int? PatientId { get; set; }
        public Patient? Patient { get; set; }

        public int? DoctorId { get; set; }
        public Doctor? Doctor { get; set; }

        public int? AppointmentId { get; set; }
        public Appointment? Appointment { get; set; }

        public int? InvoiceId { get; set; }

        /// <summary>De-duplication key for generated reminders ("rem1h:147:202612081630").</summary>
        [MaxLength(60)]
        public string? Key { get; set; }

        public ICollection<NotificationRead> Reads { get; set; } = [];
    }

    /// <summary>Read receipt: a notification marked read by one signed-in user.</summary>
    public class NotificationRead : HasId
    {
        public int NotificationId { get; set; }
        public Notification? Notification { get; set; }

        [MaxLength(450)]
        public string UserId { get; set; } = string.Empty;

        public DateTime ReadAt { get; set; }
    }

    public static class NotificationType
    {
        public const string Reminder = "reminder";
        public const string Status = "status";
    }

    public static class NotificationAudience
    {
        public const string Patient = "patient";
        public const string Doctor = "doctor";
    }
}
