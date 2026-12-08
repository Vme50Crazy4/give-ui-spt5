using SPTarkov.DI.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Helpers.Dialogue.Commando.SptCommands;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Dialog;
using SPTarkov.Server.Core.Models.Eft.Profile;

namespace GiveUI;

/// <summary>
/// `spt give-profile-item &lt;itemId&gt;` - clones an item (with all of its contents)
/// that already exists somewhere in your profile and mails it to you.
/// </summary>
[Injectable]
public class GiveProfileItemSptCommand(GiveUIGiveService giveService, ISptLogger<GiveProfileItemSptCommand> logger) : ISptCommand
{
    public string Command => "give-profile-item";

    public string CommandHelp => "spt give-profile-item <itemId> - mails you a copy of an item that is in your profile";

    public ValueTask<string> PerformAction(UserDialogInfo commandHandler, MongoId sessionId, SendMessageRequest request)
    {
        var itemId = GivePresetSptCommand.LastToken(request.Text);

        if (string.IsNullOrWhiteSpace(itemId))
        {
            return new ValueTask<string>("Usage: spt give-profile-item <itemId>");
        }

        try
        {
            return new ValueTask<string>(giveService.GiveCopyOfProfileItem(sessionId, itemId));
        }
        catch (Exception exception)
        {
            logger.Error($"[GiveUI] spt give-profile-item failed: {exception}");
            return new ValueTask<string>($"Failed to give item: {exception.Message}");
        }
    }
}
