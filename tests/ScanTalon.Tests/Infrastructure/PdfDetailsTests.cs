using ScanTalon.Application.Abstractions;
using ScanTalon.Domain.Documents;
using ScanTalon.Infrastructure.Pdf;
using PdfSharp.Pdf.IO;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>The PDF's title, author and password: written into the file, and the password really needed to open it.</summary>
public sealed class PdfDetailsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("scantalon-details-").FullName;

    private static ExportPage Page() => new(new ScannedPage(Guid.NewGuid(), ImagingTests.Page("text.jpg"), 150), null);

    [Fact]
    public async Task Title_and_author_are_written_and_the_password_is_needed_to_open_the_file()
    {
        var path = Path.Combine(_folder, "secret.pdf");
        var details = new PdfDetails("Contract", "Ola Nordmann", "s3cret");
        await new PdfSharpExporter().ExportAsync([Page()], path, new PdfExportOptions(Details: details), CancellationToken.None);

        Assert.ThrowsAny<Exception>(() => PdfReader.Open(path, PdfDocumentOpenMode.Import).Dispose());
        using var pdf = PdfReader.Open(path, "s3cret", PdfDocumentOpenMode.Import);
        Assert.Equal("Contract", pdf.Info.Title);
        Assert.Equal("Ola Nordmann", pdf.Info.Author);
        Assert.Equal(1, pdf.PageCount);
    }

    [Fact]
    public async Task Pdf_a_stays_readable_without_a_password()
    {
        var path = Path.Combine(_folder, "archive.pdf");
        await new PdfSharpExporter().ExportAsync([Page()], path, new PdfExportOptions(PdfA: true, Details: new PdfDetails(Password: "x")), CancellationToken.None);

        using var pdf = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        Assert.Equal("archive", pdf.Info.Title);
    }

    [Fact]
    public async Task The_facts_read_from_the_document_are_written_as_subject_tags_and_properties()
    {
        var path = Path.Combine(_folder, "invoice.pdf");
        var details = new PdfDetails(Subject: "Faktura from Example AS", Keywords: "Faktura; Example AS",
            Properties: new Dictionary<string, string> { ["Sender"] = "Example AS", ["Amount"] = "12500.00" });
        await new PdfSharpExporter().ExportAsync([Page()], path, new PdfExportOptions(Details: details), CancellationToken.None);

        using var pdf = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        Assert.Equal("Faktura from Example AS", pdf.Info.Subject);
        Assert.Equal("Faktura; Example AS", pdf.Info.Keywords);
        Assert.Equal("Example AS", pdf.Info.Elements.GetString("/Sender"));
        Assert.Equal("12500.00", pdf.Info.Elements.GetString("/Amount"));
    }

    [Fact]
    public async Task Pdf_a_keeps_subject_and_tags_in_its_metadata_but_no_properties_of_its_own()
    {
        var path = Path.Combine(_folder, "archive-facts.pdf");
        var details = new PdfDetails(Subject: "Faktura from Example AS", Keywords: "Faktura; Example AS",
            Properties: new Dictionary<string, string> { ["Sender"] = "Example AS" });
        await new PdfSharpExporter().ExportAsync([Page()], path, new PdfExportOptions(PdfA: true, Details: details), CancellationToken.None);

        using (var pdf = PdfReader.Open(path, PdfDocumentOpenMode.Import))
        {
            Assert.Equal("Faktura from Example AS", pdf.Info.Subject);
            Assert.False(pdf.Info.Elements.ContainsKey("/Sender"));
        }
        // PDF/A asks the XMP metadata to say the same as the document information.
        var raw = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path));
        Assert.Contains("Faktura from Example AS", raw[raw.IndexOf("<x:xmpmeta", StringComparison.Ordinal)..]);
        Assert.Contains("Faktura; Example AS", raw[raw.IndexOf("<x:xmpmeta", StringComparison.Ordinal)..]);
    }

    [Fact]
    public void The_password_never_shows_in_text()
    {
        Assert.DoesNotContain("s3cret", new PdfDetails("T", "A", "s3cret").ToString());
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
