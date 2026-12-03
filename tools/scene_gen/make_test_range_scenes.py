"""Writes the Test range scenes of the C# copy: python tools/scene_gen/make_test_range_scenes.py scenes (overwrites them).
Lists that come from the code (steps, presets, kinds of unit, moves) are filled in by test_lab.gd."""
import sys
import scene_lib
from scene_lib import *

scene_lib.OUT = sys.argv[1]
WHO = [("Unit A plays, B is the enemy"), ("Unit B plays, A is the enemy")]


def heading(s, name, parent, text, unique=False):
    s.label(name, parent, text, HEAD, unique=unique, extra={"theme_override_font_sizes/font_size": "20"})


def options(s, name, parent, items, unique=True, extra=None):
    p = {"layout_mode": "2"}
    if items:
        p["selected"] = "0"                      # a scene's OptionButton otherwise starts with nothing chosen
        p["item_count"] = str(len(items))
        for i, t in enumerate(items):
            p[f"popup/item_{i}/text"] = q(t)
            p[f"popup/item_{i}/id"] = str(i)
    p.update(extra or {})
    s.add(name, "OptionButton", parent, p, unique)


def narrow(width):
    return {"custom_minimum_size": f"Vector2({width}, 0)", "clip_text": "true", "fit_to_longest_item": "false"}


def spin(s, name, parent, lo, hi, value, unique=True):
    s.add(name, "SpinBox", parent, {"layout_mode": "2", "min_value": f"{float(lo)}", "max_value": f"{float(hi)}", "value": f"{float(value)}"}, unique)


def line(s, name, parent, placeholder="", unique=True, extra=None):
    p = {"layout_mode": "2"}
    if placeholder:
        p["placeholder_text"] = q(placeholder)
    p.update(extra or {})
    s.add(name, "LineEdit", parent, p, unique)


def plain_check(s, name, parent, text, unique=True):
    s.add(name, "CheckBox", parent, {"layout_mode": "2", "text": q(text)}, unique)


# =================================================================== the unit form of one side (page 2)

s = Scene("TestSide", "PanelContainer")
s.paper()
s.nodes[0][3].update({"size_flags_horizontal": "3", "script": 'ExtResource("paper")', "Radius": "10", "Border": "2", "MarginH": "8", "MarginV": "6"})
s.box("Body", "VBoxContainer", ".", 6, unique=True)
s.box("Top", "HBoxContainer", "Body", 6)
s.label("PresetLabel", "Body/Top", "Preset:")
options(s, "Preset", "Body/Top", [], extra=narrow(190))
s.label("CardLabel", "Body/Top", "or card id:")
line(s, "CardId", "Body/Top", "e.g. TU102", extra={"custom_minimum_size": "Vector2(100, 0)"})
s.button("CopyCard", "Body/Top", "Copy card")
s.box("Head", "HBoxContainer", "Body", 6)
s.label("NameLabel", "Body/Head", "Name")
line(s, "UnitName", "Body/Head", extra={"size_flags_horizontal": "3"})
s.label("KindLabel", "Body/Head", "Type")
options(s, "Kind", "Body/Head", [], extra=narrow(170))
s.add("Numbers", "GridContainer", "Body", {"layout_mode": "2", "theme_override_constants/h_separation": "6",
      "theme_override_constants/v_separation": "4", "columns": "6"}, True)
s.note("NumbersNote", "Body", "Front / Side / Top = armour. Save, Assault, Counterattack 0 = none; Cross 0 = no check. "
       + "Tactical, Terrain, Cross-country and Road are the move and dash distances in cm.")
s.label("RulesLabel", "Body", "Special rules of the unit (comma separated):")
line(s, "Rules", "Body", "Thermal Imaging, Passengers 2, Scout, Observer, ERA ...")
s.bold_label("WeaponsTitle", "Body", "Weapons  (ROF 0 = cannot fire in that state; minimum range for missiles)", 12)
s.add("Weapons", "GridContainer", "Body", {"layout_mode": "2", "theme_override_constants/h_separation": "3",
      "theme_override_constants/v_separation": "4", "columns": "9"}, True)
for h in ["Name", "Range", "Min", "ROF H", "ROF M", "AT", "FP", "Fire", "Weapon rules"]:
    s.label("Header" + h.replace(" ", ""), "Body/Weapons", h, HEAD, extra={"theme_override_font_sizes/font_size": "13"})
s.bold_label("SituationTitle", "Body", "Situation when the test starts", 12)
s.add("Situation", "GridContainer", "Body", {"layout_mode": "2", "theme_override_constants/h_separation": "10",
      "theme_override_constants/v_separation": "4", "columns": "4"})
s.label("MovedLabel", "Body/Situation", "It moved:")
options(s, "Moved", "Body/Situation", [])
s.label("DistanceLabel", "Body/Situation", "Distance cm:")
spin(s, "Distance", "Body/Situation", 0, 200, 0)
s.label("BailedLabel", "Body/Situation", "Bailed Out models:")
spin(s, "Bailed", "Body/Situation", 0, 12, 0)
s.label("BoggedLabel", "Body/Situation", "Bogged Down models:")
spin(s, "Bogged", "Body/Situation", 0, 12, 0)
s.flow("Checks", "Body", 12)
plain_check(s, "Pinned", "Body/Checks", "Pinned Down")
plain_check(s, "Foxholes", "Body/Checks", "In Foxholes")
plain_check(s, "Building", "Body/Checks", "In a building")
plain_check(s, "Shot", "Body/Checks", "Already shot (not Gone to Ground)")
s.write("test_side.tscn")

# =================================================================== one side of a scenario (page 1)

s = Scene("ScenarioSide", "PanelContainer")
s.paper()
s.nodes[0][3].update({"script": 'ExtResource("paper")', "Radius": "10", "Border": "2", "MarginH": "8", "MarginV": "6"})
s.box("Body", "VBoxContainer", ".", 6, unique=True)
s.box("Row", "HBoxContainer", "Body", 6)
s.label("UnitLabel", "Body/Row", "Unit:")
options(s, "Unit", "Body/Row", [], extra=narrow(280))
line(s, "CardId", "Body/Row", "card id, e.g. TU102", extra={"visible": "false", "custom_minimum_size": "Vector2(150, 0)"})
s.label("ModelsLabel", "Body/Row", "Models:")
spin(s, "Models", "Body/Row", 1, 12, 1)
s.flow("Situation", "Body", 12)
s.label("MovedLabel", "Body/Situation", "It moved:")
options(s, "Moved", "Body/Situation", [])
s.label("DistanceLabel", "Body/Situation", "Distance cm:")
spin(s, "Distance", "Body/Situation", 0, 200, 0)
plain_check(s, "Pinned", "Body/Situation", "Pinned Down")
plain_check(s, "Foxholes", "Body/Situation", "In Foxholes")
plain_check(s, "Building", "Body/Situation", "In a building")
s.write("scenario_side.tscn")

# =================================================================== a scenario's settings (page 1, right)

s = Scene("ScenarioDetail", "VBoxContainer", {"size_flags_horizontal": "3", "theme_override_constants/separation": "8"})
heading(s, "Title", ".", "", unique=True)
s.note("Text", ".", unique=True)
s.note("HowTo", ".", "Choose the units and how they start. 'Show the units' opens both units in full, where every number, "
       + "weapon and special rule can still be changed; 'Start the test' goes straight to the round manager.")
s.instance("SideA", ".", "res://scenes/scenario_side.tscn", "side")
s.instance("SideB", ".", "res://scenes/scenario_side.tscn", "side")
s.box("Bar", "HBoxContainer", ".", 8)
s.label("StepLabel", "Bar", "Start at:")
options(s, "Step", "Bar", [])
s.label("PlayerLabel", "Bar", "Who plays:")
options(s, "Player", "Bar", WHO)
s.box("Go", "HBoxContainer", ".", 8)
s.button("ShowUnits", "Go", "Show the units >")
s.button("Start", "Go", "Start the test", extra={"custom_minimum_size": "Vector2(180, 40)"})
s.bold_label("Status", "Go", "", 13, BAD, unique=True)
s.write("scenario_detail.tscn")

# =================================================================== the Test range section

s = Scene("TestRange", "VBoxContainer", {"size_flags_vertical": "3", "theme_override_constants/separation": "6"},
          script="res://scripts/ui/test_lab.gd")
# ---- page 1: choose a test
s.box("Home", "VBoxContainer", ".", 6, unique=True, extra={"size_flags_vertical": "3"})
s.box("HomeTop", "HBoxContainer", "Home", 10)
heading(s, "HomeTitle", "Home/HomeTop", "Test range: choose what to test")
s.add("Spacer", "Control", "Home/HomeTop", {"layout_mode": "2", "size_flags_horizontal": "3"})
s.button("FreeTest", "Home/HomeTop", "Free test: fill in both units yourself >")
s.add("Tabs", "TabContainer", "Home", {"layout_mode": "2", "size_flags_vertical": "3", "current_tab": "0"}, True)
s.box("Combat scenarios", "HBoxContainer", "Home/Tabs", 10, extra={"size_flags_vertical": "3", "metadata/_tab_index": "0"})
s.add("ScenarioList", "ItemList", "Home/Tabs/Combat scenarios", {"custom_minimum_size": "Vector2(330, 0)", "layout_mode": "2",
      "size_flags_vertical": "3"}, True)
s.add("ScenarioScroll", "ScrollContainer", "Home/Tabs/Combat scenarios", {"layout_mode": "2", "size_flags_horizontal": "3",
      "size_flags_vertical": "3", "horizontal_scroll_mode": "0"})
s.box("ScenarioBox", "VBoxContainer", "Home/Tabs/Combat scenarios/ScenarioScroll", 8, unique=True, extra={"size_flags_horizontal": "3"})
R = "Home/Tabs/Special rules"
s.box("Special rules", "HBoxContainer", "Home/Tabs", 10, extra={"visible": "false", "size_flags_vertical": "3", "metadata/_tab_index": "1"})
s.box("RuleLeft", "VBoxContainer", R, 4, extra={"custom_minimum_size": "Vector2(330, 0)"})
line(s, "RuleFilter", R + "/RuleLeft", "Find a rule...")
plain_check(s, "OnlyApplied", R + "/RuleLeft", "Only rules the program applies")
s.add("RuleList", "ItemList", R + "/RuleLeft", {"layout_mode": "2", "size_flags_vertical": "3"}, True)
s.note("RuleNote", R + "/RuleLeft", "Rules in grey only have a description: the program does not apply them yet.")
s.box("RuleRight", "VBoxContainer", R, 8, extra={"size_flags_horizontal": "3", "size_flags_vertical": "3"})
s.rich("RuleText", R + "/RuleRight", 160, extra={"size_flags_vertical": "3"})
s.bold_label("TestTitle", R + "/RuleRight", "The test", 14)
s.note("RuleTest", R + "/RuleRight", "Pick a rule on the left.", unique=True)
s.flow("RuleButtons", R + "/RuleRight", 8)
s.button("Compare", R + "/RuleRight/RuleButtons", "", extra={"disabled": "true"})
s.button("WithRule", R + "/RuleRight/RuleButtons", "Open the test with the rule >", extra={"disabled": "true"})
s.button("WithoutRule", R + "/RuleRight/RuleButtons", "Open the test without the rule >", extra={"disabled": "true"})
s.rich("RuleResult", R + "/RuleRight", 180, extra={"size_flags_vertical": "3"})
# ---- page 2: the two units
s.add("Settings", "ScrollContainer", ".", {"visible": "false", "layout_mode": "2", "size_flags_vertical": "3", "horizontal_scroll_mode": "0"}, True)
s.box("Form", "VBoxContainer", "Settings", 8, extra={"size_flags_horizontal": "3"})
s.box("FormTop", "HBoxContainer", "Settings/Form", 10)
s.button("BackToTests", "Settings/Form/FormTop", "< Back to the tests")
heading(s, "FormHeading", "Settings/Form/FormTop", "Test range: the two test units")
s.bold_label("FormTitle", "Settings/Form", "", 14, unique=True, extra={"autowrap_mode": "3"})
s.note("FormHow", "Settings/Form", "Change anything you like: pick a preset or copy a real card, then change any number, weapon or special rule "
       + "(special rules are typed as on the cards, separated by commas, e.g. 'Thermal Imaging, Passengers 2'), and the situation each "
       + "unit is in. Press 'Start the test': the normal round manager opens on the two units; every panel explains its numbers before "
       + "you roll, and the event log shows each roll and each special rule that was applied. 'Test settings' brings you back here.")
s.box("FormBar", "HBoxContainer", "Settings/Form", 8)
s.label("StepLabel", "Settings/Form/FormBar", "Start at:")
options(s, "Step", "Settings/Form/FormBar", [])
s.label("PlayerLabel", "Settings/Form/FormBar", "Who plays:")
options(s, "Player", "Settings/Form/FormBar", WHO)
s.button("StartTest", "Settings/Form/FormBar", "Start the test", extra={"custom_minimum_size": "Vector2(180, 40)"})
s.bold_label("Status", "Settings/Form/FormBar", "", 13, BAD, unique=True)
s.box("Sides", "HBoxContainer", "Settings/Form", 10)
s.instance("SideA", "Settings/Form/Sides", "res://scenes/test_side.tscn", "tside")
s.instance("SideB", "Settings/Form/Sides", "res://scenes/test_side.tscn", "tside")
# ---- page 3: the battle
s.box("BattleHolder", "VBoxContainer", ".", 4, unique=True, extra={"visible": "false", "size_flags_vertical": "3"})
s.write("test_range.tscn")
print("written")
