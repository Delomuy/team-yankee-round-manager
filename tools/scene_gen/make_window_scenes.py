"""Writes the small windows' scenes of the C# copy: python tools/scene_gen/make_window_scenes.py scenes (overwrites
them): army name, size and upgrades, weapons per model, battle statistics, rule description, 3D model viewer (frame and
setting rows) and the STL model choice."""
import sys
import scene_lib
from scene_lib import *

scene_lib.OUT = sys.argv[1]


def rich_text(s, name, parent, min_w, min_h, extra=None):
    p = {"custom_minimum_size": f"Vector2({min_w}, {min_h})", "layout_mode": "2", "size_flags_vertical": "3",
         "theme_override_colors/default_color": INK, "bbcode_enabled": "true", "selection_enabled": "true"}
    p.update(extra or {})
    s.add(name, "RichTextLabel", parent, p, True)


# =================================================================== army name and description

W = 480
s = Scene("ArmyNameDialog", "ConfirmationDialog", {"dialog_hide_on_ok": "false"}, script="res://scripts/ui/army_name_dialog.gd")
s.box("Body", "VBoxContainer", ".", 6)
s.label("Intro", "Body", "", unique=True, extra={"visible": "false", "custom_minimum_size": f"Vector2({W}, 0)", "autowrap_mode": "3"})
s.label("NameLabel", "Body", "Name")
s.add("ArmyName", "LineEdit", "Body", {"custom_minimum_size": f"Vector2({W}, 0)", "layout_mode": "2"}, True)
s.box("ProblemRow", "HBoxContainer", "Body", 8)
s.label("Problem", "Body/ProblemRow", "", BAD, unique=True, extra={"custom_minimum_size": f"Vector2({W - 170}, 0)",
        "size_flags_horizontal": "3", "autowrap_mode": "3"})
s.button("UseFree", "Body/ProblemRow", "", extra={"size_flags_vertical": "4"})
s.label("DescriptionLabel", "Body", "Description")
s.add("Description", "TextEdit", "Body", {"custom_minimum_size": f"Vector2({W}, 110)", "layout_mode": "2",
      "placeholder_text": q("Description (what this army is for, tactics, notes ...)"), "wrap_mode": "1"}, True)
s.write("army_name_dialog.tscn")

# =================================================================== a unit's size, upgrades and copies

s = Scene("UnitEditDialog", "AcceptDialog", script="res://csharp/ui/cards/UnitEditDialog.cs")
s.box("Body", "VBoxContainer", ".", 8)
s.add("Scroll", "ScrollContainer", "Body", {"layout_mode": "2", "horizontal_scroll_mode": "0"}, True)
s.box("CopiesRow", "HBoxContainer", "Body", 10)
s.label("CopiesLabel", "Body/CopiesRow", "Copies of this unit:")
s.add("Copies", "SpinBox", "Body/CopiesRow", {"layout_mode": "2", "min_value": "1.0", "max_value": "30.0", "value": "1.0"}, True)
s.bold_label("Price", "Body/CopiesRow", "", 15, unique=True, extra={"size_flags_horizontal": "3"})
s.write("unit_edit_dialog.tscn")

# =================================================================== weapons per model

s = Scene("ModelWeaponsDialog", "AcceptDialog", script="res://csharp/ui/cards/ModelWeaponsDialog.cs")
s.paper_panel("Frame", ".", 6, 12, 10, 2)
s.box("Body", "VBoxContainer", "Frame", 8)
s.label("Heading", "Frame/Body", "", HEAD, unique=True, extra={"theme_override_font_sizes/font_size": "20"})
s.note("Note", "Frame/Body", unique=True, extra={"custom_minimum_size": "Vector2(600, 0)"})
s.add("Scroll", "ScrollContainer", "Frame/Body", {"layout_mode": "2"}, True)
s.add("Grid", "GridContainer", "Frame/Body/Scroll", {"layout_mode": "2", "theme_override_constants/h_separation": "10",
      "theme_override_constants/v_separation": "6"}, True)
s.bold_label("ModelTitle", "Frame/Body/Scroll/Grid", "MODEL", 12, BROWN)
s.note("NoWeapons", "Frame/Body", "This card has no weapons.", unique=True, extra={"visible": "false"})
s.write("model_weapons_dialog.tscn")

# =================================================================== battle statistics

s = Scene("BattleStatsDialog", "AcceptDialog", {"title": q("Battle statistics"), "ok_button_text": q("Close")},
          script="res://scripts/ui/battle_stats_dialog.gd")
s.add("Tabs", "TabContainer", ".", {"custom_minimum_size": "Vector2(1400, 700)", "current_tab": "0"}, True)
s.box("Past", "HBoxContainer", "Tabs", 10, extra={"metadata/_tab_index": "0"})
s.box("Left", "VBoxContainer", "Tabs/Past", 4, extra={"custom_minimum_size": "Vector2(400, 0)"})
s.bold_label("ListTitle", "Tabs/Past/Left", "Saved battles, newest first", 14)
s.add("List", "ItemList", "Tabs/Past/Left", {"auto_translate_mode": "2", "layout_mode": "2", "size_flags_vertical": "3"}, True)
s.paper_panel("ReportFrame", "Tabs/Past", 8, 12, 8, 2, extra={"size_flags_horizontal": "3", "size_flags_vertical": "3"})
rich_text(s, "Report", "Tabs/Past/ReportFrame", 0, 300, {"size_flags_horizontal": "3"})
s.paper_panel("Global", "Tabs", 8, 12, 8, 2, extra={"visible": "false", "metadata/_tab_index": "1"})
rich_text(s, "GlobalReport", "Tabs/Global", 0, 300, {"size_flags_horizontal": "3"})
s.write("battle_stats_dialog.tscn")

# =================================================================== a special rule's description

s = Scene("RulePopup", "AcceptDialog", {"ok_button_text": q("Close")})
s.paper_panel("Frame", ".", 6, 8, 6, 2)
rich_text(s, "Text", "Frame", 580, 320)
s.write("rule_popup.tscn")

# =================================================================== the 3D model viewer

s = Scene("ModelViewerDialog", "AcceptDialog", {"ok_button_text": q("Close")}, script="res://csharp/ui/model3d/ModelViewerDialog.cs")
s.box("Body", "HBoxContainer", ".", 10, unique=True)
s.box("Left", "VBoxContainer", "Body", 4, extra={"size_flags_horizontal": "3", "size_flags_vertical": "3"})
s.add("ViewHolder", "Control", "Body/Left", {"custom_minimum_size": "Vector2(200, 150)", "layout_mode": "2",
      "size_flags_horizontal": "3", "size_flags_vertical": "3"}, True)
s.label("Hint", "Body/Left", "Drag to turn, right-drag to move, wheel to zoom, double-click to centre. Click a soldier, then click him again to change his model or pose.",
        MUTED, extra={"custom_minimum_size": "Vector2(200, 0)", "text_overrun_behavior": "3"})
s.add("Scroll", "ScrollContainer", "Body", {"custom_minimum_size": "Vector2(330, 0)", "layout_mode": "2", "size_flags_vertical": "3",
      "horizontal_scroll_mode": "0"})
s.box("Side", "VBoxContainer", "Body/Scroll", 6, unique=True, extra={"size_flags_horizontal": "3"})
s.write("model_viewer_dialog.tscn")

s = Scene("SettingSlider", "VBoxContainer", {"theme_override_constants/separation": "6"})
s.box("Head", "HBoxContainer", ".", 4)
s.label("SettingName", "Head", "", unique=True, extra={"size_flags_horizontal": "3"})
s.label("Value", "Head", "", unique=True)
s.add("Slider", "HSlider", ".", {"layout_mode": "2", "size_flags_horizontal": "3"}, True)
s.write("setting_slider.tscn")

s = Scene("SettingColour", "HBoxContainer", {"theme_override_constants/separation": "6"})
s.label("SettingName", ".", "", unique=True, extra={"size_flags_horizontal": "3"})
s.add("Picker", "ColorPickerButton", ".", {"custom_minimum_size": "Vector2(70, 26)", "layout_mode": "2", "edit_alpha": "false"}, True)
s.write("setting_colour.tscn")

# =================================================================== STL model choice (Export 3D print)

SW = 640
s = Scene("StlChoiceDialog", "ConfirmationDialog")
s.add("Scroll", "ScrollContainer", ".", {"custom_minimum_size": f"Vector2({SW + 30}, 200)", "horizontal_scroll_mode": "0"}, True)
s.box("Content", "VBoxContainer", "Scroll", 10, unique=True, extra={"custom_minimum_size": f"Vector2({SW}, 0)"})
s.note("Intro", "Scroll/Content", unique=True, extra={"custom_minimum_size": f"Vector2({SW}, 0)"})
s.write("stl_choice_dialog.tscn")

s = Scene("StlVehicle", "PanelContainer")
s.paper()
s.nodes[0][3].update({"script": 'ExtResource("paper")', "Radius": "8", "Border": "1", "MarginH": "8", "MarginV": "6",
                      "FrameColor": "Color(0.55, 0.45, 0.3, 1)"})
s.box("Box", "VBoxContainer", ".", 4)
p = {"layout_mode": "2", "theme_override_font_sizes/font_size": "17"}
for k in ["font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color"]:
    p["theme_override_colors/" + k] = INK
s.add("Use", "CheckBox", "Box", p, True)
s.box("Line", "HBoxContainer", "Box", 6)
s.label("ModelLabel", "Box/Line", "Model:")
s.add("Model", "OptionButton", "Box/Line", {"custom_minimum_size": f"Vector2({SW - 70}, 0)", "layout_mode": "2", "clip_text": "true",
      "fit_to_longest_item": "false"}, True)
s.box("Parts", "VBoxContainer", "Box", 3, unique=True)
s.write("stl_vehicle.tscn")
print("written")
