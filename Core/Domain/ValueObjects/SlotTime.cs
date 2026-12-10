using Core.Data.Entities;

namespace Core.Domain.ValueObjects
{
    /// <summary>
    /// ENCAPSULATION — one bookable appointment slot. The start and length are private fields set only through
    /// <see cref="TryCreate"/>, which enforces the clinic's rules: an open day (Monday–Saturday), an open hour
    /// (9 AM–1 PM, 3–8 PM), a length that divides the hour (10, 12, 15, 20, 30 or 60 minutes), a start on a slot
    /// boundary (e.g. :00 / :20 / :40 for 20-minute slots) and an end inside the same hour.
    /// </summary>
    public sealed class SlotTime : IEquatable<SlotTime>
    {
        private readonly DateTime _start;
        private readonly int _minutes;

        private SlotTime(DateTime start, int minutes)
        {
            _start = start;
            _minutes = minutes;
        }

        public DateTime Start => _start;
        public DateTime End => _start.AddMinutes(_minutes);
        public int Minutes => _minutes;

        public static bool TryCreate(DateTime start, int minutes, out SlotTime? slot, out string? error)
        {
            slot = null;
            error = Validate(start, minutes);
            if (error != null) return false;
            slot = new SlotTime(start, minutes);
            return true;
        }

        /// <exception cref="ArgumentException">The time is not a valid slot.</exception>
        public static SlotTime Create(DateTime start, int minutes) =>
            TryCreate(start, minutes, out var slot, out var error) ? slot! : throw new ArgumentException(error);

        private static string? Validate(DateTime start, int minutes)
        {
            if (minutes < 10 || minutes > 60 || 60 % minutes != 0)
                return "A slot must be 10, 12, 15, 20, 30 or 60 minutes long.";
            if (start.Second != 0 || start.Millisecond != 0)
                return "A slot starts on a whole minute.";
            if (!ClinicHours.IsOpenDay(start))
                return "The clinic is closed on Sunday.";
            if (!ClinicHours.Hours.Contains(start.Hour))
                return $"{start:h:mm tt} is outside clinic hours (9 AM–1 PM and 3–8 PM).";
            if (start.Minute % minutes != 0)
                return $"{start:h:mm tt} is not on a {minutes}-minute slot boundary.";
            return null;   // start + minutes always ends within the same hour because minutes divides 60
        }

        public bool Overlaps(DateTime start, DateTime end) => _start < end && End > start;
        public bool Overlaps(SlotTime other) => Overlaps(other.Start, other.End);

        public override string ToString() => $"{_start:ddd d MMM, h:mm tt} ({_minutes} min)";

        public bool Equals(SlotTime? other) => other is not null && other._start == _start && other._minutes == _minutes;
        public override bool Equals(object? obj) => Equals(obj as SlotTime);
        public override int GetHashCode() => HashCode.Combine(_start, _minutes);
    }
}
