using Core.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using UnitofWork;

namespace Service.Notifications
{
    /// <summary>
    /// OBSERVER PATTERN — the subject. Patients (<see cref="PatientNotifier"/>), doctors (<see cref="DoctorNotifier"/>)
    /// and the console log (<see cref="ConsoleLogNotifier"/>) subscribe in DependencyRegister; booking, every status
    /// change, rescheduling, payments and reminders are published here, and each subscriber decides what to do.
    /// A failing subscriber is logged and skipped; a failed save never undoes the change that caused the event.
    /// </summary>
    public sealed class AppointmentEventPublisher(IUnitOfWork unitOfWork, ILogger<AppointmentEventPublisher> logger) : IAppointmentEventPublisher
    {
        private readonly List<INotifier> _subscribers = [];

        public IReadOnlyList<INotifier> Subscribers => _subscribers;

        public void Subscribe(INotifier notifier)
        {
            ArgumentNullException.ThrowIfNull(notifier);
            if (!_subscribers.Contains(notifier)) _subscribers.Add(notifier);
        }

        public void Unsubscribe(INotifier notifier) => _subscribers.Remove(notifier);

        public async Task<int> PublishAsync(AppointmentNews news)
        {
            var deliveries = new List<Notification>();
            foreach (var subscriber in _subscribers.ToList())
            {
                try { subscriber.Update(news, deliveries); }
                catch (Exception ex) { logger.LogError(ex, "Notifier {Name} failed on {Kind} for appointment {Id}", subscriber.Name, news.Kind, news.Appointment.Id); }
            }
            if (deliveries.Count == 0) return 0;

            try
            {
                unitOfWork.NotificationRepository.InsertAll(deliveries);
                await unitOfWork.CompleteAsync();
                return deliveries.Count;
            }
            catch (DbUpdateException ex) when (news.IsReminder && news.Key != null)
            {
                // The unique reminder key: another run created this reminder first.
                logger.LogInformation(ex, "Reminder {Key} already created", news.Key);
                unitOfWork.ClearChanges();
                return 0;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Could not save notifications for {Kind} on appointment {Id}", news.Kind, news.Appointment.Id);
                unitOfWork.ClearChanges();
                return 0;
            }
        }
    }
}
