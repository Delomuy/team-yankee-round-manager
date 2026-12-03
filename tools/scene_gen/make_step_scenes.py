"""Writes the step panel scenes of the C# copy: python tools/scene_gen/make_step_scenes.py scenes (overwrites them)."""
import sys
import scene_lib
from scene_lib import *

scene_lib.OUT = sys.argv[1]

# =================================================================== shared pieces

s = Scene("StepTop", "HBoxContainer", {"theme_override_constants/separation": "8"})
s.label("Head", ".", color=HEAD, unique=True, extra={"size_flags_horizontal": "3", "mouse_filter": "1",
        "theme_override_font_sizes/font_size": "20"})
s.button("HowItWorks", ".", "How it works")
s.write("step_top.tscn")

s = Scene("GridFrame", "PanelContainer")
s.paper()
s.nodes[0][3].update({"size_flags_horizontal": "3", "script": 'ExtResource("paper")', "Radius": "10", "Border": "2", "MarginH": "6", "MarginV": "6"})
s.box("Body", "VBoxContainer", ".", 4, unique=True)
s.box("Box", "VBoxContainer", "Body", 4, unique=True, extra={"custom_minimum_size": "Vector2(0, 120)", "size_flags_horizontal": "3"})
s.write("grid_frame.tscn")

s = Scene("UnitModels", "VBoxContainer", {"theme_override_constants/separation": "4"})
s.box("Heading", "HBoxContainer", ".", 6)
s.bold_label("NameLabel", "Heading", "", 12, unique=True)
p = {"layout_mode": "2", "mouse_filter": "1", "tooltip_text": q("Click the unit's name to choose all of its models (click again to drop them)."),
     "theme_override_fonts/font": s.font(), "theme_override_font_sizes/font_size": "12", "flat": "true", "alignment": "0"}
for k in INK_KEYS_BUTTON:
    p["theme_override_colors/" + k] = INK
s.add("NameButton", "Button", "Heading", p, True)
s.button("Card", "Heading", "Card", extra={"custom_minimum_size": "Vector2(0, 22)", "focus_mode": "0",
         "tooltip_text": q("Show the unit's card"), "theme_override_font_sizes/font_size": "11"})
s.flow("Models", ".", 5, 5, unique=True)
s.write("unit_models.tscn")

s = Scene("TargetWindow", "AcceptDialog", {"ok_button_text": q("Done"), "exclusive": "false"})
s.box("Body", "VBoxContainer", ".", 6)
s.bold_label("ArmyTitle", "Body", "1. Which army?", 14, unique=True)
s.box("ArmyRow", "HBoxContainer", "Body", 8, unique=True)
s.bold_label("Intro", "Body", "", 14, unique=True)
s.bold_label("Hint", "Body", "", 13, unique=True)
s.bold_label("Error", "Body", "", 13, BAD, unique=True, extra={"visible": "false", "custom_minimum_size": "Vector2(860, 0)", "autowrap_mode": "3"})
s.scroll("Scroll", "Body", {"custom_minimum_size": "Vector2(880, 420)"})
s.box("Box", "VBoxContainer", "Body/Scroll", 4, unique=True, extra={"size_flags_horizontal": "3"})
s.write("target_window.tscn")

# =================================================================== Shooting step

GRID = ("res://scenes/grid_frame.tscn", "grid")
DICE = "res://csharp/ui/DiceTray.cs"

s = Scene("ShootingLayout", "VBoxContainer")
s.bold_label("Hint", ".", "", 13, unique=True, extra={"autowrap_mode": "3"})
s.bold_label("Error", ".", "", 13, BAD, unique=True, extra={"visible": "false", "autowrap_mode": "3"})
s.box("Body", "HBoxContainer", ".", 12, extra={"size_flags_vertical": "3"})
s.box("Left", "VBoxContainer", "Body", 4, extra={"size_flags_horizontal": "3", "size_flags_stretch_ratio": "0.85"})
s.scroll("OwnScroll", "Body/Left", {"size_flags_vertical": "3"})
s.instance("OwnFrame", "Body/Left/OwnScroll", *GRID)
s.bold_label("WeaponTitle", "Body/Left", "Weapon", 14)
s.box("WeaponBox", "VBoxContainer", "Body/Left", 2, unique=True)
s.rich("Rules", "Body/Left", 0, extra={"fit_content": "true"})
s.box("Right", "VBoxContainer", "Body", 6, extra={"size_flags_horizontal": "3", "size_flags_vertical": "3", "size_flags_stretch_ratio": "1.15"})
s.paper_panel("TargetsFrame", "Body/Right", 8, 8, 6, 2, RED, extra={"size_flags_vertical": "3"})
s.box("Targets", "VBoxContainer", "Body/Right/TargetsFrame", 4, extra={"size_flags_vertical": "3"})
s.box("TargetsHead", "HBoxContainer", "Body/Right/TargetsFrame/Targets", 8)
s.bold_label("TargetsTitle", "Body/Right/TargetsFrame/Targets/TargetsHead", "TARGETS: range and situation of each", 14,
             extra={"size_flags_horizontal": "3"})
s.button("ChooseTargets", "Body/Right/TargetsFrame/Targets/TargetsHead", "Choose targets...",
         extra={"tooltip_text": q("Opens a window with the enemy models: choose the army (when there are several), then the models shot at.")})
s.scroll("SituScroll", "Body/Right/TargetsFrame/Targets", {"custom_minimum_size": "Vector2(0, 120)", "size_flags_vertical": "3"})
s.box("SituBox", "VBoxContainer", "Body/Right/TargetsFrame/Targets/SituScroll", 3, unique=True, extra={"size_flags_horizontal": "3"})
s.flow("Volley", "Body/Right", 12)
s.bold_label("EveryShot", "Body/Right/Volley", "Every shot:", 13)
s.check("OutOfCommand", "Body/Right/Volley", "Shooter moved Out of Command (+1)")
s.check("Smoke", "Body/Right/Volley", "Shooting through Smoke (+1)")
s.check("Night", "Body/Right/Volley", "Night (+1)")
s.check("FireSmoke", "Body/Right/Volley", "Fire Smoke instead (special rule Smoke: hits place Smoke, no damage)", extra={"visible": "false"})
s.paper_panel("PreviewFrame", "Body/Right", 8, 10, 6, 2, extra={"size_flags_vertical": "3", "size_flags_stretch_ratio": "1.6"})
s.rich("Preview", "Body/Right/PreviewFrame", 120, extra={"size_flags_vertical": "3", "size_flags_stretch_ratio": "1.6"})
s.box("FireRow", "HBoxContainer", "Body/Right", 10)
s.button("Fire", "Body/Right/FireRow", "FIRE!", extra={"custom_minimum_size": "Vector2(140, 44)", "size_flags_vertical": "0"})
s.box("ResultBox", "VBoxContainer", "Body/Right/FireRow", 2, extra={"size_flags_horizontal": "3"})
s.bold_label("Result", "Body/Right/FireRow/ResultBox", "", 14, unique=True, extra={"autowrap_mode": "3"})
s.ext_res("Script", DICE, "dice")
s.add("Dice", "VBoxContainer", "Body/Right/FireRow/ResultBox", {"layout_mode": "2", "script": 'ExtResource("dice")'}, True)
s.write("step_shooting.tscn")

s = Scene("ShootingTargetRow", "HFlowContainer", {"theme_override_constants/h_separation": "10", "theme_override_constants/v_separation": "2"})
s.bold_label("Name", ".", "", 13, unique=True, extra={"custom_minimum_size": "Vector2(170, 0)", "mouse_filter": "1", "clip_text": "true"})
s.box("Shots", "HBoxContainer", ".", 2)
s.button("Minus", "Shots", "-", extra={"tooltip_text": q("One shot fewer at this model (none = it is no longer a target)")})
s.bold_label("Count", "Shots", "", 13, BAD, left=False, unique=True, extra={"custom_minimum_size": "Vector2(28, 0)"})
s.button("Plus", "Shots", "+", extra={"tooltip_text": q("One more shot at this model")})
s.box("Distance", "HBoxContainer", ".", 4)
s.check("InRange", "Distance", "In range", extra={"tooltip_text": q("The model is within the range of the chosen weapon (and not inside its minimum range).")})
s.check("Long", "Distance", "Over 40cm (+1)", extra={"tooltip_text": q("The model is more than 40cm away: +1 to hit, and +1 armour unless the weapon is HEAT.")})
s.label("Reach", "Distance", unique=True)
s.box("Facing", "HBoxContainer", ".", 4, unique=True)
s.label("FacingLabel", "Facing", "Armour hit:")
s.add("FacingOption", "OptionButton", "Facing", {"layout_mode": "2", "item_count": "3", "popup/item_0/text": q("Front"),
      "popup/item_0/id": "0", "popup/item_1/text": q("Side"), "popup/item_1/id": "1", "popup/item_2/text": q("Top"), "popup/item_2/id": "2"}, True)
s.check("Concealed", ".", "Concealed (+1)")
s.check("GoneToGround", ".", "Gone to Ground", extra={"tooltip_text": q("Gone to Ground: +2 to hit together with Concealed.")})
s.check("Cover", ".", "Bulletproof Cover")
s.button("CopyToAll", ".", "Copy to all", extra={"tooltip_text": q("Give every chosen target this range and situation (armour hit only to armoured ones).")})
s.write("shooting_target_row.tscn")

# =================================================================== Artillery step

s = Scene("ArtilleryLayout", "VBoxContainer")
s.bold_label("Hint", ".", "", 13, unique=True, extra={"autowrap_mode": "3"})
s.bold_label("Error", ".", "", 13, BAD, unique=True, extra={"visible": "false", "autowrap_mode": "3"})
s.box("Body", "HBoxContainer", ".", 12, extra={"size_flags_vertical": "3"})
s.box("Left", "VBoxContainer", "Body", 4, extra={"size_flags_horizontal": "3", "size_flags_stretch_ratio": "0.85"})
s.scroll("OwnScroll", "Body/Left", {"size_flags_vertical": "3"})
s.instance("OwnFrame", "Body/Left/OwnScroll", *GRID)
s.bold_label("WeaponTitle", "Body/Left", "Weapon", 14)
s.box("WeaponBox", "VBoxContainer", "Body/Left", 2, unique=True)
s.rich("Rules", "Body/Left", 0, extra={"fit_content": "true"})
s.box("Right", "VBoxContainer", "Body", 6, extra={"size_flags_horizontal": "3", "size_flags_vertical": "3", "size_flags_stretch_ratio": "1.15"})
s.box("SpotRow", "HBoxContainer", "Body/Right", 6)
s.label("SpotLabel", "Body/Right/SpotRow", "Spotting team from:")
s.add("Spotter", "OptionButton", "Body/Right/SpotRow", {"layout_mode": "2", "size_flags_horizontal": "3", "clip_text": "true"}, True)
s.label("AimLabel", "Body/Right/SpotRow", "Distance to the Aiming Point:")
s.add("Aim", "SpinBox", "Body/Right/SpotRow", {"layout_mode": "2", "tooltip_text": q("Distance from the bombarding models to the Aiming Point (the centre of the Template), in cm."),
      "max_value": "999.0", "value": "60.0", "suffix": q("cm")}, True)
s.label("AimReach", "Body/Right/SpotRow", unique=True)
s.flow("Checks", "Body/Right", 12)
s.check("Repeat", "Body/Right/Checks", "Repeat Bombardment on the Ranged In marker",
        extra={"tooltip_text": q("Repeat Bombardment on the Ranged In marker: Ranges In at once, no penalty.")})
s.check("NoRanging", "Body/Right/Checks", "No ranging needed (Aircraft)")
s.check("NotSeen", "Body/Right/Checks", "Not in Line of Sight of the Spotting Team (+1)")
s.check("Smoke", "Body/Right/Checks", "Through Smoke (+1)")
s.check("Night", "Body/Right/Checks", "Night (+1)")
s.box("RangeRow", "HBoxContainer", "Body/Right", 8)
s.button("RangeIn", "Body/Right/RangeRow", "Roll to Range In")
s.bold_label("RangeStatus", "Body/Right/RangeRow", "Not Ranged In yet", 13, unique=True)
s.paper_panel("TargetsFrame", "Body/Right", 8, 8, 6, 2, RED, extra={"size_flags_vertical": "3"})
s.box("Targets", "VBoxContainer", "Body/Right/TargetsFrame", 4, extra={"size_flags_vertical": "3"})
s.box("TargetsHead", "HBoxContainer", "Body/Right/TargetsFrame/Targets", 8)
s.bold_label("TargetsTitle", "Body/Right/TargetsFrame/Targets/TargetsHead", "UNDER THE TEMPLATE: situation of each unit", 14,
             extra={"size_flags_horizontal": "3"})
s.button("ChooseTargets", "Body/Right/TargetsFrame/Targets/TargetsHead", "Choose models under the Template...",
         extra={"tooltip_text": q("Opens a window with the enemy models: choose the army (when there are several), then every model under the Template.")})
s.scroll("SituScroll", "Body/Right/TargetsFrame/Targets", {"custom_minimum_size": "Vector2(0, 70)", "size_flags_vertical": "3"})
s.box("SituBox", "VBoxContainer", "Body/Right/TargetsFrame/Targets/SituScroll", 3, unique=True, extra={"size_flags_horizontal": "3"})
s.paper_panel("PreviewFrame", "Body/Right", 8, 10, 6, 2, extra={"size_flags_vertical": "3", "size_flags_stretch_ratio": "1.6"})
s.rich("Preview", "Body/Right/PreviewFrame", 100, extra={"size_flags_vertical": "3"})
s.box("FireRow", "HBoxContainer", "Body/Right", 10)
s.button("Fire", "Body/Right/FireRow", "FIRE bombardment!", extra={"custom_minimum_size": "Vector2(200, 44)", "size_flags_vertical": "0"})
s.box("ResultBox", "VBoxContainer", "Body/Right/FireRow", 2, extra={"size_flags_horizontal": "3"})
s.bold_label("Result", "Body/Right/FireRow/ResultBox", "", 14, unique=True, extra={"autowrap_mode": "3"})
s.ext_res("Script", DICE, "dice")
s.add("Dice", "VBoxContainer", "Body/Right/FireRow/ResultBox", {"layout_mode": "2", "script": 'ExtResource("dice")'}, True)
s.write("step_artillery.tscn")

s = Scene("ArtilleryTargetRow", "HFlowContainer", {"theme_override_constants/h_separation": "10"})
s.bold_label("Name", ".", "", 13, unique=True, extra={"custom_minimum_size": "Vector2(300, 0)", "clip_text": "true"})
s.check("GoneToGround", ".", "Gone to Ground (+1 to hit)")
s.check("Cover", ".", "Bulletproof Cover")
s.write("artillery_target_row.tscn")

# =================================================================== Assault step

s = Scene("AssaultLayout", "VBoxContainer")
s.box("Bar", "HBoxContainer", ".", 8)
s.button("Attackers", "Bar", "1. Assaulting models", extra={"custom_minimum_size": "Vector2(200, 38)"})
s.button("Defenders", "Bar", "2. Defending models", extra={"custom_minimum_size": "Vector2(200, 38)"})
s.button("Reset", "Bar", "Finish / start again")
s.bold_label("Hint", "Bar", "", 14, unique=True, extra={"size_flags_horizontal": "3", "autowrap_mode": "3"})
s.box("Grids", "HBoxContainer", ".", 10)
s.instance("OwnFrame", "Grids", *GRID)
s.instance("EnemyFrame", "Grids", *GRID)
s.box("Columns", "HBoxContainer", ".", 14)
s.box("Charge", "VBoxContainer", "Columns", 4, extra={"custom_minimum_size": "Vector2(320, 0)"})
s.check("Sneak", "Columns/Charge", "Infantry sneaked up on Tanks: no Defensive Fire",
        extra={"tooltip_text": q("The infantry was Concealed and did not Move or Shoot")})
s.button("ChargeButton", "Columns/Charge", "3. Charge into Contact")
s.button("ChargeCross", "Columns/Charge", "Roll Cross to charge across Difficult Terrain")
s.button("Scoot", "Columns/Charge", "Shoot and Scoot (instead of assaulting)",
         extra={"tooltip_text": q("Movement Order for the unit of the chosen assaulting models: Skill test; on a pass the teams that did not Move in the Movement Step may Move up to 10cm.")})
s.box("Defensive", "VBoxContainer", "Columns", 4, extra={"size_flags_horizontal": "3"})
s.bold_label("DefensiveTitle", "Columns/Defensive", "4. Defensive Fire: the defenders' weapons", 13)
s.box("DefWeapons", "VBoxContainer", "Columns/Defensive", 2, unique=True)
s.button("DefensiveFire", "Columns/Defensive", "4. Fire Defensive Fire")
s.box("Fight", "VBoxContainer", "Columns", 4, extra={"custom_minimum_size": "Vector2(340, 0)"})
s.box("HitRow", "HBoxContainer", "Columns/Fight", 6)
s.label("HitLabel", "Columns/Fight/HitRow", "Assault to hit on:")
s.add("HitOn", "SpinBox", "Columns/Fight/HitRow", {"layout_mode": "2", "min_value": "2.0", "max_value": "8.0", "value": "4.0"}, True)
s.label("TanksLabel", "Columns/Fight", "Hits on tanks use:")
s.add("AttackWeapon", "OptionButton", "Columns/Fight", {"layout_mode": "2", "clip_text": "true"}, True)
s.button("RollHits", "Columns/Fight", "5. Roll to hit and saves")
s.button("Check", "Columns/Fight", "6. Is the Assault over? / Counterattack test")
s.ext_res("Script", DICE, "dice")
s.add("Dice", "VBoxContainer", ".", {"layout_mode": "2", "script": 'ExtResource("dice")'}, True)
s.paper_panel("StatusFrame", ".", 8, 10, 8, 2)
s.rich("Status", "StatusFrame", 70, extra={"fit_content": "true"})
s.write("step_assault.tscn")

# =================================================================== Movement step

MODE_COLOURS = ["Color(0.35, 0.3, 0.25, 1)", "Color(0.13, 0.5, 0.17, 1)", "Color(0.8, 0.6, 0.05, 1)",
                "Color(0.85, 0.4, 0.05, 1)", "Color(0.7, 0.13, 0.13, 1)"]
FAST = "Color(0.05, 0.4, 0.45, 1)"
s = Scene("MoveButtons", "HBoxContainer", {"theme_override_constants/separation": "4"})
s.sub.append(("StyleBoxEmpty", "focus", {}))
for name, col in [("Halted", MODE_COLOURS[0]), ("Tactical", MODE_COLOURS[1]), ("Fast", FAST), ("TerrainDash", MODE_COLOURS[2]),
                  ("CrossDash", MODE_COLOURS[3]), ("RoadDash", MODE_COLOURS[4])]:
    stylebox(s, name + "_off", "Color(0.98, 0.95, 0.88, 1)", col)
    stylebox(s, name + "_hover", "Color(0.93, 0.88, 0.76, 1)", col)
    stylebox(s, name + "_on", col, col)
    stylebox(s, name + "_grey", "Color(0.98, 0.95, 0.88, 1)", "Color(0.7, 0.66, 0.6, 1)")
    s.add(name, "Button", ".", {
        "layout_mode": "2",
        "theme_override_colors/font_disabled_color": "Color(0.65, 0.61, 0.55, 1)",
        "theme_override_colors/font_hover_pressed_color": "Color(1, 1, 1, 1)",
        "theme_override_colors/font_hover_color": col,
        "theme_override_colors/font_pressed_color": "Color(1, 1, 1, 1)",
        "theme_override_colors/font_focus_color": col,
        "theme_override_colors/font_color": col,
        "theme_override_font_sizes/font_size": "13",
        "theme_override_styles/focus": 'SubResource("focus")',
        "theme_override_styles/disabled": f'SubResource("{name}_grey")',
        "theme_override_styles/hover_pressed": f'SubResource("{name}_on")',
        "theme_override_styles/hover": f'SubResource("{name}_hover")',
        "theme_override_styles/pressed": f'SubResource("{name}_on")',
        "theme_override_styles/normal": f'SubResource("{name}_off")',
        "toggle_mode": "true"}, True)
s.write("move_buttons.tscn")

s = Scene("MovementUnit", "PanelContainer")
s.paper()
s.nodes[0][3].update({"script": 'ExtResource("paper")', "Radius": "8", "Border": "2", "MarginH": "8", "MarginV": "6"})
s.box("Body", "VBoxContainer", ".", 4)
s.box("Head", "HBoxContainer", "Body", 8)
p = {"layout_mode": "2", "tooltip_text": q("Click for the card"), "theme_override_fonts/font": s.font(), "flat": "true", "alignment": "0"}
for k in INK_KEYS_BUTTON:
    p["theme_override_colors/" + k] = INK
s.add("Name", "Button", "Body/Head", p, True)
s.button("Card", "Body/Head", "Card", extra={"custom_minimum_size": "Vector2(0, 22)", "focus_mode": "0",
         "tooltip_text": q("Show the unit's card"), "theme_override_font_sizes/font_size": "11"})
s.label("OrderLabel", "Body/Head", "Order:")
s.add("Order", "OptionButton", "Body/Head", {"layout_mode": "2", "item_count": "5",
      "popup/item_0/text": q("- no order -"), "popup/item_0/id": "0", "popup/item_1/text": q("Blitz Move (Skill)"), "popup/item_1/id": "1",
      "popup/item_2/text": q("Follow Me! (Courage)"), "popup/item_2/id": "2", "popup/item_3/text": q("Cross Here"), "popup/item_3/id": "3",
      "popup/item_4/text": q("Dig In (Skill, instead of Moving)"), "popup/item_4/id": "4"}, True)
s.button("Test", "Body/Head", "Test")
s.label("OrderResult", "Body/Head", unique=True)
s.flow("Distances", "Body", 14, unique=True)
s.label("DistancesLabel", "Body/Distances", "Distances:", HEAD)
for i, name in enumerate(["Tactical", "TerrainDash", "CrossDash", "RoadDash"]):
    s.bold_label(name, "Body/Distances", "", 13, MODE_COLOURS[i + 1], unique=True)
s.box("AllRow", "HBoxContainer", "Body", 6, unique=True, extra={"visible": "false"})
s.label("AllLabel", "Body/AllRow", "All models:", HEAD, extra={"custom_minimum_size": "Vector2(230, 0)"})
s.add("Grid", "GridContainer", "Body", {"layout_mode": "2", "theme_override_constants/h_separation": "12",
      "theme_override_constants/v_separation": "4", "columns": "4"}, True)
for h in ["Model", "Movement", "Difficult terrain", "Where"]:
    s.label("Header" + h.replace(" ", ""), "Body/Grid", h, HEAD)
s.write("movement_unit.tscn")

# =================================================================== Starting step

s = Scene("StartingRow", "HBoxContainer", {"theme_override_constants/separation": "8"})
p = {"custom_minimum_size": "Vector2(300, 0)", "layout_mode": "2", "flat": "true", "alignment": "0"}
for k in INK_KEYS_BUTTON:
    p["theme_override_colors/" + k] = INK
s.add("Name", "Button", ".", p, True)
s.button("Card", ".", "Card", extra={"custom_minimum_size": "Vector2(0, 22)", "focus_mode": "0",
         "tooltip_text": q("Show the unit's card"), "theme_override_font_sizes/font_size": "11"})
s.button("Remount", ".", "", extra={"visible": "false"})
s.button("Rally", ".", "", extra={"visible": "false"})
s.button("Arrival", ".", "", extra={"visible": "false"})
s.label("Result", ".", unique=True)
s.write("starting_row.tscn")

# =================================================================== Set-up (round 0)

s = Scene("DeployLayout", "VBoxContainer")
s.label("Heading", ".", "Round 0 - set-up: who rides in or on which vehicle", HEAD, extra={"theme_override_font_sizes/font_size": "20"})
s.note("Note", ".", unique=True)
s.bold_label("Status", ".", "", 13, BAD, unique=True)
s.write("step_deploy.tscn")

s = Scene("DropBox", "PanelContainer", script="res://csharp/ui/DropZone.cs")
s.box("Body", "VBoxContainer", ".", 3)
s.bold_label("Head", "Body", "", 11, BROWN, unique=True, extra={"mouse_filter": "2"})
s.flow("Flow", "Body", 5, 5, unique=True, extra={"size_flags_horizontal": "3"})
s.write("drop_box.tscn")

s = Scene("CarrierBox", "VBoxContainer", {"custom_minimum_size": "Vector2(236, 0)", "theme_override_constants/separation": "3"})
s.instance("OnTop", ".", "res://scenes/drop_box.tscn", "drop", extra={"visible": "false", "custom_minimum_size": "Vector2(236, 70)"})
s.add("Middle", "CenterContainer", ".", {"layout_mode": "2"}, True)
s.instance("Inside", ".", "res://scenes/drop_box.tscn", "drop", extra={"visible": "false", "custom_minimum_size": "Vector2(236, 70)"})
s.note("NoSeats", ".", "(no seats inside)", unique=True, extra={"visible": "false"})
s.write("carrier_box.tscn")

s = Scene("DeployPlayer", "PanelContainer")
s.paper()
s.nodes[0][3].update({"script": 'ExtResource("paper")', "Radius": "10", "Border": "2", "MarginH": "8", "MarginV": "6"})
s.box("Body", "VBoxContainer", ".", 6, unique=True)
s.note("Note", "Body", unique=True, extra={"visible": "false"})
s.box("Columns", "HBoxContainer", "Body", 10, unique=True)
s.instance("Pool", "Body/Columns", "res://scenes/drop_box.tscn", "drop", extra={"custom_minimum_size": "Vector2(340, 120)", "size_flags_horizontal": "3"})
s.box("Right", "VBoxContainer", "Body/Columns", 3, extra={"size_flags_horizontal": "3", "size_flags_stretch_ratio": "1.6"})
s.bold_label("CarriersTitle", "Body/Columns/Right", "CARRIERS", 11, BROWN)
s.flow("Carriers", "Body/Columns/Right", 8, 8, unique=True)
s.write("deploy_player.tscn")
print("written")
