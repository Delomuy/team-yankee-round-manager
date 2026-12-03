"""Writes the card window, card sheet and card editor scenes of the C# copy:
python tools/scene_gen/make_card_scenes.py scenes (overwrites them). Tables and lists that depend on the card are
filled in by unit_sheet.gd / unit_editor.gd / card_browser.gd."""
import sys
import scene_lib
from scene_lib import *

scene_lib.OUT = sys.argv[1]
WHITE = "Color(1, 1, 1, 1)"


def label(s, name, parent, text, size, color=INK, bold=False, align=1, unique=True, extra=None):
    """UnitSheet._label: a font size, a colour, optionally bold; centred unless told otherwise."""
    p = {"layout_mode": "2", "theme_override_colors/font_color": color, "theme_override_font_sizes/font_size": str(size),
         "horizontal_alignment": str(align)}
    if bold:
        p["theme_override_fonts/font"] = s.font()
    if text:
        p["text"] = q(text)
    p.update(extra or {})
    s.add(name, "Label", parent, p, unique)


def wrap(min_w):
    """UnitSheet._wrap."""
    return {"custom_minimum_size": f"Vector2({min_w}, 0)", "size_flags_horizontal": "3", "autowrap_mode": "3"}


def flat_style(s, sid, bg, radius, mh, mv):
    s.sub.append(("StyleBoxFlat", sid, {
        "content_margin_left": f"{float(mh)}", "content_margin_top": f"{float(mv)}", "content_margin_right": f"{float(mh)}",
        "content_margin_bottom": f"{float(mv)}", "bg_color": bg, "corner_radius_top_left": str(radius),
        "corner_radius_top_right": str(radius), "corner_radius_bottom_right": str(radius), "corner_radius_bottom_left": str(radius)}))
    return f'SubResource("{sid}")'


def emblem(s, name, parent):
    s.add(name, "TextureRect", parent, {"visible": "false", "custom_minimum_size": "Vector2(60, 60)", "layout_mode": "2",
          "size_flags_vertical": "4", "mouse_filter": "2", "expand_mode": "1", "stretch_mode": "5"}, True)


def spin(s, name, parent, lo, hi, value, unique=True, extra=None):
    p = {"layout_mode": "2", "min_value": f"{float(lo)}", "max_value": f"{float(hi)}", "value": f"{float(value)}"}
    p.update(extra or {})
    s.add(name, "SpinBox", parent, p, unique)


def line(s, name, parent, placeholder="", unique=True, extra=None):
    p = {"layout_mode": "2"}
    if placeholder:
        p["placeholder_text"] = q(placeholder)
    p.update(extra or {})
    s.add(name, "LineEdit", parent, p, unique)


def options(s, name, parent, items, unique=True, extra=None):
    p = {"layout_mode": "2"}
    if items:
        p["selected"] = "0"
        p["item_count"] = str(len(items))
        for i, t in enumerate(items):
            p[f"popup/item_{i}/text"] = q(t)
            p[f"popup/item_{i}/id"] = str(i)
    p.update(extra or {})
    s.add(name, "OptionButton", parent, p, unique)


def plain_check(s, name, parent, text, unique=True, extra=None):
    p = {"layout_mode": "2", "text": q(text)}
    p.update(extra or {})
    s.add(name, "CheckBox", parent, p, unique)


NARROW = lambda w: {"custom_minimum_size": f"Vector2({w}, 0)", "clip_text": "true", "fit_to_longest_item": "false"}

# =================================================================== the card sheet

s = Scene("UnitSheet", "PanelContainer", script="res://csharp/ui/cards/UnitSheet.cs")
s.sub.append(("StyleBoxEmpty", "empty", {}))
s.nodes[0][3]["theme_override_styles/panel"] = 'SubResource("empty")'
s.paper_panel("Page", ".", 10, 10, 10, 0, extra={"Tint": "Color(0.97, 0.96, 0.93, 1)"})
s.box("Root", "VBoxContainer", "Page", 8)
s.add("Heading", "PanelContainer", "Page/Root", {"layout_mode": "2"}, True)
s.box("HeadingRow", "HBoxContainer", "Page/Root/Heading", 10)
emblem(s, "LeftEmblem", "Page/Root/Heading/HeadingRow")
s.box("Titles", "VBoxContainer", "Page/Root/Heading/HeadingRow", 0, extra={"size_flags_horizontal": "3"})
label(s, "TeamYankee", "Page/Root/Heading/HeadingRow/Titles", "TEAM YANKEE", 12, "Color(1, 1, 1, 0.85)", unique=False)
label(s, "UnitName", "Page/Root/Heading/HeadingRow/Titles", "", 26, WHITE, True)
label(s, "UnitId", "Page/Root/Heading/HeadingRow/Titles", "", 12, "Color(1, 1, 1, 0.7)")
emblem(s, "RightEmblem", "Page/Root/Heading/HeadingRow")
s.add("Body", "BoxContainer", "Page/Root", {"layout_mode": "2", "theme_override_constants/separation": "12"}, True)
O = "Page/Root/Body/Options/Lines"
s.paper_panel("Options", "Page/Root/Body", 10, 4, 4, 2, unique=True,
              extra={"size_flags_horizontal": "3", "size_flags_vertical": "0", "size_flags_stretch_ratio": "4.0"})
s.box("Lines", "VBoxContainer", "Page/Root/Body/Options", 4)
label(s, "OptionsName", O, "", 16, INK, True)
label(s, "AttachmentNote", O, "Attachment: not bought on its own.", 12, "Color(0.5, 0.3, 0, 1)", extra={"visible": "false", **wrap(80)})
label(s, "SelectHint", O, "Click the size you want and tick the upgrades you want.", 11, "Color(0.35, 0.35, 0.35, 1)",
      extra={"visible": "false", **wrap(80)})
s.box("OptionRows", "VBoxContainer", O, 4, unique=True, extra={"visible": "false"})
label(s, "UpgradesTitle", O, "OPTIONS", 14, INK, True, 0, extra={"visible": "false"})
s.box("Upgrades", "VBoxContainer", O, 4, unique=True, extra={"visible": "false"})
label(s, "NotesTitle", O, "NOTES", 14, INK, True, 0, extra={"visible": "false"})
s.box("Notes", "VBoxContainer", O, 4, unique=True, extra={"visible": "false"})
C = "Page/Root/Body/Card"
s.box("Card", "VBoxContainer", "Page/Root/Body", 8, unique=True, extra={"size_flags_horizontal": "3", "size_flags_stretch_ratio": "6.0"})
p = {"custom_minimum_size": "Vector2(70, 0)", "layout_mode": "2", "size_flags_horizontal": "3", "theme_override_colors/default_color": INK,
     "bbcode_enabled": "true", "fit_content": "true", "scroll_active": "false", "autowrap_mode": "3"}
for k in ["normal_font_size", "bold_font_size", "italics_font_size", "bold_italics_font_size"]:
    p["theme_override_font_sizes/" + k] = "12"
s.add("Types", "RichTextLabel", C, p, True)
s.box("Top", "HBoxContainer", C, 8, unique=True)
s.box("Stats", "VBoxContainer", C + "/Top", 6, unique=True, extra={"size_flags_horizontal": "3"})
s.paper_panel("Pills", C + "/Top/Stats", 8, 2, 2, 2, unique=True)
s.box("PillRow", "HBoxContainer", C + "/Top/Stats/Pills", 2)
s.instance("Courage", C + "/Top/Stats/Pills/PillRow", "res://scenes/sheet_pill.tscn", "pill")
s.instance("Skill", C + "/Top/Stats/Pills/PillRow", "res://scenes/sheet_pill.tscn", "pill")
s.write("unit_sheet.tscn")

s = Scene("SheetPill", "VBoxContainer", {"size_flags_horizontal": "3", "theme_override_constants/separation": "1"})
style = flat_style(s, "red", "Color(0.745, 0.122, 0.141, 1)", 8, 4, 2)
s.add("Pill", "PanelContainer", ".", {"layout_mode": "2", "theme_override_styles/panel": style})
label(s, "Value", "Pill", "", 14, WHITE, True)
s.write("sheet_pill.tscn")

s = Scene("SheetStat", "PanelContainer")
s.paper()
s.nodes[0][3].update({"size_flags_horizontal": "3", "script": 'ExtResource("paper")', "Radius": "8", "Border": "2", "MarginH": "2", "MarginV": "2"})
s.box("Lines", "VBoxContainer", ".", 0)
s.add("TitleBox", "PanelContainer", "Lines", {"layout_mode": "2"}, True)
label(s, "Title", "Lines/TitleBox", "", 11, WHITE, True)
label(s, "Value", "Lines", "", 22, INK, True)
s.write("sheet_stat.tscn")

s = Scene("SheetOptionRow", "PanelContainer")
s.paper()
s.nodes[0][3].update({"script": 'ExtResource("paper")', "Radius": "7", "Border": "2", "MarginH": "4", "MarginV": "3"})
s.box("Row", "HBoxContainer", ".", 6)
s.add("Radio", "CheckBox", "Row", {"visible": "false", "layout_mode": "2", "size_flags_vertical": "4", "focus_mode": "0"}, True)
label(s, "Models", "Row", "", 13, INK, True, 0, extra=wrap(120))
s.add("Badge", "PanelContainer", "Row", {"layout_mode": "2", "size_flags_vertical": "8"}, True)
label(s, "Points", "Row/Badge", "", 12, WHITE, True)
s.write("sheet_option_row.tscn")

s = Scene("SheetUpgradeRow", "HBoxContainer", {"theme_override_constants/separation": "6"})
s.add("Tick", "CheckBox", ".", {"layout_mode": "2", "size_flags_vertical": "0", "focus_mode": "0"}, True)
label(s, "Text", ".", "", 12, INK, False, 0, extra=wrap(120))
spin(s, "Count", ".", 1, 1, 1, extra={"visible": "false", "size_flags_vertical": "0", "tooltip_text": q("How many of them"), "prefix": q("x ")})
s.write("sheet_upgrade_row.tscn")

# =================================================================== the card windows

s = Scene("CardPopup", "AcceptDialog", {"ok_button_text": q("Close")})
s.add("Scroll", "ScrollContainer", ".", {"horizontal_scroll_mode": "0"}, True)
s.write("card_popup.tscn")

s = Scene("CardWindow", "AcceptDialog", {"ok_button_text": q("Close")})
s.box("Body", "VBoxContainer", ".", 6)
s.box("Buttons", "HBoxContainer", "Body", 6)
s.button("Attach", "Body/Buttons", "Attach picture...")
s.button("Remove", "Body/Buttons", "Remove picture")
s.button("WeaponsPerModel", "Body/Buttons", "Weapons per model...")
s.add("Gap", "Control", "Body/Buttons", {"visible": "false", "custom_minimum_size": "Vector2(24, 0)", "layout_mode": "2"}, True)
s.button("Edit", "Body/Buttons", "Edit card...", extra={"visible": "false",
         "tooltip_text": q("Change this card. A card from the original files keeps its original: 'Restore original' brings it back.")})
s.button("Copy", "Body/Buttons", "Copy card...", extra={"visible": "false"})
s.button("Restore", "Body/Buttons", "Restore original", extra={"visible": "false",
         "tooltip_text": q("Throw away your changes and use the card from the original files again.")})
s.button("Delete", "Body/Buttons", "Delete card...", extra={"visible": "false"})
s.box("EmblemRow", "HBoxContainer", "Body", 6, unique=True, extra={"visible": "false"})
s.label("EmblemLabel", "Body/EmblemRow", "Emblem when printed")
s.add("Emblem", "OptionButton", "Body/EmblemRow", {"layout_mode": "2"}, True)
s.note("Hint", "Body", unique=True, extra={"custom_minimum_size": "Vector2(400, 0)"})
s.add("Scroll", "ScrollContainer", "Body", {"layout_mode": "2", "horizontal_scroll_mode": "0"}, True)
s.box("CardBox", "VBoxContainer", "Body/Scroll", 0, unique=True, extra={"size_flags_horizontal": "3"})
s.add("PictureFile", "FileDialog", ".", {"title": q("Choose a picture for this card"),
      "file_mode": "0", "access": "2", "filters": 'PackedStringArray("*.png, *.jpg, *.jpeg, *.webp ; Images")',
      "use_native_dialog": "true"}, True)
s.write("card_window.tscn")

# =================================================================== the card editor

s = Scene("UnitEditor", "ConfirmationDialog", {"ok_button_text": q("Save card"), "dialog_hide_on_ok": "false"},
          script="res://csharp/ui/cards/UnitEditor.cs")
s.add("Paper", "PanelContainer", ".", {}, True)
s.box("Content", "VBoxContainer", "Paper", 6)
s.label("Status", "Paper/Content", "", BAD, unique=True, extra={"autowrap_mode": "3"})
s.add("Scroll", "ScrollContainer", "Paper/Content", {"custom_minimum_size": "Vector2(1420, 710)", "layout_mode": "2",
      "horizontal_scroll_mode": "0"})
s.box("Body", "VBoxContainer", "Paper/Content/Scroll", 10, unique=True, extra={"size_flags_horizontal": "3"})
s.write("unit_editor.tscn")

s = Scene("EditorSection", "HBoxContainer", {"theme_override_constants/separation": "8"})
s.bold_label("Title", ".", "", 18, BROWN, unique=True, extra={"size_flags_horizontal": "3"})
s.button("Action", ".", "", extra={"visible": "false"})
s.write("editor_section.tscn")

s = Scene("EditorCard", "VBoxContainer", {"theme_override_constants/separation": "6"})
G = "Grid"
s.add(G, "GridContainer", ".", {"layout_mode": "2", "theme_override_constants/h_separation": "10",
      "theme_override_constants/v_separation": "6", "columns": "4"})
s.label("IdLabel", G, "Card id:")
line(s, "Id", G, extra={"custom_minimum_size": "Vector2(160, 0)"})
s.label("NameLabel", G, "Name:")
line(s, "UnitName", G, extra={"custom_minimum_size": "Vector2(360, 0)"})
s.label("NationLabel", G, "Nation:")
s.box("NationRow", "HBoxContainer", G, 4)
s.add("Nation", "OptionButton", G + "/NationRow", {"layout_mode": "2", "size_flags_horizontal": "3"}, True)
s.button("NewNation", G + "/NationRow", "New...", extra={"tooltip_text": q("Add a nation (name, file prefix, card colour)")})
s.label("KindLabel", G, "Kind of unit:")
options(s, "Kind", G, ["Armoured", "Ground", "Air"], extra={"tooltip_text": q(
    "Armoured: has armour (tanks, APCs, SP guns). Ground: infantry and guns (save, rally). Air: helicopters and planes.")})
s.label("TypeLabel", G, "Card type:")
s.box("TypeRow", "HBoxContainer", G, 2)
line(s, "UnitType", G + "/TypeRow", extra={"custom_minimum_size": "Vector2(220, 0)"})
s.add("TypePick", "MenuButton", G + "/TypeRow", {"layout_mode": "2", "tooltip_text": q("Card types used on the cards"), "text": q("v"),
      "flat": "false"}, True)
s.label("AircraftLabel", G, "Aircraft:", unique=True, extra={"visible": "false"})
options(s, "Aircraft", G, ["helicopter", "jet"], extra={"visible": "false"})
s.add("Spacer1", "Control", G, {"layout_mode": "2"}, True)
s.add("Spacer2", "Control", G, {"layout_mode": "2"}, True)
s.box("TransportRow", "HBoxContainer", ".", 10)
plain_check(s, "Attachment", "TransportRow", "Transport / attachment card (not bought on its own)", extra={"tooltip_text": q(
    "Transports (BTR-60 Transport, M113 ...) come with the unit that rides in them and have no sizes of their own.")})
s.label("PassengersLabel", "TransportRow", "Passengers:")
spin(s, "Passengers", "TransportRow", 0, 20, 0, extra={"tooltip_text": q("How many infantry teams fit inside (the 'Passengers N' rule). 0 = carries nobody.")})
s.write("editor_card.tscn")

s = Scene("EditorRules", "GridContainer", {"theme_override_constants/h_separation": "10", "columns": "2"})
s.label("RulesLabel", ".", "Special rules:")
line(s, "Rules", ".", "Thermal Imaging, Chobham Armour  (comma separated)", extra={"size_flags_horizontal": "3"})
s.label("ListLabel", ".", "Army list:")
s.box("Row", "HBoxContainer", ".", 8)
s.label("CopiesLabel", "Row", "Copies allowed")
spin(s, "Copies", "Row", 0, 9, 0)
s.label("ExclusiveLabel", "Row", "Exclusive with ids")
line(s, "Exclusive", "Row", "TS102, TS138", extra={"custom_minimum_size": "Vector2(220, 0)"})
plain_check(s, "FormationOnly", "Row", "Formation only")
plain_check(s, "Hq", "Row", "HQ card", extra={"tooltip_text": q(
    "An HQ (commander) card: it leads a formation, shows the HQ emblem and acts after the army's other units.")})
s.write("editor_rules.tscn")

s = Scene("EditorSize", "PanelContainer")
s.paper()
s.nodes[0][3].update({"script": 'ExtResource("paper")', "Radius": "8", "Border": "1", "MarginH": "8", "MarginV": "6"})
s.box("Lines", "VBoxContainer", ".", 4)
s.box("Top", "HBoxContainer", "Lines", 6)
s.bold_label("SizeTitle", "Lines/Top", "", 15, left=False, unique=True)
s.label("LabelLabel", "Lines/Top", "Label:")
line(s, "SizeLabel", "Lines/Top", "made from the models when empty", extra={"size_flags_horizontal": "3"})
s.label("PointsLabel", "Lines/Top", "Points")
spin(s, "Points", "Lines/Top", 0, 999, 0)
s.label("DynamicLabel", "Lines/Top", "Dynamic points")
spin(s, "Dynamic", "Lines/Top", 0, 999, 0)
s.button("DeleteSize", "Lines/Top", "Delete size")
s.add("Models", "GridContainer", "Lines", {"layout_mode": "2", "theme_override_constants/h_separation": "6", "columns": "4"}, True)
s.box("Buttons", "HBoxContainer", "Lines", 6)
s.button("AddModels", "Lines/Buttons", "+ Models")
s.button("AddTransport", "Lines/Buttons", "+ Transport vehicles")
s.write("editor_size.tscn")

s = Scene("EditorUpgrade", "VBoxContainer", {"theme_override_constants/separation": "4"})
s.box("Row", "HBoxContainer", ".", 6)
line(s, "Text", "Row", "Add AT-11 Sniper missile for +1 point.", extra={"size_flags_horizontal": "3"})
s.label("PointsLabel", "Row", "Points")
spin(s, "Cost", "Row", -99, 99, 0)
options(s, "Kind", "Row", ["once for the unit", "each one picked", "for every model"], extra={"tooltip_text": q(
    "Once: '+1 point'.  Each one picked: '+1 point each' for 'any or all' / 'up to two' (the player sets how many).\n"
    "For every model: '+1 point per tank', 'all M109 ... +1 point each', 'per two aircraft' (counted from the size).")})
s.button("Remove", "Row", "X")
s.box("CountRow", "HBoxContainer", ".", 6, unique=True, extra={"visible": "false"})
s.label("CountLabel", "CountRow", "   Count only models named")
line(s, "CountModels", "CountRow", "empty = every model of the size (e.g. Milan)", extra={"custom_minimum_size": "Vector2(300, 0)"})
s.label("FixedLabel", "CountRow", "or a fixed number")
spin(s, "Fixed", "CountRow", 0, 99, 0, extra={"tooltip_text": q("0 = count the models of the size. Use a number when the models come from another option.")})
s.label("GroupLabel", "CountRow", "one cost per")
spin(s, "Group", "CountRow", 1, 20, 1, extra={"tooltip_text": q("2 = '+3 points per two aircraft'; 8 = 'for every eight (or part thereof) teams'."),
     "suffix": q("models")})
s.write("editor_upgrade.tscn")

s = Scene("EditorTransport", "VBoxContainer", {"theme_override_constants/separation": "4"})
s.label("RidesIn", ".", unique=True)
s.box("Row", "HBoxContainer", ".", 6)
s.label("LinkLabel", "Row", "Link transport card")
s.add("Transport", "OptionButton", "Row", {"layout_mode": "2", **NARROW(360)}, True)
s.label("PerSizeLabel", "Row", "vehicles per size")
spin(s, "Count", "Row", 1, 99, 1)
s.button("AddToEvery", "Row", "Add to every size")
s.note("Note", ".", "Adds a row of that transport to every size that has none yet; set the number of vehicles of each "
       + "size in its rows above. Remove a transport by deleting its rows.")
s.write("editor_transport.tscn")

s = Scene("EditorCarried", "VBoxContainer", {"theme_override_constants/separation": "4"})
s.label("UsedBy", ".", unique=True)
s.box("Pending", "VBoxContainer", ".", 4, unique=True, extra={"visible": "false"})
s.box("Row", "HBoxContainer", ".", 6)
s.label("LinkLabel", "Row", "Link to unit")
s.add("Unit", "OptionButton", "Row", {"layout_mode": "2", **NARROW(400)}, True)
s.button("Link", "Row", "Link")
s.note("Note", ".", "Linking adds one vehicle of this transport to every size of that unit (that unit's card is "
       + "saved as changed). Set the right number of vehicles afterwards in that unit's card.")
s.write("editor_carried.tscn")
print("written")
