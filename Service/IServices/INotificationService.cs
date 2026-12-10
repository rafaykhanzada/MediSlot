using Core.Data.DTO;
using Service.Services;

namespace Service.IServices
{
    public interface INotificationService
    {
        /// <summary>Which notifications a signed-in user sees: staff all; a doctor theirs; a patient theirs.</summary>
        Task<NotificationScope> ScopeAsync(string? userId, IEnumerable<string> roles);

        Task<int> UnreadCount(string userId, NotificationScope scope, DateTime now);
        Task<NotificationListVM> List(string userId, NotificationScope scope, NotificationFilterVM filter, DateTime now);
        Task<bool> ToggleRead(int id, string userId, NotificationScope scope, DateTime now);
        Task<int> MarkAllRead(string userId, NotificationScope scope, DateTime now);

        // Events — each call is best-effort: failures are logged, never thrown.
        Task AppointmentBookedAsync(int appointmentId);
        Task AppointmentStatusChangedAsync(int appointmentId, string from, string to);
        Task AppointmentRescheduledAsync(int appointmentId, DateTime from);
        Task InvoicePaidAsync(int invoiceId, decimal amount, string method);

        /// <summary>Creates the 1-hour and day-before (6 PM batch) reminders that are due. Idempotent.</summary>
        Task<int> SendDueRemindersAsync(DateTime now);

        /// <summary>Sends a reminder to the patient and the doctor right away (front desk, "Send reminder now").</summary>
        Task<Core.Utils.ResultModel> SendReminderNowAsync(int appointmentId, DateTime now);
    }
}
