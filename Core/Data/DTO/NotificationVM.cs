namespace Core.Data.DTO
{
    /// <summary>Panel filters (Notifications artboard): tab, subscriber and "Unread only".</summary>
    public class NotificationFilterVM
    {
        /// <summary>all, reminder, status.</summary>
        public string? Tab { get; set; }
        /// <summary>all, patient, doctor.</summary>
        public string? Who { get; set; }
        public bool Unread { get; set; }
    }

    public class NotificationListVM
    {
        public NotificationFilterVM Filter { get; set; } = new();
        public List<NotificationItemVM> Items { get; set; } = [];
        /// <summary>Per tab: all, reminder, status.</summary>
        public Dictionary<string, int> Counts { get; set; } = [];
        public int UnreadCount { get; set; }
        /// <summary>Staff see everyone's notifications and the Everyone / Patients / Doctors filter.</summary>
        public bool ShowAudience { get; set; }
        /// <summary>How many days back the panel looks.</summary>
        public int WindowDays { get; set; }
    }

    public class NotificationItemVM
    {
        public int Id { get; set; }
        public DateTime At { get; set; }
        public string Type { get; set; } = string.Empty;
        public string Icon { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string? Body { get; set; }
        public string Audience { get; set; } = string.Empty;
        public string AudienceName { get; set; } = string.Empty;
        public string Channel { get; set; } = string.Empty;
        public bool Unread { get; set; }
        public int? AppointmentId { get; set; }
        public int? InvoiceId { get; set; }
        public int? PatientId { get; set; }
        public int? DoctorId { get; set; }
        /// <summary>The person it was sent to has opened it ("Seen"); otherwise it is waiting in their list ("Delivered").</summary>
        public bool Seen { get; set; }
    }
}
