using SPTarkov.DI.Annotations;
using System.Reflection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Dialogue.Commando.SptCommands;
using SPTarkov.Server.Core.Services.Locales;

namespace GiveUI;

[Injectable(TypePriority = OnLoadOrder.Preload)]
public class GiveUIServer(
    ISptLogger<GiveUIServer> logger,
    GiveUIItemIndex itemIndex,
    LocaleService localeService,
    IEnumerable<ISptCommand> sptCommands) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var assembly = Assembly.GetExecutingAssembly();

        logger.Info($"[GiveUI] loaded v{assembly.GetName().Version}, web UI: /GiveUI/index.html");

        try
        {
            var supported = string.Join(",", localeService.GetServerSupportedLocales());
            logger.Info($"[GiveUI] server locale = {localeService.GetDesiredServerLocale()}, supported = {supported}");
        }
        catch (Exception exception)
        {
            logger.Warning($"[GiveUI] could not read the locale configuration: {exception.Message}");
        }

        foreach (var command in sptCommands)
        {
            logger.Info($"[GiveUI] commando command available: spt {command.Command} - {command.CommandHelp?.Split('\n')[0]}");
        }

        itemIndex.WarmUp();

        return Task.CompletedTask;
    }
}
