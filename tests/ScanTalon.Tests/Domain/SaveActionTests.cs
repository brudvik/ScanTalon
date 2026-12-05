using ScanTalon.Domain.Documents;

namespace ScanTalon.Tests.Domain;

/// <summary>Placeholders, command lines and conditions of the actions after saving.</summary>
public class SaveActionTests
{
    private static readonly Dictionary<string, string> Values = new() { ["file"] = @"C:\A\b c.pdf", ["sender"] = "Example AS", ["amount"] = "12500.00" };

    [Fact]
    public void Placeholders_are_filled_in_and_unknown_ones_stay()
    {
        Assert.Equal(@"C:\A\b c.pdf from Example AS {nope}", SaveActionText.Expand("{file} from {Sender} {nope}", Values));
        Assert.Equal("https://x/?s=Example%20AS", SaveActionText.Expand("https://x/?s={sender}", Values, Uri.EscapeDataString));
    }

    [Fact]
    public void A_command_line_splits_on_spaces_outside_quotes()
    {
        Assert.Equal(["--file", "{file}", "two words", ""], SaveActionText.SplitArguments("--file \"{file}\"  \"two words\" \"\""));
    }

    [Theory]
    [InlineData("", "", true)]
    [InlineData("faktura", "", true)]
    [InlineData("example", "", true)]
    [InlineData("kvittering", "", false)]
    [InlineData("", "Receipt", false)]
    [InlineData("", "document", true)]
    public void Conditions_look_at_kind_sender_and_profile(string when, string profile, bool applies)
    {
        var action = new SaveAction("A", SaveActionKind.Copy, @"D:\X", When: when, Profile: profile);
        Assert.Equal(applies, action.AppliesTo("Faktura", "Example AS", "Document"));
    }

    [Fact]
    public void An_action_that_is_off_or_has_no_target_never_runs()
    {
        Assert.False(new SaveAction("A", SaveActionKind.Copy, @"D:\X", Enabled: false).AppliesTo(null, null, null));
        Assert.False(new SaveAction("A", SaveActionKind.Copy, " ").AppliesTo(null, null, null));
    }
}
