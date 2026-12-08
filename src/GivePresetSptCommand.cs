using SPTarkov.DI.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Helpers.Dialogue.Commando.SptCommands;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Dialog;
using SPTarkov.Server.Core.Models.Eft.Profile;

namespace GiveUI;

/// <summary>
/// `spt give-preset &lt;presetId&gt;` - same as the give-ui "give gear preset" button,
/// available from the in-game commando chat as well.
/// </summary>
[Injectable]
public class GivePresetSptCommand(GiveUIGiveService giveService, ISptLogger<GivePresetSptCommand> logger) : ISptCommand
{
    public string Command => "give-preset";

    public string CommandHelp => "spt give-preset <presetId> - gives a preset (weapon/equipment build) by its template id";

    public ValueTask<string> PerformAction(UserDialogInfo commandHandler, MongoId sessionId, SendMessageRequest request)
    {
        var presetId = LastToken(request.Text);

        if (string.IsNullOrWhiteSpace(presetId))
        {
            return new ValueTask<string>("Usage: spt give-preset <presetId>");
        }

        try
        {
            return new ValueTask<string>(giveService.GivePreset(sessionId, presetId));
        }
        catch (Exception exception)
        {
            logger.Error($"[GiveUI] spt give-preset failed: {exception}");
            return new ValueTask<string>($"Failed to give preset: {exception.Message}");
        }
    }

    public static string LastToken(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? string.Empty : parts[^1];
    }
}
