using Core.Data.Common;
using Core.Domain.Factories;
using Core.Domain.States;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Core.Data.Entities
{
    /// <summary>
    /// A booked slot. Lifecycle: requested → confirmed → checkedin → inconsultation → completed,
    /// with cancelled (from any open state) and noshow (from confirmed) as final states.
    /// A slot is held while the status is anything but cancelled (filtered unique index on DoctorId + Start).
    /// </summary>
    public class Appointment : HasIdDate
    {
        /// <summary>Running number shown as "APT-2417".</summary>
        public int Number { get; set; }

        public int PatientId { get; set; }
        public Patient? Patient { get; set; }

        public int DoctorId { get; set; }
        public Doctor? Doctor { get; set; }

        public DateTime Start { get; set; }
        public DateTime End { get; set; }

        /// <summary>opd, emg or fu.</summary>
        [MaxLength(3)]
        public string Type { get; set; } = AppointmentType.Opd;

        /// <summary>requested, confirmed, checkedin, inconsultation, completed, cancelled, noshow.</summary>
        [MaxLength(16)]
        public string Status { get; set; } = AppointmentStatus.Requested;

        /// <summary>Consultation fee at the time of booking (PKR).</summary>
        [Column(TypeName = "decimal(18,2)")]
        public decimal Fee { get; set; }

        /// <summary>Reason for the visit / booking note.</summary>
        [MaxLength(200)]
        public string? Note { get; set; }

        public bool RemindHourBefore { get; set; } = true;
        public bool RemindDayBefore { get; set; } = true;

        /// <summary>Where the booking came from: desk or portal.</summary>
        [MaxLength(10)]
        public string Source { get; set; } = "desk";

        public DateTime? ConfirmedAt { get; set; }
        public DateTime? CheckedInAt { get; set; }
        /// <summary>Position in the doctor's queue for the day, given at check-in.</summary>
        public int? QueueNumber { get; set; }
        public DateTime? ConsultStartedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public DateTime? CancelledAt { get; set; }

        [MaxLength(100)]
        public string? CancelReason { get; set; }

        /// <summary>Concurrency token: a status change from a stale page is rejected.</summary>
        [Timestamp]
        public byte[] RowVersion { get; set; } = [];

        public ICollection<AppointmentEvent> Events { get; set; } = [];

        /// <summary>STATE PATTERN: the state object for <see cref="Status"/> (not stored; computed from it).</summary>
        [NotMapped]
        public AppointmentState State => AppointmentStates.For(Status);

        /// <summary>The appointment type object for <see cref="Type"/> (FACTORY: AppointmentFactory.Kind).</summary>
        [NotMapped]
        public AppointmentKind Kind => AppointmentFactory.Kind(Type);

        /// <summary>Moves to a new status through the current state, which rejects illegal moves.</summary>
        /// <exception cref="IllegalTransitionException">e.g. completing a Cancelled appointment.</exception>
        public void MoveTo(string toStatus) => Status = State.MoveTo(toStatus).Key;

        [NotMapped]
        public string Code => $"APT-{Number}";
    }

    /// <summary>Activity log entry for an appointment (status changes, reschedules, rejected transitions).</summary>
    public class AppointmentEvent : HasId
    {
        public int AppointmentId { get; set; }
        public Appointment? Appointment { get; set; }

        public DateTime At { get; set; }

        /// <summary>Status after the event, or "rejected" for a blocked transition.</summary>
        [MaxLength(16)]
        public string ToStatus { get; set; } = string.Empty;

        /// <summary>e.g. "Confirmed", "Confirmed (rescheduled)", "Complete rejected".</summary>
        [MaxLength(60)]
        public string Title { get; set; } = string.Empty;

        [MaxLength(300)]
        public string? Note { get; set; }

        [MaxLength(450)]
        public string? ActorId { get; set; }

        /// <summary>"Rabia Saleem · Reception".</summary>
        [MaxLength(120)]
        public string? Actor { get; set; }
    }

    /// <summary>One open hour in a doctor's weekly schedule (e.g. Monday 4 PM).</summary>
    public class DoctorSchedule : HasId
    {
        public int DoctorId { get; set; }
        public Doctor? Doctor { get; set; }

        /// <summary>1 = Monday … 6 = Saturday (the clinic is closed on Sunday).</summary>
        public int Day { get; set; }

        /// <summary>Start hour, 24-hour clock (9 = 9:00 AM, 16 = 4:00 PM).</summary>
        public int Hour { get; set; }
    }

    public static class AppointmentStatus
    {
        public const string Requested = "requested";
        public const string Confirmed = "confirmed";
        public const string CheckedIn = "checkedin";
        public const string InConsultation = "inconsultation";
        public const string Completed = "completed";
        public const string Cancelled = "cancelled";
        public const string NoShow = "noshow";

        /// <summary>Statuses that still hold the slot and can change.</summary>
        public static readonly string[] Open = [Requested, Confirmed, CheckedIn, InConsultation];
        public static readonly string[] Final = [Completed, Cancelled, NoShow];

        // The allowed transitions are defined by the State classes (Core/Domain/States/AppointmentState.cs):
        // AppointmentStates.For(status).CanMoveTo(to) / .AllowedNext.
    }

    public static class AppointmentType
    {
        public const string Opd = "opd";
        public const string Emergency = "emg";
        public const string FollowUp = "fu";
        public static readonly string[] All = [Opd, Emergency, FollowUp];

        /// <summary>The type's label from its AppointmentKind class (OPD for anything unknown).</summary>
        public static string Label(string? key) => AppointmentFactory.IsKnown(key) ? AppointmentFactory.Kind(key).Label : "OPD";
    }

    /// <summary>Clinic opening hours: Monday–Saturday, 9 AM–1 PM and 3–8 PM, break 1–3 PM.</summary>
    public static class ClinicHours
    {
        public static readonly int[] Hours = [9, 10, 11, 12, 15, 16, 17, 18, 19];
        public const int BreakStart = 13;
        public const int BreakEnd = 15;
        public const int Close = 20;
        public static readonly int[] Days = [1, 2, 3, 4, 5, 6];

        /// <summary>1 = Monday … 7 = Sunday.</summary>
        public static int DayOf(DateTime date) => date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;
        public static bool IsOpenDay(DateTime date) => date.DayOfWeek != DayOfWeek.Sunday;
    }
}
