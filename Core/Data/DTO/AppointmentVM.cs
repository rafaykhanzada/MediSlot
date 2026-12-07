namespace Core.Data.DTO
{
    /// <summary>Appointment detail page (Appointment artboard, lifecycle and stale variants).</summary>
    public class AppointmentDetailVM
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
        public decimal Fee { get; set; }
        public string? Note { get; set; }
        public string Source { get; set; } = "desk";
        public bool RemindHourBefore { get; set; }
        public bool RemindDayBefore { get; set; }
        public DateTime CreatedOn { get; set; }
        public DateTime? CancelledAt { get; set; }
        public string? CancelReason { get; set; }
        public int? QueueNumber { get; set; }

        public int PatientId { get; set; }
        public string PatientName { get; set; } = string.Empty;
        public string Cnic { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Mr { get; set; } = string.Empty;

        public int DoctorId { get; set; }
        public string? DoctorUserId { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string? Specialization { get; set; }
        public string? Room { get; set; }

        /// <summary>Concurrency token, base64: posted back with every action.</summary>
        public string RowVersion { get; set; } = string.Empty;

        /// <summary>Newest first.</summary>
        public List<AppointmentEventVM> Events { get; set; } = [];

        /// <summary>Statuses reachable from the current one.</summary>
        public List<string> Allowed { get; set; } = [];

        public List<StepVM> Stepper { get; set; } = [];
        public List<ReminderLineVM> Reminders { get; set; } = [];

        /// <summary>Reschedule choices: same doctor, appointment day (or today when that has passed).</summary>
        public DateTime RescheduleDate { get; set; }
        public List<SlotVM> RescheduleSlots { get; set; } = [];

        /// <summary>Next open appointment of the same doctor that day ("Next patient" link).</summary>
        public int? NextId { get; set; }

        /// <summary>When the page was rendered (stale-page hint).</summary>
        public DateTime LoadedAt { get; set; }

        /// <summary>Set when the posted action was refused because the page was out of date.</summary>
        public BlockedTransitionVM? Blocked { get; set; }

        /// <summary>The 15-minute grace period after the start time has passed (No-show allowed).</summary>
        public bool GracePassed { get; set; }

        public bool IsFinal => Allowed.Count == 0;
        public bool IsEnded => Status is "cancelled" or "noshow";
        public bool CanReschedule => Status is "requested" or "confirmed";
    }

    public class AppointmentEventVM
    {
        public DateTime At { get; set; }
        public string ToStatus { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string? Note { get; set; }
        public string? Actor { get; set; }
    }

    /// <summary>One step of the Requested → Confirmed → Checked-in → Completed stepper.</summary>
    public class StepVM
    {
        public int Number { get; set; }
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        /// <summary>done, current, todo or skipped.</summary>
        public string State { get; set; } = "todo";
        public string Time { get; set; } = "—";
        /// <summary>The connector after this step is filled.</summary>
        public bool LineDone { get; set; }
        public bool Last { get; set; }
    }

    public class ReminderLineVM
    {
        public string Title { get; set; } = string.Empty;
        public string Meta { get; set; } = string.Empty;
        /// <summary>sent, skipped, waiting, scheduled.</summary>
        public string State { get; set; } = "waiting";
    }

    /// <summary>Why an action from an out-of-date page was refused.</summary>
    public class BlockedTransitionVM
    {
        /// <summary>The action that was attempted ("complete").</summary>
        public string Attempted { get; set; } = string.Empty;
        /// <summary>Status the page was showing.</summary>
        public string Seen { get; set; } = string.Empty;
        /// <summary>Status on the server.</summary>
        public string Current { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string? Explanation { get; set; }
    }

    /// <summary>Status change posted from the detail page, the queue or the dashboard.</summary>
    public class TransitionFormVM
    {
        public int Id { get; set; }
        /// <summary>Target status key.</summary>
        public string To { get; set; } = string.Empty;
        /// <summary>Status the page was showing when the button was pressed.</summary>
        public string Seen { get; set; } = string.Empty;
        public string? RowVersion { get; set; }
        public string? Reason { get; set; }
        public string? Note { get; set; }
        /// <summary>Where to go afterwards (local path only).</summary>
        public string? ReturnUrl { get; set; }
    }

    public class RescheduleFormVM
    {
        public int Id { get; set; }
        public DateTime Start { get; set; }
        public string Seen { get; set; } = string.Empty;
        public string? RowVersion { get; set; }
    }

    // ---------------------------------------------------------------- Calendar

    public class CalendarVM
    {
        /// <summary>day or week.</summary>
        public string View { get; set; } = "day";
        public DateTime Date { get; set; }
        public DateTime Today { get; set; }
        public string RangeLabel { get; set; } = string.Empty;
        public DateTime Prev { get; set; }
        public DateTime Next { get; set; }
        /// <summary>"9 AM" … "7 PM": one row per clinic hour.</summary>
        public List<string> Rows { get; set; } = [];
        public List<CalendarColumnVM> Columns { get; set; } = [];
        /// <summary>Hour row and minute (rounded to 5) of the current time, when the day shown is today and within hours.</summary>
        public int? NowRow { get; set; }
        public int NowMinute { get; set; }
        public List<(DateTime Date, string Label, bool IsToday)> WeekDays { get; set; } = [];
        public List<CalendarWeekRowVM> Week { get; set; } = [];
        public bool CanBook { get; set; }
        /// <summary>Doctor's own schedule (one column, no doctor filter).</summary>
        public bool Mine { get; set; }
    }

    public class CalendarColumnVM
    {
        public int DoctorId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Spec { get; set; }
        public string Initials { get; set; } = string.Empty;
        public string Avatar { get; set; } = string.Empty;
        public int Count { get; set; }
        /// <summary>Hatched "Off duty" / "Break" / "On leave" runs: (first hour row, hour rows spanned, label).</summary>
        public List<(int Row, int Span, string Label)> Off { get; set; } = [];
        public List<CalendarBlockVM> Blocks { get; set; } = [];
    }

    public class CalendarBlockVM
    {
        public int Id { get; set; }
        /// <summary>Hour row (0 = 9 AM).</summary>
        public int Row { get; set; }
        /// <summary>Minutes past the hour (multiple of 5).</summary>
        public int Minute { get; set; }
        /// <summary>Length in minutes (15, 20, 30, 45 or 60).</summary>
        public int Minutes { get; set; }
        public DateTime Start { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string Patient { get; set; } = string.Empty;
    }

    public class CalendarWeekRowVM
    {
        public int DoctorId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Spec { get; set; }
        public List<CalendarWeekCellVM> Cells { get; set; } = [];
    }

    public class CalendarWeekCellVM
    {
        public DateTime Date { get; set; }
        /// <summary>Null when the doctor works that day; otherwise "Off" or "On leave".</summary>
        public string? OffLabel { get; set; }
        public int Total { get; set; }
        public int Free { get; set; }
        /// <summary>One entry per appointment, ordered by status (the bar draws one segment each).</summary>
        public List<string> Segments { get; set; } = [];
    }

    // ---------------------------------------------------------------- Doctor queue

    public class QueueVM
    {
        public DateTime Now { get; set; }
        public int DoctorId { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public string? Room { get; set; }
        public QueueItemVM? Current { get; set; }
        public List<QueueItemVM> Waiting { get; set; } = [];
        public int Seen { get; set; }
        public int StillBooked { get; set; }
        public QueueItemVM? NextBooked { get; set; }
        public List<QueueItemVM> Earlier { get; set; } = [];
        /// <summary>Admin / reception: pick whose queue to view.</summary>
        public List<OptionVM> Doctors { get; set; } = [];
        public bool IsOwn { get; set; }
    }

    public class QueueItemVM
    {
        public int Id { get; set; }
        public int PatientId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime Start { get; set; }
        public DateTime? CheckedInAt { get; set; }
        public DateTime? StartedAt { get; set; }
        public DateTime? EndedAt { get; set; }
        public DateTime? DateOfBirth { get; set; }
        public string Sex { get; set; } = string.Empty;
        public string? Note { get; set; }
        public string RowVersion { get; set; } = string.Empty;
    }

    // ---------------------------------------------------------------- Dashboard

    public class DashboardVM
    {
        public DateTime Now { get; set; }
        public int Total { get; set; }
        public int Done { get; set; }
        public int Waiting { get; set; }
        public string? LongestWait { get; set; }
        public int Pending { get; set; }
        public DateTime? OldestRequest { get; set; }
        public int NoShows { get; set; }
        public List<string> NoShowNames { get; set; } = [];
        public string Filter { get; set; } = "all";
        public Dictionary<string, int> Counts { get; set; } = [];
        public List<AppointmentSummaryVM> Rows { get; set; } = [];
        public List<DashboardReminderVM> Reminders { get; set; } = [];
        public List<DutyDoctorVM> OnDuty { get; set; } = [];
        public bool CanAct { get; set; }
        public Dictionary<int, string> RowVersions { get; set; } = [];
        /// <summary>"Waiting for doctor", "Slot released", "Marked 3:00 PM" for rows without a next step.</summary>
        public Dictionary<int, string> EndNotes { get; set; } = [];
        /// <summary>"Showing today's 2:30–5 PM window".</summary>
        public string WindowLabel { get; set; } = string.Empty;
    }

    public class DashboardReminderVM
    {
        public string Title { get; set; } = string.Empty;
        public string Meta { get; set; } = string.Empty;
        /// <summary>Scheduled, Queued, Delivered.</summary>
        public string State { get; set; } = string.Empty;
        public string Icon { get; set; } = "bell";
        public string Tone { get; set; } = "confirmed";
    }

    public class DutyDoctorVM
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Spec { get; set; } = string.Empty;
        public string Initials { get; set; } = string.Empty;
        public string Avatar { get; set; } = string.Empty;
        public string Free { get; set; } = string.Empty;
    }
}
