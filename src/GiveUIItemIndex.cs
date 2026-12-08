using SPTarkov.DI.Annotations;
using System.Text.Encodings.Web;
using System.Text.Json;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Locales;

namespace GiveUI;

/// <summary>
/// Builds (once) a compact JSON catalogue of every item template and every global preset
/// so the web UI can search the whole item database without shipping it.
/// </summary>
[Injectable]
public class GiveUIItemIndex(
    TemplateTable templateTable,
    GlobalTable globalTable,
    LocaleService localeService,
    ISptLogger<GiveUIItemIndex> logger)
{
    /// <summary>Locales the web UI offers a switcher for (files that ship with SPT).</summary>
    public static readonly string[] Languages = ["ch", "en", "ru", "jp", "kr", "fr", "ge", "pl"];

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly Lock _lock = new();
    private readonly Dictionary<string, string> _catalogues = [];

    public void WarmUp()
    {
        _ = GetCatalogueJson(null);
    }

    /// <summary>
    /// Returns the catalogue, localised to <paramref name="language"/> (SPT locale key such as
    /// "en", "ch", "ru"). Null/unknown falls back to the server's configured locale.
    /// </summary>
    public string GetCatalogueJson(string? language)
    {
        var key = Normalise(language);

        lock (_lock)
        {
            if (_catalogues.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var build = Build(key);
            _catalogues[key] = build;
            return build;
        }
    }

    private string Normalise(string? language)
    {
        var wanted = language?.Trim().ToLowerInvariant();

        if (!string.IsNullOrEmpty(wanted))
        {
            // The browser reports zh-CN / zh-TW, SPT calls the Chinese catalogue "ch".
            if (wanted.StartsWith("zh"))
            {
                wanted = "ch";
            }

            return wanted;
        }

        try
        {
            return localeService.GetDesiredServerLocale() ?? "en";
        }
        catch
        {
            return "en";
        }
    }

    private string Build(string language)
    {
        var locale = LoadLocale(language);

        string Localise(MongoId id, string suffix, string fallback)
        {
            return locale.TryGetValue($"{id} {suffix}", out var name) && !string.IsNullOrWhiteSpace(name)
                ? name
                : fallback;
        }

        // [id, name, shortName, width, height, stackMax, parent, type, rootId, rootName]
        var items = new List<object[]>(templateTable.Items.Count);

        foreach (var (id, template) in templateTable.Items)
        {
            if (template is null || string.Equals(template.Type, "Node", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var props = template.Properties;
            var (rootId, rootTemplate) = FindRoot(template);
            var rawName = props?.Name ?? template.Name ?? string.Empty;
            var rawShortName = props?.ShortName ?? string.Empty;

            items.Add([
                id.ToString(),
                Localise(id, "Name", rawName),
                Localise(id, "ShortName", rawShortName),
                props?.Width ?? 1,
                props?.Height ?? 1,
                Math.Max(props?.StackMaxSize ?? 1, 1),
                template.Parent.ToString(),
                template.Type ?? string.Empty,
                rootId,
                rootTemplate is null ? string.Empty : Localise(rootId, "Name", rootTemplate.Name ?? string.Empty),
            ]);
        }

        // [id, name, type, rootTpl, rootName]
        var presets = new List<object[]>();

        foreach (var (id, preset) in globalTable.ItemPresets)
        {
            if (preset?.Items is null || preset.Items.Count == 0)
            {
                continue;
            }

            var rootTpl = preset.Items[0].Template;
            templateTable.Items.TryGetValue(rootTpl, out var rootTemplate);

            presets.Add([
                id.ToString(),
                preset.Name ?? string.Empty,
                preset.Type ?? string.Empty,
                rootTpl.ToString(),
                rootTemplate is null ? string.Empty : Localise(rootTpl, "Name", rootTemplate.Name ?? string.Empty),
            ]);
        }

        // [id, key, displayName] - keys are the lower case SkillTypes names the `spt profile skill` command expects.
        var skills = new List<object[]>();

        foreach (var skillType in Enum.GetValues<SkillTypes>())
        {
            var key = skillType.ToString();

            if (string.Equals(key, "None", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var displayName = locale.TryGetValue(key, out var localised) && !string.IsNullOrWhiteSpace(localised)
                ? localised
                : key;

            skills.Add([(int)skillType, key.ToLowerInvariant(), displayName]);
        }

        return JsonSerializer.Serialize(new { items, presets, skills }, SerializerOptions);
    }

    // Root node of the whole item tree ("Item"); everything descends from it, so the
    // useful grouping is the highest ancestor *below* it (Weapon, Ammo, Armor, ...).
    private const string ItemRootId = "54009119af1c881c07000029";

    private (string Id, TemplateItem? Template) FindRoot(TemplateItem template)
    {
        var current = template;
        var visited = new HashSet<MongoId>();

        for (var depth = 0; depth < 12; depth++)
        {
            var parentId = current.Parent;

            if (parentId.IsEmpty
                || string.Equals(parentId.ToString(), ItemRootId, StringComparison.OrdinalIgnoreCase)
                || !visited.Add(parentId))
            {
                break;
            }

            if (!templateTable.Items.TryGetValue(parentId, out var parent) || parent is null)
            {
                break;
            }

            current = parent;
        }

        return (current.Id.ToString(), current);
    }

    private Dictionary<string, string> LoadLocale(string language)
    {
        // GetLocaleDb falls back to English when the key is unknown, so try the requested
        // language first (zh-cn and friends map to the "ch" catalogue) and validate the result.
        foreach (var candidate in new[] { language, "ch", "en" })
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            try
            {
                var db = localeService.GetLocaleDb(candidate);

                if (db is { Count: > 0 } && db.Keys.Any(key => key.EndsWith(" Name", StringComparison.Ordinal)))
                {
                    return db;
                }
            }
            catch (Exception exception)
            {
                logger.Warning($"[GiveUI] could not load locale '{candidate}': {exception.Message}");
            }
        }

        return [];
    }
}
