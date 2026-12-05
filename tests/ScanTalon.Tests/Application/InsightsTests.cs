using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Insights;

namespace ScanTalon.Tests.Application;

/// <summary>
/// The numbers read from an invoice (sum, due date, KID, account, invoice and organisation number), and
/// the check digits that keep phone and customer numbers from being taken for them.
/// </summary>
public class InsightsTests
{
    private static readonly DateOnly Today = new(2026, 12, 5);

    /// <summary>A page with one line of text per entry, 80 px apart, words split on spaces.</summary>
    private static RecognizedText Lines(params string[] lines)
    {
        var words = new List<RecognizedWord>();
        for (var i = 0; i < lines.Length; i++)
        {
            var x = 100.0;
            var height = i == 0 ? 60 : 20; // the first line is the big sender name
            foreach (var word in lines[i].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                words.Add(new RecognizedWord(word, x, 100 + i * 80, word.Length * height * 0.5, height));
                x += word.Length * height * 0.5 + 10;
            }
        }
        return new RecognizedText(1240, 1754, words);
    }

    private static DocumentInsights Read(params string[] lines) => DocumentInsights.Read([Lines(lines)], Today);

    [Fact]
    public void An_invoice_gives_every_number_needed_to_pay_it()
    {
        var insights = Read(
            "Example Company AS",
            "Org.nr 987 654 325 MVA",
            "Faktura",
            "Fakturanr: 2026-0417",
            "Fakturadato: 01.12.2026",
            "Forfallsdato: 15.12.2026",
            "Sum eks. mva 10 000,00",
            "Til betaling: kr 12 500,00",
            "Kontonummer 1234.56.78903",
            "KID 1234567890128");

        Assert.Equal("Faktura", insights.Kind);
        Assert.Equal("Example Company AS", insights.Sender);
        Assert.Equal(new DateOnly(2026, 12, 1), insights.Date);
        Assert.Equal(new DateOnly(2026, 12, 15), insights.DueDate);
        Assert.Equal(12500.00m, insights.Amount);
        Assert.Equal("1234.56.78903", insights.Account);
        Assert.Equal("1234567890128", insights.Kid);
        Assert.Equal("2026-0417", insights.InvoiceNumber);
        Assert.Equal("987 654 325", insights.OrganisationNumber);
        Assert.True(insights.HasPaymentDetails);
    }

    [Fact]
    public void A_value_under_its_label_is_found_too()
    {
        var insights = Read("Example Company AS", "Beløp å betale", "1 499,50", "KID-nr", "0000 1234 5674");

        Assert.Equal(1499.50m, insights.Amount);
        Assert.Equal("000012345674", insights.Kid);
    }

    [Fact]
    public void On_a_receipt_the_total_is_the_largest_labelled_sum()
    {
        var insights = Read("Example Shop", "Kvittering", "Sum varer 120,00", "Total 149,90", "Kort 149,90");

        Assert.Equal("Kvittering", insights.Kind);
        Assert.Equal(149.90m, insights.Amount);
    }

    [Theory]
    [InlineData("Amount due: 1,234.56", 1234.56)]
    [InlineData("Til betaling 450,-", 450)]
    [InlineData("Å betale NOK 99", 99)]
    [InlineData("Til betaling: 12.500,00 kr", 12500)]
    public void Amounts_are_read_in_the_usual_ways_of_writing_them(string line, double expected) =>
        Assert.Equal((decimal)expected, Read("Example Company AS", line).Amount);

    [Fact]
    public void A_date_on_the_sum_line_is_not_read_as_an_amount() =>
        Assert.Equal(300m, Read("Example Company AS", "Til betaling innen 15.12.2026: kr 300,00").Amount);

    [Fact]
    public void Numbers_that_fail_their_check_digits_are_not_offered()
    {
        var insights = Read("Example Company AS", "Kontonummer 1234.56.78901", "KID 1234567890123", "Telefon 22 33 44 55", "Org.nr 987 654 322");

        Assert.Null(insights.Account);
        Assert.Null(insights.Kid);
        Assert.Null(insights.OrganisationNumber);
        Assert.False(insights.HasPaymentDetails);
    }

    [Theory]
    [InlineData("1234567890128", true)]   // MOD10
    [InlineData("12345678903", true)]     // MOD11
    [InlineData("1234567890123", false)]
    public void Kid_check_digits(string kid, bool valid) => Assert.Equal(valid, NumberChecks.IsKid(kid));

    [Fact]
    public void An_unreadable_document_gives_nothing() =>
        Assert.Same(DocumentInsights.None, DocumentInsights.Read([null], Today));
}
