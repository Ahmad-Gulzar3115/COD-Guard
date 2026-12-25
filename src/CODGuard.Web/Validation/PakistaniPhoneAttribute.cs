using System.ComponentModel.DataAnnotations;
using CODGuard.Core.Helpers;

namespace CODGuard.Web.Validation;

/// <summary>R10: valid only if the value normalizes to 03XXXXXXXXX.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class PakistaniPhoneAttribute : ValidationAttribute
{
    public PakistaniPhoneAttribute()
        : base("Enter a valid Pakistani mobile number, e.g. 0300 1234567 or +92 300 1234567.")
    {
    }

    public override bool IsValid(object? value) =>
        value is null || (value is string s && (s.Length == 0 || PhoneNormalizer.Normalize(s) is not null));
}
