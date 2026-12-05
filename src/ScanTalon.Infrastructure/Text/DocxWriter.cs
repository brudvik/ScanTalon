using System.IO.Compression;
using System.Security;
using System.Text;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Text;

namespace ScanTalon.Infrastructure.Text;

/// <summary>
/// Writes a Word document (Office Open XML, .docx) from paragraphs: plain paragraphs, headings and page
/// breaks, which is all recognised text needs.
/// </summary>
/// <remarks>
/// <para>
/// A .docx is a zip of a few XML parts. Writing the handful that are needed directly keeps ScanTalon free of
/// a large dependency for this one feature: the content types, the package relationships, the document, its
/// styles and its properties. Word, LibreOffice, Google Docs and Pages open it.
/// </para>
/// <para>
/// The text uses the built-in styles "Normal" and "Heading 1", so the user can restyle the whole document in
/// one place, and the headings appear in the navigation pane. The file is written to a temporary name next
/// to the target first and then moved over it, so a failed write never leaves half a document behind.
/// </para>
/// </remarks>
internal sealed class DocxWriter : IWordExporter
{
    private const string Main = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    /// <inheritdoc />
    public async Task WriteAsync(string path, IReadOnlyList<IReadOnlyList<TextParagraph>> pages, string? title, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var temporary = path + ".writing";
        try
        {
            await using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                Add(zip, "[Content_Types].xml", ContentTypes);
                Add(zip, "_rels/.rels", PackageRelationships);
                Add(zip, "word/_rels/document.xml.rels", DocumentRelationships);
                Add(zip, "word/styles.xml", Styles);
                Add(zip, "docProps/core.xml", Core(title));
                Add(zip, "word/document.xml", Document(pages));
            }
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            File.Delete(temporary);
            throw;
        }
    }

    /// <summary>The body: the paragraphs of each page, with a page break before every page but the first.</summary>
    internal static string Document(IReadOnlyList<IReadOnlyList<TextParagraph>> pages)
    {
        var body = new StringBuilder();
        for (var i = 0; i < pages.Count; i++)
        {
            if (i > 0) body.Append("<w:p><w:r><w:br w:type=\"page\"/></w:r></w:p>");
            foreach (var paragraph in pages[i])
            {
                body.Append("<w:p>");
                if (paragraph.IsHeading) body.Append("<w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr>");
                body.Append("<w:r><w:t xml:space=\"preserve\">").Append(Escape(paragraph.Text)).Append("</w:t></w:r></w:p>");
            }
        }
        return $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="{Main}"><w:body>{body}<w:sectPr><w:pgSz w:w="11906" w:h="16838"/><w:pgMar w:top="1417" w:right="1417" w:bottom="1417" w:left="1417" w:header="708" w:footer="708" w:gutter="0"/></w:sectPr></w:body></w:document>""";
    }

    /// <summary>Text made safe for XML; characters XML 1.0 does not allow (control codes from a bad recognition) are left out.</summary>
    internal static string Escape(string text)
    {
        var clean = new string(text.Where(c => c is '\t' or '\n' or '\r' || c >= ' ' && c != '￾' && c != '￿').ToArray());
        return SecurityElement.Escape(clean) ?? "";
    }

    private static string Core(string? title) =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:dcterms="http://purl.org/dc/terms/" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"><dc:title>{Escape(title ?? "")}</dc:title><dc:creator>ScanTalon</dc:creator><dcterms:created xsi:type="dcterms:W3CDTF">{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ}</dcterms:created></cp:coreProperties>""";

    private static void Add(ZipArchive zip, string name, string content)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private const string ContentTypes = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/><Override PartName="/word/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml"/><Override PartName="/docProps/core.xml" ContentType="application/vnd.openxmlformats-package.core-properties+xml"/></Types>""";

    private const string PackageRelationships = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties" Target="docProps/core.xml"/></Relationships>""";

    private const string DocumentRelationships = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""";

    private const string Styles = $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:styles xmlns:w="{Main}"><w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii="Calibri" w:hAnsi="Calibri" w:cs="Calibri" w:eastAsia="Calibri"/><w:sz w:val="22"/><w:szCs w:val="22"/></w:rPr></w:rPrDefault><w:pPrDefault><w:pPr><w:spacing w:after="160" w:line="259" w:lineRule="auto"/></w:pPr></w:pPrDefault></w:docDefaults><w:style w:type="paragraph" w:default="1" w:styleId="Normal"><w:name w:val="Normal"/><w:qFormat/></w:style><w:style w:type="paragraph" w:styleId="Heading1"><w:name w:val="heading 1"/><w:basedOn w:val="Normal"/><w:next w:val="Normal"/><w:uiPriority w:val="9"/><w:qFormat/><w:pPr><w:keepNext/><w:spacing w:before="240" w:after="120"/><w:outlineLvl w:val="0"/></w:pPr><w:rPr><w:b/><w:sz w:val="32"/><w:szCs w:val="32"/></w:rPr></w:style></w:styles>""";
}
