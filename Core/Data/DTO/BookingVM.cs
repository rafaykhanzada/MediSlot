namespace Core.Data.DTO
{
    /// <summary>
    /// Booking wizard state, carried in the query string so every step is a plain link:
    /// /appointment/book?patientId=1&amp;type=opd&amp;doctorId=2&amp;date=2026-12-07&amp;time=16:30&amp;step=5
    /// </summary>
    public class BookingQueryVM
    {
        public int? PatientId { get; set; }
        public string? Type { get; set; }
        public int? DoctorId { get; set; }
        public DateTime? Date { get; set; }
        /// <summary>"16:30".</summary>
        public string? Time { get; set; }
        public int? Step { get; set; }
        /// <summary>Patient search (step 1).</summary>
        public string? Q { get; set; }
        /// <summary>Specialization filter (step 3).</summary>
        public string? Spec { get; set; }

        public DateTime? Start => Date is DateTime d && TimeSpan.TryParse(Time, out var t) ? d.Date + t : null;

        /// <summary>The query with some values replaced; null removes a value.</summary>
        public Dictionary<string, string?> With(params (string Key, object? Value)[] changes)
        {
            var map = new Dictionary<string, string?>
            {
                ["patientId"] = PatientId?.ToString(),
                ["type"] = Type,
                ["doctorId"] = DoctorId?.ToString(),
                ["date"] = Date?.ToString("yyyy-MM-dd"),
                ["time"] = Time,
                ["spec"] = Spec
            };
            foreach (var (k, v) in changes)
                map[k] = v switch { null => null, DateTime d => d.ToString("yyyy-MM-dd"), _ => v.ToString() };
            return map.Where(x => !string.IsNullOrEmpty(x.Value)).ToDictionary(x => x.Key, x => x.Value);
        }
    }

    /// <summary>Review &amp; confirm (step 5) form.</summary>
    public class BookingFormVM
    {
        public int PatientId { get; set; }
        public string Type { get; set; } = "opd";
        public int DoctorId { get; set; }
        public DateTime Start { get; set; }
        public bool RemindHourBefore { get; set; }
        public bool RemindDayBefore { get; set; }
        public bool SendSms { get; set; }
        public string? Note { get; set; }
        /// <summary>"portal" when the patient books from the portal.</summary>
        public string Source { get; set; } = "desk";
    }

    public class BookingPatientVM
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string MrNumber { get; set; } = string.Empty;
        public string Cnic { get; set; } = string.Empty;
        public string? Phone { get; set; }
        /// <summary>"Here today", "Last visit 18 Oct", "New patient".</summary>
        public string Last { get; set; } = string.Empty;
    }

    public class BookingTypeVM
    {
        public string Key { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string Short { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Icon { get; set; } = string.Empty;
        /// <summary>"PKR 1,500 – 3,000".</summary>
        public string FeeRange { get; set; } = string.Empty;
        public int Shortcut { get; set; }
    }

    public class BookingDoctorVM
    {
        public DoctorCardVM Card { get; set; } = new();
        public decimal? Fee { get; set; }
        /// <summary>"Next: today 4:00 PM", "On call now", "No emergency cover", "On leave".</summary>
        public string Next { get; set; } = string.Empty;
        public bool Disabled { get; set; }
    }

    public class BookingVM
    {
        public BookingQueryVM Query { get; set; } = new();
        public int Step { get; set; } = 1;
        /// <summary>Furthest step the current choices allow.</summary>
        public int MaxReach { get; set; } = 1;

        public BookingPatientVM? Patient { get; set; }
        public BookingTypeVM? Type { get; set; }
        public BookingDoctorVM? Doctor { get; set; }
        public DateTime? Start { get; set; }
        public DateTime? End { get; set; }
        public decimal? Fee { get; set; }

        // Step 1
        public List<BookingPatientVM> Patients { get; set; } = [];
        // Step 2
        public List<BookingTypeVM> Types { get; set; } = [];
        // Step 3
        public List<string> Specs { get; set; } = [];
        public List<BookingDoctorVM> Doctors { get; set; } = [];
        // Step 4
        public List<DateTabVM> Dates { get; set; } = [];
        public DateTime Date { get; set; }
        public List<SlotPeriodVM> Periods { get; set; } = [];
        // Step 5 conflict variant
        public bool Conflict { get; set; }
        public List<DateTime> Alternatives { get; set; } = [];
        public string? Error { get; set; }
    }
}
