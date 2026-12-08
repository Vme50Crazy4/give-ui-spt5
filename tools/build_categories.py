"""Build a fine-grained item category tree for the Give UI item browser.

Reads the SPT template database (items.json) plus the SPT global locales, walks each
real item's category ancestry, drops the meaningless technical roots and writes a
compact JSON next to the web UI:

    { "v": 1,
      "names": { "<catId>": "<display name>" },
      "paths": [ ["<catId>", ...], ... ],
      "items": { "<tplId>": <pathIndex> } }

Usage:  python build_categories.py [locale]      (locale default: ch)
"""
import json
import os
import sys
import collections
import io

sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding="utf-8", errors="replace")

DB = r"H:/Client.1.3.5.1.48982/SPT_Runtime/SPT_Data/database"
OUT_DIR = r"H:/Client.1.3.5.1.48982/SPT_Runtime/user/mods/GiveUI/wwwroot"
ROOT = "54009119af1c881c07000029"
LOCALE = sys.argv[1] if len(sys.argv) > 1 else "ch"

# Technical roots that carry no meaning for a human looking for an item.
DROP = {
    "566162e44bdc2d3f298b4573",  # 组合物品
    "5661632d4bdc2d903d8b456b",  # 可堆叠物品
    "5448eb774bdc2d0a728b4567",  # 交换用物品
}

# Nodes the SPT locale files never got a name for (the client shows nothing, so the
# raw template name is an English identifier). Hand-mapped to readable Chinese.
ZH = {
    "BuiltInInserts": "内置插板",
    "PromoContainer": "推广物资箱",
    "QuestItem": "任务物品",
    "KeyMechanical": "机械钥匙",
    "Mask": "头套面罩",
    "Helmet": "头盔",
    "Notes": "便条",
    "Flyer": "海报",
    "Dogtags": "狗牌",
    "HelmetArmor": "头盔护甲",
    "Hat": "帽子",
    "PlateCarrier": "板甲携具",
    "EventContainer": "活动物资箱",
    "AuxiliaryMod": "辅助模块",
    "ChestRig": "胸挂",
    "Tarko": "玩偶摆件",
    "ArmBand": "臂章",
    "Plates": "插板",
    "Keycard": "钥匙卡",
    "RewardContainer": "奖励物资箱",
    "Other": "其他",
    "HeadSet": "耳机",
    "BallisticMask": "防弹面罩",
    "Tapes": "录音带",
    "FaceShields": "面甲",
    "OneHandedLongMelee": "单手长柄近战",
    "OneHandedShortMelee": "单手短柄近战",
    "ArenaContainer": "竞技场物资箱",
    "HideoutAreaContainer": "藏身处容器",
    "SecretExit": "秘密撤离点",
    "HelmetCover": "头盔罩",
    "BattlePassDocument": "通行证文件",
    "LocationContainer": "地点物资箱",
    "NightVision": "夜视仪",
    "CylinderMagazine": "转轮弹巢",
    "GasMask": "防毒面具",
    "RandomLootContainer": "随机物资箱",
    "HelmetHeadSet": "头盔耳机",
    "LMG": "轻机枪",
    "DialogItem": "对话物品",
    "Fuel": "燃料",
    "FaceCover": "面部防护",
    "Revolver": "左轮手枪",
    "VolumetricThrowWeapon": "投掷武器",
    "HelmetGear": "头盔配件",
    "SAW": "班用机枪",
    "RevolverPistol": "转轮手枪",
    "StationaryWeapon": "固定武器",
    "TwoHandedMelee": "双手近战",
    "ArmorPlate": "护甲插板",
    "Headwear": "头部穿戴",
    "RepairKits": "维修套件",
    "Recorder": "录音机",
    "Completable": "任务交付物",
    "ThermalVision": "热成像仪",
    "SpringDrivenCylinder": "弹簧弹巢",
    "SortingTable": "分拣台",
    "RocketLauncher": "火箭筒",
    "Compass": "指南针",
    "CultistAmulet": "邪教徒护符",
    "PlantingKits": "布设工具",
    "MarkOfUnknown": "无名者印记",
    "Multitools": "多功能工具",
    "RadioTransmitter": "无线电发信机",
    "PortableRangeFinder": "便携测距仪",
    "Rocket": "火箭弹",
    "RevolverLauncher": "转轮榴弹发射器",
    "RevolverShotgun": "转轮霰弹枪",
}

# English labels for the same nodes (the SPT English locale also has no name for them).
EN = {
    "BuiltInInserts": "Insert plates",
    "PromoContainer": "Promo container",
    "QuestItem": "Quest items",
    "KeyMechanical": "Mechanical keys",
    "Mask": "Masks & face covers",
    "Helmet": "Helmets",
    "Notes": "Notes",
    "Flyer": "Flyers",
    "Dogtags": "Dog tags",
    "HelmetArmor": "Helmet armor",
    "Hat": "Hats",
    "PlateCarrier": "Plate carriers",
    "EventContainer": "Event container",
    "AuxiliaryMod": "Auxiliary mods",
    "ChestRig": "Chest rigs",
    "Tarko": "Figurines",
    "ArmBand": "Armbands",
    "Plates": "Armor plates",
    "Keycard": "Keycards",
    "RewardContainer": "Reward container",
    "Other": "Other",
    "HeadSet": "Headsets",
    "BallisticMask": "Ballistic masks",
    "Tapes": "Audio tapes",
    "FaceShields": "Face shields",
    "OneHandedLongMelee": "One-handed long melee",
    "OneHandedShortMelee": "One-handed short melee",
    "ArenaContainer": "Arena container",
    "HideoutAreaContainer": "Hideout container",
    "SecretExit": "Secret exits",
    "HelmetCover": "Helmet covers",
    "BattlePassDocument": "Battle pass documents",
    "LocationContainer": "Location container",
    "NightVision": "Night vision",
    "CylinderMagazine": "Cylinder magazines",
    "GasMask": "Gas masks",
    "RandomLootContainer": "Random loot container",
    "HelmetHeadSet": "Helmet headset",
    "LMG": "Light machine guns",
    "DialogItem": "Dialog items",
    "Fuel": "Fuel",
    "FaceCover": "Face covers",
    "Revolver": "Revolvers",
    "VolumetricThrowWeapon": "Throwables",
    "HelmetGear": "Helmet gear",
    "SAW": "Squad automatic weapons",
    "RevolverPistol": "Revolver pistols",
    "StationaryWeapon": "Stationary weapons",
    "TwoHandedMelee": "Two-handed melee",
    "ArmorPlate": "Armor plates",
    "Headwear": "Headwear",
    "RepairKits": "Repair kits",
    "Recorder": "Recorders",
    "Completable": "Hand-in items",
    "ThermalVision": "Thermal vision",
    "SpringDrivenCylinder": "Spring cylinder magazines",
    "SortingTable": "Sorting table",
    "RocketLauncher": "Rocket launchers",
    "Compass": "Compasses",
    "CultistAmulet": "Cultist amulets",
    "PlantingKits": "Planting kits",
    "MarkOfUnknown": "Mark of the Unknown",
    "Multitools": "Multitools",
    "RadioTransmitter": "Radio transmitters",
    "PortableRangeFinder": "Range finders",
    "Rocket": "Rockets",
    "RevolverLauncher": "Revolver launchers",
    "RevolverShotgun": "Revolver shotguns",
}

BAD = {"", "item", "node", "no name"}


def load(p):
    with open(p, encoding="utf-8") as f:
        return json.load(f)


items = load(os.path.join(DB, "templates", "items.json"))
zh = load(os.path.join(DB, "locales", "global", "ch.json"))
en = load(os.path.join(DB, "locales", "global", "en.json"))
loc = load(os.path.join(DB, "locales", "global", f"{LOCALE}.json"))

parent = {k: (v.get("_parent") or "") for k, v in items.items()}
types = {k: (v.get("_type") or "") for k, v in items.items()}


def raw_name(i):
    t = items.get(i) or {}
    p = t.get("_props") or {}
    for n in (p.get("Name"), t.get("_name")):
        if n and n.strip().lower() not in BAD and not n.strip().startswith("_"):
            return n.strip()
    return ""


def display_name(i):
    for src in (loc, zh, en):
        n = src.get(i + " Name")
        if n and n.strip().lower() not in BAD:
            return n.strip()
    raw = raw_name(i)
    if not raw:
        return ""
    # the client shows nothing for these nodes, so the raw value is an identifier
    if LOCALE in ("ch", "zh"):
        return ZH.get(raw, raw)
    return EN.get(raw, raw)


def node_chain(tid):
    out, cur, seen = [], tid, set()
    while cur in items and cur not in seen:
        seen.add(cur)
        out.append(cur)
        cur = parent[cur]
        if not cur or cur == ROOT:
            break
    return list(reversed(out))


names = {}
paths = []
path_ids = {}
item_path = {}

for tid in items:
    if types[tid] == "Node" or tid == ROOT:
        continue

    chain = [c for c in node_chain(tid) if types.get(c) == "Node"]
    keep = []
    for c in chain:
        if c in DROP:
            continue
        n = display_name(c)
        if not n:
            continue
        names[c] = n
        keep.append(c)

    if not keep:
        continue

    key = tuple(keep)
    idx = path_ids.get(key)
    if idx is None:
        idx = len(paths)
        path_ids[key] = idx
        paths.append(list(key))
    item_path[tid] = idx

payload = {"v": 1, "locale": LOCALE, "names": names, "paths": paths, "items": item_path}

suffix = "" if LOCALE == "ch" else f".{LOCALE}"
out = os.path.join(OUT_DIR, f"categories{suffix}.json")
with open(out, "w", encoding="utf-8") as f:
    json.dump(payload, f, ensure_ascii=False, separators=(",", ":"))
    f.write("\n")

print(f"locale={LOCALE} items={len(item_path)} paths={len(paths)} names={len(names)}")
print(f"wrote {out} ({os.path.getsize(out) / 1024:.0f} KB)")

top = collections.Counter()
for tid, idx in item_path.items():
    top[names[paths[idx][0]]] += 1
print("top-level groups:")
for n, c in top.most_common(30):
    print(f"  {c:>5}  {n}")
