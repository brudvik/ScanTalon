namespace ScanTalon.Application.Documents.Insights;

/// <summary>
/// The check digits of the numbers found on Norwegian invoices: KID, bank account and organisation
/// number. A number that passes is almost certainly what it looks like, not a phone number or a customer
/// number that happens to have the same length, so the reader can trust it without a label.
/// </summary>
internal static class NumberChecks
{
    /// <summary>A KID (payment reference): 2–25 digits whose last is a MOD10 (Luhn) or MOD11 check digit, "-" standing for 10.</summary>
    public static bool IsKid(string kid) =>
        kid.Length is >= 2 and <= 25 && kid[..^1].All(char.IsAsciiDigit)
        && (char.IsAsciiDigit(kid[^1]) && Mod10(kid[..^1]) == kid[^1] - '0' || Mod11(kid[..^1], Weights2To7) == (kid[^1] == '-' ? 10 : kid[^1] - '0'));

    /// <summary>A Norwegian bank account: 11 digits, the last a MOD11 check digit of the first ten.</summary>
    public static bool IsAccount(string digits) =>
        digits.Length == 11 && digits.All(char.IsAsciiDigit) && Mod11(digits[..10], [5, 4, 3, 2, 7, 6, 5, 4, 3, 2]) == digits[10] - '0';

    /// <summary>A Norwegian organisation number: 9 digits starting with 8 or 9, the last a MOD11 check digit.</summary>
    public static bool IsOrganisationNumber(string digits) =>
        digits.Length == 9 && digits.All(char.IsAsciiDigit) && digits[0] is '8' or '9'
        && Mod11(digits[..8], [3, 2, 7, 6, 5, 4, 3, 2]) == digits[8] - '0';

    /// <summary>The weights 2, 3, …, 7, 2, 3, … from the right, as KID uses them.</summary>
    private static readonly int[] Weights2To7 = [];

    /// <summary>The Luhn check digit of <paramref name="digits"/>.</summary>
    private static int Mod10(string digits)
    {
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var d = digits[^(i + 1)] - '0';
            if (i % 2 == 0) d = d * 2 > 9 ? d * 2 - 9 : d * 2;
            sum += d;
        }
        return (10 - sum % 10) % 10;
    }

    /// <summary>
    /// The MOD11 check digit of <paramref name="digits"/> with <paramref name="weights"/> from the left, or
    /// 2, 3, …, 7 repeating from the right when the list is empty; 10 means "-", -1 that no digit fits.
    /// </summary>
    private static int Mod11(string digits, int[] weights)
    {
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var weight = weights.Length > 0 ? weights[i] : 2 + (digits.Length - 1 - i) % 6;
            sum += (digits[i] - '0') * weight;
        }
        var check = 11 - sum % 11;
        return check == 11 ? 0 : check;
    }
}
