#!/usr/bin/env python3 -I
"""
Checks a hack's name table (sidecar/Resources/hacks/*.json) against data. Read-only; never modifies the ROM.

    python3 -I tools/hackmap/check.py <hack.gba> [table.json]

What is checked:
  - Coverage: every ID in the ROM is in the table, with the same name
  - Moves: the official name exists; the type matches the ROM; a vanilla ID (1–354) may map to the vanilla move only if its effect is the same as in vanilla Emerald,
          if the effect changed it must map to another move (the hack replaced this ID); two or more mismatches in power/accuracy/PP count as an error
          an entry marked "hack-original" is also an error if an official move with the same type, power, accuracy, PP and a shared character in its name exists
  - Abilities: among the species that have it, at least one also has this ability officially
  - Items: a vanilla ID whose hold effect and pocket are unchanged must map to the vanilla item; if changed, the mapping must be stated
Vanilla data comes from pret/pokeemerald and official move data from rh-hideout/pokeemerald-expansion; the first run downloads them to a cache folder.
Exit code is 1 when there are problems.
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

# Reviewed exceptions confirmed to be fine (changed by the hack itself)
MOVE_EFFECT_UPDATED = {51, 59, 74, 127, 242, 302, 310, 326, 344}  # vanilla moves whose added effect the hack changed to the Gen 4 one
MOVE_TYPE_CHANGED = {18}  # Whirlwind (吹飞): the hack made it Flying type
ABILITY_NEW_HOLDER = {98}  # Slush Rush (滑雪/拨雪): the hack gave it to Glaceon; the effect is the hail speed boost

TYPES = ["NORMAL", "FIGHTING", "FLYING", "POISON", "GROUND", "ROCK", "BUG", "GHOST", "STEEL",
         "FIRE", "WATER", "GRASS", "ELECTRIC", "PSYCHIC", "ICE", "DRAGON", "DARK", "FAIRY"]


def read(name):
    path = os.path.join(CACHE, name)
    if not os.path.exists(path):
        os.makedirs(CACHE, exist_ok=True)
        print(f"Downloading {SOURCES[name]}")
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
    """English name → (power set, type set, accuracy set, PP set). Values from every generation count."""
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
        if name not in ids:  # TMs/HMs are named after moves; map them in order to TM01… / HM01…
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

    # ── Coverage ──
    for sec in ("moves", "abilities", "items"):
        for k, name in R[sec].items():
            e = M[sec].get(k)
            if e is None:
                errors.append(f"{sec} {k} {name}: not in the table")
            elif e[0] != name:
                errors.append(f"{sec} {k}: the table has '{e[0]}' but the ROM has '{name}'")
        for k in M[sec]:
            if k not in R[sec]:
                errors.append(f"{sec} {k} {M[sec][k][0]}: this ID is not in the ROM")

    # ── Moves ──
    move_id = {n: i for i, n in enumerate(O["moves"]) if n}
    van = vanilla_moves()
    stats = official_move_stats()
    md = ptr(0x1CC)
    for k, (hack, off) in M["moves"].items():
        i = int(k)
        b = rom[md + i * 12: md + i * 12 + 12]
        effect, power, rtype, acc, pp = b[0], b[1], b[2], b[3], b[4]
        rtype = rtype if rtype < 9 else rtype - 1  # Gen 3 type numbers: 9 is "???", the rest shift down by one
        if not off:
            # Hack-original: an official move with the same type, power, accuracy, PP and a shared character in the name may have been missed
            for n, oid in move_id.items():
                st = stats.get(O["movesEn"][oid].lower())
                if st and O["moveTypes"][oid] == rtype and power in st[0] and acc in st[2] and pp in st[3] and set(n) & set(hack) and power > 1:
                    errors.append(f"Move {i} {hack}: marked hack-original, but its data is identical to official {n}")
            continue
        oid = move_id.get(off)
        if oid is None:
            errors.append(f"Move {i} {hack}: '{off}' is not an official move name")
            continue
        if O["moveTypes"][oid] != rtype and i not in MOVE_TYPE_CHANGED:
            errors.append(f"Move {i} {hack} → {off}: type mismatch (ROM {rtype}, official {O['moveTypes'][oid]})")
        if i in van:
            # Effect and type must both match vanilla for it to still be the vanilla move (Zen Headbutt replacing Headbutt: both "may flinch" but different types)
            # A vanilla "???"-type move (Curse) only compares effect: the hack made it Ghost type like Gen 5
            same = effect == van[i][0] and (rtype == van[i][1] or van[i][1] == -1)
            if oid == i and not same and i not in MOVE_EFFECT_UPDATED | MOVE_TYPE_CHANGED:
                errors.append(f"Move {i} {hack} → {off}: effect or type differs from vanilla (effect {effect}/{van[i][0]}); the hack may have replaced this ID")
            if oid != i and same:
                errors.append(f"Move {i} {hack} → {off}: effect and type both match vanilla {O['moves'][i]}, yet it maps to another move")
        st = stats.get(O["movesEn"][oid].lower())
        if st:
            bad = []
            if not (power in st[0] or (power <= 1 and (st[0] & {0, 1} or max(st[0] | {0}) > 1))):
                bad.append(f"power {power}/{sorted(st[0])}")
            if not (acc in st[2] or (acc in (0, 100) and st[2] == {0})):
                bad.append(f"accuracy {acc}/{sorted(st[2])}")
            if pp not in st[3]:
                bad.append(f"PP {pp}/{sorted(st[3])}")
            if len(bad) >= 2:
                errors.append(f"Move {i} {hack} → {off}: data doesn't match ({', '.join(bad)})")
            elif bad:
                notes.append(f"Move {i} {hack} → {off}: the hack changed the value ({bad[0]})")

    # ── Abilities ──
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
            errors.append(f"Ability {k} {hack}: '{off}' is not an official ability name")
            continue
        hs = holders.get(int(k), [])
        if hs and not any(aid in O["speciesAbilities"].get(str(n), []) for n in hs) and int(k) not in ABILITY_NEW_HOLDER:
            errors.append(f"Ability {k} {hack} → {off}: none of the species that have it in the hack ({[O['species'][n] for n in hs[:5]]}) has this ability officially")

    # ── Items ──
    item_names = set(n for n in O["items"] if n) | set(n for n in O["items3"] if n)
    vit = vanilla_items()
    it = ptr(0x1C8)
    for k, (hack, off) in M["items"].items():
        i = int(k)
        if off and off not in item_names:
            errors.append(f"Item {i} {hack}: '{off}' is not an official item name")
        if i not in vit:
            continue
        b = rom[it + i * 44: it + i * 44 + 44]
        hold, pocket, unused = b[18], b[26], vit[i][2]
        same = not unused and hold == vit[i][0] and pocket == vit[i][1]
        if same and off != O["items3"][i]:
            errors.append(f"Item {i} {hack}: data matches vanilla {O['items3'][i]}, yet the table says '{off}'")
        if not same and off == O["items3"][i] and not unused:
            errors.append(f"Item {i} {hack}: hold effect or pocket differs from vanilla {O['items3'][i]}; the hack may have replaced this ID")

    for n in notes:
        print("  ·", n)
    print(f"\n{len(notes)} entries where the hack only adjusted values (mapping unaffected).")
    original = [f"{k} {v[0]}" for k, v in M["moves"].items() if not v[1]]
    print(f"{len(original)} hack-original moves: {', '.join(original)}")
    if errors:
        print(f"\n✗ {len(errors)} problems:")
        for e in errors:
            print("  ✗", e)
        return 1
    print("\n✓ The table matches the ROM data everywhere")
    return 0


if __name__ == "__main__":
    sys.exit(main())
