using Core.Data.Entities;
using Core.Utils;

namespace Service.Notifications
{
    /// <summary>What happened to an appointment — the event the publisher sends to every subscribed notifier.</summary>
    public enum NewsKind
    {
        Booked,
        StatusChanged,
        Rescheduled,
        PaymentReceived,
        ReminderHourBefore,
        ReminderDayBefore,
        /// <summary>Sent from the appointment page with "Send reminder now".</summary>
        ReminderNow
    }

    /// <summary>OBSERVER: the event object passed to <see cref="INotifier.Update"/>.</summary>
    public sealed class AppointmentNews
    {
        public required NewsKind Kind { get; init; }
        public required AppointmentSnapshot Appointment { get; init; }
        public DateTime At { get; init; } = DateTime.Now;

        /// <summary>Status change: the old and new status keys.</summary>
        public string? From { get; init; }
        public string? To { get; init; }

        /// <summary>Reschedule: the old start time.</summary>
        public DateTime? PreviousStart { get; init; }

        /// <summary>Completed visit or payment: the bill.</summary>
        public BillInfo? Bill { get; init; }

        /// <summary>1-hour reminder: how many patients the doctor has after this one today.</summary>
        public int BookedAfter { get; init; }

        /// <summary>Reminders: de-duplication key, so the same reminder is never written twice.</summary>
        public string? Key { get; init; }

        public bool IsReminder => Kind is NewsKind.ReminderHourBefore or NewsKind.ReminderDayBefore or NewsKind.ReminderNow;
    }

    public sealed record BillInfo(int Id, string Number, decimal Total, bool PaidInFull = false, decimal Amount = 0, string? Method = null);

    /// <summary>The appointment facts a notifier needs, read once by the publisher's caller.</summary>
    public sealed class AppointmentSnapshot
    {
        public int Id { get; init; }
        public int Number { get; init; }
        public DateTime Start { get; init; }
        public string Type { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public string? Note { get; init; }
        public string? CancelReason { get; init; }
        public int? QueueNumber { get; init; }
        public int PatientId { get; init; }
        public string Patient { get; init; } = string.Empty;
        public int DoctorId { get; init; }
        public string Doctor { get; init; } = string.Empty;
        public string? Spec { get; init; }
        public string? Room { get; init; }
        public string? Actor { get; init; }

        public string Code => "APT-" + Number;
        public string TypeLabel => AppointmentType.Label(Type);
        public string DoctorShort => string.Join(' ', Doctor.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2));
        public string When => $"{Start.ToString("ddd d MMM", Fmt.Culture)}, {Fmt.Time(Start)}";
        public string ActorName => string.IsNullOrEmpty(Actor) ? "the front desk" : Actor.Split(" · ")[0];
        public string Where => string.Join(", ", new[] { Brand.Short, Room }.Where(s => !string.IsNullOrEmpty(s)));
    }
}
