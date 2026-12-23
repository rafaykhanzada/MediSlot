namespace Core.Data.DTO
{
    /// <summary>Patient portal sign-in: CNIC or mobile number + password.</summary>
    public class PortalLoginVM
    {
        public string? Login { get; set; }
        public string? Password { get; set; }
        public string? ReturnUrl { get; set; }
    }

    /// <summary>Shared by every portal screen (header + bottom tabs).</summary>
    public class PortalShellVM
    {
        public int PatientId { get; set; }
        public string FirstName { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? UrduName { get; set; }
        public int Unread { get; set; }
        /// <summary>Unpaid and part-paid bills (badge on the Bills tab).</summary>
        public int DueBills { get; set; }
        /// <summary>"en" or "ur" (header greeting and reminder wording).</summary>
        public string Lang { get; set; } = "en";
    }

    public class PortalAppointmentVM
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public DateTime Start { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string Doctor { get; set; } = string.Empty;
        public string? Spec { get; set; }
        public string? Room { get; set; }
        public decimal Fee { get; set; }
        /// <summary>Requested or Confirmed: the patient may cancel it.</summary>
        public bool CanCancel { get; set; }
        /// <summary>The bill opens at check-in, so a visit in progress already has one.</summary>
        public int? InvoiceId { get; set; }
        public decimal? BillTotal { get; set; }
        public string? BillStatus { get; set; }
    }

    /// <summary>Bills tab: every invoice on the patient's account, the ones with money due first.</summary>
    public class PortalBillsVM
    {
        public PortalShellVM Shell { get; set; } = new();
        public List<InvoiceSummaryVM> Due { get; set; } = [];
        public List<InvoiceSummaryVM> Settled { get; set; } = [];
        public decimal Outstanding { get; set; }
    }

    /// <summary>One visit as the patient sees it: the doctor's record, prescription and bill (read-only).</summary>
    public class PortalVisitDetailVM
    {
        public PortalShellVM Shell { get; set; } = new();
        public VisitPageVM Visit { get; set; } = new();
    }

    /// <summary>Profile tab: the patient's details as the clinic has them, and a password change.</summary>
    public class PortalProfileVM
    {
        public PortalShellVM Shell { get; set; } = new();
        public string MrNumber { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? UrduName { get; set; }
        public string? FatherName { get; set; }
        public string Cnic { get; set; } = string.Empty;
        public DateTime? DateOfBirth { get; set; }
        public string Sex { get; set; } = string.Empty;
        public string? BloodGroup { get; set; }
        public string Phone { get; set; } = string.Empty;
        public string? Address { get; set; }
        public string? City { get; set; }
        public string? EmergencyContactName { get; set; }
        public string? EmergencyContactPhone { get; set; }
        public string? Allergies { get; set; }
        public string? Conditions { get; set; }
        public string ReminderLanguage { get; set; } = "en";
        public PortalPasswordVM Password { get; set; } = new();
        /// <summary>The editable part (contact details), prefilled from the record or the posted form.</summary>
        public PortalContactVM Contact { get; set; } = new();
    }

    /// <summary>What a patient may change themselves. Identity (name, CNIC, date of birth) and medical details stay with the clinic.</summary>
    public class PortalContactVM
    {
        public string? Phone { get; set; }
        public string? Address { get; set; }
        public string? City { get; set; }
        public string? EmergencyContactName { get; set; }
        public string? EmergencyContactPhone { get; set; }
        /// <summary>"en" or "ur".</summary>
        public string? ReminderLanguage { get; set; }
    }

    public class PortalPasswordVM
    {
        public string? Current { get; set; }
        public string? New { get; set; }
        public string? Confirm { get; set; }
    }

    public class PortalVisitVM
    {
        public int AppointmentId { get; set; }
        public DateTime Start { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string Doctor { get; set; } = string.Empty;
        public string? Spec { get; set; }
        /// <summary>"Hypertension review · amlodipine continued".</summary>
        public string Note { get; set; } = string.Empty;
        public int? InvoiceId { get; set; }
        public decimal? BillTotal { get; set; }
        public decimal? BillBalance { get; set; }
        public string? BillStatus { get; set; }
    }

    public class PortalReminderVM
    {
        public string Title { get; set; } = string.Empty;
        public string? Urdu { get; set; }
        public DateTime At { get; set; }
        public string Channel { get; set; } = string.Empty;
        public bool Unread { get; set; }
    }

    public class PortalHomeVM
    {
        public PortalShellVM Shell { get; set; } = new();
        public PortalAppointmentVM? Next { get; set; }
        public int MoreUpcoming { get; set; }
        public List<PortalReminderVM> Reminders { get; set; } = [];
        public PortalVisitVM? LastVisit { get; set; }
        public decimal Outstanding { get; set; }
    }

    public class PortalVisitsVM
    {
        public PortalShellVM Shell { get; set; } = new();
        public List<PortalAppointmentVM> Upcoming { get; set; } = [];
        public List<PortalVisitVM> Past { get; set; } = [];
        public decimal Outstanding { get; set; }
        public int OutstandingCount { get; set; }
    }

    public class PortalAlertsVM
    {
        public PortalShellVM Shell { get; set; } = new();
        public NotificationListVM List { get; set; } = new();
    }

    public class PortalBookVM
    {
        public PortalShellVM Shell { get; set; } = new();
        public BookingVM Booking { get; set; } = new();
    }

    /// <summary>Front desk: the patient's portal access on the profile page.</summary>
    public class PortalAccessVM
    {
        /// <summary>none, invited (no password yet), active, inactive.</summary>
        public string State { get; set; } = "none";
        public string? UserName { get; set; }
    }

    public sealed record PortalInviteVM(string UserId, string Name, string Token);
}
