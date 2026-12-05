using ScanTalon.Domain.Documents;

namespace ScanTalon.Tests.Domain;

/// <summary>
/// Archive rules: which rule files a document, the folder it gives, and the rules ScanTalon learns from
/// where the user saved.
/// </summary>
public class ArchiveRuleTests
{
    private const string Base = @"C:\Docs";
    private static readonly DateOnly Date = new(2026, 12, 1);

    [Fact]
    public void The_first_own_rule_that_fits_wins_over_a_learned_one()
    {
        ArchiveRule[] rules =
        [
            new("Example Power", @"Learned", Learned: true),
            new("faktura example", @"Bills\{sender}\{year}"),
            new("Faktura", "Invoices"),
        ];

        Assert.Equal(@"Bills\{sender}\{year}", ArchiveRules.Find(rules, "Faktura", "Example  Power")?.Folder);
        Assert.Equal("Invoices", ArchiveRules.Find(rules, "Faktura", "Other AS")?.Folder);
        Assert.Equal("Learned", ArchiveRules.Find(rules, "Kvittering", "example power")?.Folder);
        Assert.Null(ArchiveRules.Find(rules, null, null));
    }

    [Fact]
    public void Placeholders_are_filled_in_and_folder_names_made_valid()
    {
        var rule = new ArchiveRule("x", @"Bills\{sender}\{year}-{month}");

        Assert.Equal(@"C:\Docs\Bills\Example AS\2026-12", ArchiveRules.FolderFor(rule, Base, "Faktura", "Example AS", Date));
        Assert.Equal(@"C:\Docs\Bills\A B\2026-12", ArchiveRules.FolderFor(rule, Base, null, "A:B?", Date));
        Assert.Equal(@"D:\Archive\Faktura", ArchiveRules.FolderFor(new ArchiveRule("x", @"D:\Archive\{kind}"), Base, "Faktura", null, Date));
    }

    [Fact]
    public void Saving_in_another_folder_learns_the_sender_and_the_save_folder_forgets_it()
    {
        IReadOnlyList<ArchiveRule> rules = [];

        rules = ArchiveRules.Learn(rules, "Example AS", "Faktura", @"C:\Docs\Power", Base);
        Assert.Equal(new ArchiveRule("Example AS", "Power", Learned: true), Assert.Single(rules));

        rules = ArchiveRules.Learn(rules, "example as", null, @"E:\Elsewhere", Base);
        Assert.Equal(@"E:\Elsewhere", Assert.Single(rules).Folder);

        rules = ArchiveRules.Learn(rules, "Example AS", null, Base, Base);
        Assert.Empty(rules);
    }

    [Fact]
    public void Nothing_is_learned_when_an_own_rule_files_it_there_already_or_without_a_sender()
    {
        IReadOnlyList<ArchiveRule> rules = [new("Faktura", "Invoices")];

        Assert.Same(rules, ArchiveRules.Learn(rules, "Example AS", "Faktura", @"C:\Docs\Invoices", Base));
        Assert.Same(rules, ArchiveRules.Learn(rules, null, "Faktura", @"C:\Docs\Other", Base));
    }
}
