using System.IO.Compression;
using System.Xml.Linq;
using ScanTalon.Application.Documents.Text;
using ScanTalon.Infrastructure.Text;

namespace ScanTalon.Tests.Infrastructure;

/// <summary>The Word document: a valid package, the text in its paragraphs, headings and page breaks.</summary>
public class DocxWriterTests
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    [Fact]
    public async Task Writes_a_package_with_paragraphs_headings_and_a_break_between_pages()
    {
        var path = Path.Combine(Path.GetTempPath(), $"scantalon-{Guid.NewGuid():N}.docx");
        try
        {
            IReadOnlyList<IReadOnlyList<TextParagraph>> pages =
            [
                [new TextParagraph("Report & summary", true), new TextParagraph("Body <text>.", false)],
                [new TextParagraph("Second page.", false)],
            ];
            await new DocxWriter().WriteAsync(path, pages, "Q4 \"report\"", CancellationToken.None);

            using var zip = ZipFile.OpenRead(path);
            Assert.Equal(
                ["[Content_Types].xml", "_rels/.rels", "docProps/core.xml", "word/_rels/document.xml.rels", "word/document.xml", "word/styles.xml"],
                zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
            foreach (var entry in zip.Entries) using (var stream = entry.Open()) XDocument.Load(stream); // every part is well-formed XML

            XDocument document;
            using (var stream = zip.GetEntry("word/document.xml")!.Open()) document = XDocument.Load(stream);
            var paragraphs = document.Descendants(W + "p").ToList();
            Assert.Equal(["Report & summary", "Body <text>.", "", "Second page."],
                paragraphs.Select(p => string.Concat(p.Descendants(W + "t").Select(t => t.Value))));
            Assert.Equal("Heading1", paragraphs[0].Descendants(W + "pStyle").Single().Attribute(W + "val")!.Value);
            Assert.Equal("page", paragraphs[2].Descendants(W + "br").Single().Attribute(W + "type")!.Value);

            using (var stream = zip.GetEntry("docProps/core.xml")!.Open())
                Assert.Contains("Q4 \"report\"", XDocument.Load(stream).Root!.Value, StringComparison.Ordinal);
            Assert.False(File.Exists(path + ".writing"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Characters_XML_does_not_allow_are_left_out() =>
        Assert.Equal("ab&amp;c", DocxWriter.Escape("a\u0001b&c"));
}
