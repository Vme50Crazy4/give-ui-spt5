using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using SPTarkov.DI.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Helpers.Dialogue;
using SPTarkov.Server.Core.Helpers.Dialogue.Commando.SptCommands;
using SPTarkov.Server.Core.Models.Eft.Dialog;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Eft.Ws;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Services.Locales;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;

namespace GiveUI;

/// <summary>Request body shared by every POST endpoint of the web UI.</summary>
public class GiveUIRequest : IRequestData
{
    // SPT deserializes route bodies with System.Text.Json and default (case sensitive)
    // naming, so every property needs its wire name spelled out.
    [JsonPropertyName("sessionId")]
    public string? SessionId { get; set; }

    [JsonPropertyName("bot")]
    public string? Bot { get; set; }

    [JsonPropertyName("text")]
    public string? Text { get; set; }

    [JsonPropertyName("itemId")]
    public string? ItemId { get; set; }

    [JsonPropertyName("presetId")]
    public string? PresetId { get; set; }

    [JsonPropertyName("action")]
    public string? Action { get; set; }

    [JsonPropertyName("amount")]
    public long? Amount { get; set; }
}

/// <summary>
/// Read-only data endpoints plus the generic command tunnel that gives the web UI the
/// exact same behaviour as the in-game `spt ...` chat commands.
/// </summary>
[Injectable]
public class GiveUIApi(
    ISptLogger<GiveUIApi> logger,
    JsonUtil jsonUtil,
    GiveUIItemIndex itemIndex,
    GiveUIGiveService giveService,
    TradersTable tradersTable,
    SaveServer saveServer,
    Watermark watermark,
    GiftService giftService,
    TarcoinStoreService tarcoinStoreService,
    NotificationSendHelper notificationSendHelper,
    CommandoDialogChatBot commandoChatBot,
    SptDialogueChatBot sptChatBot,
    LocaleService localeService,
    IEnumerable<ISptCommand> sptCommands)
{
    public string GetServerInfo()
    {
        var locale = CurrentLocale();
        var licenses = new List<object>();
        var gifts = giftService.GetGifts();

        if (gifts is not null)
        {
            foreach (var (giftId, gift) in gifts)
            {
                licenses.Add(new
                {
                    id = giftId,
                    text = gift?.LocaleTextId ?? giftId,
                    message = PickLocale(gift?.MessageText, locale),
                    items = gift?.Items?.Count ?? 0,
                    tarcoins = gift?.Tarcoins ?? 0,
                });
            }
        }

        return jsonUtil.Serialize(
            new
            {
                version = watermark.GetVersionTag(),
                modVersion = typeof(GiveUIApi).Assembly.GetName().Version?.ToString(3) ?? "1.1.0",
                maxLevel = GetMaxLevel(),
                locale,
                languages = GiveUIItemIndex.Languages,
                gifts = licenses,
            },
            false
        );
    }

    /// <summary>
    /// Gift messages come as one big "&lt;ch&gt;...&lt;/ch&gt;&lt;en&gt;...&lt;/en&gt;" blob.
    /// Return just the requested language (falling back to ch, then the first one), with tags stripped.
    /// </summary>
    private static string PickLocale(string? message, string locale)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return string.Empty;
        }

        if (!message.Contains('<'))
        {
            return message;
        }

        foreach (var candidate in new[] { locale, "ch", "en" })
        {
            var start = message.IndexOf($"<{candidate}>", StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                continue;
            }

            start += candidate.Length + 2;
            var end = message.IndexOf($"</{candidate}>", start, StringComparison.OrdinalIgnoreCase);
            var value = end < 0 ? message[start..] : message[start..end];

            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return Regex.Replace(message, "<[^>]*>", string.Empty).Trim();
    }

    public string GetProfiles()
    {
        var profiles = new List<object>();

        foreach (var (id, profile) in saveServer.GetProfiles())
        {
            var info = profile?.CharacterData?.PmcData?.Info;

            profiles.Add(new
            {
                id = id.ToString(),
                nickname = info?.Nickname ?? id.ToString(),
                level = info?.Level ?? 0,
                side = info?.Side ?? string.Empty,
            });
        }

        return jsonUtil.Serialize(new { profiles }, false);
    }

    public string GetItemsJson(string? language = null) => itemIndex.GetCatalogueJson(language);

    public string GetCommands()
    {
        var commands = sptCommands
            .Select(command => new { command = command.Command, help = command.CommandHelp })
            .ToList();

        return jsonUtil.Serialize(new { commands }, false);
    }

    public string GetProfile(GiveUIRequest request)
    {
        var sessionId = new MongoId(request.SessionId ?? string.Empty);
        var profile = saveServer.GetProfile(sessionId);

        if (profile is null)
        {
            return Error("profile not found");
        }

        var pmcData = profile.CharacterData?.PmcData;

        if (pmcData is null)
        {
            return Error("pmc profile not found");
        }

        var skills = new List<object>();

        if (pmcData.Skills?.Common is not null)
        {
            foreach (var skill in pmcData.Skills.Common)
            {
                skills.Add(new { id = skill.Id, progress = skill.Progress });
            }
        }

        var traders = new List<object>();
        var tradersInfo = pmcData.TradersInfo ?? [];
        var traderLocale = LocalizedTraderNames();

        foreach (var (id, trader) in tradersTable)
        {
            tradersInfo.TryGetValue(id, out var info);

            var nickname = trader?.Base?.Nickname ?? id.ToString();

            traders.Add(new
            {
                id = id.ToString(),
                nickname,
                display = traderLocale.GetValueOrDefault($"{id} Nickname", nickname),
                full = traderLocale.GetValueOrDefault($"{id} FullName", string.Empty),
                name = trader?.Base?.Name ?? string.Empty,
                rep = info?.Standing ?? 0.0,
                spend = info?.SalesSum ?? 0,
                loyalty = info?.LoyaltyLevel ?? 0,
            });
        }

        // [id, tpl, count]
        var stashItems = new List<object[]>();

        foreach (var item in pmcData.Inventory?.Items ?? [])
        {
            stashItems.Add([
                item.Id.ToString(),
                item.Template.ToString(),
                item.Upd?.StackObjectsCount ?? 1,
            ]);
        }

        var weaponBuilds = new List<object>();
        var equipmentBuilds = new List<object>();

        foreach (var build in profile.UserBuildData?.WeaponBuilds ?? [])
        {
            weaponBuilds.Add(new { id = build.Id.ToString(), name = build.Name });
        }

        foreach (var build in profile.UserBuildData?.EquipmentBuilds ?? [])
        {
            equipmentBuilds.Add(new { id = build.Id.ToString(), name = build.Name });
        }

        return jsonUtil.Serialize(
            new
            {
                id = sessionId.ToString(),
                nickname = pmcData.Info?.Nickname ?? string.Empty,
                level = pmcData.Info?.Level ?? 0,
                side = pmcData.Info?.Side ?? string.Empty,
                experience = pmcData.Info?.Experience ?? 0,
                skills,
                traders,
                stashItems,
                stashRows = profile.PurchasedShopStashRows ?? 0,
                tarcoins = pmcData.TarCoinBalance ?? 0,
                weaponBuilds,
                equipmentBuilds,
                mail = GetRecentMail(profile),
            },
            false
        );
    }

    public async Task<string> RunCommand(GiveUIRequest request)
    {
        var sessionIdText = request.SessionId ?? string.Empty;
        var text = request.Text ?? string.Empty;

        if (!MongoId.IsValidMongoId(sessionIdText))
        {
            return Error("invalid session id");
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return Error("empty command");
        }

        var sessionId = new MongoId(sessionIdText);
        var message = new SendMessageRequest
        {
            DialogId = sessionIdText,
            Type = MessageType.SystemMessage,
            Text = text,
            ReplyTo = string.Empty,
        };

        try
        {
            string reply;

            if (string.Equals(request.Bot, "spt", StringComparison.OrdinalIgnoreCase))
            {
                reply = await sptChatBot.HandleMessage(sessionId, message);
            }
            else
            {
                reply = await commandoChatBot.HandleMessage(sessionId, message);
            }

            return jsonUtil.Serialize(new { ok = true, message = reply }, false);
        }
        catch (Exception exception)
        {
            logger.Error($"[GiveUI] command '{text}' failed: {exception}");
            return Error(exception.Message);
        }
    }

    public string GivePreset(GiveUIRequest request)
    {
        var sessionId = new MongoId(request.SessionId ?? string.Empty);

        try
        {
            var reply = giveService.GivePreset(sessionId, request.PresetId ?? string.Empty);
            return jsonUtil.Serialize(new { ok = true, message = reply }, false);
        }
        catch (Exception exception)
        {
            logger.Error($"[GiveUI] give preset failed: {exception}");
            return Error(exception.Message);
        }
    }

    public string GiveProfileItem(GiveUIRequest request)
    {
        var sessionId = new MongoId(request.SessionId ?? string.Empty);

        try
        {
            var reply = giveService.GiveCopyOfProfileItem(sessionId, request.ItemId ?? string.Empty);
            return jsonUtil.Serialize(new { ok = true, message = reply }, false);
        }
        catch (Exception exception)
        {
            logger.Error($"[GiveUI] give profile item failed: {exception}");
            return Error(exception.Message);
        }
    }

    /// <summary>
    ///     Upper bound for the balance, keeps it well inside the int range accepted by the client.
    /// </summary>
    private const long MaxTarcoinBalance = 99_999_999;

    /// <summary>
    ///     Change the account TarCoin balance (Expansions Hub), not the TarCoin inventory item.
    ///     action: add / sub / set. The profile is saved immediately and the game client is notified
    ///     through the same WebSocket events SPT uses for its own TarCoin shop.
    /// </summary>
    public async Task<string> ChangeTarcoin(GiveUIRequest request)
    {
        var sessionIdText = request.SessionId ?? string.Empty;

        if (!MongoId.IsValidMongoId(sessionIdText))
        {
            return Error("invalid session id");
        }

        var sessionId = new MongoId(sessionIdText);
        var pmcData = saveServer.GetProfile(sessionId)?.CharacterData?.PmcData;

        if (pmcData is null)
        {
            return Error("profile not found");
        }

        var action = (request.Action ?? "add").Trim().ToLowerInvariant();

        if (action is not ("add" or "sub" or "set"))
        {
            return Error("unknown action");
        }

        var amount = request.Amount ?? 0;

        if ((action is "add" or "sub") && amount <= 0)
        {
            return Error("amount must be greater than 0");
        }

        if (action == "set" && amount < 0)
        {
            return Error("amount cannot be negative");
        }

        var current = tarcoinStoreService.GetBalance(sessionId);
        var target = action switch
        {
            "add" => (long)current + amount,
            "sub" => (long)current - amount,
            _ => amount,
        };

        if (target < 0)
        {
            return Error("insufficient balance");
        }

        if (target > MaxTarcoinBalance)
        {
            return Error($"balance cannot exceed {MaxTarcoinBalance}");
        }

        var delta = target - current;
        var balance = (int)target;

        if (delta > 0)
        {
            // CreditAsync adds to the live profile and pushes both "increased" and "balance" events.
            await tarcoinStoreService.CreditAsync(sessionId, (int)delta);
        }
        else if (delta < 0)
        {
            pmcData.TarCoinBalance = balance;
            await notificationSendHelper.SendMessageAsync(
                sessionId,
                new WsExpansionsBalance
                {
                    EventType = NotificationEventType.UpdateAccountTarcoinBalance,
                    EventIdentifier = new MongoId(),
                    Balance = balance,
                }
            );
        }

        if (delta != 0)
        {
            await saveServer.SaveProfileAsync(sessionId);
            logger.Info($"[GiveUI] tarcoin {action} {amount}: {current} -> {balance} ({sessionIdText})");
        }

        return jsonUtil.Serialize(
            new
            {
                ok = true,
                balance = tarcoinStoreService.GetBalance(sessionId),
                message = $"TarCoin {current} -> {target}",
            },
            false
        );
    }

    private string Error(string message) => jsonUtil.Serialize(new { ok = false, message }, false);

    private int GetMaxLevel() => 79;

    /// <summary>Locale entries for the traders ("&lt;id&gt; Nickname" / "&lt;id&gt; FullName"), empty on failure.</summary>
    private Dictionary<string, string> LocalizedTraderNames()
    {
        try
        {
            return localeService.GetLocaleDb(CurrentLocale()) ?? new Dictionary<string, string>();
        }
        catch
        {
            return new Dictionary<string, string>();
        }
    }

    /// <summary>The configured server locale, normalised to the catalogue key ("zh-cn" becomes "ch").</summary>
    private string CurrentLocale()
    {
        try
        {
            var locale = localeService.GetDesiredServerLocale() ?? "en";

            return locale.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "ch" : locale.ToLowerInvariant();
        }
        catch
        {
            return "en";
        }
    }

    /// <summary>
    /// Last few system messages (mail) of the profile, newest first. Gives the player a receipt
    /// for everything the web UI hands out and lets us tell "command rejected" from "command ran".
    /// </summary>
    private List<object> GetRecentMail(SptProfile profile)
    {
        var found = new List<(long Time, object Entry)>();

        foreach (var (dialogId, dialogue) in profile.DialogueRecords ?? [])
        {
            foreach (var message in dialogue?.Messages ?? [])
            {
                if (message is null || message.MessageType != MessageType.SystemMessage)
                {
                    continue;
                }

                var text = message.Text ?? string.Empty;

                if (text.Length > 160)
                {
                    text = text[..160];
                }

                found.Add((
                    message.DateTime ?? 0,
                    new
                    {
                        dialog = dialogId.ToString(),
                        text,
                        items = message.Items?.Data?.Count ?? 0,
                        time = message.DateTime ?? 0,
                    }
                ));
            }
        }

        return found
            .OrderByDescending(entry => entry.Time)
            .Take(40)
            .Select(entry => entry.Entry)
            .ToList();
    }
}
