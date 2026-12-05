using System.IO;
using System.Runtime.InteropServices;

namespace ScanTalon.App.Services;

/// <summary>Opens a new e-mail in the user's own mail program with files attached.</summary>
public interface IMailService
{
    /// <summary>Opens a new message with <paramref name="files"/> attached; the user writes and sends it.</summary>
    /// <param name="files">The files to attach.</param>
    /// <param name="subject">The subject to suggest.</param>
    /// <returns>True when the mail program took the message (also when the user then closed it unsent); false when no mail program answered.</returns>
    Task<bool> ComposeAsync(IReadOnlyList<string> files, string subject);
}

/// <summary>
/// Simple MAPI (MAPISendMail), the standard Windows way to hand a message with attachments to the
/// default mail program: classic Outlook, Thunderbird, eM Client and others answer it.
/// </summary>
/// <remarks>
/// Some mail apps (the new Outlook, Windows Mail) do not implement Simple MAPI; then false is returned
/// and the caller shows the file in Explorer instead, so it can be attached by hand. The call blocks
/// until the compose window is closed in some programs, so it runs on its own STA thread, as MAPI asks.
/// </remarks>
internal sealed partial class MailService : IMailService
{
    /// <summary>Show the compose window, so the user picks the recipient and sends it.</summary>
    private const uint MapiDialog = 0x8;

    /// <summary>Let the mail program ask the user to log on when it is not running.</summary>
    private const uint MapiLogonUi = 0x1;

    /// <summary>The user cancelled; the mail program did answer.</summary>
    private const uint MapiUserAbort = 1;

    /// <inheritdoc />
    public Task<bool> ComposeAsync(IReadOnlyList<string> files, string subject)
    {
        // The main window owns the compose window, so it opens in front of ScanTalon, not behind it.
        var owner = System.Windows.Application.Current?.MainWindow is { } window
            ? new System.Windows.Interop.WindowInteropHelper(window).Handle
            : IntPtr.Zero;
        var done = new TaskCompletionSource<bool>();
        var thread = new Thread(() =>
        {
            try
            {
                var result = Send(files, subject, owner);
                done.SetResult(result is 0 or MapiUserAbort);
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        }) { IsBackground = true, Name = "MAPI" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    /// <summary>Builds the MAPI structures in unmanaged memory and makes the call.</summary>
    private static uint Send(IReadOnlyList<string> files, string subject, IntPtr owner)
    {
        var size = Marshal.SizeOf<MapiFileDesc>();
        var attachments = Marshal.AllocHGlobal(size * files.Count);
        var strings = new List<IntPtr>();
        try
        {
            for (var i = 0; i < files.Count; i++)
            {
                var path = Marshal.StringToHGlobalUni(files[i]);
                var name = Marshal.StringToHGlobalUni(Path.GetFileName(files[i]));
                strings.Add(path);
                strings.Add(name);
                // Position -1: the attachment is not placed inside the body text.
                Marshal.StructureToPtr(new MapiFileDesc { Position = -1, PathName = path, FileName = name }, attachments + i * size, false);
            }
            var subjectText = Marshal.StringToHGlobalUni(subject);
            strings.Add(subjectText);
            var message = new MapiMessage { Subject = subjectText, FileCount = (uint)files.Count, Files = attachments };
            return MAPISendMailW(IntPtr.Zero, owner, ref message, MapiDialog | MapiLogonUi, 0);
        }
        finally
        {
            foreach (var s in strings) Marshal.FreeHGlobal(s);
            Marshal.FreeHGlobal(attachments);
        }
    }

    /// <summary>The Unicode form (Windows 8 and later), so paths and names with any letters arrive intact; Windows converts for older mail programs.</summary>
    [LibraryImport("mapi32.dll")]
    private static partial uint MAPISendMailW(IntPtr session, IntPtr uiParam, ref MapiMessage message, uint flags, uint reserved);

    /// <summary>The MapiMessage structure of Simple MAPI; strings are UTF-16 pointers.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MapiMessage
    {
        /// <summary>Must be 0.</summary>
        public uint Reserved;
        /// <summary>The subject line.</summary>
        public IntPtr Subject;
        /// <summary>The body text; none, the user writes it.</summary>
        public IntPtr NoteText;
        /// <summary>Not used.</summary>
        public IntPtr MessageType;
        /// <summary>Not used for sending.</summary>
        public IntPtr DateReceived;
        /// <summary>Not used.</summary>
        public IntPtr ConversationId;
        /// <summary>No flags.</summary>
        public uint Flags;
        /// <summary>The sender; none, the mail program fills it in.</summary>
        public IntPtr Originator;
        /// <summary>No recipients: the user picks them in the compose window.</summary>
        public uint RecipientCount;
        /// <summary>No recipients.</summary>
        public IntPtr Recipients;
        /// <summary>The number of attachments.</summary>
        public uint FileCount;
        /// <summary>The attachments: an array of MapiFileDesc.</summary>
        public IntPtr Files;
    }

    /// <summary>The MapiFileDesc structure: one attachment.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MapiFileDesc
    {
        /// <summary>Must be 0.</summary>
        public uint Reserved;
        /// <summary>No flags.</summary>
        public uint Flags;
        /// <summary>Where in the body the attachment goes; -1 for not in the body.</summary>
        public int Position;
        /// <summary>The file to attach.</summary>
        public IntPtr PathName;
        /// <summary>The name the recipient sees.</summary>
        public IntPtr FileName;
        /// <summary>Not used.</summary>
        public IntPtr FileType;
    }
}
