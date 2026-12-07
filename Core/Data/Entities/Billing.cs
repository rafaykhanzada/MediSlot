using Core.Data.Common;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Core.Data.Entities
{
    /// <summary>The doctor's notes for one completed consultation (VisitBill artboard, left side).</summary>
    public class VisitRecord : HasIdDate
    {
        public int AppointmentId { get; set; }
        public Appointment? Appointment { get; set; }

        /// <summary>"148/92".</summary>
        [MaxLength(10)]
        public string? BloodPressure { get; set; }
        public int? Pulse { get; set; }
        public int? SpO2 { get; set; }

        [Column(TypeName = "decimal(5,1)")]
        public decimal? WeightKg { get; set; }

        [MaxLength(600)]
        public string? Complaint { get; set; }

        /// <summary>Diagnoses separated by "; " (shown as chips).</summary>
        [MaxLength(300)]
        public string? Diagnosis { get; set; }

        /// <summary>"In 2 weeks with lipid profile and echo report".</summary>
        [MaxLength(200)]
        public string? FollowUp { get; set; }

        /// <summary>Suggested follow-up interval in days (null = none).</summary>
        public int? FollowUpDays { get; set; }

        /// <summary>"Dr. Ayesha Khan · Cardiology · PMDC 48211-P".</summary>
        [MaxLength(160)]
        public string? SignedBy { get; set; }
        public DateTime? SignedAt { get; set; }

        public ICollection<VisitMedicine> Medicines { get; set; } = [];
    }

    /// <summary>One prescription line.</summary>
    public class VisitMedicine : HasId
    {
        public int VisitRecordId { get; set; }
        public VisitRecord? VisitRecord { get; set; }

        public int Sort { get; set; }

        /// <summary>"Amlodipine 10 mg".</summary>
        [MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        /// <summary>Optional change note, e.g. "↑ from 5 mg".</summary>
        [MaxLength(40)]
        public string? Change { get; set; }

        /// <summary>"1 tablet in the morning".</summary>
        [MaxLength(100)]
        public string? Dose { get; set; }

        /// <summary>Dose wording in Urdu for the patient.</summary>
        [MaxLength(120)]
        public string? DoseUrdu { get; set; }

        /// <summary>"30" or "As needed".</summary>
        [MaxLength(20)]
        public string? Days { get; set; }
    }

    /// <summary>Tests and procedures that can be ordered during a visit and billed (ECG, lipid profile …).</summary>
    public class ServiceItem : HasIdDate
    {
        [MaxLength(80)]
        public string Name { get; set; } = string.Empty;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Price { get; set; }

        /// <summary>Lab, Imaging, Procedure.</summary>
        [MaxLength(20)]
        public string Category { get; set; } = "Lab";

        public int Sort { get; set; }
    }

    /// <summary>
    /// One bill per appointment. Opened at check-in (the consultation fee is collected then),
    /// finalised with the extras ordered when the visit completes, void if the visit is cancelled after check-in.
    /// </summary>
    public class Invoice : HasIdDate
    {
        /// <summary>Running sequence; Number = "INV-26-04127".</summary>
        public int Seq { get; set; }

        [MaxLength(20)]
        public string Number { get; set; } = string.Empty;

        public int AppointmentId { get; set; }
        public Appointment? Appointment { get; set; }

        public int PatientId { get; set; }
        public Patient? Patient { get; set; }

        public DateTime IssuedAt { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Subtotal { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Discount { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Total { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Paid { get; set; }

        /// <summary>unpaid, partial, paid, void.</summary>
        [MaxLength(10)]
        public string Status { get; set; } = InvoiceStatus.Unpaid;

        /// <summary>Why the invoice was voided ("Cancelled after check-in · refund due").</summary>
        [MaxLength(120)]
        public string? VoidReason { get; set; }

        [Timestamp]
        public byte[] RowVersion { get; set; } = [];

        public ICollection<InvoiceItem> Items { get; set; } = [];
        public ICollection<Payment> Payments { get; set; } = [];

        [NotMapped]
        public decimal Balance => Status == InvoiceStatus.Void ? 0 : Math.Max(0, Total - Paid);
    }

    public class InvoiceItem : HasId
    {
        public int InvoiceId { get; set; }
        public Invoice? Invoice { get; set; }

        /// <summary>consult or extra.</summary>
        [MaxLength(10)]
        public string Kind { get; set; } = "extra";

        public int? ServiceItemId { get; set; }
        public ServiceItem? ServiceItem { get; set; }

        /// <summary>"Consultation — OPD", "ECG (12-lead)".</summary>
        [MaxLength(100)]
        public string Description { get; set; } = string.Empty;

        /// <summary>"Cardiology · Dr. Ayesha Khan", "Ordered during visit".</summary>
        [MaxLength(100)]
        public string? Detail { get; set; }

        public int Qty { get; set; } = 1;

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }
    }

    public class Payment : HasId
    {
        public int InvoiceId { get; set; }
        public Invoice? Invoice { get; set; }

        public DateTime At { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal Amount { get; set; }

        /// <summary>cash, card, bank.</summary>
        [MaxLength(10)]
        public string Method { get; set; } = "cash";

        /// <summary>check-in or checkout.</summary>
        [MaxLength(10)]
        public string Stage { get; set; } = "checkout";

        [MaxLength(450)]
        public string? ReceivedById { get; set; }

        /// <summary>"Rabia Saleem, Reception".</summary>
        [MaxLength(120)]
        public string? ReceivedBy { get; set; }
    }

    public static class InvoiceStatus
    {
        public const string Unpaid = "unpaid";
        public const string Partial = "partial";
        public const string Paid = "paid";
        public const string Void = "void";
        public static readonly string[] All = [Unpaid, Partial, Paid, Void];

        public static string For(decimal total, decimal paid) => paid <= 0 ? Unpaid : paid >= total ? Paid : Partial;
    }

    public static class PaymentMethod
    {
        public static readonly string[] All = ["cash", "card", "bank"];
        public static string Label(string? key) => key switch { "card" => "Card", "bank" => "Bank transfer", _ => "Cash" };
    }
}
