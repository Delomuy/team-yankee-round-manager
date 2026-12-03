#!/usr/bin/env python3
"""
Collects the program's interface texts into lang/en.json (the template for a new language) and tells how many texts
each other language file (lang/<code>.json) still lacks.

A language file:  {"code": "es", "name": "Español", "strings": {"English text": "translated text", ...}}
The keys are the English texts exactly as the code writes them (see csharp/Lang.cs). This script finds the
texts given to UIUtil.label / button / check / note ..., to .text / .tooltip_text / .title / .dialog_text ... =, to
add_item / add_button / UIUtil.option([...]) and to tr() / Lang.t(), also when they are split over several lines with
"+". Texts formatted with "%" are only taken when written inside tr("...") or Lang.t("...") (the code translates them
first and fills in the numbers after).
Keys already in en.json stay (texts the scan cannot see, like the section names in MainMenu.SECTIONS).

Usage (from the project folder):
    python tools/lang_strings.py              # refresh lang/en.json, count what each language lacks
    python tools/lang_strings.py --missing es # also list the texts lang/es.json does not translate yet
"""
import argparse
import ast
import json
import re
import sys
from pathlib import Path

PROJECT = Path(__file__).resolve().parent.parent
LANG_DIR = PROJECT / "lang"
LIT = r'"(?:[^"\\\n]|\\.)*"'
CHAIN = re.compile(rf'({LIT}(?:\s*\\?\s*\+\s*{LIT})*)(\s*%)?')
CONTEXT = re.compile(
    r'(?:(?:UIUtil|UIActions|CardActions)\.(?:label|bold_label|button|check|note|heading|section|small_button|title_bar)\(\s*'
    r'|\.(?:text|tooltip_text|title|ok_button_text|cancel_button_text|dialog_text|placeholder_text)\s*=\s*'
    r'|\.(?:Text|TooltipText|Title|DialogText|OkButtonText|PlaceholderText)\s*=\s*'          # C# properties
    r'|\b_?(?:grid_frame|_row)\(\s*'
    r'|\bgrid_box\([^,()]*(?:\([^()]*\))?[^,()]*,\s*'          # StepPanel.grid_box(frame, "TITLE", colour)
    r'|\b(?:add_(?:item|button|check_item)|Add(?:Item|Button|CheckItem))\(\s*'
    r'|\bMakeButton\(\s*'                                       # StepPanel.MakeButton("Start again", handler)
    r'|(?P<tr>\b[tT]r|Lang\.[tT])\(\s*)')
# texts written on nodes in a scene (Godot translates them itself)
SCENE_TEXT = re.compile(rf'^(?:text|tooltip_text|title|placeholder_text|ok_button_text|popup/item_\d+/text) = ({LIT})', re.M)
# Texts held in constants or passed through variables, which the scan cannot see (MainMenu.SECTIONS / HINTS,
# main.gd SECTIONS, CardBrowser._confirm titles). Add a text here when it is shown but never found by the scan.
CONSTANT_TEXTS = [
    "Armour", "All cards", "With a picture", "Without a picture", "All types", "Ground", "Air",   # texts in const arrays the scan misses
    "Cards", "Formations", "Armies", "Battle", "Test range", "Settings",
    "Browse every unit card", "Every nation's formations: look at them, try them out, edit them",
    "Build the armies of 2 to 8 players", "Run the battle step by step", "Try any rule with two test units",
    "Game options (dice input ...), language and title picture", "Delete card", "Delete", "Restore original",
    "Every card of every nation", "Edit armies", "Test settings",
    # MainMenu._big_button / ExportDialog._row button texts (passed as later arguments)
    "Import, export and print", "Print cards and 3D tokens, model lists, .zip backups, imports and new nations", "Close the program",
    "Print cards...", "3D print tokens...", "Model list...", "Export unit data...", "Export card pictures...",
    "Export saved armies...", "Armoured", "Exit",
    "Export unit data", "Export card pictures", "Export saved armies",   # ExportDialog.ZIP_*_TITLES
    "Import unit data", "Import card pictures", "Import saved armies", "Import saved armies...", "Import army file...", "Export army file...",
    "Import unit data...", "Import card pictures...", "Import cards...", "New nation...",
    # AppSettings.DISPLAY_MODES and ProgramFolders.list (texts in constants / dictionaries)
    "Windowed", "Windowed, maximised", "Fullscreen windowed (borderless)", "Fullscreen (exclusive)",
    "Program", "Where the program itself is.", "Unit data", "Cards, your own cards, formations and added nations, one folder per nation.",
    "Saved armies", "One file per saved army.", "Card pictures", "Pictures named after the card id, like TU102.png.",
    "Model icons", "Icons of the models in battle.", "Flags and emblems", "Used on printed cards and in the program.",
    "Settings and logs", "settings.cfg, the title picture and the run logs (logs/godot.log).",
    # C# "x ? "text" : ..." assignments the scan misses (AssaultPanel, DeployPanel, BattleScreen)
    "The assault is over: press 'Finish / start again'.", "A Counterattack has no Defensive Fire.", "No infantry to carry.", "Admin: ON",
    # BattleScreen admin mode (_admin_check / _admin_button texts, model states in the log)
    "Moved", "Shot", "Pinned", "Kill all", "Revive all", "Destroyed", "OK", "Bailed out",
    # RuleLibrary menus: special rule categories (Lang.t(category) in build_model)
    "Weapon", "Equipment", "Ability", "Other",
    # CoreRulesDB.table_bbcode column headings (data/rules/core_rules.json "columns")
    "Terrain", "Going", "Dash speed", "Height", "Bulletproof Cover", "Notes",
    # C# "x ? "text" : ..." in the card screens (FlagsEmblemsDialog, UnitSheet's swap button); "%d" was read from
    # the GDScript CardView._cells(["...", "%d" % cost]) and is kept so en.json stays the same
    "No flag yet: the cards get a plain background in the nation colour.", "Picture", "%d",
    # nation labels (RulesDB.nation_label; the nation filter shows the raw names, hence EastGerman / WestGerman)
    "American", "ANZAC", "Belgian", "British", "Canadian", "Cuban", "Czechoslovak", "Danish", "Dutch", "East German", "EastGerman", "Finnish", "France", "Iranian", "Iraqi", "Israeli", "Norwegian", "Polish", "Soviet", "Swedish", "Syrian", "West German", "WestGerman",
]
HELP = ("The English texts of the program (the keys of every language file). To add a language: copy this file to "
        "<code>.json, set code and name, and replace each text with its translation; texts left out stay in English. "
        "Refresh this list with: python tools/lang_strings.py")


def literal(chain):
    parts = re.findall(LIT, chain)
    return "".join(ast.literal_eval(p) for p in parts)


def scan():
    found = {}
    for f in sorted((PROJECT / "scenes").glob("*.tscn")):
        for m in SCENE_TEXT.finditer(f.read_text(encoding="utf-8")):
            s = literal(m.group(1))
            if len(s.strip()) >= 2 and re.search(r"[A-Za-z]", s) and s != "TY helper":   # the program name
                found.setdefault(s, f.name)
    for f in sorted((PROJECT / "scripts").rglob("*.gd")) + sorted((PROJECT / "csharp").rglob("*.cs")):
        if "tests" in f.parts:
            continue
        text = f.read_text(encoding="utf-8")
        for m in CONTEXT.finditer(text):
            c = CHAIN.match(text, m.end())
            if not c:
                continue
            if c.group(2) and not m.group("tr"):
                continue                    # "...%s..." % x outside tr(): not a fixed text
            s = literal(c.group(1))
            if len(s.strip()) < 2 or not re.search(r"[A-Za-z]", s) or s.startswith(("res://", "user://")):
                continue
            found.setdefault(s, f.name)
        # lists of shown names kept in constants (step names, move kinds, orders, headings, menu sections and hints)
        # (GDScript "const X := [...]", C# "static readonly string[] X = { ... }")
        for m in re.finditer(r'(?:const|static readonly [\w\[\]<>.]+) (?:SECTIONS|PHASE_NAMES|MOVE_NAMES|STEPS|STEP_NAMES|HEADERS|ORDERS|HINTS)\s*:?=\s*([\[{])', text):
            close = "]" if m.group(1) == "[" else "}"
            depth, j = 0, m.start(1)
            while j < len(text):
                depth += text[j] == m.group(1)
                depth -= text[j] == close
                if depth == 0:
                    break
                j += 1
            for p in re.findall(LIT, text[m.start(1):j]):
                s = ast.literal_eval(p)
                if re.search(r"[A-Za-z]", s) and not re.fullmatch(r"[a-z_]+", s):
                    found.setdefault(s, f.name)
        # drop-downs / table rows: UIUtil.option(["All types", ...]), C# _cells(new[] { "Weapon", ... })
        for m in re.finditer(r'(?:UIUtil\.option|_cells)\(\s*(?:\[([^\]]*)\]|new(?:\s+string)?\s*\[\]\s*\{([^}]*)\})', text):
            for p in re.findall(LIT, m.group(1) or m.group(2)):
                s = ast.literal_eval(p)
                if len(s.strip()) >= 2 and re.search(r"[A-Za-z]", s):
                    found.setdefault(s, f.name)
    return found


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--missing", metavar="CODE", help="list the texts lang/CODE.json does not translate")
    args = ap.parse_args()
    LANG_DIR.mkdir(exist_ok=True)
    en_path = LANG_DIR / "en.json"
    en = json.loads(en_path.read_text(encoding="utf-8")) if en_path.is_file() else {}
    old = dict(en.get("strings", {}))
    found = scan()
    new = [s for s in found if s not in old]
    strings = {}
    for s in list(old) + list(found):          # keep the order of the file, drop texts the code no longer has
        if s in found or s in CONSTANT_TEXTS:
            strings[s] = old.get(s, s)
    for s in CONSTANT_TEXTS:
        strings.setdefault(s, s)
    gone = [s for s in old if s not in strings]
    if gone:
        print(f"removed {len(gone)} text(s) no longer in the code")
    out = {"_help": HELP, "code": "en", "name": "English", "strings": strings}
    en_path.write_text(json.dumps(out, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"lang/en.json: {len(strings)} texts ({len(new)} new)")
    for p in sorted(LANG_DIR.glob("*.json")):
        if p.name == "en.json":
            continue
        d = json.loads(p.read_text(encoding="utf-8"))
        tr = d.get("strings", {})
        done = [k for k in strings if str(tr.get(k, "")).strip()]
        unknown = [k for k in tr if k not in strings]
        print(f"lang/{p.name} ({d.get('name', '?')}): {len(done)} of {len(strings)} translated"
              + (f"; {len(unknown)} keys not in en.json (texts changed in the code?)" if unknown else ""))
        if args.missing == d.get("code", p.stem):
            for k in strings:
                if not str(tr.get(k, "")).strip():
                    print("   ", json.dumps(k, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main())
