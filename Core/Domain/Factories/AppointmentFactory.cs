using Core.Data.Entities;
using Core.Domain.States;
using Core.Domain.ValueObjects;

namespace Core.Domain.Factories
{
    /// <summary>
    /// An appointment type. Each type is its own class and decides its own fee, label and rules
    /// (POLYMORPHISM). Instances come only from <see cref="AppointmentFactory.Kind"/>.
    /// </summary>
    public abstract class AppointmentKind
    {
        /// <summary>The value stored in tblAppointment.Type.</summary>
        public abstract string Key { get; }
        public abstract string Label { get; }

        /// <summary>The fee for this type from a doctor's fee card; null when the doctor doesn't offer it.</summary>
        public abstract decimal? FeeFrom(decimal opd, decimal followUp, decimal? emergency);

        /// <summary>Lower comes first in the doctor's waiting list.</summary>
        public virtual int QueuePriority => 1;

        /// <summary>Can a patient book this type in the portal?</summary>
        public virtual bool BookableOnline => true;

        public override string ToString() => Label;
    }

    public sealed class OpdAppointment : AppointmentKind
    {
        internal OpdAppointment() { }
        public override string Key => AppointmentType.Opd;
        public override string Label => "OPD";
        public override decimal? FeeFrom(decimal opd, decimal followUp, decimal? emergency) => opd;
    }

    public sealed class FollowUpAppointment : AppointmentKind
    {
        internal FollowUpAppointment() { }
        public override string Key => AppointmentType.FollowUp;
        public override string Label => "Follow-up";
        public override decimal? FeeFrom(decimal opd, decimal followUp, decimal? emergency) => followUp;
    }

    public sealed class EmergencyAppointment : AppointmentKind
    {
        internal EmergencyAppointment() { }
        public override string Key => AppointmentType.Emergency;
        public override string Label => "Emergency";
        public override decimal? FeeFrom(decimal opd, decimal followUp, decimal? emergency) => emergency;   // null: no emergency cover
        public override int QueuePriority => 0;
        public override bool BookableOnline => false;
    }

    /// <summary>
    /// FACTORY PATTERN — the one place appointments and appointment types are created. Booking (desk and portal)
    /// and the demo-data seeder call <see cref="Create"/>; nothing else uses <c>new Appointment</c>.
    /// </summary>
    public static class AppointmentFactory
    {
        private static readonly AppointmentKind Opd = new OpdAppointment();
        private static readonly AppointmentKind FollowUp = new FollowUpAppointment();
        private static readonly AppointmentKind Emergency = new EmergencyAppointment();

        public static IReadOnlyList<AppointmentKind> Kinds { get; } = [Opd, Emergency, FollowUp];

        public static bool IsKnown(string? type) => Kinds.Any(k => k.Key == type);

        /// <summary>The appointment type for a stored key ("opd", "emg", "fu").</summary>
        /// <exception cref="ArgumentException">Unknown type.</exception>
        public static AppointmentKind Kind(string? type) =>
            Kinds.FirstOrDefault(k => k.Key == type) ?? throw new ArgumentException($"Unknown appointment type '{type}'.", nameof(type));

        /// <summary>
        /// A new appointment in the Requested state for a validated <see cref="SlotTime"/>.
        /// The fee must come from <see cref="AppointmentKind.FeeFrom"/> for the doctor.
        /// </summary>
        public static Appointment Create(AppointmentKind kind, int patientId, int doctorId, SlotTime slot, decimal fee,
            string? note = null, bool remindHourBefore = true, bool remindDayBefore = true, string source = "desk",
            int number = 0, DateTime? createdOn = null, string? createdBy = null)
        {
            ArgumentNullException.ThrowIfNull(kind);
            ArgumentNullException.ThrowIfNull(slot);
            if (fee < 0) throw new ArgumentOutOfRangeException(nameof(fee), "A fee can't be negative.");
            return new Appointment
            {
                Number = number,
                PatientId = patientId,
                DoctorId = doctorId,
                Start = slot.Start,
                End = slot.End,
                Type = kind.Key,
                Status = AppointmentStates.Requested.Key,
                Fee = fee,
                Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
                RemindHourBefore = remindHourBefore,
                RemindDayBefore = remindDayBefore,
                Source = source == "portal" ? "portal" : "desk",
                CreatedOn = createdOn ?? DateTime.Now,
                CreatedBy = createdBy,
                IsActive = true
            };
        }
    }
}
