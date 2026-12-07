namespace Core.Data.DTO
{
    /// <summary>An appointment as shown in lists, timelines and cards.</summary>
    public class AppointmentSummaryVM
    {
        public int Id { get; set; }
        public string Number { get; set; } = string.Empty;
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
        /// <summary>Status key: requested, confirmed, checkedin, inconsultation, completed, cancelled, noshow.</summary>
        public string Status { get; set; } = string.Empty;
        /// <summary>Type key: opd, emg, fu.</summary>
        public string Type { get; set; } = string.Empty;
        public int PatientId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string PatientMr { get; set; } = string.Empty;
        public string? PatientPhone { get; set; }
        public int DoctorId { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string? Specialization { get; set; }
        public string? Room { get; set; }
        public string? Note { get; set; }
        public DateTime? CheckedInAt { get; set; }
        public int? QueueNumber { get; set; }
        public decimal Fee { get; set; }
        public int? InvoiceId { get; set; }
    }

    /// <summary>A completed consultation (Visit records tab).</summary>
    public class VisitRecordVM
    {
        public int AppointmentId { get; set; }
        public string Title { get; set; } = string.Empty;
        public DateTime When { get; set; }
        public string? Diagnosis { get; set; }
        public string? Prescription { get; set; }
        public string? FollowUp { get; set; }
        public int? InvoiceId { get; set; }
    }

    /// <summary>An invoice row (Bills tab, billing list, portal).</summary>
    public class InvoiceSummaryVM
    {
        public int Id { get; set; }
        public string Number { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public string Items { get; set; } = string.Empty;
        public decimal Total { get; set; }
        public decimal Paid { get; set; }
        /// <summary>unpaid, partial, paid, void.</summary>
        public string Status { get; set; } = string.Empty;
        public string? Method { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string? DoctorName { get; set; }
        public int? AppointmentId { get; set; }
    }
}
