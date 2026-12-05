using System.Globalization;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Application.Documents.Insights;

/// <summary>
/// The numbers of <see cref="DocumentInsights"/> one field at a time, as text in a fixed form, so a value
/// the user typed can be checked, compared with what was read, and put in place of it.
/// </summary>
/// <remarks>
/// The fixed form does not depend on the user's language: amounts as "12500.00", dates as "2026-12-15",
/// accounts as "1234.56.78903", organisation numbers as "987 654 321", KIDs as their digits.
/// </remarks>
public static class InsightValues
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>The value of <paramref name="field"/> in the fixed form, or null when it was not found.</summary>
    public static string? Get(DocumentInsights insights, InsightField field) => field switch
    {
        InsightField.Amount => insights.Amount?.ToString("0.00", Invariant),
        InsightField.DueDate => insights.DueDate?.ToString("yyyy-MM-dd", Invariant),
        InsightField.Date => insights.Date?.ToString("yyyy-MM-dd", Invariant),
        InsightField.Account => insights.Account,
        InsightField.Kid => insights.Kid,
        InsightField.InvoiceNumber => insights.InvoiceNumber,
        InsightField.OrganisationNumber => insights.OrganisationNumber,
        _ => null
    };

    /// <summary>The insights with <paramref name="field"/> set to <paramref name="value"/> (in the fixed form; null removes it).</summary>
    public static DocumentInsights With(DocumentInsights insights, InsightField field, string? value) => field switch
    {
        InsightField.Amount => insights with { Amount = value is null ? null : decimal.Parse(value, Invariant) },
        InsightField.DueDate => insights with { DueDate = value is null ? null : DateOnly.ParseExact(value, "yyyy-MM-dd", Invariant) },
        InsightField.Date => insights with { Date = value is null ? null : DateOnly.ParseExact(value, "yyyy-MM-dd", Invariant) },
        InsightField.Account => insights with { Account = value },
        InsightField.Kid => insights with { Kid = value },
        InsightField.InvoiceNumber => insights with { InvoiceNumber = value },
        InsightField.OrganisationNumber => insights with { OrganisationNumber = value },
        _ => insights
    };

    /// <summary>
    /// Reads a value the user typed ("12 500,00", "15.12.2026", "1234 56 78903") into the fixed form.
    /// Accounts, KIDs and organisation numbers must pass their check digits: a typing error is caught
    /// here rather than in the bank.
    /// </summary>
    /// <param name="field">What was typed.</param>
    /// <param name="text">The text; empty removes the value.</param>
    /// <param name="culture">The user's culture, for decimal commas and date order.</param>
    /// <param name="value">The value in the fixed form, or null for an empty text.</param>
    /// <returns>False when the text is not a valid value of the field.</returns>
    public static bool TryParse(InsightField field, string text, CultureInfo culture, out string? value)
    {
        value = null;
        var trimmed = text.Trim();
        if (trimmed.Length == 0) return true;
        var digits = new string(trimmed.Where(char.IsAsciiDigit).ToArray());
        switch (field)
        {
            case InsightField.Amount:
                var plain = trimmed.Replace("kr", "", StringComparison.OrdinalIgnoreCase).Replace("nok", "", StringComparison.OrdinalIgnoreCase)
                    .Replace(",-", "").Replace(" ", "").Replace(" ", "").Replace(" ", "");
                if (!decimal.TryParse(plain, NumberStyles.Number, culture, out var amount) || amount <= 0) return false;
                value = Math.Round(amount, 2).ToString("0.00", Invariant);
                return true;
            case InsightField.DueDate or InsightField.Date:
                if (!DateOnly.TryParse(trimmed, culture, out var date) && !DateOnly.TryParseExact(trimmed, "yyyy-MM-dd", Invariant, DateTimeStyles.None, out date))
                    return false;
                value = date.ToString("yyyy-MM-dd", Invariant);
                return true;
            case InsightField.Account:
                if (!NumberChecks.IsAccount(digits)) return false;
                value = $"{digits[..4]}.{digits[4..6]}.{digits[6..]}";
                return true;
            case InsightField.Kid:
                var kid = trimmed.EndsWith('-') ? digits + "-" : digits;
                if (!NumberChecks.IsKid(kid)) return false;
                value = kid;
                return true;
            case InsightField.OrganisationNumber:
                if (!NumberChecks.IsOrganisationNumber(digits)) return false;
                value = $"{digits[..3]} {digits[3..6]} {digits[6..]}";
                return true;
            case InsightField.InvoiceNumber:
                if (trimmed.Length > 30) return false;
                value = trimmed;
                return true;
            default:
                return false;
        }
    }
}
