using System.Diagnostics;
using System.IO;
using System.Text;
using ScanTalon.Application.Abstractions;
using ScanTalon.Application.Documents.Actions;
using ScanTalon.Domain;
using ScanTalon.Domain.Documents;

namespace ScanTalon.Infrastructure.SaveActions;

/// <summary>
/// Starts a program or script with the saved file: the arguments with their placeholders filled in, every
/// detail as <c>SCANTALON_*</c> environment variables, and the JSON on standard input.
/// </summary>
/// <remarks>
/// <para>
/// Safety: the details come from text recognition, so a "sender" may hold anything. The program is
/// started directly, never through a shell, and each argument is passed on its own, so a value can never
/// become a command or an extra argument. PowerShell scripts (.ps1) are run with <c>-File</c>, which also
/// takes the arguments as plain text. Batch files (.bat, .cmd) are read by cmd.exe, which treats
/// characters such as <c>&amp;</c> and <c>|</c> as commands: those characters are taken out of the
/// values for them.
/// </para>
/// <para>
/// The program runs in the folder of the file, without a window, for at most five minutes. An exit code
/// other than 0 counts as a failure, reported with the last line the program wrote.
/// </para>
/// </remarks>
internal sealed class ProgramAction
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);
    private static readonly char[] BatchSpecial = ['&', '|', '<', '>', '^', '%', '!', '"', '(', ')'];

    /// <summary>Runs the program with the document's JSON on standard input, and waits for it.</summary>
    public async Task<SaveActionResult> RunAsync(SaveAction action, SavedDocument saved, CancellationToken cancellationToken)
    {
        var (exitCode, output, errors) = await ExecuteAsync(action, saved, saved.Json(), cancellationToken);
        var said = LastLine(errors) ?? LastLine(output);
        if (exitCode != 0)
            throw new DomainException(ErrorCode.SaveActionFailed, action.Name, $"exit code {exitCode}{(said is null ? "" : ": " + said)}");
        return new SaveActionResult(said is null ? "Exit code 0" : $"Exit code 0: {said}");
    }

    /// <summary>A step before saving: runs the program with <paramref name="json"/> on standard input, and returns what it wrote to standard output.</summary>
    public async Task<string> AskAsync(SaveAction action, string json, SavedDocument document, CancellationToken cancellationToken)
    {
        var (exitCode, output, errors) = await ExecuteAsync(action, document, json, cancellationToken);
        var said = LastLine(errors) ?? LastLine(output);
        if (exitCode != 0)
            throw new DomainException(ErrorCode.SaveActionFailed, action.Name, $"exit code {exitCode}{(said is null ? "" : ": " + said)}");
        return output;
    }

    /// <summary>Starts the program with the arguments, the environment and <paramref name="input"/> on standard input, and waits for it.</summary>
    private async Task<(int ExitCode, string Output, string Errors)> ExecuteAsync(SaveAction action, SavedDocument saved, string input, CancellationToken cancellationToken)
    {
        var values = saved.Values();
        var target = SaveActionText.Expand(action.Target.Trim().Trim('"'), values);
        var extension = Path.GetExtension(target).ToLowerInvariant();
        var batch = extension is ".bat" or ".cmd";
        Func<string, string>? clean = batch ? v => new string(v.Where(c => !BatchSpecial.Contains(c)).ToArray()) : null;

        var start = new ProcessStartInfo
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Directory.Exists(values["folder"]) ? values["folder"] : Environment.CurrentDirectory
        };
        if (extension == ".ps1")
        {
            start.FileName = "powershell.exe";
            foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", target }) start.ArgumentList.Add(a);
        }
        else start.FileName = target;

        foreach (var argument in SaveActionText.SplitArguments(action.Arguments))
        {
            // "{files}" on its own: one argument per file, so a receiver gets them as a list.
            if (argument.Equals("{files}", StringComparison.OrdinalIgnoreCase))
                foreach (var file in saved.Files) start.ArgumentList.Add(file);
            else start.ArgumentList.Add(SaveActionText.Expand(argument, values, clean));
        }
        foreach (var (name, value) in values)
            start.Environment["SCANTALON_" + name.ToUpperInvariant()] = name == "files" ? string.Join(Environment.NewLine, saved.Files) : value;

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new DomainException(ErrorCode.SaveActionFailed, action.Name, $"{target}: {ex.Message}");
        }

        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var errors = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            // A program that does not read its input must not block the run.
            await process.StandardInput.WriteAsync(input.AsMemory(), cancellationToken);
            process.StandardInput.Close();
        }
        catch (IOException)
        {
            // The program closed its input or ended already: it did not want the JSON.
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            if (cancellationToken.IsCancellationRequested) throw;
            throw new DomainException(ErrorCode.SaveActionFailed, action.Name, $"{Path.GetFileName(target)} did not finish within {Timeout.TotalMinutes:0} minutes");
        }

        return (process.ExitCode, await output, await errors);
    }

    private static string? LastLine(string text)
    {
        var line = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
        return line is null ? null : line.Length <= 300 ? line : line[..300];
    }
}
