namespace Core.Domain.ValueObjects
{
    /// <summary>
    /// ENCAPSULATION — a Pakistani CNIC number. The digits live in a private field that can only be set through
    /// <see cref="TryParse"/> / <see cref="Parse"/>, which validate the format, so an invalid CNIC can never exist.
    /// Accepts "3520212345671", "35202-1234567-1" or "35202 1234567 1"; always prints as 12345-1234567-1.
    /// </summary>
    public sealed class Cnic : IEquatable<Cnic>
    {
        public const int Length = 13;
        public const string FormatHint = "CNIC must have 13 digits, e.g. 35202-1234567-1.";

        private readonly string _digits;

        private Cnic(string digits) => _digits = digits;

        /// <summary>The 13 digits without separators.</summary>
        public string Digits => _digits;

        public static bool TryParse(string? value, out Cnic? cnic)
        {
            cnic = null;
            if (string.IsNullOrWhiteSpace(value)) return false;
            var digits = new System.Text.StringBuilder(Length);
            foreach (var c in value.Trim())
            {
                if (char.IsAsciiDigit(c)) digits.Append(c);
                else if (c is not ('-' or ' ')) return false;          // letters and other symbols are not allowed
            }
            if (digits.Length != Length) return false;
            cnic = new Cnic(digits.ToString());
            return true;
        }

        /// <exception cref="FormatException">The value is not a 13-digit CNIC.</exception>
        public static Cnic Parse(string? value) =>
            TryParse(value, out var cnic) ? cnic! : throw new FormatException(FormatHint);

        public static bool IsValid(string? value) => TryParse(value, out _);

        /// <summary>12345-1234567-1</summary>
        public override string ToString() => $"{_digits[..5]}-{_digits[5..12]}-{_digits[12]}";

        public bool Equals(Cnic? other) => other is not null && other._digits == _digits;
        public override bool Equals(object? obj) => Equals(obj as Cnic);
        public override int GetHashCode() => _digits.GetHashCode();
    }
}
