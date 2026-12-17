using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;

namespace GiveUI;

/// <summary>
/// Read-only JSON endpoints used by the web UI.
/// SPT dispatches static routes (no request body) before dynamic ones, and a static
/// route always receives an <see cref="EmptyRequestData"/> instance, so every POST
/// endpoint lives in <see cref="GiveUIDynamicRouter"/> instead.
/// </summary>
[Injectable]
public class GiveUIRouter(GiveUIApi api, JsonUtil jsonUtil) : StaticRouter(jsonUtil, BuildRoutes(api))
{
    private static List<RouteAction> BuildRoutes(GiveUIApi api)
    {
        var routes = new List<RouteAction>
        {
            new RouteAction<EmptyRequestData>(
                "/give-ui/api/server",
                (url, info, sessionId, output, token) => new ValueTask<string>(api.GetServerInfo())
            ),
            new RouteAction<EmptyRequestData>(
                "/give-ui/api/profiles",
                (url, info, sessionId, output, token) => new ValueTask<string>(api.GetProfiles())
            ),
            new RouteAction<EmptyRequestData>(
                "/give-ui/api/items",
                (url, info, sessionId, output, token) => new ValueTask<string>(api.GetItemsJson(null))
            ),
            new RouteAction<EmptyRequestData>(
                "/give-ui/api/commands",
                (url, info, sessionId, output, token) => new ValueTask<string>(api.GetCommands())
            ),
        };

        // SPT matches routes on the path only (the query string is not passed to the handler),
        // so each supported language gets its own route: /give-ui/api/items/ch, .../en, ...
        foreach (var language in GiveUIItemIndex.Languages)
        {
            var code = language;

            routes.Add(
                new RouteAction<EmptyRequestData>(
                    $"/give-ui/api/items/{code}",
                    (url, info, sessionId, output, token) => new ValueTask<string>(api.GetItemsJson(code))
                )
            );
        }

        return routes;
    }
}

/// <summary>
/// Write endpoints. SPT deserializes the request body into <see cref="GiveUIRequest"/>
/// before the handler runs, which is exactly what the static router cannot do.
/// <para>
/// They live under /launcher/ on purpose: SPT de-shuffles every request body except for
/// a small allow-list, and <c>SptHttpListener.ShouldShuffleRequest</c> skips any path that
/// starts with /launcher. Registering the write API under that prefix is what lets the
/// browser post plain JSON to the server.
/// </para>
/// </summary>
[Injectable]
public class GiveUIDynamicRouter(GiveUIApi api, JsonUtil jsonUtil)
    : DynamicRouter(jsonUtil, BuildRoutes(api))
{
    private static List<RouteAction> BuildRoutes(GiveUIApi api)
    {
        return
        [
            new RouteAction<GiveUIRequest>(
                "/launcher/give-ui/api/profile",
                (url, info, sessionId, output, token) => new ValueTask<string>(api.GetProfile(info))
            ),
            new RouteAction<GiveUIRequest>(
                "/launcher/give-ui/api/command",
                (url, info, sessionId, output, token) => new ValueTask<string>(api.RunCommand(info))
            ),
            new RouteAction<GiveUIRequest>(
                "/launcher/give-ui/api/give-preset",
                (url, info, sessionId, output, token) => new ValueTask<string>(api.GivePreset(info))
            ),
            new RouteAction<GiveUIRequest>(
                "/launcher/give-ui/api/give-profile-item",
                (url, info, sessionId, output, token) =>
                    new ValueTask<string>(api.GiveProfileItem(info))
            ),
            new RouteAction<GiveUIRequest>(
                "/launcher/give-ui/api/tarcoin",
                (url, info, sessionId, output, token) => new ValueTask<string>(api.ChangeTarcoin(info))
            ),
        ];
    }
}
