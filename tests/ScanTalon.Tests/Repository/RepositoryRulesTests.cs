using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ScanTalon.Tests.Repository;

/// <summary>
/// Enforces the rules in CONTRIBUTING.md on the source tree itself, so they cannot quietly erode:
/// small files, documented code, and no user-facing text outside the resource files.
/// </summary>
public class RepositoryRulesTests
{
    /// <summary>The most lines a code file may have. Larger files are split by responsibility.</summary>
    public const int MaxLines = 300;

    /// <summary>File types the line limit applies to: code, markup, scripts and build files.</summary>
    private static readonly string[] LimitedExtensions = [".cs", ".xaml", ".ps1", ".csproj", ".props", ".targets", ".slnx"];

    [Fact]
    public void No_code_file_is_longer_than_the_limit()
    {
        var tooLong = RepositoryFiles.Under("")
            .Where(f => LimitedExtensions.Contains(Path.GetExtension(f)))
            .Select(f => (File: RepositoryFiles.Relative(f), Lines: File.ReadLines(f).Count()))
            .Where(f => f.Lines > MaxLines)
            .Select(f => $"{f.File}: {f.Lines} lines")
            .ToList();

        Assert.True(tooLong.Count == 0, $"Split these files (max {MaxLines} lines):\n" + string.Join("\n", tooLong));
    }

    [Fact]
    public void Every_type_and_non_private_member_in_src_is_documented()
    {
        var files = RepositoryFiles.Under("src").Where(f => f.EndsWith(".cs", StringComparison.Ordinal)).ToList();

        // A partial type needs its documentation in one part only (C# merges the parts), so first
        // collect the partial types that are documented somewhere.
        var documentedPartials = files
            .SelectMany(f => Parse(f).DescendantNodes().OfType<TypeDeclarationSyntax>())
            .Where(t => t.Modifiers.Any(SyntaxKind.PartialKeyword) && HasDocumentation(t))
            .Select(t => t.Identifier.Text)
            .ToHashSet();

        var missing = files
            .SelectMany(f => UndocumentedDeclarations(f, documentedPartials).Select(d => $"{RepositoryFiles.Relative(f)}:{d}"))
            .ToList();

        Assert.True(missing.Count == 0, "Add XML documentation (/// <summary>) to:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void Src_contains_no_Norwegian_text_outside_the_resource_files()
    {
        // User-facing text lives in Strings.resx / Strings.nb.resx; code, comments and markup are English.
        char[] norwegian = ['æ', 'ø', 'å', 'Æ', 'Ø', 'Å', '«', '»'];
        var offending = RepositoryFiles.Under("src")
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".xaml", StringComparison.Ordinal))
            .SelectMany(f => File.ReadLines(f)
                .Select((line, i) => (Line: line, Number: i + 1))
                .Where(l => l.Line.IndexOfAny(norwegian) >= 0)
                .Select(l => $"{RepositoryFiles.Relative(f)}:{l.Number}: {l.Line.Trim()}"))
            .ToList();

        Assert.True(offending.Count == 0, "Move this text to the resource files:\n" + string.Join("\n", offending));
    }

    /// <summary>Types, and members other than private ones and overrides (which inherit their documentation), without a doc comment.</summary>
    private static IEnumerable<string> UndocumentedDeclarations(string path, IReadOnlySet<string> documentedPartials)
    {
        foreach (var node in Parse(path).DescendantNodes())
        {
            var name = node switch
            {
                TypeDeclarationSyntax type when type.Modifiers.Any(SyntaxKind.PartialKeyword)
                    && documentedPartials.Contains(type.Identifier.Text) => null,
                BaseTypeDeclarationSyntax type => type.Identifier.Text,
                DelegateDeclarationSyntax d => d.Identifier.Text,
                EnumMemberDeclarationSyntax e => e.Identifier.Text,
                MemberDeclarationSyntax member when NeedsDocumentation(member) => MemberName(member),
                _ => null
            };
            if (name is not null && !HasDocumentation(node))
                yield return $"{node.GetLocation().GetLineSpan().StartLinePosition.Line + 1} {name}";
        }
    }

    private static SyntaxNode Parse(string path) => CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot();

    private static bool NeedsDocumentation(MemberDeclarationSyntax member)
    {
        if (member is not (MethodDeclarationSyntax or PropertyDeclarationSyntax or ConstructorDeclarationSyntax
            or EventDeclarationSyntax or EventFieldDeclarationSyntax or FieldDeclarationSyntax
            or IndexerDeclarationSyntax or OperatorDeclarationSyntax or ConversionOperatorDeclarationSyntax))
            return false;

        var modifiers = member.Modifiers;
        if (modifiers.Any(SyntaxKind.OverrideKeyword)) return false;
        if (member is ConstructorDeclarationSyntax && modifiers.Any(SyntaxKind.StaticKeyword)) return false;
        if (member is MethodDeclarationSyntax { ExplicitInterfaceSpecifier: not null }) return false;

        // Members of interfaces are public without a modifier; elsewhere no modifier means private.
        var inInterface = member.Parent is InterfaceDeclarationSyntax;
        var isPrivate = modifiers.Any(SyntaxKind.PrivateKeyword) && !modifiers.Any(SyntaxKind.ProtectedKeyword)
                        || (!inInterface && !modifiers.Any(m => m.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.InternalKeyword or SyntaxKind.ProtectedKeyword));
        return !isPrivate;
    }

    private static string MemberName(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax m => m.Identifier.Text + "()",
        PropertyDeclarationSyntax p => p.Identifier.Text,
        ConstructorDeclarationSyntax c => c.Identifier.Text + " constructor",
        EventDeclarationSyntax e => e.Identifier.Text,
        BaseFieldDeclarationSyntax f => string.Join(", ", f.Declaration.Variables.Select(v => v.Identifier.Text)),
        IndexerDeclarationSyntax => "this[]",
        _ => member.Kind().ToString()
    };

    private static bool HasDocumentation(SyntaxNode node) =>
        node.GetLeadingTrivia().Any(t => t.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia)
                                      || t.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia));
}
