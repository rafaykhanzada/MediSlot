using Core.Data.Entities;

namespace Core.Domain.States
{
    /// <summary>
    /// STATE PATTERN — the base class for an appointment's status. Each status is its own subclass and overrides
    /// only the moves that are legal from it (OnConfirm, OnCheckIn, …). Every other move falls through to the base
    /// implementation, which returns null, so <see cref="MoveTo"/> rejects it with an <see cref="IllegalTransitionException"/>.
    /// The lifecycle diagram in the documentation is drawn from these classes:
    ///   Requested → Confirmed → Checked-in → In consultation → Completed, with Cancelled and No-show as exits.
    /// </summary>
    public abstract class AppointmentState
    {
        /// <summary>The value stored in tblAppointment.Status.</summary>
        public abstract string Key { get; }

        public abstract string Label { get; }

        /// <summary>Final states allow no further moves.</summary>
        public virtual bool IsFinal => false;

        // One hook per event. A state overrides the ones it allows and returns the next state.
        protected virtual AppointmentState? OnConfirm() => null;
        protected virtual AppointmentState? OnCheckIn() => null;
        protected virtual AppointmentState? OnStartVisit() => null;
        protected virtual AppointmentState? OnComplete() => null;
        protected virtual AppointmentState? OnCancel() => null;
        protected virtual AppointmentState? OnNoShow() => null;

        private AppointmentState? Next(string to) => to switch
        {
            AppointmentStatus.Confirmed => OnConfirm(),
            AppointmentStatus.CheckedIn => OnCheckIn(),
            AppointmentStatus.InConsultation => OnStartVisit(),
            AppointmentStatus.Completed => OnComplete(),
            AppointmentStatus.Cancelled => OnCancel(),
            AppointmentStatus.NoShow => OnNoShow(),
            _ => null
        };

        public bool CanMoveTo(string to) => Next(to) != null;

        /// <summary>The state after the move.</summary>
        /// <exception cref="IllegalTransitionException">The move is not allowed from this state.</exception>
        public AppointmentState MoveTo(string to) => Next(to) ?? throw new IllegalTransitionException(this, to);

        // Named moves for readability in code and tests: state.Confirm().CheckIn().Complete()
        public AppointmentState Confirm() => MoveTo(AppointmentStatus.Confirmed);
        public AppointmentState CheckIn() => MoveTo(AppointmentStatus.CheckedIn);
        public AppointmentState StartVisit() => MoveTo(AppointmentStatus.InConsultation);
        public AppointmentState Complete() => MoveTo(AppointmentStatus.Completed);
        public AppointmentState Cancel() => MoveTo(AppointmentStatus.Cancelled);
        public AppointmentState MarkNoShow() => MoveTo(AppointmentStatus.NoShow);

        private IReadOnlyList<string>? _allowed;

        /// <summary>The statuses this state can move to, in lifecycle order.</summary>
        public IReadOnlyList<string> AllowedNext => _allowed ??= AppointmentStates.Order.Where(CanMoveTo).ToList();

        public override string ToString() => Label;
    }

    public sealed class RequestedState : AppointmentState
    {
        public override string Key => AppointmentStatus.Requested;
        public override string Label => "Requested";
        protected override AppointmentState OnConfirm() => AppointmentStates.Confirmed;
        protected override AppointmentState OnCancel() => AppointmentStates.Cancelled;
    }

    public sealed class ConfirmedState : AppointmentState
    {
        public override string Key => AppointmentStatus.Confirmed;
        public override string Label => "Confirmed";
        protected override AppointmentState OnCheckIn() => AppointmentStates.CheckedIn;
        protected override AppointmentState OnCancel() => AppointmentStates.Cancelled;
        protected override AppointmentState OnNoShow() => AppointmentStates.NoShow;      // after the 15-minute grace period
    }

    public sealed class CheckedInState : AppointmentState
    {
        public override string Key => AppointmentStatus.CheckedIn;
        public override string Label => "Checked-in";
        protected override AppointmentState OnStartVisit() => AppointmentStates.InConsultation;
        protected override AppointmentState OnComplete() => AppointmentStates.Completed;     // complete without a separate start
        protected override AppointmentState OnCancel() => AppointmentStates.Cancelled;       // bill voided, refund due
        protected override AppointmentState OnNoShow() => AppointmentStates.NoShow;          // patient left the waiting area
    }

    public sealed class InConsultationState : AppointmentState
    {
        public override string Key => AppointmentStatus.InConsultation;
        public override string Label => "In consultation";
        protected override AppointmentState OnComplete() => AppointmentStates.Completed;
    }

    public sealed class CompletedState : AppointmentState
    {
        public override string Key => AppointmentStatus.Completed;
        public override string Label => "Completed";
        public override bool IsFinal => true;
    }

    public sealed class CancelledState : AppointmentState
    {
        public override string Key => AppointmentStatus.Cancelled;
        public override string Label => "Cancelled";
        public override bool IsFinal => true;
    }

    public sealed class NoShowState : AppointmentState
    {
        public override string Key => AppointmentStatus.NoShow;
        public override string Label => "No-show";
        public override bool IsFinal => true;
    }

    /// <summary>The single instance of each state (states hold no data, so they are shared), looked up by status key.</summary>
    public static class AppointmentStates
    {
        public static readonly AppointmentState Requested = new RequestedState();
        public static readonly AppointmentState Confirmed = new ConfirmedState();
        public static readonly AppointmentState CheckedIn = new CheckedInState();
        public static readonly AppointmentState InConsultation = new InConsultationState();
        public static readonly AppointmentState Completed = new CompletedState();
        public static readonly AppointmentState Cancelled = new CancelledState();
        public static readonly AppointmentState NoShow = new NoShowState();

        public static readonly IReadOnlyList<AppointmentState> All = [Requested, Confirmed, CheckedIn, InConsultation, Completed, Cancelled, NoShow];

        internal static readonly string[] Order = All.Select(s => s.Key).ToArray();

        public static bool IsKnown(string? key) => All.Any(s => s.Key == key);

        /// <exception cref="ArgumentException">Unknown status key.</exception>
        public static AppointmentState For(string? key) =>
            All.FirstOrDefault(s => s.Key == key) ?? throw new ArgumentException($"Unknown appointment status '{key}'.", nameof(key));
    }

    /// <summary>Thrown when a move is not allowed from the current state, e.g. completing a Cancelled appointment.</summary>
    public sealed class IllegalTransitionException(AppointmentState from, string to)
        : InvalidOperationException($"Cannot move a {from.Label} appointment to {(AppointmentStates.IsKnown(to) ? AppointmentStates.For(to).Label : to)}.")
    {
        public AppointmentState From { get; } = from;
        public string To { get; } = to;
    }
}
