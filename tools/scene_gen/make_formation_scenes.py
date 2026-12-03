"""Writes the formation screen scenes of the C# copy: python tools/scene_gen/make_formation_scenes.py scenes
(overwrites them). The slot columns' cards are added by formation_screen.gd."""
import sys
import scene_lib
from scene_lib import *

scene_lib.OUT = sys.argv[1]
WHITE = "Color(1, 1, 1, 1)"


def box_style(s, sid, bg, border, border_w, radius, mh, mv):
    """The StyleBoxFlat AppTheme.box(bg, border, border_w, radius, margin_h, margin_v) makes."""
    s.sub.append(("StyleBoxFlat", sid, {
        "content_margin_left": f"{float(mh)}", "content_margin_top": f"{float(mv)}", "content_margin_right": f"{float(mh)}",
        "content_margin_bottom": f"{float(mv)}", "bg_color": bg,
        "border_width_left": str(border_w), "border_width_top": str(border_w), "border_width_right": str(border_w),
        "border_width_bottom": str(border_w), "border_color": border,
        "corner_radius_top_left": str(radius), "corner_radius_top_right": str(radius),
        "corner_radius_bottom_right": str(radius), "corner_radius_bottom_left": str(radius)}))
    return f'SubResource("{sid}")'


# =================================================================== the screen

s = Scene("FormationScreen", "VBoxContainer", {"size_flags_vertical": "3", "theme_override_constants/separation": "6"},
          script="res://scripts/ui/formation_screen.gd")
s.box("Top", "HBoxContainer", ".", 10)
s.button("Back", "Top", "< Back to armies")
s.label("Title", "Top", "", HEAD, unique=True, extra={"size_flags_horizontal": "3", "theme_override_font_sizes/font_size": "20"})
s.button("ClearChoices", "Top", "Clear choices", extra={"visible": "false"})
s.button("EditFormation", "Top", "Edit formation", extra={"visible": "false"})
s.label("FormationLabel", "Top", "Formation:")
s.add("Formation", "OptionButton", "Top", {"custom_minimum_size": "Vector2(400, 0)", "layout_mode": "2", "clip_text": "true",
      "fit_to_longest_item": "false"}, True)
s.bold_label("Points", "Top", "", 15, unique=True, extra={"custom_minimum_size": "Vector2(200, 0)", "horizontal_alignment": "2"})
s.note("Status", ".", unique=True)
s.label("Problems", ".", "", BAD, unique=True, extra={"autowrap_mode": "3"})
s.add("Scroll", "ScrollContainer", ".", {"layout_mode": "2", "size_flags_vertical": "3", "horizontal_scroll_mode": "0"})
s.box("Body", "VBoxContainer", "Scroll", 10, extra={"size_flags_horizontal": "3"})
s.bold_label("TopTitle", "Scroll/Body", "HEADQUARTERS AND COMPULSORY UNITS", 18, BROWN)
s.note("TopNote", "Scroll/Body", "Always part of the formation. Click a card to set its size and upgrades; where a slot offers "
       + "several cards (OR), click another card to swap.")
s.flow("TopFlow", "Scroll/Body", 12, 12, unique=True, extra={"size_flags_horizontal": "3"})
s.bold_label("BottomTitle", "Scroll/Body", "ADDITIONAL UNITS", 18, BROWN)
s.note("BottomNote", "Scroll/Body", "Optional units that scale the formation up. Click a card to take it (gold outline), click it "
       + "again to change its size and upgrades or remove it. Greyed-out cards are exclusive with a chosen one.")
s.flow("BottomFlow", "Scroll/Body", 12, 12, unique=True, extra={"size_flags_horizontal": "3"})
s.write("formation_screen.tscn")

# =================================================================== one slot: a column of OR choices

s = Scene("SlotColumn", "PanelContainer")
s.paper()
s.nodes[0][3].update({"script": 'ExtResource("paper")', "Radius": "10", "Border": "2", "MarginH": "6", "MarginV": "6"})
s.box("Cards", "VBoxContainer", ".", 4, unique=True)
s.bold_label("Group", "Cards", "", 12, left=False, unique=True)
s.label("Tag", "Cards", "", MUTED, unique=True)
s.write("slot_column.tscn")

# =================================================================== the red OR between two choices

s = Scene("OrTag", "PanelContainer")
style = box_style(s, "panel", RED, WHITE, 2, 6, 6, 1)
s.nodes[0][3].update({"custom_minimum_size": "Vector2(90, 0)", "size_flags_horizontal": "4", "theme_override_styles/panel": style})
s.bold_label("Text", ".", "OR", 15, WHITE, left=False)
s.write("or_tag.tscn")

# =================================================================== a card the formation names but the unit data lacks

s = Scene("MissingCard", "PanelContainer")
style = box_style(s, "panel", "Color(0.85, 0.84, 0.8, 1)", "Color(0.6, 0.6, 0.6, 1)", 2, 9, 8, 8)
s.nodes[0][3].update({"custom_minimum_size": "Vector2(165, 232)", "theme_override_styles/panel": style})
s.label("Text", ".", "", MUTED, unique=True, extra={"horizontal_alignment": "1", "vertical_alignment": "1", "autowrap_mode": "3"})
s.write("missing_card.tscn")

# =================================================================== a card folded to one line

s = Scene("CardStrip", "PanelContainer", {"mouse_default_cursor_shape": "2"}, script="res://csharp/ui/cards/CardStrip.cs")
s.box("Lines", "VBoxContainer", ".", 0, extra={"mouse_filter": "2"})
s.bold_label("Name", "Lines", "", 12, "Color(0.32, 0.32, 0.32, 1)", unique=True, extra={"mouse_filter": "2", "clip_text": "true"})
s.label("Id", "Lines", "", "Color(0.45, 0.45, 0.45, 1)", unique=True, extra={"mouse_filter": "2", "theme_override_font_sizes/font_size": "11"})
s.write("card_strip.tscn")
print("written")
