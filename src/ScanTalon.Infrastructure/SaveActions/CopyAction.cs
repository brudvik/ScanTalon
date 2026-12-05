using System.IO;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Infrastructure.SaveActions;

/// <summary>
/// Copies the saved file(s) to another folder: a cloud folder, a network share, or the inbox folder of a
/// program that picks files up by itself. The folder may hold placeholders (<c>D:\Sync\{sender}</c>);
/// a file that is there already is not replaced: the copy gets a number, "(2)".
/// </summary>
/// <remarks>
/// When the folder's drive or network share cannot be reached (a NAS that is off, a VPN that is down, a
/// USB disk that is out), the copy is reported as <see cref="ErrorCode.SaveActionUnavailable"/> and made
/// again later; other failures, such as no access, are reported at once.
/// </remarks>
internal sealed class CopyAction
{
    /// <summary>Copies the files.</summary>
    public Task<SaveActionResult> RunAsync(SaveAction action, SavedDocument saved, CancellationToken cancellationToken) => Task.Run(() =>
    {
        // Values become parts of a path here: characters a folder name cannot have are taken out.
        var values = saved.Values();
        var folder = SaveActionText.Expand(action.Target.Trim().Trim('"'), values, FileNameTemplate.Clean);
        try
        {
            Directory.CreateDirectory(folder);
            foreach (var file in saved.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                File.Copy(file, FreeName(folder, Path.GetFileName(file)));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new DomainException(RootIsGone(folder) ? ErrorCode.SaveActionUnavailable : ErrorCode.SaveActionFailed, action.Name, ex.Message);
        }
        return new SaveActionResult($"Copied to {folder}");
    }, cancellationToken);

    /// <summary>Whether the drive or share the folder is on cannot be reached now.</summary>
    private static bool RootIsGone(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(folder));
            return !string.IsNullOrEmpty(root) && !Directory.Exists(root);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            return false;
        }
    }

    private static string FreeName(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        for (var n = 2; File.Exists(path); n++)
            path = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(name)} ({n}){Path.GetExtension(name)}");
        return path;
    }
}
