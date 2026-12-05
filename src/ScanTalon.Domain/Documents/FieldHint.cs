namespace ScanTalon.Domain.Documents;

/// <summary>A number read from a document that the user can check and correct.</summary>
public enum InsightField
{
    /// <summary>The sum to pay.</summary>
    Amount,

    /// <summary>When it must be paid.</summary>
    DueDate,

    /// <summary>The account to pay to.</summary>
    Account,

    /// <summary>The payment reference (KID).</summary>
    Kid,

    /// <summary>The invoice number.</summary>
    InvoiceNumber,

    /// <summary>The document's date.</summary>
    Date,

    /// <summary>The sender's organisation number.</summary>
    OrganisationNumber
}

/// <summary>
/// Where one sender writes one of the numbers: the label next to (or above) the value on that sender's
/// documents, learned when the user corrected a value ScanTalon read wrongly or did not find.
/// </summary>
/// <remarks>
/// Senders use their own words ("Betales senest", "Deres ref"), which the general labels miss or
/// confuse with another number. A label learned from one document of a sender is tried first on the next
/// one from the same sender, so the user corrects each sender's layout once.
/// </remarks>
/// <param name="Sender">The sender as read from the documents, compared ignoring case.</param>
/// <param name="Field">The number the label belongs to.</param>
/// <param name="Label">The label's text in lower case, e.g. "betales senest".</param>
public sealed record FieldHint(string Sender, InsightField Field, string Label)
{
    /// <summary>The hints for <paramref name="sender"/>, or none when the sender is unknown.</summary>
    public static IReadOnlyList<FieldHint> For(IEnumerable<FieldHint> hints, string? sender) =>
        sender is null ? [] : hints.Where(h => string.Equals(h.Sender.Trim(), sender.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();

    /// <summary>Adds <paramref name="hint"/>, replacing an earlier one for the same sender and field.</summary>
    /// <param name="hints">The hints kept so far; changed in place.</param>
    /// <param name="hint">The new hint.</param>
    public static void Remember(List<FieldHint> hints, FieldHint hint)
    {
        hints.RemoveAll(h => h.Field == hint.Field && string.Equals(h.Sender.Trim(), hint.Sender.Trim(), StringComparison.CurrentCultureIgnoreCase));
        hints.Add(hint);
    }
}
