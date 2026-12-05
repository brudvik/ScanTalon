using System.Globalization;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Insights;
using ScanTalon.Application.Documents.Naming;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Tests.Application;

/// <summary>
/// Correcting the document details: values the user types are checked, the sender's own label is learned
/// from a correction, and the next document from that sender is read with it.
/// </summary>
public class CorrectionTests
{
    private static readonly DateOnly Today = new(2026, 12, 5);
    private static readonly CultureInfo Norwegian = CultureInfo.GetCultureInfo("nb-NO");

    /// <summary>A page with one line of text per entry, 80 px apart; the first line is the big sender name.</summary>
    private static RecognizedText Page(params string[] lines)
    {
        var words = new List<RecognizedWord>();
        for (var i = 0; i < lines.Length; i++)
        {
            var x = 100.0;
            var height = i == 0 ? 60 : 20;
            foreach (var word in lines[i].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                words.Add(new RecognizedWord(word, x, 100 + i * 80, word.Length * height * 0.5, height));
                x += word.Length * height * 0.5 + 10;
            }
        }
        return new RecognizedText(1240, 1754, words);
    }

    /// <summary>An invoice whose sender writes the due date and the sum with words no general rule knows.</summary>
    private static RecognizedText OddInvoice(string due, string sum) => Page(
        "Odd Power AS",
        "Faktura",
        "Fakturadato 01.12.2026",
        $"Betales senest {due}",
        $"Beløp å overføre {sum}",
        "Konto 1234.56.78903");

    [Fact]
    public void A_label_learned_from_one_invoice_reads_the_next_from_the_same_sender()
    {
        var first = OddInvoice("20.12.2026", "1 234,50");
        Assert.Null(DocumentInsights.Read([first], Today).DueDate); // the general labels miss it

        var label = FieldLearner.LabelFor(DocumentFacts.Lines(first), InsightField.DueDate, "2026-12-20");
        Assert.Equal("betales senest", label);

        var hints = new[] { new FieldHint("Odd Power AS", InsightField.DueDate, label!) };
        var next = DocumentInsights.Read([OddInvoice("10.01.2027", "999,00")], Today, hints);
        Assert.Equal(new DateOnly(2027, 1, 10), next.DueDate);

        // Another sender is not read with this sender's label.
        var other = Page("Other AS", "Faktura", "Betales senest 10.01.2027");
        Assert.Null(DocumentInsights.Read([other], Today, hints).DueDate);
    }

    [Fact]
    public void A_sum_label_leaves_out_the_currency()
    {
        var label = FieldLearner.LabelFor(DocumentFacts.Lines(Page("Odd Power AS", "Til overføring kr 1 234,50")), InsightField.Amount, "1234.50");
        Assert.Equal("til overføring", label);
    }

    [Fact]
    public void Nothing_is_learned_when_the_value_is_not_on_the_page()
    {
        Assert.Null(FieldLearner.LabelFor(DocumentFacts.Lines(OddInvoice("20.12.2026", "1 234,50")), InsightField.Kid, "1234567890128"));
    }

    [Theory]
    [InlineData(InsightField.Amount, "kr 12 500,50", "12500.50")]
    [InlineData(InsightField.Amount, "12500", "12500.00")]
    [InlineData(InsightField.DueDate, "15.12.2026", "2026-12-15")]
    [InlineData(InsightField.Account, "1234 56 78903", "1234.56.78903")]
    [InlineData(InsightField.Kid, "1234 5678 90128", "1234567890128")]
    [InlineData(InsightField.OrganisationNumber, "987654325", "987 654 325")]
    [InlineData(InsightField.InvoiceNumber, " 2026-0417 ", "2026-0417")]
    public void Typed_values_are_read_into_one_form(InsightField field, string typed, string expected)
    {
        Assert.True(InsightValues.TryParse(field, typed, Norwegian, out var value));
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData(InsightField.Account, "1234.56.78904")]
    [InlineData(InsightField.Kid, "1234567890127")]
    [InlineData(InsightField.OrganisationNumber, "987654321")]
    [InlineData(InsightField.Amount, "abc")]
    [InlineData(InsightField.DueDate, "32.12.2026")]
    public void A_wrong_digit_or_a_non_value_is_refused(InsightField field, string typed) =>
        Assert.False(InsightValues.TryParse(field, typed, Norwegian, out _));

    [Fact]
    public void An_empty_text_removes_the_value()
    {
        Assert.True(InsightValues.TryParse(InsightField.Kid, "  ", Norwegian, out var value));
        Assert.Null(value);
        Assert.Null(InsightValues.With(DocumentInsights.None with { Kid = "1234567890128" }, InsightField.Kid, value).Kid);
    }

    [Fact]
    public void A_newer_hint_for_the_same_sender_and_field_replaces_the_older()
    {
        var hints = new List<FieldHint> { new("Odd Power AS", InsightField.Amount, "old") };
        FieldHint.Remember(hints, new FieldHint("odd power as", InsightField.Amount, "new"));
        Assert.Equal("new", Assert.Single(hints).Label);
        Assert.Single(FieldHint.For(hints, "ODD POWER AS"));
    }

    [Fact]
    public void The_facts_become_subject_tags_and_properties_in_a_fixed_form()
    {
        var insights = DocumentInsights.None with
        {
            Kind = "Faktura", Sender = "Example AS", Amount = 12500.5m, DueDate = new DateOnly(2026, 12, 15), Kid = "1234567890128"
        };
        var details = InsightMetadata.Apply(new PdfDetails("My title"), insights, "Faktura from Example AS");

        Assert.Equal("My title", details.Title);
        Assert.Equal("Faktura from Example AS", details.Subject);
        Assert.Equal("Faktura; Example AS", details.Keywords);
        Assert.Equal("12500.50", details.Properties!["Amount"]);
        Assert.Equal("2026-12-15", details.Properties["DueDate"]);
        Assert.Equal("Example AS", details.Properties["Sender"]);
        Assert.False(details.Properties.ContainsKey("Account"));
    }
}
