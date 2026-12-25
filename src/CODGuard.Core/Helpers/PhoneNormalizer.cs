namespace CODGuard.Core.Helpers;

/// <summary>
/// R10: normalizes Pakistani mobile numbers to 03XXXXXXXXX.
/// Accepts +92, 92, 0092 prefixes, a leading 0 or none, spaces, dashes, dots and brackets.
/// </summary>
public static class PhoneNormalizer
{
    /// <returns>The normalized number, or null if it is not a valid Pakistani mobile number.</returns>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var trimmed = input.Trim();
        var hasPlus = trimmed.StartsWith('+');

        // Keep digits only; reject any letters or other symbols.
        var digits = new System.Text.StringBuilder(trimmed.Length);
        foreach (var ch in trimmed)
        {
            if (char.IsAsciiDigit(ch))
            {
                digits.Append(ch);
            }
            else if (ch is not (' ' or '-' or '.' or '(' or ')' or '+'))
            {
                return null;
            }
        }

        var d = digits.ToString();

        // Strip the country code in all its forms: +92 / 0092 / 92.
        if (d.StartsWith("0092"))
        {
            d = d[4..];
        }
        else if (d.StartsWith("92") && (hasPlus || d.Length == 12))
        {
            d = d[2..];
        }

        // Now expect 3XXXXXXXXX (10 digits) or 03XXXXXXXXX (11 digits).
        if (d.Length == 10 && d[0] == '3')
        {
            d = "0" + d;
        }

        return d.Length == 11 && d.StartsWith("03") ? d : null;
    }

    /// <summary>Masks a normalized number for riders and the dispute page: 03001234567 → 03XX-XXX4567.</summary>
    public static string Mask(string? normalized)
    {
        if (string.IsNullOrEmpty(normalized) || normalized.Length != 11)
        {
            return "03XX-XXXXXXX";
        }

        return $"03XX-XXX{normalized[7..]}";
    }
}
