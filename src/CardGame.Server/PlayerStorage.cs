using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using CardGame.Lan;

namespace CardGame.Server;

internal sealed record PlayerStorageRoot(string DirectoryPath);

/// <summary>Only a server-issued browser identity can select a private library. Room tokens never select files.</summary>
internal static class PlayerStorage
{
    private const string CookieName = "card.player";
    private static readonly object PlayerKey = new();

    public static void UsePlayerStorage(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            var request = context.Request;
            if (request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(request.Method)
                && request.Headers["Sec-Fetch-Site"] is { Count: > 0 } site
                && site.ToString() is not ("same-origin" or "none"))
                throw new RoomException("请从游戏页面发起操作。", 403);
            // Strict cookies are withheld on an invitation from another site. Never
            // replace the player's identity on the initial document navigation.
            if (request.Path == "/api/modes" && CanInitialize(request) && IsPlayerRequest(request))
                _ = PlayerId(context);
            await next();
        });
    }

    public static string For(HttpContext context)
    {
        if (!IsPlayerRequest(context.Request))
            throw new RoomException("请从游戏页面访问个人档案。", 403);
        var root = context.RequestServices.GetRequiredService<PlayerStorageRoot>();
        // The owning stores create their directories on the first successful write.
        return Path.Combine(root.DirectoryPath, PlayerId(context));
    }

    internal static bool IsPlayerRequest(HttpRequest request)
    {
        if (request.Headers["Sec-Fetch-Site"] is { Count: > 0 } site)
            return site.ToString() is "same-origin" or "none";
        // Plain HTTP LAN browsers may omit Fetch Metadata. Honor any origin
        // information they provide while retaining direct HTTP client access.
        var origin = $"{request.Scheme}://{request.Host}";
        if (request.Headers.Origin is { Count: > 0 } supplied)
            return string.Equals(supplied, origin, StringComparison.OrdinalIgnoreCase);
        return request.Headers.Referer is not { Count: > 0 } reference ||
            Uri.TryCreate(reference, UriKind.Absolute, out var uri) &&
            string.Equals(uri.GetLeftPart(UriPartial.Authority), origin, StringComparison.OrdinalIgnoreCase);
    }

    // A no-referrer navigation on HTTP can omit all origin metadata. Only
    // initialize from API reads. Downloads with an existing cookie still work.
    private static bool CanInitialize(HttpRequest request) =>
        HttpMethods.IsGet(request.Method) && request.Headers["Sec-Fetch-Mode"] != "navigate" &&
        !request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase);

    private static string PlayerId(HttpContext context)
    {
        if (context.Items[PlayerKey] is string current) return current;
        var protector = context.RequestServices.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("CardGame.Server.PlayerStorage.v1");
        if (context.Request.Cookies[CookieName] is { Length: > 0 and < 1000 } cookie)
        {
            try
            {
                var id = protector.Unprotect(cookie);
                if (id.Length == 64 && id.All(Uri.IsHexDigit))
                {
                    context.Items[PlayerKey] = id;
                    return id;
                }
            }
            catch (CryptographicException) { /* A stale cookie cannot select another player's files. */ }
        }
        // Deep links bootstrap from a private GET. Before accepting a write, require
        // proof that the browser actually retained that identity.
        if (!CanInitialize(context.Request))
            throw new RoomException("未能识别个人档案。请启用此站点的 Cookie，重新加载页面后再试。", 403);
        var fresh = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        context.Items[PlayerKey] = fresh;
        context.Response.Cookies.Append(CookieName, protector.Protect(fresh), new CookieOptions
        {
            HttpOnly = true, SameSite = SameSiteMode.Strict, Secure = context.Request.IsHttps,
            MaxAge = TimeSpan.FromDays(365), IsEssential = true, Path = "/"
        });
        return fresh;
    }
}
