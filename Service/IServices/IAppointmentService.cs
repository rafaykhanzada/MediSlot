using Core.Data.DTO;
using Core.Utils;
using Service.Services;

namespace Service.IServices
{
    public interface IAppointmentService
    {
        string UserId { get; set; }

        /// <summary>Booking wizard state for the current query (each step's options and the summary).</summary>
        Task<BookingVM> Booking(BookingQueryVM query, DateTime now);

        /// <summary>
        /// Books a slot in a serializable transaction. Success: Data = appointment id.
        /// Slot taken: Message = "slot-taken", Data = nearest free times (List&lt;DateTime&gt;).
        /// </summary>
        Task<ResultModel> Book(BookingFormVM model, DateTime now);

        Task<AppointmentSummaryVM?> Summary(int id);

        /// <summary>Appointment detail: stepper, activity log, reminders and reschedule slots.</summary>
        Task<AppointmentDetailVM?> Detail(int id, DateTime now);

        /// <summary>
        /// Moves an appointment to another status. When the page showed an older status nothing changes:
        /// Message = "stale", Data = BlockedTransitionVM, and a "rejected" event is logged.
        /// </summary>
        Task<ResultModel> Transition(TransitionFormVM model, ActorScope scope, DateTime now);

        /// <summary>Moves a requested / confirmed appointment to another free slot of the same doctor.</summary>
        Task<ResultModel> Reschedule(RescheduleFormVM model, ActorScope scope, DateTime now);

        /// <summary>Day view (doctor columns) or week view (doctor × day load bars).</summary>
        Task<CalendarVM> Calendar(DateTime? date, string? view, int? onlyDoctorId, DateTime now);

        /// <summary>A doctor's queue for today: in consultation, waiting (emergencies first), earlier.</summary>
        Task<QueueVM?> Queue(int doctorId, DateTime now);

        /// <summary>Checked-in patients waiting for the doctor (sidebar count).</summary>
        Task<int> WaitingCount(int doctorId, DateTime now);

        /// <summary>Reception dashboard: KPIs, live table, reminders, doctors on duty.</summary>
        Task<DashboardVM> Dashboard(string? filter, DateTime now);
    }
}
