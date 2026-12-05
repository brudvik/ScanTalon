using ScanTalon.Application.Documents.Inbox;

namespace ScanTalon.Tests.Application;

/// <summary>The rules of the watched folder: which folders may be watched, which files are left alone, and which profile a subfolder means.</summary>
public class InboxPathsTests
{
    [Theory]
    [InlineData(@"C:\Scans", @"C:\Scans", true)]
    [InlineData(@"C:\Scans", @"C:\Scans\Saved", true)]
    [InlineData(@"C:\Scans\Inbox", @"C:\Scans", true)]
    [InlineData(@"C:\Scans\", @"c:\scans", true)]
    [InlineData(@"C:\Scans", @"C:\ScansSaved", false)]
    [InlineData(@"C:\Inbox", @"C:\Documents", false)]
    [InlineData(@"C:\Inbox", null, false)]
    public void Watched_and_save_folder_must_not_overlap(string watched, string? save, bool overlap) =>
        Assert.Equal(overlap, InboxPaths.Overlap(watched, save));

    [Theory]
    [InlineData("scan.pdf", false)]
    [InlineData(@"Receipt\scan.pdf", false)]
    [InlineData(@"Imported\scan.pdf", true)]
    [InlineData(@"failed\scan.pdf", true)]
    [InlineData(@"Receipt\Deeper\scan.pdf", true)]
    [InlineData("~scan.pdf", true)]
    [InlineData(".scan.pdf", true)]
    [InlineData("scan.pdf.tmp", true)]
    [InlineData("scan.part", true)]
    public void Backups_temporary_files_and_deep_folders_are_left_alone(string relative, bool ignored) =>
        Assert.Equal(ignored, InboxPaths.IsIgnored(relative));

    [Fact]
    public void The_subfolder_is_the_first_level_only()
    {
        Assert.Null(InboxPaths.SubfolderOf("scan.pdf"));
        Assert.Equal("Receipt", InboxPaths.SubfolderOf(@"Receipt\scan.pdf"));
    }

    [Fact]
    public void A_subfolder_named_after_a_profile_picks_it_by_name_or_key_ignoring_case()
    {
        (string, string)[] profiles = [("Profile_Receipt", "Receipt"), ("Invoices", "Invoices")];
        Assert.Equal("Profile_Receipt", InboxPaths.ProfileFor("receipt", profiles));
        Assert.Equal("Profile_Receipt", InboxPaths.ProfileFor("Profile_Receipt", profiles));
        Assert.Equal("Invoices", InboxPaths.ProfileFor(" Invoices ", profiles));
        Assert.Null(InboxPaths.ProfileFor("Holiday", profiles));
        Assert.Null(InboxPaths.ProfileFor(null, profiles));
    }
}
