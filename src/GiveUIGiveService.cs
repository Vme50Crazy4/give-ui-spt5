using SPTarkov.DI.Annotations;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils.Cloners;

namespace GiveUI;

/// <summary>
/// Handles the three give operations that SPT itself does not offer:
/// giving a saved weapon/equipment build by preset id, and cloning an item that
/// already exists somewhere in the player profile.
/// </summary>
[Injectable]
public class GiveUIGiveService(
    ISptLogger<GiveUIGiveService> logger,
    PresetHelper presetHelper,
    ItemHelper itemHelper,
    MailSendService mailSendService,
    SaveServer saveServer,
    ICloner cloner)
{
    private const string MailTitle = "Give UI";

    /// <summary>Root template used by the game for a saved equipment build (a virtual
    /// "equipment" container that holds the slots: headwear, armor, rig, backpack, weapons).
    /// It cannot exist in a stash, so it is swapped for its children before mailing.</summary>
    private const string EquipmentContainerTpl = "55d7217a4bdc2d86028b456d";

    /// <summary>
    /// Gives a preset by id. The id can be a global item preset (weapons / equipment
    /// shipped with the game) or one of the builds the player saved themselves.
    /// </summary>
    public string GivePreset(MongoId sessionId, string presetId)
    {
        if (!MongoId.IsValidMongoId(presetId))
        {
            return $"Invalid preset id: {presetId}";
        }

        var id = new MongoId(presetId);
        var profile = saveServer.GetProfile(sessionId);
        var pmcData = profile?.CharacterData?.PmcData;

        if (pmcData is null)
        {
            return "Profile not found";
        }

        if (presetHelper.IsPreset(id))
        {
            var preset = presetHelper.GetPreset(id);

            if (preset?.Items is null || preset.Items.Count == 0)
            {
                return $"Preset {presetId} has no items";
            }

            return SendItemsToPlayer(sessionId, pmcData, preset.Items, $"preset '{preset.Name}'");
        }

        var weaponBuild = profile?.UserBuildData?.WeaponBuilds?.FirstOrDefault(build => build.Id == id);

        if (weaponBuild?.Items is { Count: > 0 })
        {
            return SendItemsToPlayer(
                sessionId,
                pmcData,
                weaponBuild.Items,
                $"weapon build '{weaponBuild.Name}'"
            );
        }

        var equipmentBuild = profile?.UserBuildData?.EquipmentBuilds?.FirstOrDefault(build => build.Id == id);

        if (equipmentBuild?.Items is { Count: > 0 })
        {
            return SendItemsToPlayer(
                sessionId,
                pmcData,
                equipmentBuild.Items,
                $"equipment build '{equipmentBuild.Name}'",
                promoteEquipmentRoot: true
            );
        }

        return $"Preset {presetId} not found";
    }

    private string SendItemsToPlayer(MongoId sessionId, PmcData pmcData, List<Item> source, string label, bool promoteEquipmentRoot = false)
    {
        var cloned = cloner.Clone(source);

        if (cloned is null)
        {
            return "Failed to clone items";
        }

        var items = itemHelper.ReplaceIDs(cloned, pmcData, pmcData.InsuredItems).ToList();

        if (items.Count == 0)
        {
            return "Failed to build items";
        }

        if (promoteEquipmentRoot)
        {
            // an equipment build is rooted on the virtual "equipment" container; drop it and
            // let every slot item (weapon, armor, rig, helmet, backpack ...) be its own root
            var container = items.FirstOrDefault(item =>
                string.Equals(item.Template.ToString(), EquipmentContainerTpl, StringComparison.OrdinalIgnoreCase)
            );

            if (container is not null)
            {
                foreach (var child in items.Where(item => item.ParentId is { } parent && parent == container.Id).ToList())
                {
                    child.ParentId = null;
                    child.SlotId = null;
                }

                items.Remove(container);
            }
        }

        // anything still pointing at a parent that is not part of the set becomes a root
        var ids = items.Select(item => item.Id).ToHashSet();

        foreach (var item in items)
        {
            if (item.ParentId is { } parentId && !ids.Contains(parentId))
            {
                item.ParentId = null;
                item.SlotId = null;
            }
        }

        FillDurability(items);

        mailSendService.SendSystemMessageToPlayer(sessionId, MailTitle, items, null, null);
        logger.Info($"[GiveUI] gave {label} ({items.Count} items) to {sessionId}");

        return $"Gave {label} ({items.Count} items)";
    }

    /// <summary>
    /// Builds are saved with whatever wear the item had when the player saved them, so a
    /// preset handed out "fresh" used to arrive at 40% and jam after two mags. Top every
    /// repairable item (weapons, armour, plates, helmets) back up to its maximum.
    /// </summary>
    private static void FillDurability(List<Item> items)
    {
        foreach (var item in items)
        {
            var repairable = item.Upd?.Repairable;

            if (repairable?.MaxDurability is not { } max || max <= 0)
            {
                continue;
            }

            repairable.Durability = max;
        }
    }

    public string GiveCopyOfProfileItem(MongoId sessionId, string itemId)
    {
        if (!MongoId.IsValidMongoId(itemId))
        {
            return $"Invalid item id: {itemId}";
        }

        var pmcData = saveServer.GetProfile(sessionId)?.CharacterData?.PmcData;

        if (pmcData?.Inventory?.Items is null)
        {
            return "Profile not found";
        }

        var target = new MongoId(itemId);
        var root = pmcData.Inventory.Items.FirstOrDefault(item => item.Id == target);

        if (root is null)
        {
            return $"Item {itemId} not found in profile";
        }

        var subtree = CollectSubtree(pmcData.Inventory.Items, target);

        var cloned = cloner.Clone(subtree);

        if (cloned is null)
        {
            return "Failed to clone item";
        }

        var items = itemHelper.ReplaceIDs(cloned, pmcData, pmcData.InsuredItems).ToList();

        if (items.Count == 0)
        {
            return "Failed to build item";
        }

        items[0].ParentId = null;

        mailSendService.SendSystemMessageToPlayer(sessionId, MailTitle, items, null, null);
        logger.Info($"[GiveUI] gave a copy of profile item {itemId} ({items.Count} items) to {sessionId}");

        return $"Gave a copy of the item ({items.Count} items)";
    }

    private static List<Item> CollectSubtree(List<Item> allItems, MongoId rootId)
    {
        var result = new List<Item>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>();
        queue.Enqueue(rootId.ToString());

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();

            if (!seen.Add(current))
            {
                continue;
            }

            var item = allItems.FirstOrDefault(candidate =>
                string.Equals(candidate.Id.ToString(), current, StringComparison.OrdinalIgnoreCase));

            if (item is null)
            {
                continue;
            }

            result.Add(item);

            foreach (var child in allItems.Where(candidate =>
                         string.Equals(candidate.ParentId, current, StringComparison.OrdinalIgnoreCase)))
            {
                queue.Enqueue(child.Id.ToString());
            }
        }

        return result;
    }
}
