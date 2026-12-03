# C# port: plan and state

In this copy the user's requests replace CLAUDE.md's rules "GDScript only" and "All UI is built in code": write it
in C#, and make extensive use of Godot nodes (scenes). C / C++ was dropped by the user (2026-11-29).

## Build and run (PowerShell, from this folder)

```
$g = "C:\Users\Public\Documents\Unai\Aplicaciones\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe"
dotnet build TYHelper.csproj          # always first after changing C#
& $g --headless --path . --import
& $g --headless --path . res://scenes/smoke_test.tscn --quit-after 3000
```

- .NET SDK 10.0.404 (target net8.0). The standard Godot cannot run this copy. If `dotnet` is not found in a
  terminal opened before the install, use `C:\Program Files\dotnet\dotnet.exe`.
- On a clean machine add `-p:RestoreAdditionalProjectSources=<Godot .NET folder>\GodotSharp\Tools\nupkgs`.
- Project name is "TY helper CS": its own `%APPDATA%\Godot\app_userdata\TY helper CS` (logs, settings). The settings
  files and title picture were copied from "TY helper" once; battle statistics were not.

## State (2026-11-29): smoke test 13056 checks, 0 problems, exit code 0 (same as the GDScript original)

| Done | How |
|---|---|
| Earcut | `csharp/Earcut.cs`; `scripts/data/earcut.gd` is a bridge. Same triangles as the original on all 208 token shapes, about 55x faster (31.4 s -> 0.57 s for 20 rounds) |
| PDF writer | `csharp/PdfDocument.cs`; `scripts/data/pdf_document.gd` is a bridge. Numbers round like GDScript (`csharp/GdMath.cs`) |
| Token emblem | `csharp/TokenEmblem.cs`, bridge `token_emblem.gd` (holds the filament colours; `MAX_FILAMENTS` also in C#). Identical results on 8 emblems, about 8x faster |
| Token raster | `csharp/TokenRaster.cs`, bridge `token_raster.gd`. Identical pictures, about 16x faster. The unused `image()` was dropped |
| Token mesh | `csharp/TokenMesh.cs` (geometry, STL bytes, 3MF entries); `token_mesh.gd` keeps file writing and the how-to text. Identical meshes, STL and 3MF on 18 designs; build about 4x, 3MF about 7x faster |
| Main menu | `scenes/main_menu.tscn` (every control is a node) + `csharp/MainMenu.cs`; `main_menu.gd` deleted. Checked on a screenshot |

Everything else is still GDScript (about 35,000 lines at the start).

## Method

GDScript and C# run side by side, so the port goes class by class and the program keeps running. After every step:
build, smoke test (it stays in GDScript until the end, as the referee). Compare outputs with the original before
replacing a computing class.

- A GDScript caller of a static function cannot call C#: keep a bridge `.gd` with the old `class_name` until the
  callers are C#.
- C# calls GDScript statics with `GD.Load<GDScript>(path).Call("name", ...)`.
- C# signals and methods are seen from GDScript with their C# names (`OpenRequested`, `RefreshTitle`).

## Next

1. Noise, card model assembly (heavy computing).

Card text import, dice window, token drawings (2026-11-29; smoke test now 13061 checks, 0 problems):
- `csharp/CardTextImport.cs`: identical units and warnings on 696 cards; not faster (430 ms against 318 ms).
- `scenes/dice_input.tscn` + `csharp/DiceInput.cs` (autoload; `dice_input.gd` deleted). Die faces on the buttons
  (user request; `assets/dice/die_1..6.svg`). `TYRules._typed_dice` calls `Ask` and awaits `Answered` (C# tasks
  cannot be awaited from GDScript). Smoke test `_test_dice_input`; checked on screenshots.
- `csharp/TokenDesigns.cs`, bridge `token_designs.gd` (keeps the token list). Identical marks; outlines differ only
  by less than 1e-9 mm at a few zero coordinates.
- `csharp/Lang.cs`; `tools/lang_strings.py` now also reads `csharp/*.cs` (`Lang.T`) and `scenes/*.tscn`, and keeps
  the four const-array texts it used to drop.

Data classes (2026-11-29): `csharp/data/` = UnitData, ArmoredUnitData, GroundUnitData, AirUnitData, WeaponData,
UnitOption, TeamState, ModelWeapons; their `.gd` files are deleted. Everything they work out for all 694 cards is
identical to the original's; smoke test 13061 checks, 0 problems. No speed gain is expected from these.

Rules for C# classes that GDScript uses by name (learnt by testing):
- `[GlobalClass]`, no namespace, members in snake_case (unidiomatic, until the callers are C#).
- GDScript cannot read C# constants or enums: they are in `scripts/data/unit_defs.gd` (`UnitDefs.Category`,
  `.Status`, `.AUTO`, `.RIDERS_ON_TOP`).
- It cannot pass arguments to a constructor (`TeamState.create(name)`) and does not see default arguments (write one
  overload per short form).
- `string[]` members arrive as PackedStringArray copies: assign a new array, never `append` to one.
- Never name a static method `reload` (`ModelWeapons.forget_loaded`).

- It also does not see overloaded *static* methods (overloaded instance methods work): give each its own name
  (`UnitInstance.create` / `create_sized`).
- A property `x` reserves the C# names `get_x` / `set_x`: make it a field if a method needs that name
  (`UnitInstance.code` / `set_code`).

Battle units and shooting rules (2026-11-29): `csharp/data/UnitInstance.cs` (`UnitDefs.MoveMode`, `.MOVE_NAMES`),
`csharp/rules/ShootingRules.cs` (every TYRules rule that rolls no dice), `csharp/rules/Odds.cs`. `ty_rules.gd` keeps
the dice coroutines and forwards the rest. Identical results for every card's unit and 2,163 shooter / target pairs;
smoke test 13061 checks, 0 problems.

Node screens (2026-11-29; screenshots match the code-built screens, smoke test 13061 checks, 0 problems):
- `csharp/ui/PaperPanel.cs`: the rounded parchment box as a node (`Radius`, `Border`, `MarginH`, `MarginV`,
  `FrameColor`). Use it in scenes instead of `UIUtil.paper_frame`.
- `scenes/settings.tscn` (53 nodes) + `csharp/ui/SettingsScreen.cs`; `scenes/folder_row.tscn` (also used by the
  export window, filled by `ProgramFolders.rows`).
- `scenes/rule_library.tscn`: layout only; `rule_library.gd` keeps the logic (not ported).
- Pattern for a screen: take screenshots, build the `.tscn` with `%` unique names, wire it, compare screenshots.

Armies (2026-11-29; all five pages identical on screenshots with two saved armies loaded): `scenes/armies.tscn`
(set-up page, overview, teams window), `army_editor.tscn`, `saved_armies.tscn`, and the repeated pieces
`player_setup_row.tscn`, `player_block.tscn`, `army_column.tscn`, `player_save_row.tscn`, `saved_army_row.tscn`.
Logic stays in GDScript. Create the screens with `ArmyBuilderScreen.make()`, `ArmyEditor.make()`,
`PlayerBlock.make()`, `SavedArmiesPage.make()`. Controls were not clicked by hand. Two setup captions ("Points limit
(0 = none)", "Formation") are now translatable and lack Spanish.

**Fixed: Godot sometimes crashed while closing** (0xC0000005 / 0xC000001D): .NET's finalizer thread was still
releasing Godot objects and arrays while the engine shut down. `csharp/CleanShutdown.cs`, the **first** autoload (so it
leaves the tree last), collects and waits for finalizers. Keep it first. Reproduced with a stress scene (thousands of
UnitInstances, quit at once, `DOTNET_gcConcurrent=0`, `DOTNET_GCgen0size=0x100000`): 8 crashes in 30 runs before,
0 in 60 after. A rarer crash cannot be ruled out.

**Fixed too: closing while background threads ran** (card thumbnails) hung or crashed. `CleanShutdown` first calls
`CardImages.finish_jobs()` and `CardModels.finish_jobs()`. Closing 300 thumbnails after two frames: 10 of 10 runs hung
before (with and without the .NET fix above), 10 of 10 exit 0 after. Any new `WorkerThreadPool` task needs the same.
The hang is in GDScript code the original program shares; whether the original hangs was not tested. One smoke run had taken about 9 minutes instead of a few; cause
unknown.

Unit library (2026-11-29; sampled screenshot comparison: 3 pages identical, cards and formation editor differ in a
few pixels round the box corners): `scenes/library.tscn`, `cards_section.tscn`, `formations_section.tscn`,
`formation_editor.tscn` and `card_browser.tscn` (the card selector, also instanced in the army editor). Logic stays in
GDScript; create them with `X.make()`. Still built by code inside them: nation and formation cards, card tiles, the
formation editor's right pane.

Scenes still to do: none of the windows; see the sections below for what each scene leaves to code.

Army lists (2026-12-02): `csharp/data/Army.cs`, `ArmyEntry.cs`, `FormationData.cs` (+ `GdApi.cs`: the
autoloads and static GDScript classes for C#); their `.gd` files are deleted. Everything they work out for every
formation, the 5 saved armies and 140 generated armies (288 result lines) is identical to the original's; smoke test
13061 checks, 0 problems, no data or saved army file touched. `Army.use_formations` is a field (a property would
reserve `set_use_formations`). `FormationDB` stays GDScript: the smoke test sets its static fields, which GDScript
cannot do on a C# class. The smoke run took 383 s against 241-312 s before; C# reaching GDScript (`GdApi.Unit` looks up
the autoload on every call) may cost time - not measured.

Battle engine (2026-12-02): `csharp/battle/BattleState.cs` and `BattleStats.cs`; their `.gd` files are deleted. The
phase numbers, team names and player colours GDScript needs are in `scripts/battle/battle_defs.gd` (`BattleDefs.Phase`,
`.PHASE_NAMES`, `.MAX_PLAYERS`, `.TEAM_NAMES`; callers changed from `BattleState.`). `csharp/GdSort.cs` = Godot's own
`sort_custom` algorithm (introsort, not stable), so equal items sort as in GDScript. Seven scripted battles (2 to 4
players, teams, alternating activations, kills, mounting, buildings) plus statistics, reports and saved files: all
48,109 result lines identical to the original's. Smoke test 13061 checks, 0 problems (363 s). Two smoke-test lines
changed: `BattleStats.set_dir_override(path)` (GDScript cannot set a C# static field) and `stats.unit_record(u)` (was
the private `_rec`).

Combat planning (2026-12-02): `csharp/rules/CombatPlan.cs` = every Combat function that rolls no dice (`plan_shot`,
`plan_text`, `plan_models`, `fire_limit`, `max_shots`, `weapon_index`, `volley_groups`, `split_volley`, `part_ctx`,
`plan_volley`, `bombard_problem`, `range_in_needed`, `assault_top_weapon`, `contact_remaining`, `allocate`).
`combat.gd` keeps the rolling and resolving (coroutines) and forwards those calls, so no caller changed. Every card as
a shooter against three targets, every weapon, nine situations, six contexts, and 120 volleys split over several units:
all 64,506 result lines identical to the original's. Smoke test 13061 checks, 0 problems (297 s).

Not ported yet: FormationDB, UnitDatabase, ArmyManager, ArmyFiles and the other data classes, the rolling part of
`combat.gd` and `ty_rules.gd` (dice coroutines: porting them means C# rolls that GDScript can await, e.g. a signal per
roll), the rule libraries and rule tests, and most screens.

Battle screen (2026-12-02): `scenes/battle_screen.tscn` (top bar, turn strip, the three tabs, the end page) and
`battle_end_screen.tscn`, plus the repeated pieces `battle_team_block.tscn`, `battle_unit_row.tscn` (Card + name
button, admin tick boxes, model tile grid), `turn_pill.tscn` and `activation_picker.tscn`. Logic stays in
`battle_screen.gd` / `battle_end_screen.gd`; create the screen with `BattleScreen.make()` (main, Test range and four
smoke-test lines changed from `.new()`). Screenshots of ten states (set-up, Movement step, Armies, log, admin, end
page, back, alternating-activation picker, three players with a two-player team, and that in admin mode) match the
code-built screen except PaperPanel box corners (16-78 pixels) and the clock time on the end page. Smoke test 13061
checks, 0 problems (415 s this run; runs have taken 297-415 s). Still built by code: the step panels, model tiles,
title bars and the unit window.

Step panels (2026-12-02): every step panel's layout and repeated pieces are scenes. Layouts `step_shooting.tscn`,
`step_artillery.tscn`, `step_assault.tscn`, `step_deploy.tscn`; shared `step_top.tscn` (heading + How it works),
`grid_frame.tscn` (titled model grid, `StepPanel.grid_box`), `unit_models.tscn` (unit name + Card + tile grid),
`target_window.tscn` (the enemy-model window); rows / blocks `shooting_target_row.tscn`, `artillery_target_row.tscn`,
`movement_unit.tscn`, `move_buttons.tscn` (the six colour-styled move buttons, 24 StyleBoxFlats), `starting_row.tscn`,
`deploy_player.tscn`, `carrier_box.tscn`, `drop_box.tscn`. The panels themselves stay code-made (`.new()`, because
`rebuild()` clears and rebuilds them): `StepPanel.unpack(scene)` moves a layout scene's controls into the panel and
returns its `%` nodes. The scenes are written by `tools/scene_gen/make_step_scenes.py` (edit the generated .tscn in
Godot from now on, or rerun it: it overwrites them). `tools/lang_strings.py` now also reads OptionButton items in scenes
(`popup/item_N/text`) and `grid_box(frame, "TITLE", ...)`. Fourteen screenshots (set-up empty and with a rider, empty
and filled Starting step, Movement before and after a move, Shooting with the target window open / filled / closed /
an error, Artillery battery / window / rows, Assault) match except 35-62 pixels at box corners. Smoke test 13061
checks, 0 problems (212 s). The Artillery step was already about 20 px wider than 1600 in the original (top-right
buttons cut off); unchanged.

Test range (2026-12-02): `scenes/test_range.tscn` (all three pages: choose a test with its two tabs, the unit form,
the battle holder; create with `TestLab.make()`, main and the smoke test changed from `.new()`), `test_side.tscn` (one
unit form: preset, card id, name / type, the number grid, rules, weapon grid with its header row, situation),
`scenario_detail.tscn` and `scenario_side.tscn` (a combat scenario's settings). Lists that come from the code (steps,
presets, kinds of unit, moves, scenarios) and the number / weapon rows are filled in by `test_lab.gd`. Written by
`tools/scene_gen/make_test_range_scenes.py`; the helpers both generators share are in `tools/scene_gen/scene_lib.py`
(the step scenes came out byte-identical after the split). A scene's OptionButton with items needs `selected = 0`, or
it starts with nothing chosen (caught by the screenshots). Eight screenshots (both scenarios views, rules list /
selected rule / filter, free-test form, scenario form, a test battle) match except 22-46 pixels at box corners and a
tooltip under the real mouse cursor. Smoke test 13061 checks, 0 problems (372 s). Seven texts that were shown but
hidden from the translation scan in arrays (In Foxholes, Min, ROF H, ROF M, Fire, Weapon rules, Already shot ...) are
now found in the scenes: en.json 1621 texts, Spanish lacks them.

Formation screen (2026-12-02): `scenes/formation_screen.tscn` (top bar, notes, the two card flows; `FormationScreen.make()`,
used by Armies, the Formations preview and three smoke-test lines), `slot_column.tscn` (one slot's column, cards added
by code), `or_tag.tscn`, `missing_card.tscn` and `card_strip.tscn` (`CardStrip.make().setup(...)`), written by
`tools/scene_gen/make_formation_scenes.py`. Four screenshots (preview, preview after taking an additional unit, an
army's screen) match except 61-89 pixels at the column corners; the harness's scroll to the bottom did not scroll and
no formation with a missing card was shown, so those were not compared on screen. Smoke test 13061 checks, 0 problems
(218 s); the smoke test's folding checks (CardStrip counts per column) pass.

Card window and editor (2026-12-02): the card sheet `scenes/unit_sheet.tscn` (`UnitSheet.make().setup(...)`: title with
both emblems, the options box, the card column; pieces `sheet_option_row`, `sheet_upgrade_row`, `sheet_pill`,
`sheet_stat`), the windows `card_popup.tscn` (CardView.popup) and `card_window.tscn` (the Cards tab's window with its
buttons, emblem row and picture file dialog), and the editor `unit_editor.tscn` (`UnitEditor.make().setup(...)`) with
`editor_section`, `editor_card`, `editor_rules`, `editor_size`, `editor_upgrade`, `editor_transport`, `editor_carried`.
Still built by code (their cells depend on the card): the picture / 3D view, the armour box and the movement and weapon
tables of the sheet; the rating rows and the weapon and armour-type grids of the editor. Written by
`tools/scene_gen/make_card_scenes.py`. `PaperPanel.Outline` (new) draws the frame thicker without moving the content
(the chosen size's gold frame). `scene_lib.q` now writes newlines as `\n` (a tooltip with a line break had dropped out
of the translation scan; only editor_upgrade.tscn changed). Twenty-two screenshots (five kinds of card, the card
window, the size / upgrades window, five editors at top / middle / end) match except box corners and a faint light rim
the old card page had at its rounded edge (interiors identical). Smoke test 13061 checks, 0 problems (303 s). Nine
texts that were shown but not found by the scan are now in en.json (1630); Spanish lacks them. The size / upgrades
window of a big infantry card is taller than 900 px (also in the original).

Import, export and print (2026-12-02): `scenes/export_dialog.tscn` (all four tabs and their rows; the army drop-down,
tab titles and folder rows are filled by `_build`), `card_print_dialog.tscn`, `card_review_dialog.tscn`,
`card_align_dialog.tscn`, `token_print_dialog.tscn` + `token_card.tscn` (one token: TokenPreview node, size, tick,
copies, the Leader's emblem drop-down) + `token_filament_row.tscn`, `token_view_dialog.tscn`, `model_list_dialog.tscn`,
`card_import_dialog.tscn` + `import_card_row.tscn`, `nation_dialog.tscn`, `flags_emblems_dialog.tscn` +
`emblem_tile.tscn` (its StyleBoxFlat is local to the scene; the code sets the nation colour). Every window has
`X.make()`; the `open()` functions and three smoke-test lines use it. Logic stays in GDScript; still built by code: the
print window's card tick boxes, the "No cards" / "Nothing read yet" notes, the folder rows (`ProgramFolders.rows`), the
CardFace in the review window and the alignment pictures, and the dialog buttons added with `add_button`. The review
window sets its card holder's size in code (`CardFace.SIZE * PREVIEW_SCALE` = 480.00003 high lays out 1 px taller than
the scene's 480). Written by `tools/scene_gen/make_export_scenes.py`. Twenty-four screenshots (every export tab, opened
for an army, print window for an army / single-sided / a nation, review front / back, alignment, flags of two nations,
model list, tokens default / options, both scrolled down, token large / marked, card import empty / read, new nation
empty / typed) match except 16-86 pixels at PaperPanel box corners (a first run also showed a hover highlight under the
real mouse). Smoke test 13061 checks, 0 problems (306 s). Four window titles that were shown but not found by the scan are now in en.json (1634): Import
cards from text, Import ticked cards, New nation, Add nation; Spanish lacks them.

Small windows (2026-12-02): `scenes/army_name_dialog.tscn`, `unit_edit_dialog.tscn` (`UnitEditDialog.make()`),
`model_weapons_dialog.tscn` (`ModelWeaponsDialog.make()`; the weapon columns and model rows stay code-made),
`battle_stats_dialog.tscn`, `rule_popup.tscn`, `model_viewer_dialog.tscn` with `setting_slider.tscn` and
`setting_colour.tscn` (the settings come from the SLIDERS / CHECKS / ANGLES lists, so the rows are made from them in
code; the bottom buttons and tick boxes stay code-made), `stl_choice_dialog.tscn` with `stl_vehicle.tscn` (the part
pickers stay code-made). Written by `tools/scene_gen/make_window_scenes.py`. Ten screenshots (army name with a used
and a free name, size / upgrades, weapons per model, battle statistics both tabs, a rule, the 3D viewer for a tank and
an HQ card, the STL choice) match except 0-19 pixels at box corners (two runs of the original already differ by 4
pixels in the HQ 3D view). Smoke test 13061 checks, 0 problems (320 s); no translation key lost or added. Every window
of the program is now a scene; what is still built by code are rows, cells and lists that come from the data.

Dice and combat rolls (2026-12-02): `csharp/rules/DiceRolls.cs` (d6, dice, the typed-in dice window, roll_to_hit,
score_dice, roll_test, cross_test, needed_text, fmt_dice), `csharp/rules/CombatRolls.cs` (one hit with saves, armour,
Firepower, Bailed Out / Remount and passengers; model shots, volleys, Defensive Fire, Range In, bombardments, Smoke
Bombardments, assaults; the dice-tray groups) and `csharp/rules/RollJob.cs`. The C# methods are async; GDScript cannot
await a C# Task, so each rolling function returns a RollJob and `ty_rules.gd` / `combat.gd` keep their function names
and wait with `TYRules.job_result(job)` (at once when the program rolls, after the answer when the dice are typed in),
so no caller changed. Never use ConfigureAwait(false) there: on Godot's main thread it moved the rest of a roll to a
worker thread (which may not touch the scene); plain awaits resume inline in the frame the die is typed. Random numbers
are Godot's global ones (GD.RandRange, Array.Shuffle), as before. Two seeded battles through every rolling function
(four armies, 1,558 result lines with the event log and statistics), one with program-rolled dice and one with the dice
window answering 218 questions: identical to the original's. `RuleCode` (Rule library, "In the program's code") now also
scans res://csharp (C# method and class lines, `//` comments); data/rules/rule_code_refs.json was rewritten by it, and
two smoke-test checks now look for HEAT in CombatRolls.cs. Smoke test 13061 checks, 0 problems (304 s); no translation
key lost or added.

Data classes (2026-12-02): `csharp/data/NationDB.cs`, `FormationDB.cs`, `ArmyFiles.cs`, `ArmyModelList.cs`,
`AppSettings.cs`, `DataTransfer.cs`, `StlLibrary.cs` ([GlobalClass] static classes) and the autoloads
`UnitDatabase.cs` and `ArmyManager.cs` (project.godot points at them; no [GlobalClass], so the autoload name stays the
global name; C# code uses `UnitDatabase.Instance` / `ArmyManager.Instance`). Their `.gd` files are deleted.
`ArmyNames.free_name` (scripts/data/army_names.gd) stays GDScript: it takes a Callable, and C# receives GDScript lambdas
as null. Interop changes for the callers: GDScript sees no C# default arguments, so `query(nation, category,
include_attachments)`, `deleted_cards(nation)`, `nation_dir(prefix, user_dir)`, `load_custom(dir)`,
`get_units(owner, category)`, every `AppSettings.set_*(value, store)`, `DataTransfer.import_data(files, dest_root)` /
`import_images(files, dest_dir)` / `data_destination(rel, dest_root)` take all their arguments ("" = the normal
folder); GDScript cannot read static C# constants, so `AppSettings.program_name()` / `display_modes()` /
`default_display()` and `StlLibrary.folder_name()` / `library_file()` are functions (UnitDatabase's DATA_DIR etc. are
instance properties, so `UnitDatabase.DATA_DIR` still works); `ArmyFiles.name_use` / `import_file` always take every
argument, `ArmyFiles.safe_name` replaces `_safe`. `GdMath.NaturalNoCaseCompare` = Godot's naturalnocasecmp_to (checked
on 23,836 pairs). C# properties without [Export] are not in get_property_list() but Get() reaches them: UnitDatabase's
card loading looks each JSON key up with Get(). Recorded against the originals: 792 lines (nations, formations, saved
armies, model lists), 1,632 lines (all 696 cards as unit_to_dict, searches, card editing in user://, spawned units) and
77 lines (settings changed with store = false and put back, data and picture zips exported, read and imported into
user://, the STL library): all identical. Smoke test 13061 checks, 0 problems; no translation key lost or added.

Rule libraries, rule tests, test units, language (2026-12-02): `csharp/rules/RulesDB.cs`, `CoreRulesDB.cs`,
`RuleCode.cs`, `RuleTests.cs`, `csharp/data/TestUnits.cs` and `csharp/Lang.cs` ([GlobalClass] static classes); their
`.gd` files are deleted. `Lang` is now one global class: GDScript keeps `Lang.t` / `apply` / `available` / `current` /
`strings_of`, C# keeps `Lang.T` / `Lang.Fill` (the old internal `TYHelper.Lang` that called lang.gd is gone;
AppSettings and SettingsScreen call it directly). The tables of TestUnits (PRESETS, SCENARIOS, NUMBERS, KIND_NAMES,
STEP_NAMES, WEAPON_ROWS, SITUATION) and RuleTests (TESTS, TRIALS) were generated from the GDScript constants by a
script (same key order) and are read through functions: `TestUnits.presets()`, `scenarios()`, `numbers()`,
`kind_names()`, `step_names()`, `weapon_rows()`, `situation_defaults()`, `RuleTests.tests()`, `trials()` (test_lab.gd
holds them in `static var`s now). `RuleTests.compare(test, trials)` rolls dice, so it returns a RollJob: callers write
`await TYRules.job_result(RuleTests.compare(test, n))` (test_lab and two smoke-test lines). Interop changes for the
callers (no C# default arguments): `RulesDB.find / card_text / has / describe_bbcode(name, nation)` and
`link / links(name(s), nation, light_bg, upper)` take every argument ("" / true / false as the old defaults; card_view,
unit_sheet, test_lab and seven smoke-test lines changed); `RulesDB.reload()` (no callers) became `forget_loaded()`.
Army, ArmyFiles and ArmyModelList call `RulesDB.nation_label` directly (`GdApi.RulesDB` removed). `RuleCode`'s test
files are now `csharp/rules/RuleTests.cs` and `csharp/data/TestUnits.cs`, and its cache note names RuleCode.cs, so
data/rules/rule_code_refs.json was rewritten: only test places changed (paths / lines of the moved tables, and the
smoke-test lines edited here); every non-test place is the same. `tools/lang_strings.py` also reads C# lists
`static readonly string[] STEP_NAMES = {...}` (same names as the GDScript const lists); en.json / es.json unchanged.
Removed bridges: `earcut.gd`, `token_raster.gd`, `card_text_import.gd` - `Earcut`, `TokenRaster`, `CardTextImport` are
now global C# classes with the bridges' static functions (`Earcut.triangulate(outer, holes)`,
`TokenRaster.rasterize / simulate / render`, `CardTextImport.parse / classify_upgrade`), so no caller changed.
Recorded against the originals: 13,587 results (every rule and 18 odd names x 5 nations: keys, candidates, versions,
find, card / library / pop-up texts, links, sources; every third card's rule summaries and pop-ups; all 155 core topics
with search texts, sources, BBCode and tables; both in English and Spanish; every rule test's configs and built
battle both ways, a seeded `compare` with 3 trials per test and its result text in both languages; every preset /
scenario / config_from_card of all 696 cards and the unit built from it, situations applied; Lang functions; RuleCode's
scan of a frozen copy of every script) - identical except one line: the number of places naming "Strike Aircraft" in
the real code (9 -> 7, both test places: the C# tables put several names on one line). The bridges: 510 results
(CardTextImport on every nation's unit text and every card's upgrades, Earcut and TokenRaster on every token design):
identical.
Left in GDScript: `combat.gd` and `ty_rules.gd` (GDScript callers `await` their coroutines and use their default
arguments and constants; removing them means changing every step panel's calls to `TYRules.job_result(CombatRolls...)`:
leave it to the screen ports), `token_designs.gd` / `token_emblem.gd` / `token_mesh.gd` / `pdf_document.gd` (they hold
constants that screens read in `const` expressions - TokenEmblem colours, TokenDesigns.TOKENS, TokenMesh file names
and sizes, PdfDocument.MM - plus file writing; remove them with token_print_dialog / token_preview / card_print),
`army_names.gd` (takes a GDScript Callable), `unit_defs.gd` / `battle_defs.gd` (constants for GDScript), and
`print_export.gd`: it drives GDScript-only 3D classes (CardModels.load_model with a callback and frame waits,
InfantryRig, StlChoiceDialog, UIUtil dialogs); its geometry is already C# (PrintGeometry), port it with the 3D views.

Shared UI helpers (2026-12-02): `csharp/ui/UIUtil.cs`, `AppTheme.cs`, `Paper.cs`, `PrintAssets.cs`, `CardImages.cs`,
`ModelIcons.cs`, `ProgramFolders.cs` ([GlobalClass] static classes) and the widgets `ModelSymbol.cs`, `DropZone.cs`,
`DiceTray.cs` (+ `csharp/GdPath.cs`: GDScript's get_extension / get_basename / strip_edges, which Godot's C# versions
do not match for names without a dot). Their `.gd` files are deleted; the scenes that used drop_zone.gd / dice_tray.gd
(army_editor, card_browser, drop_box, step_shooting / artillery / assault, and make_step_scenes.py) point at the .cs.
New GDScript files: `scripts/ui/ui_defs.gd` (`UIDefs`: INK, GOOD, BAD, WARN, MUTED, CATEGORY_COLORS,
FORMATION_ITEM_ICON_W and AppTheme's BROWN, BROWN_LIGHT, BROWN_HOVER, RED, EDGE, FIELD, CLEAR - GDScript cannot read C#
constants; every `UIUtil.INK` / `AppTheme.BROWN` ... in GDScript became `UIDefs.`) and `scripts/ui/ui_actions.gd`
(`UIActions.button / confirm / file_dialog / clickable_card`: they take GDScript lambdas, which C# receives as null;
callers changed from `UIUtil.`). Interop changes for the callers (made by a script over every .gd, 52 calls): no C#
default arguments, so `UIUtil.label(text, color)`, `bold_label(text, size, color, align)`, `paper_frame(child, frame,
radius, margin_h, margin_v, border, tint, solid)`, `title_bar(title, caption, colour, size, nation)`,
`add_nation_item(opt, nation, text)`, `small_spin(..., chars)`, `Paper.style(tint, margin_h, margin_v)`,
`PrintAssets.add_emblem(nation, source, emblem)`, `ModelIcons.formation_strip(f, height, light, min_width)`,
`ProgramFolders.rows(width, compact)` (and hbox / vbox / expand / spin / check / rich / AppTheme.box, whose callers
already passed everything) take every argument; constants GDScript read are functions: `PrintAssets.svg_side()`,
`choices_file()`, `set_dir_override(dir)` (was the static var `dir_override`), `CardImages.thumb_width()`,
`extensions()`, `jobs_done()` (the smoke test read `_jobs`), `ModelIcons.res_dir()`, `fowlist_dir()`, `map_file()`;
`ModelSymbol.make(letter, colour)` replaces `ModelSymbol.new(...)` (model_tile); `UIUtil.fit_popup.call_deferred(...)`
became `(func(): UIUtil.fit_popup(...)).call_deferred()` (unit_edit_dialog, model_weapons_dialog: a C# static method is
not a GDScript Callable). `CardImages.request_thumbnail(id, done)` stays C#, but `done` must be a plain method
(card_tile passes `_show_image`): the smoke test's lambda became the method `_got_thumbnail`. C# callers now call the
classes directly (CleanShutdown -> `CardImages.finish_jobs()`, DataTransfer, DiceInput -> `AppTheme.build()`,
SettingsScreen -> `ProgramFolders.rows`). `tools/lang_strings.py` also reads `UIActions.button(...)` texts and C#
`.Text / .TooltipText / .Title ... = "..."` assignments (the formation pictures' tooltip moved to C#).
Recorded against the originals: 117,439 result lines (every UIUtil builder with many texts, colours, sizes and
alignments as node trees laid out on a 1600 x 900 stage - classes, names, every stored property incl. theme overrides
and StyleBoxes, sizes, metas, signal connection counts; the round-texture shader parameters; paper frames / round
holders; title bars of every nation; every nation and formation drop-down entry with its icon's pixel hash; message,
confirm, fit_popup and settle_popup windows' sizes and places; AppTheme.box and the whole Theme incl. the drawn tick-box
icons; Paper; PrintAssets reads for every nation in the real folder and in a user:// dump folder before and after
adding / removing flags and emblems (PNG, SVG, broken files, emblems named after the nation by hand), emblem icons'
pixel hashes, the choices file, every card's emblem and picture layout; CardImages paths of every card, textures and
thumbnails (hashes), thumbnails made on worker threads; ModelIcons for every card x 4 letters, every formation's strip
in four sizes; ProgramFolders' list and rows; DropZone, DiceTray with seeded tumbling steps): identical except one line -
a C# signal has one extra connection in `get_signal_connection_list` (Godot's own EventSignalMiddleman for C# events).
Ten windowed screenshots (menu, Unit library, the American cards with thumbnails, formations, Soviet formation cards,
Armies, Settings, Rule library, a card window, and a stage of model symbols / dice / title bars / formation drop-down /
frames): all pixel-identical. Smoke test 13061 checks, 0 problems (230 s); no translation key lost or added.
Left in GDScript: `UIActions` (Callable takers), `UIDefs` (constants). Not ported (widgets with screens' logic, for the
screen ports): `ModelTile`, `CardTile`, `CardStrip`, `StepPanel` and the dialogs.

Battle screen and step panels (2026-12-02): `csharp/ui/battle/` = BattleScreen, BattleEndScreen, StepPanel,
DeployPanel, StartingPanel, MovementPanel, ShootingPanel, ArtilleryPanel, AssaultPanel, ModelTile. Their `.gd` files
(battle_screen, battle_end_screen, step_panel, step_deploy / starting / movement / shooting / artillery / assault,
model_tile) are deleted; `scenes/battle_screen.tscn` and `battle_end_screen.tscn` point at the .cs (no generator; the
row / pill / picker / step layout scenes have no script). Rolling buttons call the C# `async Task` versions directly
(DiceRolls / CombatRolls, plain awaits; every handler checks `IsInstanceValid(this)` after an await, as a GDScript
coroutine does not resume on a freed panel); the functions the smoke test awaits (`fire`, `range_in`,
`defensive_fire`, `roll_hits`, `check_over`, `shoot_and_scoot`) return a `RollJob` (smoke test: `await
TYRules.job_result(panel.fire())`). The fields the smoke test reads keep their names and stay Godot collections
(`_shooters`, `_targets`, `_situ` (edited in place), `_weapon`, `_situ_box`, `_aim_spin`, `_fire_btn`, `_chk_skip`,
`_att`, `_over`, `_def_weapons`, `_step_holder`, `_tabs`, `_log`, `_next_btn` ...). Interop: `MovementPanel.has_fast_tactical(u, models)`
takes both arguments (`[]` = every model); `BattleDefs` gained `TAB_ARMIES / TAB_STEP / TAB_LOG` and `FAST_TACTICAL`
(GDScript cannot read C# consts). BattleScreen connects to BattleState's signals with `state.Connect(...,
Callable.From(method))`, never `+=`: a C# event subscription is not dropped when the screen is freed while the state
lives on (first smoke run: 48 ObjectDisposedExceptions from the freed log label). Still GDScript and called through
`GD.Load<GDScript>(...).Call`: card_view.gd (CardView.popup), rule_popup.gd, model_weapons_dialog.gd,
battle_stats_dialog.gd (Settings opens it too). combat.gd / ty_rules.gd / battle_defs.gd stay (smoke test,
army_builder, test_lab use them). `tools/lang_strings.py` also reads `MakeButton(...)` and C# `AddItem / AddButton /
AddCheckItem(...)` texts, and lists four texts written as `cond ? "text" : ...` in C# (CONSTANT_TEXTS); en.json and
es.json unchanged.
Recorded against the originals (harness `_dump/`, deleted): seeded battles driven through every step panel's public
functions (1v1 with stats through deploy, starting, movement with move buttons / orders / Cross tests / places,
shooting volleys with the target window, ticks and Copy to all, artillery Range In and fire, assault with Defensive
Fire / roll / counterattack, Shoot and Scoot; admin mode with tile menu; unit window; End battle dialog, end page and
back; alternating activations; a three-player battle with army buttons in the target window and the automatic end),
explanation texts, results, event log, statistics and node trees after every action: 69,858 lines with the program
rolling and 69,885 with the dice window answering (27 questions) - identical to the GDScript's after the date / file
stamp of the saved battle; same Godot warnings in both runs. 15 windowed screenshots of the battle screen at every
step with Test range units (deploy placed, movement + admin + log tab, shooting window / filled / ready / fired,
artillery, assault with attackers): byte-identical PNGs. Smoke test 13061 checks, 0 problems; main scene starts
without errors. data/rules/rule_code_refs.json is rewritten by the runs (expected).

Card screens, card windows and printing (2026-12-03): `csharp/ui/cards/` = CardsSection, LibrarySection, CardBrowser,
CardTile, CardStrip, CardView, UnitSheet, UnitEditor, UnitEditDialog, RulePopup, ModelWeaponsDialog, CardFace,
CardPrint, CardPrintDialog, CardReviewDialog, CardAlignDialog, CardImportDialog, NationDialog, FlagsEmblemsDialog,
ModelListDialog, ExportDialog, TokenPrintDialog, TokenPreview, TokenViewDialog (+ `CardActions.cs`: the C# side of
UIActions - file_dialog / confirm / button / clickable_card with C# delegates). Their 24 `.gd` files are deleted, and
so are the bridges `token_designs.gd`, `token_emblem.gd`, `token_mesh.gd`, `pdf_document.gd`: `TokenDesigns`,
`TokenEmblem`, `TokenMesh` and `PdfDocument` are now [GlobalClass] (no namespace) with snake_case statics for GDScript
(`TokenDesigns.design / ids / info / leader_emblem / font_name / area / TOKENS`, `TokenEmblem.default_filaments /
filament_colours / analyse / trace`, `TokenMesh.flat / build / check / stl_bytes / three_mf / out_names / part_name /
readme / export_files / write_3mf` - the file writing and how-to text moved from the bridge into C#). The 19 scenes
that used those scripts (library, cards_section, card_browser, unit_sheet, unit_editor, unit_edit_dialog,
model_weapons_dialog, card_strip, token_card, and every window of make_export_scenes.py) point at the .cs; the four
generators were updated and reproduce all 44 of their scenes byte for byte. C# callers now call the classes directly
(MainMenu -> ExportDialog.open, BattleState -> CardTile.nation_color_for, StepPanel -> CardView.popup /
RulePopup.connect_label, BattleScreen -> ModelWeaponsDialog). New GDScript file `scripts/ui/card_defs.gd` (`CardDefs`:
TILE_SIZE, FACE_SIZE, FACE_BLEED, PAGE_MM, BLEED_MM, EditorMode {NEW, EDIT, COPY}, TAB_CARDS / TAB_FORMATIONS,
DATA_GROUP, TOKEN_CARD_SIDE, TOKENS, the token filament colours, THICKNESS / COLOUR_DEPTH / OUT_* names - GDScript
cannot read C# constants); main.gd uses `CardDefs.DATA_GROUP`. Interop for GDScript callers (smoke test, army_editor,
formation_*): every argument passed (`UnitSheet.setup(u, dynamic, selectable, option_index)`, `UnitEditor.setup(u,
CardDefs.EditorMode.X, nation)`, `CardView.build_bbcode(u, dynamic)`, `CardPrint.layout(n, duplex, flip, offset)`,
`CardReviewDialog.open(host, cards, checks, on_close)`, `PdfDocument.stroke_rect(..., gray, width)`,
`TokenPrintDialog.refresh_previews(ids)`, `TokenDesigns.design(id, scale, extra)` ...); `CardPrint.export_pdf /
render_faces` return a RollJob for GDScript (`await TYRules.job_result(...)`), C# uses `export_pdf_async /
render_faces_async`; the C# enum is `UnitEditor.EditorMode` (Window already has `Mode`); `LibrarySection.formations` is
a Control (FormationsSection is still GDScript), so the smoke test calls it through an untyped variable. ModelView,
CardModels, ModelViewerDialog, PrintExport, ArmyNameDialog and ArmyNames stay GDScript and are called through
`GD.Load<GDScript>(...)`. `tools/lang_strings.py` also reads C# `_cells(new[] { ... })`, `CardActions.button(...)` and
lists three texts the scan no longer sees (two C# `cond ? "text" : ...`, and "%d" so en.json keeps its keys);
en.json / es.json unchanged.
Recorded against the originals (harness `_dump/`, deleted): every card's text (both point modes) and helpers, every
card's tile in five states (node trees after the thumbnails arrived), every 4th card's sheet (plus option / upgrade
choices and narrow layout for every 16th), the editor's dictionary before and after finish() for all 696 cards (node
tree every 25th), copy / new / every editing action on 4 cards, saving a copy into a user:// custom folder, card uses,
the browser with every nation x category filter, searches, picture / attachment / mine filters, unavailable cards,
card windows of 4 cards, deleted-cards window, model-weapons window, Library pages and tabs, unit edit dialogs, rule /
card pop-ups, strips: 118,514 lines, identical. Printing / export: page layouts, places, back shifts, seen-from-front
pictures, page images, PDF bytes, card rules / fonts / wrapping, print / review / align / import / nation / flags /
model list / export windows (incl. zip export and import into user:// folders), token designs, flat triangles, STL
bytes, 3MF listings, how-to texts, the token window with emblem / scale / colours and its saved files, the token view:
4,772 entries, identical except one harness line printing an object's instance id. Windowed (305 files): printed card
faces front and back of 137 cards of every nation and type, a duplex PDF with PNG pages and a single-sided PDF (bytes,
dates blanked), and 24 screenshots (Library, Soviet and British cards, card window x2, editor, new card, deleted cards,
model weapons, unit edit, card pop-up, formations tab, print, review, align x2, export and its four tabs, import,
flags, tokens): all byte-identical. Same Godot warnings, except one "ObjectDB instance was leaked at exit" in the
windowed run (probably the shared TokenDesigns instance a C# static keeps; the GDScript static var was freed).
Smoke test 13061 checks, 0 problems, exit 0 (after making `UnitEditor._link_units` a Godot Array: as a C# string[]
the smoke test's `ed._link_units.append(...)` went to a copy and two checks failed); main scene starts without errors
(only the usual "Loaded resource as image file" emblem warnings). data/rules/rule_code_refs.json is rewritten by the runs (expected).

Next: see the end of this file (after step 5).

Open: the headless smoke test ends with Godot "RID allocations ... leaked at exit" errors (textures, fonts, shaped
text) that the GDScript version did not print. Probably resources held by .NET until after shutdown; a GC call in an
autoload's _ExitTree did not help. Exit code and results are unaffected.

3D-print export (2026-11-29): `csharp/StlFile.cs` (STL reading), `csharp/PrintGeometry.cs` (mesh collecting, skinning,
OBJ, 3MF), `csharp/Welder.cs`. `print_export.gd` keeps the orchestration (model loading, zip, dialogs: port it with
the 3D view classes); `stl_library.gd` keeps the library and choices. All 92 files in the exports of 14 cards (STL,
WARNO, HQ, infantry) are identical to the original's; the 14 exports took 10 s against 35 s (includes model loading,
and the second run may have had a warmer disk cache). The smoke test does not cover the export.
No exported file was opened in Bambu Studio (files identical to the original's).
2. Data classes, then rules and battle. Dice rolls become `async Task` methods awaiting `ToSignal`.
3. UI, screen by screen, each a `.tscn` + C# script: settings, rule library, cards, formations, armies, battle,
   test range, 3D views.
4. Port the smoke test, delete the GDScript.

`tools/lang_strings.py` reads only `.gd`: before porting more screens make it read `.cs` and `.tscn` too, or new
texts will be missed.


## Step 5: 3D view classes and 3D-print export (2026-12-03)

`csharp/ui/model3d/` = CardModels, CardScenery, InfantryRig, ModelView, ModelViewerDialog, StlChoiceDialog, and
`csharp/data/PrintExport.cs` ([GlobalClass], no namespace, snake_case members; 4,168 C# lines for 3,631 GDScript lines).
Their `.gd` files are deleted (card_models, card_scenery, infantry_rig, model_view, model_viewer_dialog,
stl_choice_dialog, print_export). No GDScript file uses them any more, so no GDScript caller changed. C# callers call
them directly instead of `GD.Load<GDScript>(...)`: CleanShutdown (`CardModels.finish_jobs()`), CardBrowser
(`CardModels.forget_all()`), UnitSheet (`ModelView.available / setup / team_picker / render_picture`,
`CardModels.has_model`, `ModelViewerDialog.open`, `PrintExport.ask_and_export`). `scenes/model_viewer_dialog.tscn`
points at `ModelViewerDialog.cs` (`stl_choice_dialog.tscn` has no script); `tools/scene_gen/make_window_scenes.py`
reproduces all 10 of its scenes byte for byte. `PrintExport.export_card` returns a RollJob for GDScript (`await
TYRules.job_result(...)`), C# uses `export_card_async`; `last_notes` is read with `get_last_notes()`. Worker-thread
model reading (WorkerThreadPool) and `finish_jobs` / `release` on quit work as before.
Recorded against the originals (harness `_dump/d3.gd`, deleted): 5,453 lines of data (24 cards: WARNO and War Thunder
vehicles, aircraft, HQ cards with the commander in his hatch and his fixes, infantry with and without a transport and
every team option; node trees with transforms, mesh-array hashes, every shader parameter, skeleton poses; bounds, gun
limits, 119 clamped aims per turret, turned turrets; InfantryRig men, poses, set_man / highlight; CardScenery shaders,
moss and grass fields (MultiMesh buffers) for 3 boxes x 3 view distances, set_sky; ModelView trees for 6 cards with team
switching and setting changes; limits_text; the viewer window for 3 cards; the STL choice window for 5 cards with its
picks; part_name / safe_name): identical to the GDScript's (two GDScript runs were identical too). PrintExport of 14
cards: 14 result lines and the 119 files inside the zips (3MF parts, OBJ men) byte-identical. Windowed: 13 screenshots
(ModelView of a tank, HQ, infantry with transport, helicopter, Challenger; viewer window for tank / HQ / infantry; STL
choice; two Render picture images): within the GPU's run-to-run noise (the original's own two runs differ by 1-160
pixels, port vs original 11-537 pixels, nearly all under 16 levels, at shadow edges; Render picture of an infantry card
differs by ~250k pixels between any two runs, also the original's: the grass field moves). Smoke test 13061 checks,
0 problems; main scene starts without errors; en.json unchanged (1634 texts).
Odd, kept as it was: the 96-texture cache can drop a texture a model being loaded still needs (oldest key first; a key
loaded again keeps its old place), so in a long session a part may show untextured; which part depends on the order of
loads (seen as 5 has_tex lines moving in the recordings after the asset change below).
The recording harness needed time-based waits (up to 120 s) instead of 400-2,000 frames: on 2026-12-03 afternoon loads
sometimes took longer than that many frames.

## Shared skies and infantry bases (user request 2026-12-03)

"Use 5 sky textures that alternate between models instead of having one texture per model. Same thing with the
infantry plates, have 3 variations per plate size."
- What was per card: `card_models/sky/<card id>.webp` (660 files, one per card, 3.95 MB) and one team file per
  infantry team option, `models/team_<nation>_<key>.gltf/.bin/.mats.json` (127 x 3 files, 49.8 MB). A team file is the
  base plus its static grass; the base mesh was already the same for every team of a size (small 32x25 mm: 62 files,
  medium 50x32: 49, large 65x50: 16), only the grass differed (random, seeded by the team key; it does not avoid the
  men, who are posed at run time from `infantry/teams/<team>.json`, which stays per team).
- Now: `sky/sky_1..5.webp` = copies of the skies of TFI102, TFI109, TSY102, TIR107, TS174 (chosen from 15 candidates
  around the median cloud cover of all 660; clear to scattered cloud). `models/team_base_<size>_<1..3>` = copies of
  small: team_wgermany_ce385c646edc, team_us_2a6f591096bd, team_belgium_571d232d2dcd; medium: team_us_b174aa289c35,
  team_finland_9e8cfc99fecc, team_anzac_8467adeccb49; large: team_egermany_3222bdea7387, team_britain_e545326d12b5,
  team_finland_aa0ae6ba1ee4 (the 40th / 50th / 60th percentile of grass density of their size; the .gltf's buffer uri
  renamed). Rule (fixed, depends only on the card id): sky = (sum of the id's bytes) mod 5 + 1; base = (sum of the id's
  bytes + team option index) mod 3 + 1. 19 of 659 neighbouring card ids (sorted) share a sky; use: 134 / 127 / 131 / 134
  / 134 cards per sky.
- Done by a one-off script (scratchpad `share_assets.py`): copies, rewrites `index.json` (same format: `indent=0`, only
  `"sky"` and each team's `"model"` changed), moves the 1,041 per-card files and the old index.json to
  `card_models/_backup_per_card_2026-12-03/` (nothing deleted). No program code changed: the program reads the paths
  from index.json, so old and new index.json both work (the backup's index.json can be put back with its files).
- Disk: card_models without the backup 945.1 MB -> 896.1 MB (49.0 MB saved; sky 3.95 MB -> 29 KB, team files 49.8 MB ->
  ~2.9 MB), 1,041 files -> 32. Load time: no measurable change (loading 15 cards in a row: 4.43-4.80 s before,
  4.47-4.66 s after, 3 runs each; the time goes to vehicles, men and textures, a sky is ~6 KB).
- Checked: data recording of the 24 cards: every difference is the static grass of the bases (mesh arrays, AABB), the
  entries' hashes, and the texture-cache effect above. Print export of 14 cards byte-identical (the bare bases are the
  same mesh). Screenshots: differences only in the sky and the bases' grass (difference pictures checked for a tank,
  infantry + transport and the viewer window); base small and medium looked at, large not.
- The card pictures (PNG) keep their own skies, so the 3D view's sky no longer matches the card picture's; *Render
  picture* now renders with the shared sky / base.
- `export_models.py` (Asset Explorer, not changed here) would bring the per-card files back on a re-export. Change it:
  1. `sky_file(cid, out_dir, force)`: name `sky/sky_{k}.webp` with `k = sum(cid.encode()) % 5 + 1`, drawn with
     `CR.sky(*CR.RES, zlib.crc32((SHARED_SKIES[k - 1] + ".png").encode()))`, `SHARED_SKIES = ["TFI102", "TFI109",
     "TSY102", "TIR107", "TS174"]` (the same pictures as now).
  2. A `base_geometry(base, k, out_dir)` like `team_geometry` but named `team_base_{base}_{k}`, seed
     `BASE_SEEDS[base][k - 1]` with `BASE_SEEDS = {"small": [0xce385c, 0x2a6f59, 0x571d23], "medium": [0xb174aa,
     0x9e8cfc, 0x8467ad], "large": [0x3222bd, 0xe54532, 0xaa0ae6]}` (= int(team key[:6], 16) of the chosen files),
     fingerprint `md5(f"{base}|{k}".encode() + blender_code())`.
  3. `infantry_jobs`: `for ti, t in enumerate(teams)`: keep `tname = "team_" + nation + "_" + team_key(...)` (it still
     names the men's rig file), add the job of `base_geometry(t["base"], (sum(u["id"].encode()) + ti) % 3 + 1, out_dir)`
     to `geos` instead of `team_geometry`'s, and pass both names in `tplans`.
  4. `infantry_entry`: read `<base name>.mats.json` and write `"model": "models/" + base name + ".gltf"`; the rig stays
     `rig_library(out_dir).team(tname, ...)`.

Next: Formations (formations_section, formation_editor, formation_screen), Armies (army_builder, army_editor,
saved_armies_page, player_block, army_name_dialog, army_names), Test range, Rule library, Settings and main.gd; then the
smoke test.
