namespace Core.Data.DTO
{
    /// <summary>Weekly availability grid on the Doctors page.</summary>
    public class AvailabilityVM
    {
        public int DoctorId { get; set; }
        public string DoctorName { get; set; } = string.Empty;
        public DateTime WeekStart { get; set; }
        /// <summary>Column headers, e.g. (1, "Mon 7").</summary>
        public List<(int Day, string Label)> Days { get; set; } = [];
        public List<AvailabilityRowVM> Rows { get; set; } = [];
        public int SlotMinutes { get; set; } = 30;
        /// <summary>Open slots this week (open hours × slots per hour).</summary>
        public int OpenSlots { get; set; }
        public int Booked { get; set; }
        /// <summary>Admins and the doctor themselves can change the grid.</summary>
        public bool CanEdit { get; set; }

        /// <summary>"Week of 7–12 Dec".</summary>
        public string WeekLabel
        {
            get
            {
                var end = WeekStart.AddDays(5);
                return WeekStart.Month == end.Month
                    ? $"Week of {WeekStart.Day}–{end.Day} {end:MMM}"
                    : $"Week of {WeekStart:d MMM} – {end:d MMM}";
            }
        }
    }

    public class AvailabilityRowVM
    {
        public int Hour { get; set; }
        public string Label { get; set; } = string.Empty;
        public bool IsBreak { get; set; }
        public List<AvailabilityCellVM> Cells { get; set; } = [];
    }

    public class AvailabilityCellVM
    {
        public int Day { get; set; }
        public int Hour { get; set; }
        public bool Open { get; set; }
        /// <summary>Upcoming live appointments in this hour; the hour can't be closed while there are any.</summary>
        public int Booked { get; set; }
        public bool Locked => Booked > 0;
        public string Key => $"{Day}-{Hour}";
    }

    /// <summary>Posted by the availability grid: open cells as "day-hour" keys.</summary>
    public class AvailabilityFormVM
    {
        public int DoctorId { get; set; }
        public List<string> Open { get; set; } = [];
        public int SlotMinutes { get; set; } = 30;
    }

    /// <summary>One bookable slot.</summary>
    public class SlotVM
    {
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
        /// <summary>free, booked, past.</summary>
        public string State { get; set; } = "free";
        public string Time => Utils.Fmt.Time(Start);
    }

    public class SlotPeriodVM
    {
        public string Label { get; set; } = string.Empty;
        public List<SlotVM> Slots { get; set; } = [];
    }

    /// <summary>A date tab in the slot picker.</summary>
    public class DateTabVM
    {
        public DateTime Date { get; set; }
        /// <summary>"Today" or "Tue".</summary>
        public string Dow { get; set; } = string.Empty;
        public int Free { get; set; }
        public bool Open { get; set; }
    }
}
