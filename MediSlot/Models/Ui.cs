namespace MediSlot.Models
{
    /// <summary>Labels and icons for status / type keys, as worded in the design.</summary>
    public static class Ui
    {
        public static string StatusLabel(string? key) => key switch
        {
            "requested" => "Requested",
            "confirmed" => "Confirmed",
            "checkedin" => "Checked-in",
            "inconsultation" => "In consultation",
            "completed" => "Completed",
            "cancelled" => "Cancelled",
            "noshow" => "No-show",
            _ => key ?? string.Empty
        };

        /// <summary>Queue wording (DoctorQueue artboard): Waiting → In consultation → Done / No-show.</summary>
        public static string QueueLabel(string? key) => key switch
        {
            "checkedin" => "Waiting",
            "inconsultation" => "In consultation",
            "completed" => "Done",
            "noshow" => "No-show",
            _ => StatusLabel(key)
        };

        public static string StatusIcon(string? key) => key switch
        {
            "requested" => "clock",
            "confirmed" => "check",
            "checkedin" => "checkin",
            "inconsultation" => "doctor",
            "completed" => "circle-check",
            "cancelled" => "x",
            "noshow" => "user-x",
            _ => "info"
        };

        public static string TypeLabel(string? key) => key switch
        {
            "opd" => "OPD",
            "emg" => "Emergency",
            "fu" => "Follow-up",
            _ => key ?? string.Empty
        };

        public static string TypeIcon(string? key) => key switch
        {
            "emg" => "zap",
            "fu" => "repeat",
            _ => "calendar"
        };

        public static string PayLabel(string? key) => key switch
        {
            "paid" => "Paid",
            "partial" => "Partly paid",
            "unpaid" => "Unpaid",
            "void" => "Void",
            _ => key ?? string.Empty
        };
    }
}
