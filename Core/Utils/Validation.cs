using System.ComponentModel.DataAnnotations;

namespace Core.Utils
{
    /// <summary>A CNIC: 13 digits, with or without dashes.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class CnicAttribute : ValidationAttribute
    {
        public CnicAttribute() : base("Use 12345-1234567-1 (13 digits).") { }

        public override bool IsValid(object? value) =>
            value is not string s || string.IsNullOrWhiteSpace(s) || Fmt.IsCnic(s);
    }

    /// <summary>A Pakistani mobile number: +92 3XX XXXXXXX, 03XX XXXXXXX or 3XXXXXXXXX.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class PkMobileAttribute : ValidationAttribute
    {
        public PkMobileAttribute() : base("Use +92 3XX XXXXXXX (10 digits after +92).") { }

        public override bool IsValid(object? value) =>
            value is not string s || string.IsNullOrWhiteSpace(s) || Fmt.IsMobile(s);
    }

    /// <summary>A date that is not in the future.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    public sealed class NotFutureAttribute : ValidationAttribute
    {
        public NotFutureAttribute() : base("Date can't be in the future.") { }

        public override bool IsValid(object? value) => value is not DateTime d || d.Date <= DateTime.Today;
    }
}
