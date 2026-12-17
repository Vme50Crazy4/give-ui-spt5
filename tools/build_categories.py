# -*- coding: utf-8 -*-
"""Build the item category tree (v5) for the Give UI item browser.

最终形态（2026-12-11 定版）：
  一级 11 类：武器 / 武器配件 / 装备 / 装备配件 / 弹药 / 容器 / 食物和饮料 / 药品 / 钥匙 / 通行证文件 / 其他
  二级按功能聚拢（瞄具一组、枪口一组、握把一组 ...），顺序由 SUB_ORDER / THIRD_ORDER 决定；
  paths 的先后就是网页端的显示顺序，前端不再按件数重排。
  两处手工修正表：
    ITEM_OVERRIDE  {模板ID: 目标路径}  单件物品改归类（按 ID，不按名字，改名不会失效）
    HIDE_ITEMS     {模板ID}            隐藏不可用模板（内置插板、藏身处容器、破片实体等）

用法：
  python build_categories.py <SPT database 目录> <输出目录> <ch|en>
跑两次分别生成 categories.json（ch）与 categories.en.json（en）。
"""
import collections
import io
import json
import os
import sys

sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding="utf-8", errors="replace")

DB = sys.argv[1]
OUT_DIR = sys.argv[2]
LOCALE = sys.argv[3] if len(sys.argv) > 3 else "ch"

ROOT = "54009119af1c881c07000029"

DROP = {
    "566162e44bdc2d3f298b4573",  # 组合物品
    "5661632d4bdc2d903d8b456b",  # 可堆叠物品
    "5448eb774bdc2d0a728b4567",  # 交换用物品
}

# --- key nodes -----------------------------------------------------------------
N_WEAPON = "5422acb9af1c889c16000029"
N_MODS = "5448fe124bdc2da5018b4567"
N_EQUIP = "543be5f84bdc2dd4348b456a"
N_ARMORED_EQUIP = "57bef4c42459772e8d35a53b"
N_HEADWEAR = "5a341c4086f77401f2541505"
N_HELMET = "6ae86466726040b858086332"
N_HAT = "6ae86462c493d72e98086331"
N_MASK = "6ae867bf063e50592c055ee0"
N_BALLISTIC_MASK = "6ae867bd630aa29a5c055ede"
N_GAS_MASK = "6ae867bee0a2cd1aac055edf"
N_FACE_COVER = "5a341c4686f77469e155819e"
N_FACE_SHIELDS = "6ae875046ff1388359032d4c"
N_HELMET_ARMOR = "6ae8750562ae418575032d4e"
N_HELMET_COVER = "6ae87505f242b88c62032d4d"
N_HELMET_GEAR = "6ae87504d7d0b1a8d6032d4b"
N_HELMET_HEADSET = "6ae86a506eb374e787058932"
N_PLATE_CARRIER = "6ae864769f8be12373086334"
N_CHEST_RIG = "6ae864717886424b15086333"
N_ARMOR = "5448e54d4bdc2dcc718b4568"
N_PLATES = "6ae86bbbcaa9da06590fca6d"
N_ARMOR_PLATE = "644120aa86ffbe10ee032b6f"   # 内置插板（装备自带内衬，不可拆 -> 隐藏）
N_HEADSET = "6ae86a4e6c78892bbb058931"
N_VISORS = "5448e5724bdc2ddf718b4568"
N_BACKPACK = "5448e53e4bdc2d60728b4567"
N_ARMBAND = "5b3f15d486f77432d0509248"

# 物品级覆盖（优先级最高）。归类默认跟游戏数据库 _parent，只有手册与 _parent 不一致时在这里按手册纠正。
ITEM_OVERRIDE = {
    "5f2a9575926fd9352339381f": ["武器", "突击卡宾枪"],   # Kel-Tec RFB：数据库 _parent 是精确射手步枪，游戏手册归突击卡宾枪
    # VSK-94：不覆盖 → _parent 精确射手步枪（与手册一致）
    # TKPD：不覆盖 → _parent 精确射手步枪（与手册一致）
    # AS "Val" MOD.4：不覆盖 → _parent 突击步枪（与手册、AS VAL 一致）
}


def is_grenade_ammo(nm):
    """弹药里属于榴弹/爆炸物的那部分。"""
    t = nm.strip()
    if t.startswith(("40x46", "40毫米", "25x59", "30x29")):
        return True
    if any(k in t for k in ("榴弹", "破片", "MON-50", "O-832DU", "ShG-2", "VOG-30")):
        return True
    return t in ("F1", "V40", "Airsoft", "!!!DO")

# 武器类细分
N_LMG = "6ae86460b0675a875c08632d"
N_SAW = "6ae86460b10c4a459f08632c"
N_REV_PISTOL = "6ae8645f4c3cc7e32e086329"
N_REV_SHOTGUN = "6ae8645fe91febd4b008632a"
N_REV_LAUNCHER = "6ae86460737688abd408632b"
N_MELEE = "5447e1d04bdc2dff2f8b4567"
N_THROW = "543be6564bdc2df4348b4568"

# 瞄具 / 战术设备
N_IRONSIGHT = "55818ac54bdc2d5b648b456e"
N_TACTICAL = "55818b164bdc2ddc698b456c"
N_FLASHLIGHT = "55818b084bdc2d5b648b4571"   # 原生手电筒节点，并入战术设备>手电
N_SPECIAL_SCOPE = "55818aeb4bdc2ddc698b456a"
N_NV = "5a2c3a9486f774688b05e574"          # 夜视设备（头戴，装不到枪上）
N_THERMAL = "5d21f59b6dbe99052b54ef83"     # 热成像目镜（头戴）

# 容器
N_AMMO_BOX = "543be5cb4bdc2deb348b4568"
N_AMMO = "5485a8684bdc2da71d8b4567"          # 弹药（一级）
N_MOB_CONTAINER = "5448bf274bdc2dfc2f8b456a"  # 便携式储藏箱 -> 安全箱
N_SIMPLE_CONTAINER = "5795f317245977243854e041"  # 普通储藏箱
N_RANDOM_LOOT = "62f109593b54472778797866"   # 随机物资箱
N_PORTABLE_CASE = "5448bf274bdc2dfc2f8b456a"
N_STASH = "566abbb64bdc2d144c8b457d"
N_INVENTORY = "55d720f24bdc2d88028b456d"
N_FIXED_CONTAINER = "567583764bdc2d98058b456e"
N_LOCKED = "5671435f4bdc2d96058b4569"
N_HIDEOUT_CONTAINER = "63da6da4784a55176c018dba"
N_SORTING = "6050cac987d3f925bf016837"

# 命中这些节点就不进树（工作台/仓库类占位容器，对发放没有意义）
HIDE_NODES = {N_STASH, N_INVENTORY, N_FIXED_CONTAINER, N_LOCKED, N_HIDEOUT_CONTAINER, N_SORTING}

# 节点改名（覆盖 SPT 官方译名）
RENAME = {
    N_LMG: ("机枪", "Machine guns"),
    N_SAW: ("机枪", "Machine guns"),
    N_REV_PISTOL: ("手枪", "Handguns"),
    N_REV_SHOTGUN: ("霰弹枪", "Shotguns"),
    N_REV_LAUNCHER: ("榴弹发射器", "Grenade launchers"),
    N_IRONSIGHT: ("照门", "Iron sights"),
    N_TACTICAL: ("战术设备", "Tactical devices"),
    N_PORTABLE_CASE: ("安全箱", "Secure containers"),
    N_AMMO_BOX: ("弹药包", "Ammo packs"),
}

# 挂在 Hat 节点下、但实际是头盔配件的两件基座（SPT 数据里放错了父节点）
HEADWEAR_GEAR_FIX = {
    "5a16bb52fcdbcb001a3b00dc",   # Wilcox Skull Lock 头罩基座
    "5c066ef40db834001966a595",   # Armasight 夜视镜头罩基座
}

HELMET_GEAR_NODES = {N_HELMET_ARMOR, N_HELMET_COVER, N_HELMET_GEAR, N_HELMET_HEADSET}
FACE_NODES = {N_MASK, N_BALLISTIC_MASK, N_GAS_MASK, N_FACE_COVER, N_FACE_SHIELDS}

ZH = {
    "BuiltInInserts": "内置插板", "PromoContainer": "推广物资箱", "QuestItem": "任务物品",
    "KeyMechanical": "机械钥匙", "Mask": "头套面罩", "Helmet": "头盔", "Notes": "便条",
    "Flyer": "海报", "Dogtags": "狗牌", "HelmetArmor": "头盔护甲", "Hat": "帽子",
    "PlateCarrier": "弹挂甲", "EventContainer": "活动物资箱", "AuxiliaryMod": "辅助模块",
    "ChestRig": "胸挂", "Tarko": "玩偶摆件", "ArmBand": "臂章", "Plates": "护甲插板",
    "Keycard": "钥匙卡", "RewardContainer": "奖励物资箱", "Other": "其他", "HeadSet": "耳机",
    "BallisticMask": "防弹面罩", "Tapes": "录音带", "FaceShields": "面甲",
    "OneHandedLongMelee": "单手长柄近战", "OneHandedShortMelee": "单手短柄近战",
    "ArenaContainer": "竞技场物资箱", "HideoutAreaContainer": "藏身处容器",
    "SecretExit": "秘密撤离点", "HelmetCover": "头盔罩", "BattlePassDocument": "通行证文件",
    "LocationContainer": "地点物资箱", "NightVision": "夜视仪",
    "CylinderMagazine": "转轮弹巢", "GasMask": "防毒面具", "RandomLootContainer": "随机物资箱",
    "HelmetHeadSet": "头盔耳机", "LMG": "轻机枪", "DialogItem": "对话物品", "Fuel": "燃料",
    "FaceCover": "面部防护", "Revolver": "左轮手枪", "VolumetricThrowWeapon": "投掷武器",
    "HelmetGear": "头盔配件", "SAW": "班用机枪", "RevolverPistol": "转轮手枪",
    "StationaryWeapon": "固定武器", "TwoHandedMelee": "双手近战", "ArmorPlate": "内置插板",
    "Headwear": "头部穿戴", "RepairKits": "维修套件", "Recorder": "录音机",
    "Completable": "任务交付物", "ThermalVision": "热成像仪",
    "SpringDrivenCylinder": "弹簧弹巢", "SortingTable": "分拣台", "RocketLauncher": "火箭筒",
    "Compass": "指南针", "CultistAmulet": "邪教徒护符", "PlantingKits": "布设工具",
    "MarkOfUnknown": "无名者印记", "Multitools": "多功能工具", "RadioTransmitter": "无线电发信机",
    "PortableRangeFinder": "便携测距仪", "Rocket": "火箭弹", "RevolverLauncher": "转轮榴弹发射器",
    "RevolverShotgun": "转轮霰弹枪", "ArmoredEquipment": "护甲装备", "Armor": "护甲",
    "Backpack": "背包", "Visors": "眼镜", "Earpiece": "耳机",
}

EN = {
    "BuiltInInserts": "Built-in plates", "PromoContainer": "Promo container", "QuestItem": "Quest items",
    "KeyMechanical": "Mechanical keys", "Mask": "Masks", "Helmet": "Helmets", "Notes": "Notes",
    "Flyer": "Flyers", "Dogtags": "Dog tags", "HelmetArmor": "Helmet armor", "Hat": "Hats",
    "PlateCarrier": "Plate carriers", "EventContainer": "Event container", "AuxiliaryMod": "Auxiliary mods",
    "ChestRig": "Chest rigs", "Tarko": "Figurines", "ArmBand": "Armbands", "Plates": "Armor plates",
    "Keycard": "Keycards", "RewardContainer": "Reward container", "Other": "Other", "HeadSet": "Headsets",
    "BallisticMask": "Ballistic masks", "Tapes": "Audio tapes", "FaceShields": "Face shields",
    "OneHandedLongMelee": "One-handed long melee", "OneHandedShortMelee": "One-handed short melee",
    "ArenaContainer": "Arena container", "HideoutAreaContainer": "Hideout container",
    "SecretExit": "Secret exits", "HelmetCover": "Helmet covers", "BattlePassDocument": "Battle pass docs",
    "LocationContainer": "Location container", "NightVision": "Night vision",
    "CylinderMagazine": "Cylinder magazines", "GasMask": "Gas masks", "RandomLootContainer": "Random loot container",
    "HelmetHeadSet": "Helmet headset", "LMG": "Light machine guns", "DialogItem": "Dialog items", "Fuel": "Fuel",
    "FaceCover": "Face covers", "Revolver": "Revolvers", "VolumetricThrowWeapon": "Throwables",
    "HelmetGear": "Helmet gear", "SAW": "Squad automatic weapons", "RevolverPistol": "Revolver pistols",
    "StationaryWeapon": "Stationary weapons", "TwoHandedMelee": "Two-handed melee", "ArmorPlate": "Built-in plates",
    "Headwear": "Headwear", "RepairKits": "Repair kits", "Recorder": "Recorders",
    "Completable": "Hand-in items", "ThermalVision": "Thermal vision",
    "SpringDrivenCylinder": "Spring cylinder magazines", "SortingTable": "Sorting table",
    "RocketLauncher": "Rocket launchers", "Compass": "Compasses", "CultistAmulet": "Cultist amulets",
    "PlantingKits": "Planting kits", "MarkOfUnknown": "Mark of the Unknown", "Multitools": "Multitools",
    "RadioTransmitter": "Radio transmitters", "PortableRangeFinder": "Range finders", "Rocket": "Rockets",
    "RevolverLauncher": "Revolver launchers", "RevolverShotgun": "Revolver shotguns",
    "ArmoredEquipment": "Armored equipment", "Armor": "Armor", "Backpack": "Backpacks",
    "Visors": "Eyewear", "Earpiece": "Headsets",
}

BAD = {"", "item", "node", "no name"}
NONZH = LOCALE not in ("ch", "zh")


def load(p):
    with open(p, encoding="utf-8") as f:
        return json.load(f)


items = load(os.path.join(DB, "templates", "items.json"))
zh = load(os.path.join(DB, "locales", "global", "ch.json"))
en = load(os.path.join(DB, "locales", "global", "en.json"))
loc = load(os.path.join(DB, "locales", "global", f"{LOCALE}.json"))

parent = {k: (v.get("_parent") or "") for k, v in items.items()}
types = {k: (v.get("_type") or "") for k, v in items.items()}


def armor_class(tid):
    p = (items.get(tid) or {}).get("_props") or {}
    try:
        return int(p.get("armorClass") or 0)
    except Exception:
        return 0


def raw_name(i):
    t = items.get(i) or {}
    n = t.get("_name")
    if n and n.strip().lower() not in BAD:
        return n.strip()
    p = t.get("_props") or {}
    n = p.get("Name")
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
    return (ZH if not NONZH else EN).get(raw, raw)


def cat_name(node_id):
    """分类名：先查改名表，再走正常取名。"""
    hit = RENAME.get(node_id)
    if hit:
        return hit[1] if NONZH else hit[0]
    return display_name(node_id)


def node_chain(tid):
    out, cur, seen = [], tid, set()
    while cur in items and cur not in seen:
        seen.add(cur)
        out.append(cur)
        cur = parent[cur]
        if not cur or cur == ROOT:
            break
    return list(reversed(out))


def is_tactical_light(tid):
    """战术设备三分类：有手电 + 有镭射 / 只有镭射 / 只有手电。"""
    name = display_name(tid)
    low = name.lower()
    has_light = any(k in name for k in ("手电", "照明", "补光")) or "light" in low or "flashlight" in low
    has_laser = any(k in name for k in ("激光", "镭射", "LAM", "Laser")) or "laser" in low or "lam" in low
    if has_light and has_laser:
        return "镭射手电"
    if has_light:
        return "手电"
    return "镭射设备"


def is_nvg_mount(tid):
    """装在头盔装置槽上的夜视/热成像转接基座。"""
    name = display_name(tid)
    low = name.lower()
    if any(k in name for k in ("夜视仪支架", "夜视仪基座", "NVG 基座", "NVG基座", "夜视基座")):
        return True
    return ("nvg" in low or "nvd" in low) and "mount" in low


names = {}
paths = []
path_ids = {}
item_path = {}
_virtual = {}


def vid(path_names):
    key = tuple(path_names)
    cid = _virtual.get(key)
    if cid is None:
        cid = "v" + format(len(_virtual) + 1, "x")
        _virtual[key] = cid
        names[cid] = path_names[-1]
    return cid


# 「其他」里要提成一级的节点（按 ID 判定，避免中英名差异）
PROMOTE_IDS = {
    "543be6674bdc2df1348b4569",   # 食物和饮料
    "543be5664bdc2dd4348b4569",   # 药品
    "543be5e94bdc2df1348b4568",   # 钥匙
    "6a28212a0368f4438b0d0a45",   # 通行证文件
}

# 「其他」里要提成一级的二级名（食物和饮料 / 药品 / 钥匙 / 通行证文件 / 弹药）
PROMOTE = {
    "食物和饮料": ["食物和饮料"],
    "药品": ["药品"],
    "钥匙": ["钥匙"],
    "通行证文件": ["通行证文件"],
    "弹药": ["弹药", "弹药"],
    "弹药包": ["弹药", "弹药包"],
}


PROMOTE_NAMES_TOP = set()


def emit(tid, name_path, keep_ids=()):
    ov = ITEM_OVERRIDE.get(tid)
    if ov:
        name_path = ov
    elif len(name_path) >= 2 and name_path[0] == "其他":
        pr = PROMOTE.get(name_path[1])
        if pr:
            name_path = pr + list(name_path[2:])
        elif name_path[1] in PROMOTE_NAMES_TOP:          # 走节点 ID 提前标记的情况
            name_path = [name_path[1]] + list(name_path[2:])
    ids = [vid(name_path[:i]) for i in range(1, len(name_path) + 1)]
    key = tuple(ids) + tuple(keep_ids)
    idx = path_ids.get(key)
    if idx is None:
        idx = len(paths)
        path_ids[key] = idx
        paths.append(list(ids) + list(keep_ids))
    item_path[tid] = idx


def leaf_label(chain_ids):
    for c in reversed(chain_ids):
        if types.get(c) == "Node":
            n = cat_name(c)
            if n:
                return n
    return ""


# 手雷的破片实体模板（不是能投出去的手雷本体），按用户要求隐藏
HIDE_ITEMS = {
    "69dd0de23dfe95d9e70b5ebb",   # TarCoin（Expansions Hub 余额，改由档案页 TarCoin 面板管理，不在物品栏发放）
    "63b35f281745dd52341e5da7",   # F1 Shrapnel
    "67654a6759116d347b0bfb86",   # V40 破片
    "5996f6cb86f774678763a6ca",   # RGD-5破片手榴弹
    "5996f6fc86f7745e585b4de3",   # M67破片手榴弹
}

for tid in items:
    if types[tid] == "Node" or tid == ROOT or tid in HIDE_ITEMS:
        continue

    chain = [c for c in node_chain(tid) if types.get(c) == "Node" and c not in DROP]
    if not chain:
        continue
    idset = set(chain)

    # ---- 无用容器：整条跳过 ------------------------------------------------
    if idset & HIDE_NODES:
        continue

    # ---- 武器 --------------------------------------------------------------
    if N_MELEE in idset:
        after = chain[chain.index(N_MELEE) + 1:]
        tail = leaf_label(after)
        emit(tid, ["武器", "近战武器"] + ([tail] if tail and tail != "近战武器" else []))
        continue
    if N_THROW in idset:
        after = chain[chain.index(N_THROW) + 1:]
        tail = leaf_label(after)
        emit(tid, ["武器", "投掷武器"] + ([tail] if tail and tail != "投掷武器" else []))
        continue
    if N_WEAPON in idset:
        after = [c for c in chain if c != N_WEAPON]
        tail = leaf_label(after) if after else ""
        emit(tid, ["武器"] + ([tail] if tail and tail != "武器" else []))
        continue

    # ---- 武器配件 ----------------------------------------------------------
    if N_MODS in idset:
        # 头戴夜视 / 热成像 -> 头盔配件
        if N_NV in idset:
            emit(tid, ["装备配件", "头盔配件", "夜视仪"])
            continue
        if N_THERMAL in idset:
            emit(tid, ["装备配件", "头盔配件", "热成像仪"])
            continue
        # 战术设备：不再分子类，统一进「战术设备」（含原生手电筒节点）
        if N_TACTICAL in idset or N_FLASHLIGHT in idset:
            emit(tid, ["武器配件", "战术设备"])
            continue
        after = chain[chain.index(N_MODS) + 1:]
        tail = leaf_label(after)
        # 头盔上的夜视基座（原生挂在导轨基座下）
        if is_nvg_mount(tid):
            emit(tid, ["装备配件", "头盔配件", "夜视仪基座"])
            continue
        emit(tid, ["武器配件"] + ([tail] if tail else []))
        continue

    # ---- 装备配件 ----------------------------------------------------------
    if tid in HEADWEAR_GEAR_FIX:
        emit(tid, ["装备配件", "头盔配件"])
        continue
    if idset & HELMET_GEAR_NODES:
        after = [c for c in chain if c in HELMET_GEAR_NODES][0]
        tail = leaf_label([c for c in chain if chain.index(c) > chain.index(after)])
        emit(tid, ["装备配件", "头盔配件"] + ([tail] if tail and tail != "头盔配件" else []))
        continue
    if N_PLATES in idset:
        tail = leaf_label(chain[chain.index(N_PLATES) + 1:])
        emit(tid, ["装备配件", "护甲插板"] + ([tail] if tail and tail != "护甲插板" else []))
        continue
    if N_ARMOR_PLATE in idset:
        continue   # 内置插板：装备自带内衬，不可拆，隐藏

    # ---- 装备本体 ----------------------------------------------------------
    if N_HELMET in idset:
        emit(tid, ["装备", "头盔"])
        continue
    if N_HAT in idset:
        emit(tid, ["装备", "头盔"] if armor_class(tid) > 0 else ["装备", "帽子"])
        continue
    if N_FACE_COVER in idset or N_MASK in idset or idset & FACE_NODES:
        if N_BALLISTIC_MASK in idset:
            emit(tid, ["装备", "面部装备", "防弹面罩"])
        elif N_GAS_MASK in idset:
            emit(tid, ["装备", "面部装备", "防毒面具"])
        else:
            emit(tid, ["装备", "面部装备", "面罩"])
        continue
    if N_PLATE_CARRIER in idset:
        emit(tid, ["装备", "弹挂甲"])
        continue
    if N_CHEST_RIG in idset:
        emit(tid, ["装备", "胸挂"])
        continue
    if N_ARMOR in idset:
        emit(tid, ["装备", "护甲"])
        continue
    if N_HEADSET in idset:
        emit(tid, ["装备", "耳机"])
        continue
    if N_VISORS in idset:
        emit(tid, ["装备", "眼镜"])
        continue
    if N_BACKPACK in idset:
        emit(tid, ["装备", "背包"])
        continue
    if N_ARMBAND in idset:
        emit(tid, ["装备", "臂章"])
        continue
    if N_ARMORED_EQUIP in idset or N_EQUIP in idset or N_HEADWEAR in idset:
        tail = leaf_label([c for c in chain if c in (N_ARMORED_EQUIP,)])
        emit(tid, ["装备", tail or "其他装备"])
        continue

    # ---- 弹药（一级）/ 容器（一级）------------------------------------------
    if N_MOB_CONTAINER in idset:
        emit(tid, ["容器", "安全箱"])
        continue
    if N_SIMPLE_CONTAINER in idset:
        emit(tid, ["容器", "普通储藏箱"])
        continue
    if N_RANDOM_LOOT in idset:
        emit(tid, ["容器", "随机物资箱"])
        continue
    if N_AMMO_BOX in idset:
        emit(tid, ["弹药", "弹药包"])
        continue
    if N_AMMO in idset:
        emit(tid, ["弹药", "榴弹" if is_grenade_ammo(display_name(tid)) else "弹药"])
        continue

    # ---- 其他：沿用原生一级 + 二级 ------------------------------------------
    top = cat_name(chain[0])
    if not top:
        continue
    rest = [c for c in chain[1:] if cat_name(c)]
    sub = cat_name(rest[0]) if rest else ""
    if chain[0] in PROMOTE_IDS:
        emit(tid, [top] + ([sub] if sub and sub != top else []))
        continue
    emit(tid, ["其他", top] + ([sub] if sub and sub != top else []))

# ---- 二级顺序：功能相近的排在一起 ------------------------------------------
TOP_ORDER = ["武器", "武器配件", "装备", "装备配件", "弹药", "容器", "食物和饮料", "药品", "钥匙", "通行证文件", "其他"]
SUB_ORDER = [
    # 武器
    "突击步枪", "手枪", "冲锋枪", "霰弹枪", "精确射手步枪", "突击卡宾枪", "狙击步枪",
    "榴弹发射器", "机枪", "固定武器", "火箭筒", "近战武器", "投掷武器",
    # 武器配件：瞄具一组 -> 枪口一组 -> 握把 -> 枪管/护木/枪托 -> 弹匣 -> 机匣 -> 导轨 -> 功能件 -> 战术设备
    "瞄准镜", "突击瞄准镜", "反射式瞄具", "紧凑型反射式瞄具", "特种观瞄", "照门",
    "消焰器", "消音器", "组合膛口制退器",
    "手枪式握把", "前握把",
    "枪管", "护木", "枪托",
    "弹匣", "转轮弹巢", "弹簧弹巢",
    "机匣", "导轨基座",
    "辅助模块", "拉机柄", "导气箍", "脚架",
    "战术设备", "手电筒", "下挂式榴弹发射器",
    # 装备
    "头盔", "帽子", "面部装备", "弹挂甲", "胸挂", "护甲", "背包", "眼镜", "臂章", "耳机",
    # 装备配件
    "头盔配件", "护甲插板",
    # 弹药
    "弹药", "弹药包", "榴弹",
    # 容器
    "安全箱", "普通储藏箱", "随机物资箱",
]
SUB_RANK = {n: i for i, n in enumerate(SUB_ORDER)}
TOP_RANK = {n: i for i, n in enumerate(TOP_ORDER)}
# 三级顺序（不在表里的保持插入序）
THIRD_ORDER = ["面罩", "防弹面罩", "防毒面具"]
THIRD_RANK = {n: i for i, n in enumerate(THIRD_ORDER)}


def sort_key(idx):
    p = paths[idx]
    top = names[p[0]]
    sub = names[p[1]] if len(p) > 1 else ""
    third = names[p[2]] if len(p) > 2 else ""
    return (TOP_RANK.get(top, len(TOP_ORDER)), SUB_RANK.get(sub, len(SUB_ORDER)),
            THIRD_RANK.get(third, len(THIRD_ORDER)), idx)


order = sorted(range(len(paths)), key=sort_key)
remap = {old: new for new, old in enumerate(order)}
paths = [paths[i] for i in order]
item_path = {t: remap[i] for t, i in item_path.items()}

# ---- 非中文界面：把硬编码中文类目名换成对应英文 ----------------------------
if NONZH:
    LNAME = {
        "武器": display_name(N_WEAPON) or "Weapons",
        "武器配件": display_name(N_MODS) or "Weapon mods",
        "装备": display_name(N_EQUIP) or "Equipment",
        "装备配件": "Equipment mods",
        "其他": "Other",
        "突击步枪": "Assault rifle",
        "精确射手步枪": "Marksman rifle",
        "突击卡宾枪": "Assault carbine",
        "头盔": display_name(N_HELMET) or "Helmets",
        "帽子": display_name(N_HAT) or "Hats",
        "护甲": display_name(N_ARMOR) or "Armor vests",
        "弹挂甲": display_name(N_PLATE_CARRIER) or "Plate carriers",
        "胸挂": display_name(N_CHEST_RIG) or "Chest rigs",
        "眼镜": display_name(N_VISORS) or "Eyewear",
        "面部装备": "Face gear",
        "面罩": "Face covers",
        "防弹面罩": "Ballistic masks",
        "防毒面具": "Gas masks",
        "背包": display_name(N_BACKPACK) or "Backpacks",
        "耳机": display_name(N_HEADSET) or "Headsets",
        "臂章": display_name(N_ARMBAND) or "Armbands",
        "头盔配件": "Helmet gear",
        "护甲插板": display_name(N_PLATES) or "Armor plates",
        "其他装备": "Other equipment",
        "头套面罩": "Face covers",
        "近战武器": "Melee weapons",
        "投掷武器": display_name(N_THROW) or "Throwables",
        "照门": "Iron sights",
        "战术设备": "Tactical devices",
        "镭射手电": "Laser + light",
        "镭射设备": "Lasers",
        "手电": "Flashlights",
        "安全箱": "Secure containers",
        "弹药包": "Ammo packs",
        "夜视仪": "Night vision",
        "热成像仪": display_name(N_THERMAL) or "Thermal",
        "夜视仪基座": "NVG mounts",
        "机枪": "Machine guns",
        "弹药": display_name(N_AMMO) or "Ammo",
        "榴弹": "Grenades",
        "容器": "Containers",
        "普通储藏箱": "Stash containers",
        "随机物资箱": "Loot containers",
        "食物和饮料": "Food and drink",
        "药品": "Meds",
        "钥匙": "Keys",
        "通行证文件": "Passes",
        "护甲插板": display_name(N_PLATES) or "Armor plates",
    }
    for key in list(names):
        if names[key] in LNAME:
            names[key] = LNAME[names[key]]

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
print("top-level:")
for n, c in top.most_common(30):
    print(f"  {c:>5}  {n}")

print("二级明细（武器/武器配件/装备配件）:")
lvl2 = collections.Counter()
for tid, idx in item_path.items():
    p = paths[idx]
    top_n = names[p[0]]
    if len(p) > 1 and top_n not in ("其他",):
        lvl2[(top_n, names[p[1]])] += 1
for (t, s), c in sorted(lvl2.items(), key=lambda x: (TOP_RANK.get(x[0][0], 9), SUB_RANK.get(x[0][1], 999))):
    print(f"  {c:>5}  {t} > {s}")
