using Core.Data.Entities;

namespace Service.Notifications
{
    /// <summary>
    /// OBSERVER PATTERN (the observer) + ABSTRACTION — anything that wants to hear about appointment events.
    /// Notifiers subscribe to the <see cref="IAppointmentEventPublisher"/>; on every event the publisher calls
    /// <see cref="Update"/> on each of them. A notifier that delivers to an in-app inbox adds the notifications
    /// it wants delivered to <paramref name="deliveries"/>; the publisher saves them together.
    /// </summary>
    public interface INotifier
    {
        /// <summary>Who this notifier speaks for, e.g. "Patients".</summary>
        string Name { get; }

        void Update(AppointmentNews news, ICollection<Notification> deliveries);
    }

    /// <summary>OBSERVER PATTERN (the subject) — keeps the list of subscribers and tells each of them about every event.</summary>
    public interface IAppointmentEventPublisher
    {
        IReadOnlyList<INotifier> Subscribers { get; }

        void Subscribe(INotifier notifier);
        void Unsubscribe(INotifier notifier);

        /// <summary>Notifies every subscriber and saves the notifications they produced. Returns how many were saved.</summary>
        Task<int> PublishAsync(AppointmentNews news);
    }
}
