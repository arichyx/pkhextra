#!/usr/bin/env python3 -I
"""
用数据核对改版对照表（sidecar/Resources/hacks/*.json）。只读，不改 ROM。

    python3 -I tools/hackmap/check.py <改版.gba> [对照表.json]

核对什么：
  - 覆盖：ROM 里每个编号都在表里，名字一致
  - 招式：官方名字存在；属性和 ROM 一致；原版编号（1–354）的效果和原版绿宝石一样才能对应原版招式，
          效果变了就必须对应别的招式（改版换掉了这个编号）；威力/命中/PP 两项以上对不上算错
          标成“改版自创”的，如果有属性、威力、命中、PP 全一样又同字的官方招式，也算错
  - 特性：持有它的宝可梦里，至少一只官方也有这个特性
  - 道具：原版编号里携带效果和口袋都没变的，必须对应原版道具；变了的必须写明对应
原版数据来自 pret/pokeemerald，官方招式数据来自 rh-hideout/pokeemerald-expansion，第一次运行会下载到缓存目录。
有问题时退出码为 1。
"""
import json, os, re, struct, subprocess, sys, tempfile, urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
CACHE = os.path.expanduser("~/Library/Caches/PKHeXtra/hackmap")
SOURCES = {
    "battle_moves.h": "https://raw.githubusercontent.com/pret/pokeemerald/master/src/data/battle_moves.h",
    "battle_move_effects.h": "https://raw.githubusercontent.com/pret/pokeemerald/master/include/constants/battle_move_effects.h",
    "moves.h": "https://raw.githubusercontent.com/pret/pokeemerald/master/include/constants/moves.h",
    "data_items.h": "https://raw.githubusercontent.com/pret/pokeemerald/master/src/data/items.h",
    "const_items.h": "https://raw.githubusercontent.com/pret/pokeemerald/master/include/constants/items.h",
    "hold_effects.h": "https://raw.githubusercontent.com/pret/pokeemerald/master/include/constants/hold_effects.h",
    "item.h": "https://raw.githubusercontent.com/pret/pokeemerald/master/include/constants/item.h",
    "moves_info.h": "https://raw.githubusercontent.com/rh-hideout/pokeemerald-expansion/master/src/data/moves_info.h",
}

# 核对过、确认没问题的例外（改版自己改的）
MOVE_EFFECT_UPDATED = {51, 59, 74, 127, 242, 302, 310, 326, 344}  # 原版招式，改版按四代改了追加效果
MOVE_TYPE_CHANGED = {18}  # 吹飞：改版改成了飞行属性
ABILITY_NEW_HOLDER = {98}  # 滑雪（拨雪）：改版给了冰伊布，效果就是冰雹天加速

TYPES = ["NORMAL", "FIGHTING", "FLYING", "POISON", "GROUND", "ROCK", "BUG", "GHOST", "STEEL",
         "FIRE", "WATER", "GRASS", "ELECTRIC", "PSYCHIC", "ICE", "DRAGON", "DARK", "FAIRY"]


def read(name):
    path = os.path.join(CACHE, name)
    if not os.path.exists(path):
        os.makedirs(CACHE, exist_ok=True)
        print(f"下载 {SOURCES[name]}")
        with urllib.request.urlopen(SOURCES[name], timeout=60) as r:
            data = r.read()
        with open(path, "wb") as f:
            f.write(data)
    return open(path, encoding="utf-8").read()


def vanilla_moves():
    eff = {k: int(v) for k, v in re.findall(r"#define (EFFECT_\w+) (\d+)", read("battle_move_effects.h"))}
    ids = {k: int(v) for k, v in re.findall(r"#define (MOVE_\w+) (\d+)", read("moves.h"))}
    out = {}
    gen3 = TYPES[:9] + ["MYSTERY"] + TYPES[9:17]
    for name, body in re.findall(r"\[(MOVE_\w+)\]\s*=\s*\{(.*?)\n\s*\}", read("battle_moves.h"), re.S):
        t = gen3.index(re.search(r"\.type\s*=\s*TYPE_(\w+)", body).group(1))
        out[ids[name]] = (eff[re.search(r"\.effect\s*=\s*(\w+)", body).group(1)], t if t < 9 else -1 if t == 9 else t - 1)
    return out


def official_move_stats():
    """英文名 → (威力集合, 属性集合, 命中集合, PP集合)。不同世代的数值都算。"""
    out = {}
    for m in re.finditer(r"\[MOVE_\w+\]\s*=\s*\{\s*\.name\s*=\s*COMPOUND_STRING\(\"([^\"]+)\"\)(.*?)\n    \},", read("moves_info.h"), re.S):
        body = m.group(2)

        def nums(field):
            mm = re.search(r"\n\s*\." + field + r"\s*=\s*([^\n]+?),\n", body)
            if not mm:
                return set()
            expr = mm.group(1)
            return {int(x) for x in re.findall(r"(?<![A-Z_])\b(\d+)\b", expr) if f"GEN_{x}" not in expr}

        tm = re.search(r"\n\s*\.type\s*=\s*([^\n]+?),\n", body)
        types = {TYPES.index(t) for t in re.findall(r"TYPE_(\w+)", tm.group(1)) if t in TYPES} if tm else set()
        out[m.group(1).lower()] = (nums("power"), types, nums("accuracy"), nums("pp"))
    return out


def vanilla_items():
    ids, n = {}, 0
    for name, val in re.findall(r"^\s*(ITEM_\w+)(?:\s*=\s*(\w+))?\s*,", read("const_items.h"), re.M):
        if val:
            n = int(val, 0) if val[0].isdigit() else ids[val]
        ids[name] = n
        n += 1
    hold = {k: int(v, 0) for k, v in re.findall(r"#define (HOLD_EFFECT_\w+)\s+(\w+)", read("hold_effects.h"))}
    pocket = {k: int(v) for k, v in re.findall(r"#define (POCKET_\w+)\s+(\d+)", read("item.h"))}
    tm = {"TM": ids["ITEM_TM01"], "HM": ids["ITEM_HM01"]}
    out = {}
    for name, body in re.findall(r"\[(ITEM_\w+)\]\s*=\s*\{(.*?)\n    \},", read("data_items.h"), re.S):
        if name not in ids:  # 技能机器按招式命名，按顺序对应 TM01… / HM01…
            ids[name] = tm[name[5:7]]
            tm[name[5:7]] += 1
        f = dict(re.findall(r"\.(\w+)\s*=\s*([^,\n]+),", body))
        unused = re.search(r'\.name\s*=\s*_\("\?+"\)', body) is not None
        out[ids[name]] = (hold.get(f.get("holdEffect", ""), 0), pocket[f["pocket"]], unused)
    return out


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    rom_path = sys.argv[1]
    map_path = sys.argv[2] if len(sys.argv) > 2 else os.path.join(ROOT, "sidecar/Resources/hacks/漆黑的魅影.json")
    M = json.load(open(map_path, encoding="utf-8"))

    with tempfile.TemporaryDirectory() as tmp:
        dump_path = os.path.join(tmp, "dump.json")
        env = {**os.environ, "DOTNET_ROLL_FORWARD": "Major"}
        env.setdefault("DOTNET_ROOT", "/opt/homebrew/opt/dotnet/libexec")
        subprocess.run(["dotnet", "run", "-v", "q", "--project", os.path.join(ROOT, "tools/hackmap/dump"), "--", rom_path, dump_path],
                       check=True, env=env)
        D = json.load(open(dump_path, encoding="utf-8"))
    O, R = D["official"], D["rom"]
    rom = open(rom_path, "rb").read()

    def ptr(off):
        return struct.unpack_from("<I", rom, off)[0] - 0x08000000

    errors, notes = [], []

    # ── 覆盖 ──
    for sec in ("moves", "abilities", "items"):
        for k, name in R[sec].items():
            e = M[sec].get(k)
            if e is None:
                errors.append(f"{sec} {k} {name}：表里没有这一条")
            elif e[0] != name:
                errors.append(f"{sec} {k}：表里是“{e[0]}”，ROM 里是“{name}”")
        for k in M[sec]:
            if k not in R[sec]:
                errors.append(f"{sec} {k} {M[sec][k][0]}：ROM 里没有这个编号")

    # ── 招式 ──
    move_id = {n: i for i, n in enumerate(O["moves"]) if n}
    van = vanilla_moves()
    stats = official_move_stats()
    md = ptr(0x1CC)
    for k, (hack, off) in M["moves"].items():
        i = int(k)
        b = rom[md + i * 12: md + i * 12 + 12]
        effect, power, rtype, acc, pp = b[0], b[1], b[2], b[3], b[4]
        rtype = rtype if rtype < 9 else rtype - 1  # 三代属性编号：9 是“???”，后面的往前挪一位
        if not off:
            # 改版自创：如果有属性、威力、命中、PP 全一样、名字又有相同字的官方招式，可能漏了
            for n, oid in move_id.items():
                st = stats.get(O["movesEn"][oid].lower())
                if st and O["moveTypes"][oid] == rtype and power in st[0] and acc in st[2] and pp in st[3] and set(n) & set(hack) and power > 1:
                    errors.append(f"招式 {i} {hack}：标成改版自创，但和官方的 {n} 数据一样")
            continue
        oid = move_id.get(off)
        if oid is None:
            errors.append(f"招式 {i} {hack}：“{off}”不是官方招式名")
            continue
        if O["moveTypes"][oid] != rtype and i not in MOVE_TYPE_CHANGED:
            errors.append(f"招式 {i} {hack} → {off}：属性不一致（ROM {rtype}，官方 {O['moveTypes'][oid]}）")
        if i in van:
            # 效果和属性都和原版一样，才算还是原版那个招式（思念头槌换掉头锤：效果同为“可能畏缩”，属性不同）
            # 原版是“???”属性的（诅咒）只比效果：改版按五代改成了幽灵属性
            same = effect == van[i][0] and (rtype == van[i][1] or van[i][1] == -1)
            if oid == i and not same and i not in MOVE_EFFECT_UPDATED | MOVE_TYPE_CHANGED:
                errors.append(f"招式 {i} {hack} → {off}：效果或属性和原版不一样（效果 {effect}/{van[i][0]}），改版可能换掉了这个编号")
            if oid != i and same:
                errors.append(f"招式 {i} {hack} → {off}：效果和属性都和原版的 {O['moves'][i]} 一样，却对应到了别的招式")
        st = stats.get(O["movesEn"][oid].lower())
        if st:
            bad = []
            if not (power in st[0] or (power <= 1 and (st[0] & {0, 1} or max(st[0] | {0}) > 1))):
                bad.append(f"威力 {power}/{sorted(st[0])}")
            if not (acc in st[2] or (acc in (0, 100) and st[2] == {0})):
                bad.append(f"命中 {acc}/{sorted(st[2])}")
            if pp not in st[3]:
                bad.append(f"PP {pp}/{sorted(st[3])}")
            if len(bad) >= 2:
                errors.append(f"招式 {i} {hack} → {off}：数据对不上（{'，'.join(bad)}）")
            elif bad:
                notes.append(f"招式 {i} {hack} → {off}：改版调了数值（{bad[0]}）")

    # ── 特性 ──
    ability_id = {n: i for i, n in enumerate(O["abilities"]) if n}
    pers = ptr(0x1BC)
    holders = {}
    for k, nat in R["national"].items():
        if nat <= 0:
            continue
        b = rom[pers + int(k) * 28: pers + int(k) * 28 + 28]
        for a in {b[22], b[23]} - {0}:
            holders.setdefault(a, []).append(nat)
    for k, (hack, off) in M["abilities"].items():
        if not off:
            continue
        aid = ability_id.get(off)
        if aid is None:
            errors.append(f"特性 {k} {hack}：“{off}”不是官方特性名")
            continue
        hs = holders.get(int(k), [])
        if hs and not any(aid in O["speciesAbilities"].get(str(n), []) for n in hs) and int(k) not in ABILITY_NEW_HOLDER:
            errors.append(f"特性 {k} {hack} → {off}：改版里有它的 {[O['species'][n] for n in hs[:5]]} 官方都没有这个特性")

    # ── 道具 ──
    item_names = set(n for n in O["items"] if n) | set(n for n in O["items3"] if n)
    vit = vanilla_items()
    it = ptr(0x1C8)
    for k, (hack, off) in M["items"].items():
        i = int(k)
        if off and off not in item_names:
            errors.append(f"道具 {i} {hack}：“{off}”不是官方道具名")
        if i not in vit:
            continue
        b = rom[it + i * 44: it + i * 44 + 44]
        hold, pocket, unused = b[18], b[26], vit[i][2]
        same = not unused and hold == vit[i][0] and pocket == vit[i][1]
        if same and off != O["items3"][i]:
            errors.append(f"道具 {i} {hack}：数据和原版的 {O['items3'][i]} 一样，表里却写的是“{off}”")
        if not same and off == O["items3"][i] and not unused:
            errors.append(f"道具 {i} {hack}：携带效果或口袋和原版的 {O['items3'][i]} 不一样，可能是改版换掉了这个编号")

    for n in notes:
        print("  ·", n)
    print(f"\n{len(notes)} 条只是改版调了数值（不影响对应）。")
    original = [f"{k} {v[0]}" for k, v in M["moves"].items() if not v[1]]
    print(f"改版自创的招式 {len(original)} 个：{'、'.join(original)}")
    if errors:
        print(f"\n✗ {len(errors)} 个问题：")
        for e in errors:
            print("  ✗", e)
        return 1
    print("\n✓ 对照表和 ROM 数据全部对得上")
    return 0


if __name__ == "__main__":
    sys.exit(main())
