using Core.Data.DTO;
using Core.Utils;

namespace Service.IServices
{
    public interface IScheduleService
    {
        string UserId { get; set; }

        /// <summary>A doctor's slots on a date: free, booked or past.</summary>
        Task<List<SlotVM>> Slots(int doctorId, DateTime date, DateTime now, int? ignoreAppointmentId = null);

        /// <summary>Slots grouped into Morning / Afternoon &amp; evening.</summary>
        Task<List<SlotPeriodVM>> Periods(int doctorId, DateTime date, DateTime now, int? ignoreAppointmentId = null);

        /// <summary>The next <paramref name="count"/> clinic days from <paramref name="from"/> with free-slot counts.</summary>
        Task<List<DateTabVM>> Dates(int doctorId, DateTime from, DateTime now, int count = 6);

        /// <summary>First free slot per doctor within the next few days.</summary>
        Task<Dictionary<int, DateTime?>> NextFree(IEnumerable<int> doctorIds, DateTime now, int days = 7);

        /// <summary>Open hours per doctor on a date.</summary>
        Task<Dictionary<int, List<int>>> HoursOn(IEnumerable<int> doctorIds, DateTime date);

        /// <summary>Weekly availability grid for the Doctors page.</summary>
        Task<AvailabilityVM?> Availability(int doctorId, DateTime now, bool canEdit);

        Task<ResultModel> SaveAvailability(AvailabilityFormVM model, DateTime now);
    }
}
