using System.IO;
using ScanTalon.App.Resources;
using ScanTalon.Application.Documents.Actions;

namespace ScanTalon.App.Views;

/// <summary>One entry of the log of actions, as the log view shows it.</summary>
/// <param name="Entry">The entry.</param>
public sealed record SaveActionLogRow(SaveActionLogEntry Entry)
{
    /// <summary>When, in the user's own short form ("05.12.2026 14:03").</summary>
    public string Time => Entry.Time.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>The action's name.</summary>
    public string Action => Entry.ActionName;

    /// <summary>The file's name, or the suggested name for a step before saving (no file yet).</summary>
    public string File => Entry.Document.Files.Count > 0 ? Path.GetFileName(Entry.Document.Files[0]) : "";

    /// <summary>"Sent", "Failed", "Waiting", "Gave up", "Test", …: what kind of entry, and how it went.</summary>
    public string Result => (Entry.Kind, Entry.Succeeded) switch
    {
        (SaveActionLogKind.Queued, _) => Strings.Log_Queued,
        (SaveActionLogKind.GivenUp, _) => Strings.Log_GivenUp,
        (SaveActionLogKind.Test, true) => Strings.Log_TestOk,
        (SaveActionLogKind.Test, false) => Strings.Log_TestFailed,
        (SaveActionLogKind.BeforeSave, true) => Strings.Log_Answered,
        (_, true) => Strings.Log_Sent,
        _ => Strings.Log_Failed
    };

    /// <summary>What happened or what the receiver said.</summary>
    public string Detail => Entry.Detail;

    /// <summary>The file is still there, so it can be opened or sent again.</summary>
    public bool HasFile => Entry.Document.Files.Count > 0 && System.IO.File.Exists(Entry.Document.Files[0]);

    /// <summary>The receiver said where it put the document.</summary>
    public bool HasLink => Entry.Link is not null;
}
