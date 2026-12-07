namespace Core.Data.DTO
{
    /// <summary>Visit record &amp; bill page (VisitBill artboard), editable by the doctor until the visit completes.</summary>
    public class VisitPageVM
    {
        public int AppointmentId { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public DateTime Start { get; set; }
        public DateTime? StartedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public int PatientId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public int DoctorId { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string? Specialization { get; set; }
        public string? Pmdc { get; set; }
        public decimal FollowUpFee { get; set; }
        public string RowVersion { get; set; } = string.Empty;

        public VisitFormVM Form { get; set; } = new();
        /// <summary>The record has been saved at least once.</summary>
        public bool HasRecord { get; set; }
        public string? SignedBy { get; set; }

        public InvoiceVM? Invoice { get; set; }
        public List<ServiceItemVM> Catalog { get; set; } = [];

        /// <summary>Doctor (own patient) or admin, while the visit is open.</summary>
        public bool CanEdit { get; set; }
        /// <summary>Reception / admin: extras and payment.</summary>
        public bool CanBill { get; set; }

        public int? NextId { get; set; }
        public string? NextName { get; set; }

        public DateTime? FollowUpDate { get; set; }
        public bool IsCompleted => Status == "completed";
    }

    public class VisitFormVM
    {
        public int AppointmentId { get; set; }
        public string? BloodPressure { get; set; }
        public int? Pulse { get; set; }
        public int? SpO2 { get; set; }
        public decimal? WeightKg { get; set; }
        public string? Complaint { get; set; }
        /// <summary>Diagnoses separated by ";".</summary>
        public string? Diagnosis { get; set; }
        public string? FollowUp { get; set; }
        public int? FollowUpDays { get; set; }
        public List<MedicineVM> Medicines { get; set; } = [];
        /// <summary>Service items ordered during the visit.</summary>
        public List<int> Orders { get; set; } = [];
        /// <summary>Concurrency guard for the appointment.</summary>
        public string? Seen { get; set; }
        /// <summary>"complete" = save and complete the visit; otherwise save only.</summary>
        public string? Action { get; set; }

        public IEnumerable<string> DiagnosisList =>
            (Diagnosis ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public class MedicineVM
    {
        public string? Name { get; set; }
        public string? Change { get; set; }
        public string? Dose { get; set; }
        public string? DoseUrdu { get; set; }
        public string? Days { get; set; }
        public bool IsEmpty => string.IsNullOrWhiteSpace(Name);
    }

    public class ServiceItemVM
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public string Category { get; set; } = string.Empty;
    }

    public class InvoiceVM
    {
        public int Id { get; set; }
        public string Number { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime IssuedAt { get; set; }
        public decimal Subtotal { get; set; }
        public decimal Discount { get; set; }
        public decimal Total { get; set; }
        public decimal Paid { get; set; }
        public decimal Balance => Status == "void" ? 0 : Math.Max(0, Total - Paid);
        public string? VoidReason { get; set; }
        public string RowVersion { get; set; } = string.Empty;
        public List<InvoiceItemVM> Items { get; set; } = [];
        public List<PaymentVM> Payments { get; set; } = [];

        // Printable invoice
        public int AppointmentId { get; set; }
        public string AppointmentCode { get; set; } = string.Empty;
        public string AppointmentType { get; set; } = string.Empty;
        public DateTime AppointmentStart { get; set; }
        public int PatientId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string Cnic { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Mr { get; set; } = string.Empty;
        public string? Address { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string? Specialization { get; set; }
        public string? Room { get; set; }
        public string? FollowUp { get; set; }
        public int? FollowUpDays { get; set; }
    }

    public class InvoiceItemVM
    {
        public int Id { get; set; }
        public string Kind { get; set; } = "extra";
        public int? ServiceItemId { get; set; }
        public string Description { get; set; } = string.Empty;
        public string? Detail { get; set; }
        public int Qty { get; set; } = 1;
        public decimal Amount { get; set; }
    }

    public class PaymentVM
    {
        public DateTime At { get; set; }
        public decimal Amount { get; set; }
        public string Method { get; set; } = "cash";
        public string Stage { get; set; } = "checkout";
        public string? ReceivedBy { get; set; }
    }

    public class PayFormVM
    {
        public int InvoiceId { get; set; }
        public string Method { get; set; } = "cash";
        public string? RowVersion { get; set; }
        public string? ReturnUrl { get; set; }
    }

    public class ExtrasFormVM
    {
        public int InvoiceId { get; set; }
        public List<int> Items { get; set; } = [];
        public string? RowVersion { get; set; }
    }

    public class BillingFilterVM
    {
        /// <summary>all, unpaid, partial, paid, void.</summary>
        public string? Status { get; set; }
        public string? Q { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 15;
    }

    public class BillingListVM
    {
        public BillingFilterVM Filter { get; set; } = new();
        public List<BillingRowVM> Rows { get; set; } = [];
        public int Total { get; set; }
        public int TotalPages => (int)Math.Ceiling(Total / (double)Math.Max(Filter.PageSize, 1));
        public Dictionary<string, int> Counts { get; set; } = [];
        public decimal CollectedToday { get; set; }
        public int PaymentsToday { get; set; }
        public decimal Outstanding { get; set; }
        public int OutstandingCount { get; set; }
        public decimal BilledThisMonth { get; set; }
        public int InvoicesThisMonth { get; set; }
    }

    public class BillingRowVM
    {
        public int Id { get; set; }
        public string Number { get; set; } = string.Empty;
        public DateTime IssuedAt { get; set; }
        public int AppointmentId { get; set; }
        public int PatientId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string PatientMr { get; set; } = string.Empty;
        public string DoctorName { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public decimal Total { get; set; }
        public decimal Paid { get; set; }
        public string Status { get; set; } = string.Empty;
        public decimal Balance => Status == "void" ? 0 : Math.Max(0, Total - Paid);
    }

    /// <summary>Doctor's "Visit records" list.</summary>
    public class VisitListVM
    {
        public string? Q { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 15;
        public int Total { get; set; }
        public int TotalPages => (int)Math.Ceiling(Total / (double)Math.Max(PageSize, 1));
        public List<VisitRowVM> Rows { get; set; } = [];
        public string DoctorName { get; set; } = string.Empty;
    }

    public class VisitRowVM
    {
        public int AppointmentId { get; set; }
        public DateTime When { get; set; }
        public int PatientId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string? Diagnosis { get; set; }
        public string? FollowUp { get; set; }
        public string? InvoiceStatus { get; set; }
    }
}
