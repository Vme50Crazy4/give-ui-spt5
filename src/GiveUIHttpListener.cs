using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Servers.Http;

namespace GiveUI;

/// <summary>
/// 兼容 SPT-Auth-Mod：当检测到服务端加载了 SptAuth.Server 时，抢在其看门人之前接管请求
/// 并验证网页管理后台的登录状态；未安装 SPT-Auth-Mod 时保持静默，交由原生路由处理。
/// </summary>
[Injectable(InjectionType.Singleton, typePriority: -10)]
public sealed class GiveUIHttpListener(GiveUIApi api) : IHttpListener
{
    private static readonly bool HasSptAuth = AppDomain.CurrentDomain
        .GetAssemblies()
        .Any(a => string.Equals(a.GetName().Name, "SptAuth.Server", StringComparison.OrdinalIgnoreCase));

    public bool CanHandle(HttpContext context)
    {
        if (!HasSptAuth) return false;

        var path = context.Request.Path.Value ?? string.Empty;
        return path.StartsWith("/give-ui/api/", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/launcher/give-ui/api/", StringComparison.OrdinalIgnoreCase);
    }

    public async Task HandleAsync(MongoId sessionId, HttpContext context, CancellationToken cancellationToken = default)
    {
        bool isAuthenticated = context.User?.Identity?.IsAuthenticated == true;
        if (!isAuthenticated)
        {
            var authResult = await context.AuthenticateAsync();
            isAuthenticated = authResult?.Succeeded == true;
        }
        if (!isAuthenticated && context.Request.Cookies.TryGetValue("SPT.Server.Web.Auth", out var authCookie))
        {
            isAuthenticated = !string.IsNullOrWhiteSpace(authCookie);
        }

        if (!isAuthenticated)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(
                """{"ok":false,"error":"unauthorized_web_admin","message":"请先在当前浏览器登录 /authenticator 管理后台"}""",
                cancellationToken
            );
            return;
        }

        var path = context.Request.Path.Value!.TrimEnd('/');
        var method = context.Request.Method;
        string responseJson;

        try
        {
            if (HttpMethods.IsGet(method))
            {
                if (path.Equals("/give-ui/api/server", StringComparison.OrdinalIgnoreCase))
                    responseJson = api.GetServerInfo();
                else if (path.Equals("/give-ui/api/profiles", StringComparison.OrdinalIgnoreCase))
                    responseJson = api.GetProfiles();
                else if (path.Equals("/give-ui/api/items", StringComparison.OrdinalIgnoreCase))
                    responseJson = api.GetItemsJson(null);
                else if (path.Equals("/give-ui/api/commands", StringComparison.OrdinalIgnoreCase))
                    responseJson = api.GetCommands();
                else if (path.StartsWith("/give-ui/api/items/", StringComparison.OrdinalIgnoreCase))
                {
                    var lang = path["/give-ui/api/items/".Length..];
                    responseJson = api.GetItemsJson(lang);
                }
                else
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
            }
            else if (HttpMethods.IsPost(method))
            {
                var req = await JsonSerializer.DeserializeAsync<GiveUIRequest>(
                    context.Request.Body,
                    cancellationToken: cancellationToken
                ) ?? new GiveUIRequest();

                if (path.Equals("/launcher/give-ui/api/profile", StringComparison.OrdinalIgnoreCase))
                    responseJson = api.GetProfile(req);
                else if (path.Equals("/launcher/give-ui/api/command", StringComparison.OrdinalIgnoreCase))
                    responseJson = await api.RunCommand(req);
                else if (path.Equals("/launcher/give-ui/api/give-preset", StringComparison.OrdinalIgnoreCase))
                    responseJson = api.GivePreset(req);
                else if (path.Equals("/launcher/give-ui/api/give-profile-item", StringComparison.OrdinalIgnoreCase))
                    responseJson = api.GiveProfileItem(req);
                else if (path.Equals("/launcher/give-ui/api/tarcoin", StringComparison.OrdinalIgnoreCase))
                    responseJson = await api.ChangeTarcoin(req);
                else
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
            }
            else
            {
                context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                return;
            }

            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(responseJson, cancellationToken);
        }
        catch (Exception ex)
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/json; charset=utf-8";
            await context.Response.WriteAsync(
                JsonSerializer.Serialize(new { ok = false, message = ex.Message }),
                cancellationToken
            );
        }
    }
}
