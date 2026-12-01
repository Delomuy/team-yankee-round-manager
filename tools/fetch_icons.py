#!/usr/bin/env python3
"""
Fetch the model icons (the silhouettes shown next to every card) from fowlist.com into model_icons/fowlist/.

fowlist.com shows one picture per card in its list builder: <span class='platoonImageSpan'><img src="img/TS-T72.svg">
right after the card's tick box (input value="TV102"). This tool reads the same index.php pages as
tools/fetch_fowlist.py (so they come from fowlist_cache/ when that tool has run before), notes which picture each card
uses, downloads every picture once to model_icons/fowlist/<site file name> and writes
model_icons/fowlist/card_icons.json = {"icons": {card id: file name}}.

The program (ModelIcons) uses, for a model: model_icons/<card id>.png/.svg (your own picture) > the picture named in
card_icons.json > model_icons/<type letter>.png > a drawn symbol. So pictures you set yourself always win.

Cards that have no tick box of their own on the site (transports such as TU205, second stat cards) get the picture of
another card of the same nation whose name matches, else none (listed in the report).

Usage (from the project folder):
    python tools/fetch_icons.py                           # every nation
    python tools/fetch_icons.py --nations Soviet American # some nations (names as on the site)
    python tools/fetch_icons.py --refresh                 # ask the site again for pages and pictures
The report of the last run is fowlist_cache/icons_report.txt.
"""
import argparse
import json
import re
import sys
import time
import urllib.parse
import urllib.request
from pathlib import Path

SCRIPT_DIR = Path(__file__).resolve().parent
sys.path.insert(0, str(SCRIPT_DIR))
import fetch_fowlist as ff  # noqa: E402  (same folder)
import convert_units  # noqa: E402

ICON_DIR = ff.PROJECT_DIR / "model_icons" / "fowlist"
MAP_FILE = ICON_DIR / "card_icons.json"
IMG_BASE = ff.BASE + "img/"
NOT_ICONS = {"Card.svg", "clear.svg", "filter.svg", "new.svg"}

# a card's tick box, then (before the next tick box) the first picture of its platoonImageSpan
CARD_RE = re.compile(r"<input\b[^>]*?\bvalue=\"([A-Z]{1,3}\d{2,4}[a-z]?)\"[^>]*>", re.S)
SPAN_RE = re.compile(r"<span class=['\"]platoonImageSpan['\"]>\s*<img src=\"img/([^\"]+)\"", re.S)


def icons_in_page(text):
    """card id -> picture file name, for every card tick box of an index.php page."""
    out = {}
    inputs = list(CARD_RE.finditer(text))
    for i, m in enumerate(inputs):
        end = inputs[i + 1].start() if i + 1 < len(inputs) else len(text)
        s = SPAN_RE.search(text, m.end(), end)
        if s and s.group(1) not in NOT_ICONS and not s.group(1).startswith(tuple(ff.NATIONS)):
            out.setdefault(m.group(1), s.group(1))
    return out


def safe_name(name):
    """The site's file name, made safe for a file system (it has spaces and the odd quote)."""
    return re.sub(r"[^A-Za-z0-9._-]+", "_", name)


def download(name, refresh, delay, last):
    dest = ICON_DIR / safe_name(name)
    if dest.is_file() and not refresh:
        return dest, last, False
    wait = delay - (time.time() - last)
    if wait > 0:
        time.sleep(wait)
    url = IMG_BASE + urllib.parse.quote(name)
    req = urllib.request.Request(url, headers={"User-Agent": ff.USER_AGENT})
    for attempt in range(3):
        try:
            with urllib.request.urlopen(req, timeout=60) as f:
                data = f.read()
            break
        except OSError:
            if attempt == 2:
                raise
            time.sleep(5 * (attempt + 1))
    dest.write_bytes(data)
    return dest, time.time(), True


def words(s):
    return set(re.findall(r"[a-z0-9]+", s.lower())) - {"unit", "platoon", "troop", "team", "hq", "the", "and"}


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--nations", nargs="*", default=list(ff.NATIONS), help="nations as named on the site")
    ap.add_argument("--refresh", action="store_true", help="ask the site again instead of using the cache")
    ap.add_argument("--delay", type=float, default=0.5, help="seconds between requests (default 0.5)")
    args = ap.parse_args()
    unknown = [n for n in args.nations if n not in ff.NATIONS]
    if unknown:
        sys.exit(f"Unknown nation(s) {unknown}. Known: {', '.join(ff.NATIONS)}")

    report = []

    def log(msg):
        print(msg, flush=True)
        report.append(msg)

    site = ff.Site(args.delay, args.refresh, log)
    ICON_DIR.mkdir(parents=True, exist_ok=True)

    # 1. which picture each card uses, from the list builder pages ----------------------
    found = {}
    for site_name in args.nations:
        before = len(found)
        first = site.page(pd="TY", ntn=site_name)
        for book, _title in ff.read_page(first).books:
            text = site.page(pd="TY", ntn=site_name, Book=book, nOF=1)
            for k, v in icons_in_page(text).items():
                found.setdefault(k, v)
            for f in ff.read_page(text).formations:
                ftext = site.page(pd="TY", ntn=site_name, Book=book, nOF=1, F1=f["code"])
                for k, v in icons_in_page(ftext).items():
                    found.setdefault(k, v)
        log(f"{site_name}: {len(found) - before} cards with a picture")

    # 2. cards of the unit files without a picture: borrow one of a same-nation card with the most name words in common
    names = {}
    for path in ff.DATA_DIR.glob("*/*_units.json"):
        if path.name.endswith("_custom_units.json"):
            continue
        for u in json.loads(path.read_text(encoding="utf-8")).get("units", []):
            names[u["id"]] = u.get("name", "")
    borrowed, none = {}, []
    for cid in sorted(names):
        if cid in found:
            continue
        letters = re.match(r"[A-Z]+", cid).group(0)
        if ff.CARD_LETTERS.get(letters) not in args.nations:
            continue
        mine = words(names[cid])
        transport = "transport" in mine
        best, score = None, 0
        for other, icon in found.items():
            if re.match(r"[A-Z]+", other).group(0) != letters or other not in names:
                continue
            if transport and "infantry" in icon.lower():
                continue
            # words of the card's name found in the picture's file name ("bradley" in TU-M3Bradley.svg) count double
            key = re.sub(r"[^a-z0-9]", "", icon.lower().split("-", 1)[-1].rsplit(".", 1)[0])
            n = 2 * sum(1 for w in mine if len(w) > 1 and w in key) + len(mine & words(names[other]))
            if n > score:
                best, score = icon, n
        if best:
            borrowed[cid] = best
        else:
            none.append(cid)

    # 3. download every picture once ----------------------------------------------------
    last, fetched, failed = 0.0, 0, []
    for icon in sorted(set(found.values()) | set(borrowed.values())):
        try:
            _dest, last, new = download(icon, args.refresh, args.delay, last)
            fetched += int(new)
        except OSError as e:
            failed.append(f"{icon} ({e})")

    # 4. the map (merged with an earlier run's map for nations not in this run) -------------
    old = {}
    if MAP_FILE.is_file():
        old = json.loads(MAP_FILE.read_text(encoding="utf-8")).get("icons", {})
    bad = {i.split(" (")[0] for i in failed}
    icons = {k: v for k, v in old.items()
             if ff.CARD_LETTERS.get(re.match(r"[A-Z]+", k).group(0)) not in args.nations}
    for k, v in {**borrowed, **found}.items():
        if v not in bad:
            icons[k] = safe_name(v)
    convert_units.write_json(MAP_FILE, {
        "_help": "card id -> picture in this folder; made by tools/fetch_icons.py from fowlist.com. "
                 "A picture model_icons/<card id>.png (or .svg) of your own wins over this list.",
        "icons": dict(sorted(icons.items())),
    })
    log(f"pictures: {len(set(icons.values()))} in model_icons/fowlist/ ({fetched} downloaded now); "
        f"{len(icons)} cards mapped ({len(borrowed)} by a matching name)")
    if failed:
        log("could not download: " + ", ".join(failed))
    if none:
        log(f"no picture for {len(none)} card(s): " + ", ".join(none))
    (ff.CACHE_DIR / "icons_report.txt").write_text("\n".join(report) + "\n", encoding="utf-8")
    return 0


if __name__ == "__main__":
    sys.exit(main())
