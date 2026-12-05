using System.Globalization;
using System.IO;
using ScanTalon.App.Localization;
using ScanTalon.App.Resources;
using ScanTalon.App.Services;
using ScanTalon.Application.Documents.Commands;
using Microsoft.Extensions.Logging;

namespace ScanTalon.App.ViewModels;

// Getting back the pages of a run that ended without tidying up (a crash or a power cut).
public sealed partial class MainViewModel
{
    /// <summary>
    /// Offers to restore pages left behind by an earlier run; called once at start-up. "Not now" keeps
    /// them for the next start, so nothing is lost by closing the question.
    /// </summary>
    private async Task OfferRecoveryAsync()
    {
        try
        {
            foreach (var session in await _mediator.Send(new FindRecoverablePagesQuery()))
            {
                // Started in the background (with Windows), the window is hidden: show it, so the question has an app behind it.
                WindowWanted?.Invoke(this, EventArgs.Empty);
                // One sentence per number, so the verb agrees with it ("1 page that was", "3 pages that were").
                var message = Text.Format(
                    session.PageCount == 1 ? Strings.Recovery_Message_One : Strings.Recovery_Message_Many,
                    session.PageCount, session.LastChanged.ToString("g", CultureInfo.CurrentCulture));
                switch (await _dialogs.ChooseAsync(Strings.Recovery_Title, message, Strings.Recovery_Restore, Strings.Recovery_Discard))
                {
                    case Choice.Primary:
                        var count = await _mediator.Send(new RecoverPagesCommand(session.Id));
                        ShowSuccess(() => Strings.Recovery_Done_Title, () => Text.Format(Strings.Recovery_Done, Text.Pages(count)));
                        break;
                    case Choice.Secondary:
                        await _mediator.Send(new DiscardRecoverablePagesCommand(session.Id));
                        break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Recovery is a safety net: if the old files cannot be read, start as usual.
            _logger.LogWarning(ex, "Could not restore pages from an earlier run");
        }
    }
}
