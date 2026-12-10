namespace Core.Domain.ValueObjects
{
    /// <summary>
    /// ENCAPSULATION — a Pakistani mobile number. The private field holds the digits with the 92 country code
    /// ("923001234567") and is only set after validation, so every PhoneNumber is a real mobile number.
    /// Accepts 03001234567, 3001234567, 923001234567 or +92 300 1234567; prints as "+92 300 1234567".
    /// </summary>
    public sealed class PhoneNumber : IEquatable<PhoneNumber>
    {
        public const string FormatHint = "Use a Pakistani mobile number, e.g. 0300 1234567 or +92 300 1234567.";

        private readonly string _digits;

        private PhoneNumber(string digits) => _digits = digits;

        /// <summary>Digits with the country code, e.g. 923001234567.</summary>
        public string Digits => _digits;

        /// <summary>The local form, e.g. 03001234567.</summary>
        public string Local => "0" + _digits[2..];

        public static bool TryParse(string? value, out PhoneNumber? phone)
        {
            phone = null;
            if (string.IsNullOrWhiteSpace(value)) return false;
            var raw = new System.Text.StringBuilder();
            foreach (var c in value.Trim())
            {
                if (char.IsAsciiDigit(c)) raw.Append(c);
                else if (c is not (' ' or '-' or '+' or '(' or ')')) return false;
            }
            var d = raw.ToString();
            if (d.StartsWith('0')) d = "92" + d[1..];
            else if (d.StartsWith('3')) d = "92" + d;
            if (d.Length != 12 || !d.StartsWith("923")) return false;    // 92 + 3XX + 7 digits
            phone = new PhoneNumber(d);
            return true;
        }

        /// <exception cref="FormatException">The value is not a Pakistani mobile number.</exception>
        public static PhoneNumber Parse(string? value) =>
            TryParse(value, out var phone) ? phone! : throw new FormatException(FormatHint);

        public static bool IsValid(string? value) => TryParse(value, out _);

        /// <summary>+92 300 1234567</summary>
        public override string ToString() => $"+{_digits[..2]} {_digits[2..5]} {_digits[5..]}";

        public bool Equals(PhoneNumber? other) => other is not null && other._digits == _digits;
        public override bool Equals(object? obj) => Equals(obj as PhoneNumber);
        public override int GetHashCode() => _digits.GetHashCode();
    }
}
