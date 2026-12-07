using Core.Data.DTO;
using Core.Utils;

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
    }
}
