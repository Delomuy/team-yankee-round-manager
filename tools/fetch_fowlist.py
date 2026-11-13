#!/usr/bin/env python3
"""
Fetch Team Yankee cards and formations from fowlist.com into the program's data folders.

How fowlist.com is read (no login needed):
  * index.php?pd=TY&ntn=<nation>                 -> the nation's books
  * index.php?pd=TY&ntn=<nation>&Book=<book>&nOF=1 -> support units (Sup-N boxes) and the formations (F1 buttons)
  * ...&F1=<formation code>                      -> the formation diagram: boxes F1-N, black box = compulsory,
                                                    the box heading = group, the box's cards = OR choices
  * fetchPlatoonDetails.php (POST {"codes": [...]}) -> the cards as JSON: stats, sizes, options and weapons
The cards are written as FowList list text (data/<prefix>/<prefix>_units.txt, the same layout as the copies made by
hand) and converted with tools/convert_units.py into data/<prefix>/<prefix>_units.json; the army-list fields
(max_copies, exclusive_with, formation_only) already in that file are kept, and so are cards of that file the site
no longer has (named in the report). Formations are merged into
data/<prefix>/<prefix>_formation_data.json:
  * a formation with the same HQ that is blank (no slots) or was made by this tool -> filled / updated, id kept
  * a formation with the same HQ that you made or changed by hand              -> kept as it is (reported)
  * anything else                                                               -> added
Your own cards (<prefix>_custom_units.json) are never touched; they still replace fetched cards with the same id.

Every page is cached in fowlist_cache/ (not in the repository), so running again does not ask the site again unless
--refresh is given. Requests are made one at a time with a pause (--delay) to go easy on the site.
Files that are replaced are copied to fowlist_cache/backup/<date-time>/ first.

Usage (from the project folder):
    python tools/fetch_fowlist.py                          # every nation
    python tools/fetch_fowlist.py --nations Canadian Dutch # some nations (names as on the site)
    python tools/fetch_fowlist.py --dry-run                # fetch and report, write nothing in data/
    python tools/fetch_fowlist.py --refresh                # ignore the cache
The report of the last run is fowlist_cache/report.txt.
"""
import argparse
import datetime
import hashlib
import html
import json
import re
import shutil
import sys
import time
import urllib.parse
import urllib.request
from html.parser import HTMLParser
from pathlib import Path

SCRIPT_DIR = Path(__file__).resolve().parent
PROJECT_DIR = SCRIPT_DIR.parent
DATA_DIR = PROJECT_DIR / "data"
CACHE_DIR = PROJECT_DIR / "fowlist_cache"
sys.path.insert(0, str(SCRIPT_DIR))
import convert_units  # noqa: E402  (same folder)

BASE = "https://fowlist.com/ty/"
USER_AGENT = "Mozilla/5.0 (compatible; TY-helper card tool)"
SOURCE_NOTE = "fowlist.com (tools/fetch_fowlist.py)"

# nation as on the site -> (nation name used in the cards, folder / file prefix)
NATIONS = {
    "ANZAC": ("ANZAC", "anzac"),
    "British": ("British", "britain"),
    "Belgian": ("Belgian", "belgium"),
    "Canadian": ("Canadian", "canada"),
    "Cuban": ("Cuban", "cuba"),
    "Czechoslovak": ("Czechoslovak", "czech"),
    "Danish": ("Danish", "denmark"),
    "French": ("French", "french"),
    "Finnish": ("Finnish", "finland"),
    "West German": ("WestGerman", "wgermany"),
    "Iraqi": ("Iraqi", "iraq"),
    "Iranian": ("Iranian", "iran"),
    "Israel": ("Israeli", "israel"),
    "Dutch": ("Dutch", "netherlands"),
    "Norwegian": ("Norwegian", "norway"),
    "Polish": ("Polish", "poland"),
    "Soviet": ("Soviet", "ussr"),
    "Swedish": ("Swedish", "sweden"),
    "Syrian": ("Syrian", "syria"),
    "American": ("American", "us"),
    "East German": ("EastGerman", "egermany"),
}

# letters of a card code -> the nation (as on the site) it belongs to; the same letters as the nation's book codes
CARD_LETTERS = {
    "TAU": "ANZAC", "TNZ": "ANZAC", "TB": "British", "TBE": "Belgian", "TCA": "Canadian", "TCU": "Cuban",
    "TCZ": "Czechoslovak", "TDK": "Danish", "TF": "French", "TFI": "Finnish", "TG": "West German", "TIQ": "Iraqi",
    "TIR": "Iranian", "TIS": "Israel", "TNL": "Dutch", "TNO": "Norwegian", "TPL": "Polish", "TS": "Soviet",
    "TSV": "Swedish", "TSY": "Syrian", "TU": "American", "TV": "East German",
}

CODE_RE = re.compile(r"^[A-Z]{1,3}\d{2,4}[a-z]?$")
REF_RE = re.compile(r"\b(T[A-Z]{0,3}\d{3}[a-z]?)\b")      # card codes named in sizes / options (TS126, TAU110)
RATING_RE = re.compile(r"^\d-\d-\d$")


# --------------------------------------------------------------------------
# HTTP with a cache
# --------------------------------------------------------------------------
class Site:
    def __init__(self, delay, refresh, log):
        self.delay = delay
        self.refresh = refresh
        self.log = log
        self.requests = 0
        self._last = 0.0
        (CACHE_DIR / "pages").mkdir(parents=True, exist_ok=True)

    def _cache_path(self, key):
        return CACHE_DIR / "pages" / (hashlib.sha1(key.encode("utf-8")).hexdigest() + ".txt")

    def _fetch(self, key, request):
        path = self._cache_path(key)
        if path.is_file() and not self.refresh:
            return path.read_text(encoding="utf-8")
        wait = self.delay - (time.time() - self._last)
        if wait > 0:
            time.sleep(wait)
        for attempt in range(3):
            try:
                with urllib.request.urlopen(request, timeout=90) as f:
                    text = f.read().decode("utf-8", "replace")
                break
            except OSError as e:
                if attempt == 2:
                    raise
                self.log(f"  retrying ({e})")
                time.sleep(5 * (attempt + 1))
        self._last = time.time()
        self.requests += 1
        path.write_text(text, encoding="utf-8")
        return text

    def page(self, **params):
        url = BASE + "index.php?" + urllib.parse.urlencode(params)
        return self._fetch(url, urllib.request.Request(url, headers={"User-Agent": USER_AGENT}))

    def platoons(self, codes):
        body = json.dumps({"codes": sorted(codes)}).encode("utf-8")
        key = "POST fetchPlatoonDetails " + body.decode("utf-8")
        req = urllib.request.Request(BASE + "fetchPlatoonDetails.php", data=body, method="POST",
                                     headers={"User-Agent": USER_AGENT, "Content-Type": "application/json"})
        text = self._fetch(key, req)
        data = json.loads(text)
        if not data.get("success"):
            raise RuntimeError(f"fetchPlatoonDetails failed for {codes}: {data}")
        return data


# --------------------------------------------------------------------------
# Reading the list builder pages
# --------------------------------------------------------------------------
class PageReader(HTMLParser):
    """Collects what the tool needs from an index.php page:
    books (Book select), formations (F1 buttons), support codes (Sup-N inputs) and formation boxes (F1-N)."""

    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.books = []            # [(code, title)]
        self.formations = []       # [{"code", "name", "division"}]
        self.support = []          # card codes
        self.boxes = {}            # box number -> {"group", "compulsory", "units"}
        self.box_order = []
        self._select = None
        self._option = None
        self._button = None        # formation button being read
        self._in_div_title = False
        self._box = None           # current F1-N box number
        self._want_group = False

    def handle_starttag(self, tag, attrs):
        a = {k: (v or "") for k, v in attrs}
        if tag == "select":
            self._select = a.get("name", "")
        elif tag == "option" and self._select == "Book":
            self._option = [a.get("value", ""), ""]
        elif tag == "button" and a.get("name") == "F1" and a.get("value"):
            self._button = {"code": a["value"], "texts": [], "division": ""}
        elif tag == "span" and self._button is not None and "div_title" in a.get("class", ""):
            self._in_div_title = True
        elif tag == "div":
            m = re.match(r"^F1-(\d+)box$", a.get("id", ""))
            if m:
                self._box = int(m.group(1))
                self.boxes[self._box] = {"group": "", "compulsory": False, "units": []}
                self.box_order.append(self._box)
                self._want_group = True
            elif re.match(r"^Sup-\d+box$", a.get("id", "")):
                self._box = None
            elif self._box is not None and "blackbox" in a.get("class", "").split():
                self.boxes[self._box]["compulsory"] = True
        elif tag == "b" and self._want_group:
            self._want_group = "reading"
        elif tag == "input":
            name, value = a.get("name", ""), a.get("value", "")
            if re.match(r"^Sup-\d+$", name) and CODE_RE.match(value):
                self.support.append(value)
            m = re.match(r"^F1-(\d+)$", name)
            if m and CODE_RE.match(value):
                box = self.boxes.setdefault(int(m.group(1)), {"group": "", "compulsory": False, "units": []})
                if int(m.group(1)) not in self.box_order:
                    self.box_order.append(int(m.group(1)))
                if value not in box["units"]:
                    box["units"].append(value)

    def handle_endtag(self, tag):
        if tag == "select":
            self._select = None
        elif tag == "option" and self._option is not None:
            code, title = self._option[0], " ".join(self._option[1].split())
            if code:
                self.books.append((code, title))
            self._option = None
        elif tag == "span" and self._in_div_title:
            self._in_div_title = False
        elif tag == "button" and self._button is not None:
            b = self._button
            texts = [t for t in b["texts"] if t and t != b["code"] and not RATING_RE.match(t) and t != b["division"]]
            self.formations.append({"code": b["code"], "name": " ".join(texts).strip(), "division": b["division"]})
            self._button = None
        elif tag == "b" and self._want_group == "reading":
            self._want_group = False

    def handle_data(self, data):
        text = " ".join(data.split())
        if self._option is not None:
            self._option[1] += data
        if self._button is not None and text:
            if self._in_div_title:
                self._button["division"] = (self._button["division"] + " " + text).strip()
            else:
                self._button["texts"].append(text)
        if self._want_group == "reading" and self._box is not None and text:
            self.boxes[self._box]["group"] = (self.boxes[self._box]["group"] + " " + text).strip()


def read_page(text):
    p = PageReader()
    p.feed(text)
    return p


# --------------------------------------------------------------------------
# Cards: JSON from the site -> FowList list text (the layout convert_units.py reads)
# --------------------------------------------------------------------------
def clean(s):
    return html.unescape(str(s or "")).replace("\r", "").strip()


def lines_of(s):
    return [x.strip() for x in clean(s).split("\n") if x.strip()]


TYPE_WORDS = ("unit", "formation", "attachment", "team", "aircraft", "helicopter")


def keywords_line(p):
    """The card's keyword line with its unit type first. Some cards on the site start with an empty entry
    (", Gun Unit") or have no unit type at all ("Amphibious, Infra-Red (IR)"): the type is then made from teamType."""
    words = [w.strip() for w in clean(p.get("Keywords", "")).split(",") if w.strip()]
    if not words or not any(t in words[0].lower() for t in TYPE_WORDS):
        typed = [w for w in words if any(t in w.lower() for t in TYPE_WORDS)]
        if typed:
            words.remove(typed[0])
            words.insert(0, typed[0])
        else:
            words.insert(0, f"{clean(p.get('teamType', '')) or 'Tank'} Unit")
    return ", ".join(words)


def save_lines(p):
    """Armour / save lines; "Gun Unit 4+" -> "Gun Save 4+" (the form tools/convert_units.py reads)."""
    out = []
    for line in lines_of(p.get("ARMOUR_SAVE", "")):
        m = re.match(r"^(\w+)\s+Unit\s+(\d\+)$", line)
        out.append(f"{m.group(1)} Save {m.group(2)}" if m else line)
    return out


def card_text(p, configs, options, weapons_by_team, warn, extra_teams=()):
    code = p["code"]
    # "0x Challenger 2 (CAM)" rows are not sizes; a card without sizes that is not an HQ is a second stat card that
    # another card points to (TB102a Chieftain Stillbrew, TB302c Challenger 2 (CAM)): make it an attachment so it is
    # not bought on its own
    configs = [c for c in configs if not re.match(r"^0+x\b", clean(c.get("configuration", "")))]
    keywords = keywords_line(p)
    first = keywords.split(",")[0]
    if not configs and not any(w in first.lower() for w in ("formation", "attachment")) and "unit" in first.lower():
        keywords = re.sub(r"\bUnit\b", "Attachment", first, count=1, flags=re.I) + keywords[len(first):]
    out = [f"{clean(p['title'])} {code}", keywords,
           "TACT. \tTERR. DASH \tCROSS C. DASH \tROAD DASH \tCROSS",
           " \t".join(clean(p.get(k, "")) for k in ("TACTICAL", "TERRAIN_DASH", "CROSS_COUNTRY_DASH", "ROAD_DASH",
                                                    "CROSScheck")),
           ""]
    for c in configs:
        rows = lines_of(c.get("configuration", ""))
        if not rows:
            continue
        cost = str(c.get("cost", "")).strip()
        dyn = str(c.get("dynamicPoints", "") or "").strip()
        if dyn and not dyn.isdigit():
            warn(f"{code}: dynamic points {dyn!r} not understood, left out")
            dyn = ""
        pts = f"({cost}/dynamic: {dyn} points)" if dyn and dyn != cost else f"({cost} points)"
        rows[-1] = f"{rows[-1]} {pts}"
        out += ["    " + r for r in rows]
    if configs:
        out.append("")
    if options:
        out += ["    " + clean(o["description"]) for o in options]
        out.append("")
    teams = list(extra_teams)
    for t in clean(p.get("teams", "")).split("|"):
        teams.append(t)
    for c in configs:
        teams += clean(c.get("teams", "")).split("|")
    for o in options:
        teams += clean(o.get("teams", "")).split("|")
    out.append("weapon. \tRange \th. ROF \tm. ROF \tAT \tFP \tNote")
    seen = set()
    for t in teams:
        for w in weapons_by_team.get(t.strip().lower(), []):
            name = clean(w.get("weapon", ""))
            if not name or name in seen:
                continue
            seen.add(name)
            out.append(" \t".join([name, clean(w.get("ranges", "")), clean(w.get("haltedROF", "")),
                                   clean(w.get("movingROF", "")), clean(w.get("antiTank", "")),
                                   clean(w.get("firePower", "")), clean(w.get("notes", ""))]))
    out.append("\t")
    for k in ("MOTIVATION", "SKILL", "IS_HIT_ON"):
        out += lines_of(p.get(k, ""))
    out += save_lines(p)
    return "\n".join(out)


def related_teams(code, platoons, configs, options=None, weapons=None):
    """Teams for a card that lists none on the site.
    Transports (TU205): the name other cards give it, "4x M2 Bradley (TU205)" -> "M2 Bradley", also in options
    ("& BTR-D (TS159)"). Second stat cards (TU180z = the IPM1 of the TU180 HQ, TB102a = Chieftain Stillbrew): the teams
    of the main card's sizes that are not the main card's own team, else all of them."""
    named = []
    # the words just before "(CODE)", after the last "with" / "&" / "in" / "Nx": "Replace all M113 with BTR-60 (TIR108)"
    pat = re.compile(r"([^,()\n]*?)\s*\(" + re.escape(code) + r"\)")
    texts = [clean(c.get("configuration", "")) for lst in configs.values() for c in lst]
    texts += [clean(o.get("description", "")) for lst in (options or {}).values() for o in lst]
    for text in texts:
        for line in text.split("\n"):
            for m in pat.finditer(line.strip()):
                name = re.split(r"\bwith\b|&|\bin\b|\b\d+x\s", m.group(1), flags=re.I)[-1].strip()
                name = re.sub(r"^(?:(?:a|an|the|up to \w+|\d+x?|one|two|three|four|five|six|eight)\s+)+", "",
                              name, flags=re.I)
                for n in (name, name[:-1] if name.endswith("s") else ""):      # "Pickup Trucks" -> "Pickup Truck"
                    if n and n not in named:
                        named.append(n)
    known = [n for n in named if weapons is None or n.lower() in weapons]
    if known:
        return known
    base = re.sub(r"[a-z]+$", "", code)
    for other in [base] + sorted(c for c in configs if c != code and re.sub(r"[a-z]+$", "", c) == base):
        if other == code or other not in configs:
            continue
        own = set()
        for p in platoons.get(other, []):
            own |= {t.strip().lower() for t in clean(p.get("teams", "")).split("|") if t.strip()}
        teams = []
        for c in configs[other]:
            teams += [t.strip() for t in clean(c.get("teams", "")).split("|") if t.strip()]
        rest = [t for t in teams if t.lower() not in own]
        if rest or teams:
            return rest or teams
    return []


# --------------------------------------------------------------------------
# The run
# --------------------------------------------------------------------------
def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--nations", nargs="*", default=list(NATIONS), help="nations as named on the site")
    ap.add_argument("--dry-run", action="store_true", help="fetch and report only; write nothing in data/")
    ap.add_argument("--refresh", action="store_true", help="ask the site again instead of using fowlist_cache/")
    ap.add_argument("--delay", type=float, default=1.0, help="seconds between requests (default 1)")
    ap.add_argument("--data", help="write into this folder instead of the project's data/ (to compare first)")
    args = ap.parse_args()
    global DATA_DIR
    if args.data:
        DATA_DIR = Path(args.data).resolve()
    unknown = [n for n in args.nations if n not in NATIONS]
    if unknown:
        sys.exit(f"Unknown nation(s) {unknown}. Known: {', '.join(NATIONS)}")

    report = []

    def log(msg):
        print(msg, flush=True)
        report.append(msg)

    site = Site(args.delay, args.refresh, log)

    # 1. books, support units and formations of every nation ------------------------------
    found = {}          # site nation -> {"codes": [...], "formations": [...]}
    for site_name in args.nations:
        nation, prefix = NATIONS[site_name]
        first = read_page(site.page(pd="TY", ntn=site_name))
        books = first.books
        log(f"{site_name}: books {', '.join(f'{c} {t}' for c, t in books) or 'none'}")
        codes, formations = [], []
        for book, title in books:
            pg = read_page(site.page(pd="TY", ntn=site_name, Book=book, nOF=1))
            for c in pg.support:
                if c not in codes:
                    codes.append(c)
            for f in pg.formations:
                if any(x["code"] == f["code"] for x in formations):
                    continue
                fp = read_page(site.page(pd="TY", ntn=site_name, Book=book, nOF=1, F1=f["code"]))
                slots = []
                for n in fp.box_order:
                    b = fp.boxes[n]
                    if b["units"]:
                        slots.append({"n": n, **b})
                f["book"] = title
                f["slots"] = slots
                formations.append(f)
                for s in slots:
                    for c in s["units"]:
                        if c not in codes:
                            codes.append(c)
            log(f"  {book}: {len(pg.support)} support cards, {len(pg.formations)} formations")
        found[site_name] = {"codes": codes, "formations": formations}

    # 2. the cards (plus transports and option cards they name) ------------------------
    wanted = set(c for v in found.values() for c in v["codes"])
    platoons, configs, options, weapons = {}, {}, {}, {}
    asked = set()
    while wanted - asked:
        batch = sorted(wanted - asked)[:25]
        asked |= set(batch)
        data = site.platoons(batch)
        for p in data.get("platoon", []):
            platoons.setdefault(p["code"], [])
            if all(x.get("autoid") != p.get("autoid") for x in platoons[p["code"]]):
                platoons[p["code"]].append(p)
            asked.add(p["code"])
        for c in data.get("config", []):
            lst = configs.setdefault(c["platoon"], [])
            if all(x.get("autoid") != c.get("autoid") for x in lst):
                lst.append(c)
            for ref in REF_RE.findall(clean(c.get("configuration", "")) + " " + clean(c.get("attachment", ""))):
                wanted.add(ref)
        for o in data.get("options", []):
            lst = options.setdefault(o["code"], [])
            if all(x["description"] != o["description"] for x in lst):
                lst.append(o)
            for ref in REF_RE.findall(clean(o.get("description", ""))):
                wanted.add(ref)
        for w in data.get("weapons", []):
            lst = weapons.setdefault(clean(w.get("team", "")).lower(), [])
            if all(clean(x.get("weapon")) != clean(w.get("weapon")) for x in lst):
                lst.append(w)
    missing = sorted(c for c in asked if c not in platoons)
    log(f"cards: {len(platoons)} fetched ({site.requests} requests to the site this run)"
        + (f"; no card on the site for {', '.join(missing)}" if missing else ""))

    # 3. which nation each card belongs to: the nation whose card letters it has (CARD_LETTERS) --------
    # A card of a nation that is not in this run (TG135a, a West German helicopter, named by an American card) is left
    # to that nation's own file; a card with letters of no known nation stays with the nation that lists it.
    letters = lambda c: re.match(r"[A-Z]+", c).group(0)
    owned = {n: [] for n in found}
    def assign(code, site_name):
        if any(code in v for v in owned.values()):
            return
        owner = CARD_LETTERS.get(letters(code), site_name)
        if owner in owned:
            owned[owner].append(code)
    for site_name, v in found.items():
        for c in v["codes"]:
            assign(c, site_name)
    for c in sorted(platoons):                       # transports / option cards named by the cards above
        if not any(c in v for v in owned.values()):
            for site_name, v in found.items():
                if any(c in REF_RE.findall(" ".join(clean(x.get("configuration", "")) + " " + clean(x.get("attachment", ""))
                                                    for x in configs.get(o, [])) + " " +
                                           " ".join(clean(x.get("description", "")) for x in options.get(o, [])))
                       for o in v["codes"]):
                    assign(c, site_name)
                    break

    # 4. write the files -------------------------------------------------------------
    stamp = datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
    backup = CACHE_DIR / "backup" / stamp
    for site_name, v in found.items():
        nation, prefix = NATIONS[site_name]
        folder = DATA_DIR / prefix
        warnings = []
        blocks = []
        for code in owned[site_name]:
            for p in platoons.get(code, []):
                own = [t.strip().lower() for t in clean(p.get("teams", "")).split("|") if t.strip()]
                has_own = any(t in weapons for t in own) or bool(configs.get(code))
                extra = () if has_own else related_teams(code, platoons, configs, options, weapons)
                blocks.append(card_text(p, configs.get(code, []), options.get(code, []), weapons, warnings.append,
                                        extra))
        text = "\n".join(blocks) + "\n"
        n_forms = len(v["formations"])
        if args.dry_run:
            log(f"{site_name} -> {nation} ({prefix}): {len(blocks)} cards, {n_forms} formations (dry run)")
            for w in warnings:
                log(f"  warning: {w}")
            continue
        folder.mkdir(parents=True, exist_ok=True)
        txt = folder / f"{prefix}_units.txt"
        js = folder / f"{prefix}_units.json"
        fm = folder / f"{prefix}_formation_data.json"
        for f in (txt, js, fm):
            if f.is_file():
                (backup / prefix).mkdir(parents=True, exist_ok=True)
                shutil.copy2(f, backup / prefix / f.name)
        previous = []
        if js.is_file():
            previous = json.loads(js.read_text(encoding="utf-8")).get("units", [])
        if blocks:
            txt.write_text(text, encoding="utf-8")
            units, _ = convert_units.convert_files([txt], js, nation, False, warnings.append)
            # cards of the old file that the site no longer has stay (formations or armies may use them)
            ids = {u["id"] for u in units}
            gone = [u for u in previous if u.get("id") not in ids]
            if gone:
                units = units + gone
                convert_units.write_json(js, {"units": units})
                log(f"  kept {len(gone)} card(s) of the old file that the site does not have: "
                    + ", ".join(u["id"] for u in gone))
        else:
            units = previous
        merged = merge_formations(fm, nation, prefix, v["formations"], log)
        log(f"{site_name} -> data/{prefix}/: {len(units)} cards, {n_forms} formations from the site ({merged})")
        for w in warnings:
            log(f"  warning: {w}")
    if not args.dry_run and backup.exists():
        log(f"replaced files were copied to {backup}")
    (CACHE_DIR / "report.txt").write_text("\n".join(report) + "\n", encoding="utf-8")
    return 0


# --------------------------------------------------------------------------
# Formations
# --------------------------------------------------------------------------
def slot_id(group, n):
    g = re.sub(r"[^a-z0-9]+", "_", group.lower()).strip("_") or "slot"
    return f"{g}_{n}"


def build_formation(f, nation, prefix, fid):
    slots = list(f["slots"])
    hq = ""
    hq_slot = next((s for s in slots if s["group"].lower().startswith("headquarters")), None)
    if hq_slot is None and slots and f["code"] in slots[0]["units"]:
        hq_slot = slots[0]
    if hq_slot is not None:
        hq = f["code"] if f["code"] in hq_slot["units"] else hq_slot["units"][0]
        slots.remove(hq_slot)
    else:
        hq = f["code"]
    out = {
        "id": fid,
        "name": f["name"],
        "division": f.get("division", ""),
        "hq": hq,
        "slots": [{"id": slot_id(s["group"], s["n"]), "group": s["group"].title(), "compulsory": s["compulsory"],
                   "units": s["units"]} for s in slots],
        "exclusive": [],
        "_source": SOURCE_NOTE,
        "_fowlist": {"code": f["code"], "book": f.get("book", "")},
    }
    if hq_slot is not None and len(hq_slot["units"]) > 1:
        out["_hq_choices"] = hq_slot["units"]
    return out


def merge_formations(path, nation, prefix, fetched, log):
    if path.is_file():
        doc = json.loads(path.read_text(encoding="utf-8"))
    else:
        doc = {"nation": nation, "formations": []}
    if "_help" not in doc:
        ref = PROJECT_DIR / "data" / "ussr" / "ussr_formation_data.json"
        if ref.is_file():
            doc = {"_help": json.loads(ref.read_text(encoding="utf-8")).get("_help", []), **doc}
    doc["nation"] = nation
    have = doc.get("formations", [])
    used_ids = {f["id"] for f in have}
    added = updated = kept = 0
    for f in fetched:
        new = build_formation(f, nation, prefix, "")
        same = [x for x in have if x.get("hq") == new["hq"] or x.get("_fowlist", {}).get("code") == f["code"]]
        target = None
        for x in same:
            if x.get("_source") == SOURCE_NOTE or not x.get("slots"):
                target = x
                break
        if target is not None:
            new["id"] = target["id"]
            have[have.index(target)] = new
            updated += 1
        elif same:
            kept += 1
            log(f"  kept your formation '{same[0].get('name')}' (HQ {new['hq']}); the site's version was not added")
        else:
            fid = f"{prefix}_{f['code'].lower()}"
            while fid in used_ids:
                fid += "_fl"
            new["id"] = fid
            used_ids.add(fid)
            have.append(new)
            added += 1
    doc["formations"] = have
    convert_units.write_json(path, doc)
    return f"{added} added, {updated} filled or updated, {kept} of yours kept"


if __name__ == "__main__":
    sys.exit(main())
