using System.Globalization;
using System.Text.RegularExpressions;

namespace Core.Utils
{
    /// <summary>
    /// Formatting and normalisation helpers shared by services and views
    /// (CNIC, Pakistani mobile numbers, money, initials, ages, dates).
    /// </summary>
    public static partial class Fmt
    {
        public static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

        [GeneratedRegex(@"\D")]
        private static partial Regex NonDigit();

        public static string Digits(string? value) => string.IsNullOrEmpty(value) ? string.Empty : NonDigit().Replace(value, string.Empty);

        /// <summary>Formats 13 digits as 12345-1234567-1. Returns the input trimmed when it isn't 13 digits.</summary>
        public static string Cnic(string? value) =>
            Core.Domain.ValueObjects.Cnic.TryParse(value, out var cnic) ? cnic!.ToString() : (value ?? string.Empty).Trim();

        /// <summary>Validated by the encapsulated <see cref="Core.Domain.ValueObjects.Cnic"/> class.</summary>
        public static bool IsCnic(string? value) => Core.Domain.ValueObjects.Cnic.IsValid(value);

        /// <summary>
        /// Normalises 03001234567, 3001234567, 923001234567 or +92 300 1234567 to "+92 300 1234567".
        /// Returns the input trimmed when it isn't a Pakistani mobile number.
        /// </summary>
        public static string Phone(string? value) =>
            Core.Domain.ValueObjects.PhoneNumber.TryParse(value, out var phone) ? phone!.ToString() : (value ?? string.Empty).Trim();

        /// <summary>Digits with the 92 country code: "03001234567" → "923001234567".</summary>
        public static string PhoneDigits(string? value)
        {
            var d = Digits(value);
            if (d.StartsWith('0')) d = "92" + d[1..];
            else if (d.StartsWith('3')) d = "92" + d;
            return d;
        }

        /// <summary>Validated by the encapsulated <see cref="Core.Domain.ValueObjects.PhoneNumber"/> class.</summary>
        public static bool IsMobile(string? value) => Core.Domain.ValueObjects.PhoneNumber.IsValid(value);

        public static string Money(decimal amount) => "PKR " + amount.ToString("#,0", Culture);

        public static string Number(int value) => value.ToString("#,0", Culture);

        public static string Initials(string? name)
        {
            var parts = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)
                                              .Where(p => !p.EndsWith('.'))
                                              .ToArray();
            return parts.Length switch
            {
                0 => "?",
                1 => parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant(),
                _ => $"{parts[0][0]}{parts[1][0]}".ToUpperInvariant()
            };
        }

        private static readonly string[] AvatarColours = ["teal", "blue", "amber", "violet", "rose", "green"];

        /// <summary>Stable avatar colour class for a record id (the design rotates six colours).</summary>
        public static string Avatar(int id) => "ms-avatar--" + AvatarColours[Math.Abs(id) % AvatarColours.Length];

        public static int? Age(DateTime? dob, DateTime? today = null)
        {
            if (dob is null) return null;
            var now = (today ?? DateTime.Today).Date;
            var age = now.Year - dob.Value.Year;
            if (dob.Value.Date > now.AddYears(-age)) age--;
            return Math.Max(age, 0);
        }

        public static string SexLabel(string? sex) => sex switch { "F" => "Female", "M" => "Male", "O" => "Other", _ => "—" };

        /// <summary>7 Dec 2026</summary>
        public static string Date(DateTime? value) => value?.ToString("d MMM yyyy", Culture) ?? "—";

        /// <summary>4:30 PM</summary>
        public static string Time(DateTime value) => value.ToString("h:mm tt", Culture);

        public static string Time(TimeSpan value) => DateTime.Today.Add(value).ToString("h:mm tt", Culture);

        /// <summary>"Today 4:30 PM", "Tomorrow 9:00 AM" or "10 Dec 11:00 AM".</summary>
        public static string When(DateTime value, DateTime? today = null, bool dot = false)
        {
            var t = (today ?? DateTime.Today).Date;
            var day = value.Date == t ? "Today"
                    : value.Date == t.AddDays(1) ? "Tomorrow"
                    : value.Date == t.AddDays(-1) ? "Yesterday"
                    : value.ToString(value.Year == t.Year ? "d MMM" : "d MMM yyyy", Culture);
            return dot ? $"{day} · {Time(value)}" : $"{day} {Time(value)}";
        }

        /// <summary>"5 min ago", "2 h ago", "Yesterday", "3 Dec".</summary>
        public static string Ago(DateTime value, DateTime? now = null)
        {
            var n = now ?? DateTime.Now;
            var span = n - value;
            if (span.TotalMinutes < 1) return "Just now";
            if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} min ago";
            if (span.TotalHours < 24 && value.Date == n.Date) return $"{(int)span.TotalHours} h ago";
            if (value.Date == n.Date.AddDays(-1)) return "Yesterday";
            return value.ToString("d MMM", Culture);
        }

        private static readonly string[] Ones =
        [
            "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
            "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"
        ];
        private static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

        private static string Below1000(long n)
        {
            var parts = new List<string>();
            if (n >= 100) { parts.Add(Ones[n / 100] + " hundred"); n %= 100; }
            if (n >= 20) { parts.Add(n % 10 == 0 ? Tens[n / 10] : $"{Tens[n / 10]}-{Ones[n % 10]}"); }
            else if (n > 0) parts.Add(Ones[n]);
            return string.Join(" ", parts);
        }

        /// <summary>
        /// Invoice amount in words, South Asian grouping (thousand, lakh, crore):
        /// 4500 → "Four thousand five hundred rupees only."
        /// </summary>
        public static string RupeesInWords(decimal amount)
        {
            var n = (long)Math.Round(Math.Abs(amount), MidpointRounding.AwayFromZero);
            string words;
            if (n == 0) words = "zero";
            else
            {
                var parts = new List<string>();
                foreach (var (size, name) in new[] { (10_000_000L, "crore"), (100_000L, "lakh"), (1_000L, "thousand") })
                {
                    if (n >= size)
                    {
                        var count = n / size;
                        parts.Add((count >= 1000 ? RupeesInWords(count).Replace(" rupees only.", "", StringComparison.Ordinal).ToLowerInvariant() : Below1000(count)) + " " + name);
                        n %= size;
                    }
                }
                if (n > 0) parts.Add(Below1000(n));
                words = string.Join(" ", parts);
            }
            return char.ToUpperInvariant(words[0]) + words[1..] + " rupees only.";
        }

        /// <summary>Splits a comma-separated list ("Penicillin, Sulfa") into trimmed items.</summary>
        public static IReadOnlyList<string> List(string? csv) =>
            (csv ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
