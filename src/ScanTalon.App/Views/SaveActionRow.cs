using CommunityToolkit.Mvvm.ComponentModel;
using ScanTalon.App.Resources;
using ScanTalon.Domain.Documents;

namespace ScanTalon.App.Views;

/// <summary>One action after saving, as edited in the dialog (see <see cref="SaveAction"/> for the meaning of each field).</summary>
public sealed partial class SaveActionRow : ObservableObject
{
    /// <summary>Starts a row from an action.</summary>
    public SaveActionRow(SaveAction action)
    {
        Kind = action.Kind;
        Name = action.Name;
        Target = action.Target;
        Arguments = action.Arguments;
        Headers = action.Headers;
        FileField = action.FileField;
        When = action.When;
        Profile = action.Profile;
        Enabled = action.Enabled;
        Server = action.Server;
        User = action.User;
        Secret = action.Secret;
        BeforeSave = action.BeforeSave && action.CanRunBeforeSave;
    }

    /// <summary>What the action does; fixed by the template it was made from.</summary>
    public SaveActionKind Kind { get; }

    /// <summary>The name shown in the list and in messages.</summary>
    [ObservableProperty]
    public partial string Name { get; set; }

    /// <summary>The program, the web address or the folder.</summary>
    [ObservableProperty]
    public partial string Target { get; set; }

    /// <summary>The program's arguments, or the extra form fields of an upload.</summary>
    [ObservableProperty]
    public partial string Arguments { get; set; }

    /// <summary>HTTP header lines.</summary>
    [ObservableProperty]
    public partial string Headers { get; set; }

    /// <summary>The form field of an upload; empty sends JSON only.</summary>
    [ObservableProperty]
    public partial string FileField { get; set; }

    /// <summary>Only for documents whose kind or sender contains this.</summary>
    [ObservableProperty]
    public partial string When { get; set; }

    /// <summary>Only for this profile; empty for any.</summary>
    [ObservableProperty]
    public partial string Profile { get; set; }

    /// <summary>Whether it runs.</summary>
    [ObservableProperty]
    public partial bool Enabled { get; set; }

    /// <summary>The SMTP server, <c>host:port</c>.</summary>
    [ObservableProperty]
    public partial string Server { get; set; }

    /// <summary>The address an e-mail is sent from, also the sign-in.</summary>
    [ObservableProperty]
    public partial string User { get; set; }

    /// <summary>The mail password, or the secret that signs HTTP calls.</summary>
    [ObservableProperty]
    public partial string Secret { get; set; }

    /// <summary>Runs before the file is written, and may answer with details, a name and a folder.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUpload), nameof(HasArguments), nameof(ArgumentsLabel))]
    public partial bool BeforeSave { get; set; }

    /// <summary>Where the receiver put the document in the last test, to open it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTestLink))]
    public partial string? TestLink { get; set; }

    /// <summary>The last test gave a link.</summary>
    public bool HasTestLink => TestLink is not null;

    /// <summary>What the last test said.</summary>
    [ObservableProperty]
    public partial string TestResult { get; set; } = "";

    /// <summary>The action starts a program.</summary>
    public bool IsCommand => Kind == SaveActionKind.Command;

    /// <summary>The action makes an HTTP call.</summary>
    public bool IsHttp => Kind == SaveActionKind.Http;

    /// <summary>The action sends an e-mail.</summary>
    public bool IsEmail => Kind == SaveActionKind.Email;

    /// <summary>An HTTP call after saving, which can upload the file; a step before saving only sends the details.</summary>
    public bool IsUpload => IsHttp && !BeforeSave;

    /// <summary>The action can run before saving (a program or a web address, which can answer).</summary>
    public bool CanBeforeSave => Kind is SaveActionKind.Command or SaveActionKind.Http;

    /// <summary>A file or folder can be picked for the target.</summary>
    public bool CanBrowse => Kind is SaveActionKind.Command or SaveActionKind.Copy;

    /// <summary>The action has arguments, form fields or a subject.</summary>
    public bool HasArguments => Kind is SaveActionKind.Command or SaveActionKind.Email || IsUpload;

    /// <summary>"Program or script", "Web address" or "Folder".</summary>
    public string TargetLabel => Kind switch
    {
        SaveActionKind.Command => Strings.Actions_Program,
        SaveActionKind.Http => Strings.Actions_Address,
        SaveActionKind.Email => Strings.Actions_MailTo,
        _ => Strings.Actions_Folder
    };

    /// <summary>"Arguments" for a program, "Form fields" for an upload, "Subject" for an e-mail.</summary>
    public string ArgumentsLabel => Kind switch
    {
        SaveActionKind.Http => Strings.Actions_FormFields,
        SaveActionKind.Email => Strings.Actions_MailSubject,
        _ => Strings.Actions_Arguments
    };

    /// <summary>The action as edited.</summary>
    public SaveAction ToAction() => new(
        string.IsNullOrWhiteSpace(Name) ? TargetLabel : Name.Trim(), Kind, Target.Trim(), Arguments.Trim(), Headers.Trim(),
        FileField.Trim(), When.Trim(), Profile.Trim(), Enabled, Server.Trim(), User.Trim(), Secret, BeforeSave && CanBeforeSave);

    /// <summary>
    /// The ready-made starting points offered by "Add": a name, and an action filled in as far as it can
    /// be without knowing the user's own addresses and keys.
    /// </summary>
    public static IReadOnlyList<(string Name, SaveAction Action)> Templates =>
    [
        (Strings.Actions_Template_Program, new SaveAction(Strings.Actions_Template_Program, SaveActionKind.Command, "", "\"{file}\"")),
        (Strings.Actions_Template_PowerShell, new SaveAction(Strings.Actions_Template_PowerShell, SaveActionKind.Command, @"C:\Scripts\scanned.ps1", "\"{file}\"")),
        (Strings.Actions_Template_Webhook, new SaveAction(Strings.Actions_Template_Webhook, SaveActionKind.Http, "https://")),
        (Strings.Actions_Template_Upload, new SaveAction(Strings.Actions_Template_Upload, SaveActionKind.Http, "https://", FileField: "file")),
        ("Paperless-ngx", new SaveAction("Paperless-ngx", SaveActionKind.Http, "http://paperless:8000/api/documents/post_document/",
            "title={name}", "Authorization: Token YOUR-TOKEN", "document")),
        (Strings.Actions_Template_Copy, new SaveAction(Strings.Actions_Template_Copy, SaveActionKind.Copy, "")),
        (Strings.Actions_Template_Email, new SaveAction(Strings.Actions_Template_Email, SaveActionKind.Email, "", "{name}", Server: "smtp.example.com:587")),
        (Strings.Actions_Template_Hook, new SaveAction(Strings.Actions_Template_Hook, SaveActionKind.Command, @"C:\Scripts\name.ps1", BeforeSave: true))
    ];
}
