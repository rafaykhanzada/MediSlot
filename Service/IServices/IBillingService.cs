using Core.Data.DTO;
using Core.Utils;

namespace Service.IServices
{
    public interface IBillingService
    {
        string UserId { get; set; }

        /// <summary>Check-in: opens the invoice with the consultation line and records the fee collected.</summary>
        Task OpenAtCheckInAsync(int appointmentId);

        /// <summary>Visit completed: makes sure the invoice exists and its totals are current.</summary>
        Task FinaliseAsync(int appointmentId);

        /// <summary>Cancelled / No-show after check-in: voids the invoice (fee to refund).</summary>
        Task VoidAsync(int appointmentId, string reason);

        /// <summary>Visit record &amp; bill page.</summary>
        Task<VisitPageVM?> VisitPage(int appointmentId, bool canEdit, bool canBill, DateTime now);

        /// <summary>Saves the doctor's visit record and the tests ordered (added to the bill).</summary>
        Task<ResultModel> SaveVisit(VisitFormVM model, DateTime now);

        /// <summary>Reception: which extras are on the bill.</summary>
        Task<ResultModel> SetExtras(ExtrasFormVM model);

        /// <summary>Collects the balance.</summary>
        Task<ResultModel> Pay(PayFormVM model, DateTime now);

        Task<InvoiceVM?> Invoice(int id);

        /// <summary>The bill of an appointment, if one has been opened.</summary>
        Task<InvoiceVM?> ForAppointment(int appointmentId);

        Task<BillingListVM> List(BillingFilterVM filter, DateTime now);

        Task<VisitListVM> DoctorVisits(int doctorId, string? q, int page);

        Task<List<InvoiceSummaryVM>> ForPatient(int patientId);
    }
}
