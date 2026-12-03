"""One-off (2026-12-03): card_models/ -> 5 shared skies and 3 shared infantry bases per base size.
Copies the chosen files to their shared names, rewrites index.json, moves every per-card sky and team base file
(and the old index.json) to _backup_per_card_2026-12-03/. Nothing is deleted. Usage: share_assets.py <card_models>"""
import json, os, shutil, sys

ROOT = sys.argv[1]
BACKUP = os.path.join(ROOT, "_backup_per_card_2026-12-03")
SKIES = ["TFI102", "TFI109", "TSY102", "TIR107", "TS174"]                  # sky/sky_1 .. sky_5
BASES = {"small": ["team_wgermany_ce385c646edc", "team_us_2a6f591096bd", "team_belgium_571d232d2dcd"],
         "medium": ["team_us_b174aa289c35", "team_finland_9e8cfc99fecc", "team_anzac_8467adeccb49"],
         "large": ["team_egermany_3222bdea7387", "team_britain_e545326d12b5", "team_finland_aa0ae6ba1ee4"]}


def pick(text, n):
    """The fixed rule: sum of the text's bytes modulo n (same card -> same pick; next card id -> usually another)."""
    return sum(text.encode("utf-8")) % n


def sky_name(cid):
    return f"sky/sky_{pick(cid, len(SKIES)) + 1}.webp"


def base_name(cid, team_index, size):
    return f"models/team_base_{size}_{(sum(cid.encode('utf-8')) + team_index) % len(BASES[size]) + 1}"


def main():
    idx_path = os.path.join(ROOT, "index.json")
    text = open(idx_path, encoding="utf-8").read()
    index = json.loads(text)
    assert json.dumps(index, indent=0) == text, "index.json not in export_models.py's format"
    if os.path.exists(BACKUP):
        sys.exit("backup folder exists already")
    os.makedirs(os.path.join(BACKUP, "sky"))
    os.makedirs(os.path.join(BACKUP, "models"))
    shutil.copy2(idx_path, os.path.join(BACKUP, "index.json"))
    # shared copies
    for i, cid in enumerate(SKIES):
        shutil.copy2(os.path.join(ROOT, "sky", cid + ".webp"), os.path.join(ROOT, "sky", f"sky_{i + 1}.webp"))
    for size, names in BASES.items():
        for i, name in enumerate(names):
            new = f"team_base_{size}_{i + 1}"
            g = json.load(open(os.path.join(ROOT, "models", name + ".gltf"), encoding="utf-8"))
            assert len(g["buffers"]) == 1 and g["buffers"][0]["uri"] == name + ".bin"
            src = open(os.path.join(ROOT, "models", name + ".gltf"), encoding="utf-8").read()
            dst = src.replace('"' + name + '.bin"', '"' + new + '.bin"')
            assert dst.count('"' + new + '.bin"') == 1
            open(os.path.join(ROOT, "models", new + ".gltf"), "w", encoding="utf-8", newline="").write(dst)
            shutil.copy2(os.path.join(ROOT, "models", name + ".bin"), os.path.join(ROOT, "models", new + ".bin"))
            shutil.copy2(os.path.join(ROOT, "models", name + ".mats.json"), os.path.join(ROOT, "models", new + ".mats.json"))
    # index
    old_skies, old_teams = set(), set()
    for cid, e in index["cards"].items():
        if e.get("sky"):
            old_skies.add(e["sky"])
            e["sky"] = sky_name(cid)
        for ti, t in enumerate(e.get("teams") or []):
            old_teams.add(t["model"])
            t["model"] = base_name(cid, ti, t["base"]) + ".gltf"
    with open(idx_path + ".tmp", "w") as f:
        json.dump(index, f, indent=0)
    os.replace(idx_path + ".tmp", idx_path)
    # move the per-card files (all of them, the chosen originals too: their shared copies are in use now)
    moved = 0
    for rel in sorted(old_skies):
        shutil.move(os.path.join(ROOT, rel), os.path.join(BACKUP, rel))
        moved += 1
    for rel in sorted(old_teams):
        for ext in (".gltf", ".bin", ".mats.json"):
            p = os.path.join(ROOT, rel[:-5] + ext)
            if os.path.exists(p):
                shutil.move(p, os.path.join(BACKUP, rel[:-5] + ext))
                moved += 1
    print(f"skies {len(old_skies)} -> {len(SKIES)}, team files {len(old_teams)} -> 9, moved {moved} files")


if __name__ == "__main__":
    main()
