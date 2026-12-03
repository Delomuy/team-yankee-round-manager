# Team Yankee unit manager and round manager — project context

**This folder is the C# port.** Read `PORT_PLAN.md` first: it gives the build and test commands and what is ported,
and it overrides what follows (which describes the GDScript original): C# and node scenes are wanted here, and only
Godot .NET can run it.

Godot 4 project (GDScript only) for the tabletop wargame **Team Yankee**: browse unit cards, build armies with
points, and run a battle step by step with every roll made and explained by the program.

**Read this first: test with the real Godot.** The user's Godot 4.7.2 is on this machine (console build, use it for
headless runs):
`C:\Users\Public\Documents\Unai\Aplicaciones\Godot_v4.7.2-stable_win64.exe\Godot_v4.7.2-stable_win64_console.exe`
(the `.exe` in the middle is a folder name). The smoke test passes headless (13056 checks, 0 problems, exit code 0, 2026-11-28, after the hide Battle / Test range setting; 13046 on 2026-11-25, after two armour types per card; 13027 the same day, after the HQ card field; 13023 checks with 696 cards in 21 nations,
2026-11-23, after renaming Unit library / Rule library; 13019 on 2026-11-22, after the Rules section; same day 13011 after the battle statistics; earlier 2026-11-21, after the battle screen fit / target window; one run beside the user's open Godot failed 3 formation-editor / export-window checks, the rerun passed; its random army has no artillery, so the model artillery
test prints "not tested"; the count varies a little with the random battle). It switches Use formations off for its run (like typed-in dice). It waits a frame between test groups: run in one frame it overflowed Godot's message queue and crashed
(signal 11) after printing "finished" - check the exit code, not only the summary line. It re-seeds the RNG before
the random battle (frames in between use random numbers; an unlucky battle floods the queue and crashes).
Its formation / card checks must not depend on formations the user fills in (the user edits those files). The random
battle draws only cards of the original unit files (`_base_pool` / `_base_nations`): the user's own cards and nations
(the user added France, 27 cards, 2026-11-12) once sent it down a path that flooded the log and crashed Godot; it
also uses only `BATTLE_NATIONS` (the first eight), and its shooting check picks a ground target. It needs a frame
before `_test_screens` and two before `_test_menu`: with ~700 cards the menu queued over a million deferred calls in
one frame and crashed Godot (signal 11).
Layouts have not been checked by eye. Run logs of the user's own sessions are in
`%APPDATA%\Godot\app_userdata\TY helper\logs\godot.log` - read them when the user reports a bug.

---

## 1. How to run and verify

| What | How |
|---|---|
| Open | Godot 4 (project says `config/features = "4.7", "Mobile"`), window 1600x900 |
| Main scene | `res://scenes/main.tscn` (root script `scripts/ui/main.gd`) |
| Smoke test | `res://scenes/smoke_test.tscn` (F6). Prints `=== finished: N checks, M problem(s) ===` |
| Static lint | `python3 tools/gdlint.py .` from the project root. Prints `files N problems M` (**the script is missing from `tools/` as of 2026-11-11**) |
| Regenerate unit JSON | `python tools/convert_units.py --all` (every `data/<prefix>/*_units.txt` -> its `.json` next to it) |
| Fetch cards + formations from fowlist.com | `python tools/fetch_fowlist.py [--nations "West German" ...] [--dry-run] [--data DIR]` (see 8. Gotchas) |
| Regenerate rules JSON | `python tools/extract_special_rules.py` (needs pdfplumber and the Special Rules PDF) |
| Fetch model icons from fowlist.com | `python tools/fetch_icons.py [--nations ...] [--refresh]` -> `model_icons/fowlist/*.svg` + `card_icons.json` (2026-11-18: 197 pictures, 676 cards; 18 transports without one; `TNO-NM135-scout.svg` is a 404 on the site) |

`tools/gdlint.py` checks bracket balance, that methods called on known classes exist with the right number of
arguments, and that `%` format strings have the right number of placeholders. It does **not** type-check or know the
Godot API. Passing it means little.

Headless runs (PowerShell, from the project root; `$g` = the console Godot above):

```
& $g --headless --path . --import                                         # rescan: registers new class_name files
& $g --headless --path . res://scenes/smoke_test.tscn --quit-after 3000   # smoke test
& $g --headless --path . --quit-after 200                                 # main scene starts without errors
```

**New `class_name` files must be registered** in `.godot/global_script_class_cache.cfg` before anything that uses
them compiles. Files written outside the editor are only picked up when Godot rescans; otherwise every script that
names the new class fails with "Could not find type" (this is how "armies cannot be created" happened: `Army` used
`FormationDB` / `FormationData`). After adding a class, run the `--import` line above.

## 2. Conventions

- GDScript with **tabs**, static typing everywhere (`var x: int = 0`, typed loops `for u: UnitInstance in list`).
- **All UI is built in code.** The two `.tscn` files only attach a root script. Do not add scene files for UI.
- English UI text, plain wording, British rule terms as on the cards (Armour, Stabiliser). The English text is the
  translation key (`Lang`, `lang/<code>.json`): Godot auto-translates Label / Button / tooltip / drop-down / title
  text that equals a key, so write fixed texts as whole literals (concatenating literals with `+` is fine). Wrap a text
  that gets numbers with `%`, or is joined to a value with `+`, in `Lang.t("...") % [...]` (works in static functions,
  unlike `tr()`); pass shown constants (step / move / order names, nation labels) through `Lang.t` where they are used.
  `UIUtil.title_bar` translates before making capitals. Never wrap ids, drag kinds, paths or file names. After adding or changing texts run
  `python tools/lang_strings.py` (refreshes `lang/en.json`, counts what each language lacks).
- Every class has a `class_name` and a `##` doc comment at the top saying what it is for.
- Helpers are static classes (`UIUtil`, `AppTheme`, `Paper`, `TYRules`, `Combat`, `RulesDB`, `ModelWeapons`,
  `ModelIcons`, `CardImages`).
- Text on the parchment must be dark (`UIUtil.INK`). White text is only for brown/red buttons and title bars.
- Rounded boxes: use `UIUtil.paper_frame(child, frame_color, radius, margin_h, margin_v, border)`.
  **Do not use `clip_children`**: nesting it made the tables disappear (see Decisions).
- Popups: the theme gives every `Window` a brown frame / title bar (`embedded_border`) and every `AcceptDialog` a
  parchment page; `main.gd` also sets the theme on the root window, so dialogs added to `get_tree().root` match.
  A popup with a scroll area calls `UIUtil.fit_popup(dlg, scroll, content, max_h)` after `popup_centered()` so it
  shrinks to its content (card windows, `CardView.popup`, `UnitEditDialog`, `ModelWeaponsDialog`).
- Keep things narrow (the screen is 1600 px): `UIUtil.narrow(option_button, width)` for drop-downs with long
  entries (formations, transports, presets), `UIUtil.small_spin(...)` for numbers in tables (a plain SpinBox is
  never narrower than ~4 characters), wrap long labels, `HFlowContainer` for rows of tick boxes.
- The battle screen fits 1600x900 without scrolling the page (user request 2026-11-21): Shooting and Artillery fill the
  *Current step* tab (`size_flags_vertical` expand) with two columns; only their own-model grid, target rows and
  explanation scroll inside. Enemy models are picked in a window (`StepPanel.open_picker` / `refresh_picker` /
  `close_picker`: army buttons when several enemy players, then that army's models). Long step help is a *How it
  works* button (`StepPanel.step_top(title, Lang.t(help), buttons)`). Every unit name has a *Card* button
  (`StepPanel.card_button(u, host)`; `unit_heading`, Movement, Starting, Armies tab). Other step panels still grow
  inside the step's scroll.
- Rule numbers the user may want to change live as constants at the top of `scripts/rules/ty_rules.gd`.

## 3. Layout of the repository

```
project.godot                 name "TY helper"; autoloads: UnitDatabase, ArmyManager, DiceInput
scenes/main.tscn, smoke_test.tscn
data/<prefix>/                one folder per nation (21: anzac, britain, belgium, canada, cuba, czech, denmark, french,
                              finland, wgermany, iraq, iran, israel, netherlands, norway, poland, ussr, sweden, syria,
                              us, egermany = NATIONS in tools/fetch_fowlist.py), every file named <prefix>_...:
  <prefix>_units.txt          FowList list text, written by tools/fetch_fowlist.py (was hand-copied for 8 nations)
  <prefix>_units.json         converted cards (694 + 2 kept old ones), loaded at start
  <prefix>_custom_units.json  cards made / copied / changed in the Cards tab (override same-id cards; French = only this)
  <prefix>_formation_data.json  formations of the nation (Soviet: the user's own 13; the rest from fowlist.com)
data/nations.json             nations added in the program (French)
lang/<code>.json              one file per language: {"code", "name", "strings": {English text: translation}};
                              en.json = every text (template, made by tools/lang_strings.py), es.json = Spanish (1550 of 1612, 2026-11-29: missing = the example / unit texts, which stay English, and the newer 3D view / Render picture / Export 3D print / commander / HQ card texts; the core rule texts themselves are English data, like cards)
data/rules/special_rules.json 155 special rules extracted from the Special Rules PDF
data/rules/core_rules.json    core rules (CoreRulesDB, Rule library section): 11 chapters, 155 topics, written out by hand in plain words from
                              relevant docs/Rules.txt (OCR of rulebook pp. 24-56, page = book page) and the Quick Reference (assault,
                              morale, reserves, ambushes, minefields; "source": "quick reference"); "applied" = the program plays it.
                              Its "note" field documents the format; a topic may have a "table" {columns, rows, widths} (Terrain features =
                              the terrain table, user request 2026-11-22). Doubtful numbers are flagged in the texts (terrain table Dash column, weapons
                              firing modifiers, Bomblets)
data/rules/extra_rules.json   user's own rule descriptions (empty)
data/rules/rule_code_refs.json  generated by RuleCode: where the code names each rule (for exported builds)
data/model_weapons.json       created at runtime: weapons per kind of model
card_images/                  optional card pictures named <card id>.png
card_models/                  optional 3D models, made by the Asset Explorer's
                              tools/card_render/export_models.py (user request 2026-11-27; its README
                              has the details). NOT baked (user's choice): `models/<name>.gltf` + .bin = geometry
                              only, one per distinct vehicle (243 for 514 cards), materials `ty_m<k>`, turret
                              parts `turret__*`; `textures/<md5>.webp`, `camo/<md5>.webp` = the card render's own
                              textures, each once; `index.json` {"version": 2, "cards": {id: {model, camo,
                              camo_tile, materials {ty_m<k>: {mode paint/camo/black/glass/flat, tex, gain, sat,
                              alpha}}, look, pose, turret_pivot (Blender axes), air}}}. Has a .gdignore (not
                              imported by the editor) and is git-ignored. Looked up in <exe folder>/card_models,
                              res://card_models (editor), user://card_models.
                              `CardModels` reads them on WorkerThreadPool threads (GLTFDocument; geometry cached as
                              PackedScene, textures as ImageTexture, released on quit: static caches outlived the
                              renderer and Godot reported leaks) and paints every part with `PAINT_SHADER` = the
                              maths of blender_render.build_material (Blender object coordinates = Godot
                              (x, -z, y); BOX projection blend 0.25, v flipped; Hue/Sat/Value node), turns the
                              turret about its pivot and banks aircraft as on the card picture. No wash / drybrush.
                              `UnitSheet._picture` shows `ModelView` instead of the picture when the card has a
                              model (not headless), with *Picture* (swap) and *3D view...* = `ModelViewerDialog`.
                              `ModelView` = the card render's look: the 3 softboxes turning with the camera
                              (`SOFTBOXES`, energy = power x pose key x `LIGHT_SCALE` = 0.8 / PI^2, soft shadows
                              from all three, `SOFTBOX_ANGLE`; ambient 0.13; calibrated against the card pictures),
                              linear tonemap (Blender "Standard"), 14 deg lens (85 mm), framed like the render from
                              the card's angle (`_card_distance`, `frame_y`), no depth of field (removed; README
                              line about it is stale), no ground for aircraft; opens at the card's angle
                              (`card_angle`). Background = `CardScenery` (user request 2026-11-27 "same background
                              and grass as the renders"): the card's own sky picture (card_models/sky/<id>.webp,
                              screen space, cover-fitted) and blender_render's moss (ground + 12 alpha-scissor
                              shells, Blender's Perlin noise ported exactly: lookup3 hash, fBm; sub-pixel octaves
                              skipped by the geometric-mean pixel footprint; lower shells darkened instead of the
                              Cycles self-shadowing). Ground layers are drawn both sides; the camera is kept above
                              the ground. 8.3 ms a frame (vsync) at 1060x730 on the user's RTX 5050. Options
                              `card_sky`, `card_grass` (off = colour gradient / plain ground).
                              Very low card angles (Challenger 2 HQ, -4 deg) show the moss behind the tank as a flat
                              band, not tufts.
                              Default ground since 2026-11-28 (user request): grass cards (`grass_cards`, CardScenery
                              FIELD_SHADER / place_grass_field): one MultiMesh of crossed upright cards with the
                              infantry bases' blade atlas over the moss ground layer (shells hidden), card size
                              growing with the distance from the camera (FIELD_CARD_H 0.22 m, FIELD_TALL 1.6,
                              FIELD_DENSITY 18/m2 near, FIELD_RADIUS 8 lengths: 12k-55k cards), coloured with the moss
                              shader's ramp / shading / dry patches, matt, no shadows cast. 3.5-4.8 ms GPU a frame
                              against 6-14 ms for the moss shells (RTX 5050, 912x476); off = the moss shells.
                              *Render picture* (card window's 3D view, UnitSheet._render_picture, 2026-11-28): replaces
                              the card's picture with `ModelView.render_picture` - its own off-screen view (instance
                              `overrides` over the shared settings via `_opt`: DEFAULTS + the card's angle, keeping the
                              turret / gun settings, team option and soldiers), PICTURE_SIZE 912x476, saved by
                              `CardImages.set_image_data` (confirm first when the card has a picture). The 475 tool-made
                              pictures (generated.json + _infantry/copied.json) were re-rendered this way 2026-11-28
                              (0.63 s a card; Blender backup in ASSET EXPLORER/exports/team_yankee/
                              _card_images_backup_2026-11-28); the 185 manual pictures were left alone.
                              Files are at 1:100 in mm (user request 2026-11-27; entry `units_per_m` 10, missing = 1):
                              `CardModels._assemble` builds in file units, then wraps the result in a node scaled
                              1 / units_per_m, so the viewer, lights, moss and pose numbers stay full-size
                              metres; PAINT_SHADER divides by `units_per_m` for the camo's object coordinates
                              (`obj_pos`), the infantry base's earth noise uses the raw mm (`raw_pos`).
                              Infantry cards (user request 2026-11-27): entry `teams` (each option its own model on its
                              base: chunky figures, earth `team_base` = mode 5 with Blender's 3D noise
                              `CardScenery.NOISE3_FUNC`, grass `team_grass` = mode 6 vertex colours), `team` = the
                              card picture's; the transport is `model` (none: the team alone). `_assemble` puts the
                              base where blender_render does (camera side, `place.gap`, forward shift; meta "focus"
                              = the team). `ModelView.team_of` / `set_team` (shared by every view of
                              the card) and `ModelView.team_picker(view)`: bottom row of the card window's picture,
                              top of ModelViewerDialog. Checked on screenshots 2026-11-27 (TU104 both teams + M113,
                              TS104a PKM team + BMP-1). Godot shaders: no `return` in fragment(), and a function
                              parameter must not share a uniform's name (both broke the paint shader once).
                              Settings shared by every view (`ModelView.setting` / `set_setting`,
                              user://model_viewer.cfg section "view2", not settings.cfg: AppSettings.save rewrites
                              that file). A stretched SubViewportContainer never shrinks below its viewport: put it
                              in a plain Control (`ModelView.framed`), never straight in a container.
                              *Reload pictures* also calls `CardModels.forget_all()`. Checked on screenshots
                              2026-11-27 (M1 Abrams, Viggen, Challenger 2 HQ, BMP-1 OP): BMP-1 close to its card;
                              War Thunder camo (Challenger 2) still lighter than on its card.
                              Turret and gun (`CardModels.turn_turret`): settings `turret_yaw` / `gun_elevation`, kept
                              inside the real vehicle's limits (card entry `gun_limits`, `clamp_aim`; `gun_pivot`,
                              `turret__gun__*` parts). HQ commander: card entry `commander` = a figure stood in the
                              hatch (`_add_commander`), lid cut out by the paint shader; hand fixes per vehicle model in
                              user://commander_fixes.json (`set_commander_fix` / `place_commander`). Infantry men are
                              not baked models: `InfantryRig` (`scripts/ui/infantry_rig.gd`) poses card_models/infantry/
                              at run time; the soldier / pose chosen per man is in user://infantry_men.cfg.
                              `PrintExport` writes one .zip per unit: <unit>.3mf (vehicle; for infantry the bare bases)
                              + one .obj per different infantryman and squad weapon.
                              `tools/lang_strings.py` does not see texts in const arrays: it dropped "Armour"
                              (FormationEditor.GROUPS) from en.json and the smoke test failed (es.json key without
                              English); put back by hand 2026-11-27 - check after every run (2026-11-28 again: Armour,
                              All cards, With a picture, Without a picture).
                              Model source (2026-11-28): every vehicle entry has `"source"` "warno" / "war_thunder"
                              (export_models.card_entry; the existing index.json was marked by the Asset Explorer's
                              card_render/mark_model_sources.py from warno_mapping.csv: 581 WARNO, 43 War Thunder).
                              *Export 3D print...* (`PrintExport`, card window): user request 2026-11-28 - vehicles
                              come from the user's STL files first (`StlLibrary`, below), else from a WARNO card model
                              split into two 3MF objects, hull and turret (all `turret__*` parts, so the gun stays on
                              the turret - never split them); War Thunder card models are never exported
                              (`PrintExport.last_notes` says so). Every part is its own object; `_write_3mf` lays them
                              out in rows of `PLATE_WIDTH`. Checked headless 2026-11-28 (T-72B STL: 3 closed parts;
                              Leopard 1 WARNO: hull + turret; Challenger 2 refused; StlChoiceDialog built for 16 cards).
                              WARNO meshes have open edges (game meshes), the STL kits are closed. Not looked at on screen.
../STL for Team Yankee/       the user's STL files (outside the repository), one folder per nation of origin (NATO\USA,
                              UK, GERMANY, NETHERLANDS, CANADA; WARSAW PACT\URSS ...; NEUTRAL NATIONS\SWEDEN, AUSTRIA,
                              Isreal; MIXED NATIONS = crews / mixed troops; CIVILIAN), Terrain left alone, `_ARCHIVES`
                              (extracted zips, readme, organise_log.txt), `_DUPLICATES` (byte-identical copies +
                              duplicates.json: removed copy -> kept file; .x_t Parasolid copies were not extracted).
                              `stl_library.json` = made by `tools/build_stl_library.py` (KITS: groups Hull / Turret /
                              Gun / Extras by file-name regex, "up" y for the "1-100 ..." kits else z, "scale" (Pbv 302
                              1:285 -> x2.85, Strv 103 jerry-can files in cm -> x10); VEHICLES: card composition name ->
                              kit options with default parts; 42 kits, 104 vehicles, 317 cards). Edit the script, not
                              the JSON. `StlLibrary`: folder (user://stl_library.cfg, else beside the project / program),
                              `vehicles_of(unit)`, `options`, `choice` / `set_choice` (user://stl_choices.json),
                              `read_stl` (binary / text, welded, Z up). `StlChoiceDialog`: per vehicle Export tick, model
                              option, part pickers (user request: the user decides between model options).
data/infantry_poses/          the user's own infantry animations (2026-11-28; user request: weapon / hand placement fixed
                              by hand). Edited in Blender: ASSET EXPLORER/exports/team_yankee/infantry_posing/animations/
                              <animation>.blend (one per animation: "01 EDIT ME" master + one man per compatible weapon
                              with his own Weapon / left hand / left finger offsets and a `use_weapon` tick; built by the
                              Asset Explorer's card_render/infantry_blend.py; NEVER rebuild over them, they hold the
                              user's work). Exported by card_render/export_poses.py ("Send animations to TY helper.bat"
                              next to the folder): index.json {unused: [poses], animations: {pose: {weapons: {weapon:
                              file}, excluded: [weapons]}}} + <pose>__<weapon>.json {bones: {name: 3x4 world matrix},
                              gun}. `InfantryRig`: `user_pose(pose, weapon)` -> `pose_soldier(..., user)` uses those bones
                              and the gun place, no hand IK; the slung weapon (arme_2, a child of the right hand in the
                              skeleton) is put back where the game's animation has it relative to `bip01 spine1`;
                              `poses_for(man)` / `default_pose(man)` / `pose_allowed` leave out unused animations and a
                              weapon's excluded ones (all of a man's poses excluded = his own list, game pose); `choice`,
                              `set_man` and ModelView's soldier menu use them; `forget_all` (Reload pictures) re-reads.
                              2026-11-28: 108 poses, 8 animations (aim, aim_mg, crouch, crouch2, look, run, walk, bazooka
                              in 3 launcher groups); unused fire, fire_mg, bazooka_fire, idle, idle2, idle_mg, idle_mg2;
                              UK vz. 59 excluded (tripod). 830 of 850 team men use them; still the game's: vz. 59 (all its
                              poses excluded), FAMAS AC58 and Dragon II in bazooka. Blender files show spine / neck / head
                              0.14 mm (print scale) off the game's (pelvis -> spine was linked; unlinked for new builds).
                              Checked headless (TS104a export, smoke test); not looked at in the running program. The
                              card pictures made before are not re-rendered.
model_icons/                  optional model icons named <card id>.png/.svg or <type letter>.png
  fowlist/                    fowlist.com silhouettes (black SVG) + card_icons.json {card id: file}, by tools/fetch_icons.py;
                              ModelIcons.get_icon: own card picture > this map (site_icon) > type letter > ModelSymbol.
                              Formations are told apart by `ModelIcons.formation_strip(f, h, light, min_width)` = pictures of
                              the HQ + first card of each compulsory slot, one per unit-type word, each with its transport
                              (BMP vs BTR-60 battalions), max 3 (`formation_textures`). Black on parchment (formation cards,
                              Armies overview: `UIUtil.formation_icons`), white + padded to 76 px in every formation
                              drop-down (`UIUtil.add_formation_item`; the brown buttons and their lists are dark).
                              Checked on screenshots 2026-11-18
                              (the U-S-*.png / U-U-*.png in model_icons/ are the user's older white examples, unused: not card ids)
assets/parchment.jpg          background texture
assets/fonts/                 DejaVuSansCondensed-Bold.ttf (+ DejaVu-LICENSE.txt): the letters of the 3D-printed tokens
tools/convert_units.py        FowList text / loose JSON -> units JSON
tools/fetch_fowlist.py        fowlist.com -> every nation's <prefix>_units.txt / .json and formations (cache: fowlist_cache/)
tools/fetch_icons.py          fowlist.com list-builder pictures (platoonImageSpan img/<name>.svg) -> model_icons/fowlist/
tools/lang_strings.py         scans scripts/ for UI texts -> lang/en.json; reports missing texts per language
tools/extract_special_rules.py  PDF -> special_rules.json
tools/gdlint.py               the static lint
scripts/data/                 resources and battle-time objects
scripts/rules/                rules engine (no UI)
scripts/battle/battle_state.gd, battle_stats.gd
scripts/ui/                   every screen, panel and widget
scripts/tests/smoke_test.gd
README.md                     user-facing manual (keep it in step with the code)
```

Shared through a **private** GitHub repository (2026-11-12, set up by the user with GitHub Desktop; Git is not
installed on the command line). `.gitignore` (checked 2026-11-29) leaves out only `.godot/`, `/android/` and
`/card_models/`. **It does not list** `relevant docs/` (rulebook, Quick Reference, Special Rules PDF: copyrighted,
never upload), `saved_army/` (the user's armies) or `exacutables/` (built .zips): none of them was in the git index
on 2026-11-29, but nothing stops them being committed. `card_images/` is tracked. Rule texts in `data/rules/` and the FowList copies are third-party too: keep the
repository private. The README's "How to run" section is written for people who clone it.

## 4. Architecture

### 4.1 Data layer (`scripts/data/`)

| Class | Kind | Purpose |
|---|---|---|
| `UnitData` | Resource | One card. `Category { ARMORED, GROUND, AIR }`, stats, `options`, `upgrades`, `weapons`, `special_rules`. `AUTO := -1` means unlimited / no check. Upgrades are paid three ways, `upgrade_kind(i)`: `once` (`per_model` false), `choice` (`per_model` true: player picks how many, `upgrade_limit` = "up to N/two" or models), `model` (`"per": "model"`: cost x `upgrade_units(i, option)` = models of the size, or rows whose name has `count_models`, or fixed `count`, divided by `group` rounded up). **`upgrade_cost(i, qty, option)` needs the chosen size** for `model` upgrades. `upgrade_price_text(i)` for display |
| `ArmoredUnitData`, `GroundUnitData`, `AirUnitData` | Resource | Subclasses: `armour_front/side/top`; transport ids; `aircraft_type` ("helicopter" / "jet"). **Two armour types on one card** (user request 2026-11-25): `armour_variants` = `[{name, front, side, top, rules?}]` (JSON field `"armour_variants"`, only on cards that have them; `rules` = extra armour rules of that model), `armour_variant(kind)` / `armour_of(kind, facing)` (names matched by `norm_name`), `main_armour_name()`, `uses_main_armour()` (false = every size is a variant, e.g. TU142a: the card's own ratings are not shown), static `armour_rows(u)` (card's own first, with `short` names), `armour_columns(u)` / `armour_rules_note(u)` / `short_names(names)`: the armour table is drawn like the official force builder (forces.team-yankee.com, user request 2026-11-25): FRONT / SIDE / TOP cells with a line per version, short name before the Front value ("M1 18" / "IPM1 19"), variant rules as a line under it ("M3A2: Appliqué Armour"); `UnitSheet._armour_box`, `CardFace._armour_box`, `CardView` (checked on screenshots 2026-11-25), `CardTile` ("Armour 18/8/2 or 19/10/2"). `UnitDatabase.clean_armour_variants` normalises; `UnitEditor` *OTHER ARMOUR TYPES* edits them; `convert_units.py` keeps them on re-conversion (`HAND_FIELDS`) |
| `WeaponData` | Resource | `range_cm`, `range_cm_min`, `rof_static`, `rof_moving` (0 = cannot fire), `salvo`, `artillery`, `anti_tank`, `firepower`, `rules` |
| `UnitOption` | Resource | One purchasable size: `label`, `models`, `points`, `points_dynamic`, `composition` = `[{count, name, unit_id?}]` |
| `UnitDatabase` | autoload | Loads `data/<prefix>/<prefix>_units.json` of every nation folder (`files_in_nation_dirs(root, suffix)`, one level deep), then the custom cards `data/<prefix>/<prefix>_custom_units.json` (exported: `user://custom_units/<prefix>_custom_units.json` wins), which replace same-id cards. Nation prefix = the file's `"prefix"` field, else its name. Paths: `nation_dir(prefix)`, `custom_file(prefix)`, `nations_file()`, `prefix_of(nation)`; `custom_dir_override` puts custom files and nations.json in one flat folder (smoke test). `get_unit(id)`, `query(nation, category, include_attachments)`, `get_nations()`, `nation_prefix`. Card editing: `unit_to_dict(u)` (exact reverse of `_build`, smoke-tested on every card), `build_unit(d)`, `save_custom(d)`, `remove_custom(id)` (restores a main card or deletes a new one), `delete_card(id)` (any card: a new one is removed, a main one is hidden - `deleted_ids` id -> nation, written as `"deleted": [ids]` in the nation's custom file and skipped on load, so re-fetching does not bring it back), `restore_deleted(id)`, `is_deleted`, `deleted_cards(nation)`, `is_custom`, `has_original`, `free_id(id)` (TS123 -> TS123c), `transport_cards()`, `users_of_transport(id)`, signal `cards_changed(id)` (every `CardBrowser` calls `update_card`), `custom_dir_override` (smoke test) |
| `ArmyEntry` | Resource | `unit_id`, `option_index`, `upgrades` = `{upgrade index: quantity}`, `formation` (key, "" = support unit), `slot` ("hq" or slot id). `get_points()` includes upgrades. `key()` identifies identical cards |
| `Army` | Resource | `army_name`, `nation`, `points_limit`, `entries`, `use_formations`, `formations` = `[{key, formation_id}]`. `add_unit`, `groups()` / `count_of` / `remove_copies` (support units only), `total_points()` (all). Limits: `support_problem(u, n)`, `room_for`, `exclusive_clash`. Formations: `add_formation`, `remove_formation`, `slot_entry`, `slot_problem`, `set_slot`, `clear_slot`, `formation_problems`, `set_use_formations`. `list_problems()` = everything illegal (shown in the editor, blocks *Start battle*) |
| `NationDB` | static | Nations = the ones with cards + the ones added in the program, kept in `data/nations.json` (`UnitDatabase.nations_file()`; `user://custom_units/nations.json` exported; the smoke test redirects it with `custom_dir_override`). `all()` (used by `UnitDatabase.get_nations()`), `add(name, label, prefix, color)`, `add_problem`, `remove` (only without cards), `is_added`, `label` (fallback of `RulesDB.nation_label`), `color` (fallback of `CardTile.nation_color_for`), `prefix_for_name`; registers prefixes in `UnitDatabase.nation_prefix`. UI: `NationDialog.open(host, on_created)` |
| `CardTextImport` | static | GDScript port of `parse_text_units` / `classify_upgrade` of `tools/convert_units.py`: `parse(text, nation)` -> `{units, warnings}`; also fills `max_copies` / `exclusive_with` / `formation_only`. Card references may use 1-3 capital letters, like `REF_RE` in `convert_units.py` (fixed 2026-11-12: it used to take only `T` + one letter, so Belgian / Israeli / Swedish infantry had lost its transport link and counted its vehicles as infantry; those three JSON files were regenerated, only 7 infantry cards changed; smoke-tested). Smoke-tested against `ussr_units.txt`. UI: `CardImportDialog` (Import, export and print > Import cards...), saved with `UnitDatabase.save_custom_many` |
| `DataTransfer` | static | Export / import as two .zip files (`ExportDialog.save_zip` / `read_zip` -> `write_import`). Unit data zip = `data/<prefix>/<prefix>_*.json/.txt` + `data/nations.json` + `data/model_weapons.json` (not `rules/`); exported builds put the user:// copies in. Pictures zip = `card_images/<id>.<ext>`. `data_files()`, `export_data`, `read_data_zip` (validates names / JSON, lists `skipped`), `import_data(files, dest_root)` (editor: res://data; exported: user://units (new, read by `UnitDatabase.load_all`), user://custom_units, user://formations, user://model_weapons.json), then `UnitDatabase.reload_all()` (signal `reloaded`: every `CardBrowser` rebuilds its tiles). `image_files()`, `export_images`, `read_images_zip`, `import_images(files, dest_dir)` (`CardImages.forget_all`). Import overwrites same-named files, never deletes others. Smoke-tested in `user://smoke_transfer` |
| `ArmyFiles` | static | Saved armies, one file `NAME_NATION_army.json` per army in `res://saved_army` (editor) / `user://saved_army` (exported). `save(army)` (renamed army: old file removed), `load_file(path)` -> `{army, warnings, error}`, `list()`, `import_file(src)`, `delete`, `would_replace_other`, `dir_override` (smoke test). Format = `Army.to_dict()` / `Army.from_dict()` (`"format": "TY helper army"`, upgrades keys as strings, informative `card` / `size` / `points`). `Army.saved_path` + `saved_json` (= `state_key()`, no names / points / description) give `is_saved()`. `Army.description` (free text) is edited in the Saved armies list: Repeated names (user request 2026-11-21: no two armies share a name, any nation): `name_key` (file-name form, lower case), `saved_names()`, `name_use(name, exclude_army, exclude_path, taken)` -> "" or where it is used (saved files, then roster), `free_name(name, check)` -> "Name (2)" ...; `read_zip` also returns `names` / `clash` / `renamed` (duplicates inside the zip renamed), `rename_zip_files(files, names, which)`, `import_file(src, new_name, new_description)` / `renamed_text`. UI: `ArmyNameDialog.open(host, title, ok, intro, name, description, check, on_ok, extra, on_extra)` (name + description, OK disabled while `check` finds the name used, *Use "Name (2)"*) is used by Save army (`SavedArmiesPage.save_player` -> `save_player_as(i, name, desc)`, which renames the army), Export army file and Import army file (on a clash; extra = *Replace the saved one* for the same file); zip import asks *Import with new names* / *Replace same-named* (`ExportDialog.import_army_zip(read, replace)`); `ArmyBuilderScreen.repeated_names_problem()` blocks *Create armies >*; the army editor marks a used name red; *Save all* skips used names. `export_file(army, path, name, description)` writes one army anywhere under a name / description chosen for the file (army unchanged; ExportDialog *Export army file...* asks for them first). `set_description(path, text)` rewrites only that field of the file (whole numbers kept as ints) and updates roster armies with that `saved_path`. Zip of every saved army: `export_zip`, `read_zip` (-> files named from the army inside, `replace` list, `skipped`), `import_zip_files` (`ExportDialog` save_zip / read_zip / write_import, `import_army_file` for one file; uses `DataTransfer.write_zip` / `write_files`) |
| `ArmyModelList` | static | Models of an army and their counts (Import, export and print > *Model list...* -> `ModelListDialog`: read-only text, Copy to clipboard, Save as .txt). `models(army)`, `entry_models(e)` (size composition + models from ticked "Add ..." upgrades, `upgrade_models(text)`; `model`-kind upgrades skipped), `text(army)`. Smoke-tested |
| `FormationData` | RefCounted | One formation: `id`, `name`, `division` ("" = none), `nation`, `hq`, `slots` = `[{id, group, compulsory, units}]`, `exclusive` = slot-id groups, `notes` (`_` fields kept on save). `full_name()` = "Division - Name" (used in every drop-down), `to_dict`, `duplicate_formation`, `new_slot_id`, `remove_slot`, `problems()` |
| `FormationDB` | static | Loads `data/<prefix>/<prefix>_formation_data.json` on first use, then `add_hq_formations()`: every HQ card (`is_hq()`, not attachments) without a formation gets a blank one (name = `name_from_hq(card name)`, no division, no slots) and the nation file is saved (all 8 nations have files now, 67 formations). `get_formation(id)`, `for_nation(nation)`, `divisions(nation)`. Editing: `new_id`, `put`, `remove`, `save_nation(nation)` (rewrites the nation's file, keeps `_help`; `res://data/<prefix>/` from the editor, flat `user://formations` exported, which then wins on load), `reload()`, `save_dir_override` (smoke test). File name = `UnitDatabase.prefix_of(nation)` + `_formation_data.json`. Format documented in the `_help` list of `ussr_formation_data.json` |
| `TokenDesigns` | static | The 3D-printable tokens (start menu *3D print tokens*, user request 2026-11-19; Move arrow 2026-11-21 = rounded shaft `union` rounded head, as `_rounded` only rounds convex shapes): `TOKENS` (id, name, copies on the sheet), `design(id, scale)` -> `{outline, marks}` = flat outlines in mm (y down). Shapes / places measured on the Team Yankee token sheet (0.16 mm per pixel); texts from the glyph outlines of `FONT_PATH` (`_glyphs` shapes the text, `_flatten_glyph` turns conic / cubic curves into polygons), `_text_line` / `_text_arc` (tops outwards, read clockwise; shrink to fit `max_w` / `max_deg`). Marks must not cross each other or the edge. Every mark outline is nudged by a few 1e-5 mm so letters on one baseline are not exactly in line (that left zero-area slivers) |
| `TokenMesh` | static | `regions(outline, marks)` sorts outlines by nesting (even depth = background, odd = marks), `fill_region` -> `Earcut`, `build(design, thickness, depth, face_down)` -> two closed meshes `{background, marks}` (`MeshAcc` welds vertices, then repairs T-junctions and slivers), `check(mesh)` (open edges, volume), `stl_bytes`, `three_mf(items)` (Bambu: every copy its own object of two parts, `Metadata/model_settings.config` extruder 1 / 2), `export_files(dir, picks, options)`. UI: `TokenPrintDialog` + `TokenPreview` |
| `Earcut` | static | Port of Mapbox earcut (polygon with holes -> triangles) |
| `TokenRaster` | static | The printed look of a token (user request 2026-11-19: previews accurate to the files): `rasterize(TokenMesh.flat(design), outline, px_mm)` = filament per pixel (inclusive triangle test, no gaps), `simulate` = Bambu Arachne defaults for a 0.4 mm nozzle (parts < `MIN_FEATURE` 0.1 mm go to their neighbours, parts < `MIN_WALL` 0.34 mm grow), `image`, `render` (both pictures + changed area). Runs on `WorkerThreadPool` (pure arrays): `TokenPreview` (cards, 0.08 mm px; exact triangles until the thread is done; tasks waited for in `_reap`) and `TokenViewDialog` (click a card, 0.05 mm px, *Mark what the nozzle changes*). Neighbour votes must read the state before each sweep (`was`): voting from pixels already handed over made thin strips vote themselves back (also fixed in `TokenEmblem._clean`) |
| `TokenEmblem` | static | Leader token emblem (user request 2026-11-19, 4 filaments at most; outside the picture counts as filament 1 in `_clean`, else a roundel touching its picture's edges got flat sides): `analyse(img, box_mm)` (resize to a `RES` = 0.0625 mm grid, k-means from 6 far-apart starts, drop colours under 3 %, keep the 4 biggest; cached by `TokenDesigns.leader_emblem`), `default_filaments` (white -> 1, near the text colour -> 2, others 3 / 4, then nearest), `trace(analysis, filaments, centre)` -> `{union, layers: {2..4: outlines}}`: `_clean` gives parts under 0.4 mm to the neighbours' filament, `_unpinch` removes corner-only pixel contacts (shared corners made non-manifold walls), `_outlines` walks pixel edges (turning right first) so neighbouring colours share exact corners. `TokenMesh.filament_sets` / `_part`: background = outline minus text + `union`; each filament its own closed part; an open part is rebuilt with outlines turned 1e-6 rad (earcut folded over staircases once). Checked: all 21 emblems face up and down closed, volumes exact, Bambu reads extruders 1-4 without repairs |
| `Lang` | static | `t(text)` = the text in the current language (use for texts with `%` / `+`). Language files `res://lang/<code>.json` (+ `user://lang`). `available()` -> [{code, name}] English first, `apply(code)` builds a `Translation` from the file's `strings` and sets the `TranslationServer` locale (live: controls re-translate), `current()`, `strings_of(code)`. Applied by `main.gd` at start from `AppSettings.language()` |
| `ArmyManager` | autoload | `roster` (2 to 8 armies built in the Armies tab; a new roster starts with 2: American, Soviet = `DEFAULT_NATIONS`), `armies` (battle slot -> Army), `battle_teams`, `use_dynamic_points`, `spawn_units(slot)` |
| `UnitInstance` | RefCounted | One unit in a battle: `data`, `option`, `owner_id`, `label`, `code`, `teams` (its models), movement, `pinned`, `foxholes`, `order`, `fired_weapons`, `transport_of` |
| `TeamState` | RefCounted | **One model** on the table (see 4.3) |
| `AppSettings` | static | `user://settings.cfg`: `manual_dice()` / `set_manual_dice(on, store)`; game options `hide_hq()` (used by `CardBrowser.refresh`, HQ = `UnitData.is_hq()`; its tick box is in the **Cards tab**, not Settings), `limit_units()` (default on, used by `Army`), `no_morale()` (stored only), `use_formations()` (every army must have a formation: `Army.require_formation`, `ArmyManager.set_player_count`, `ArmyFiles.load_file` refuses, `Army.list_problems`; Settings refuses to tick it while `ArmyManager.armies_blocking_formations()` (no formation + units + not saved), then `apply_use_formations()` closes armies without one and emits `ArmyManager.roster_changed`); program settings: `hide_battle()` / `set_hide_battle(on, store)` (user request 2026-11-28: Settings > *Hide the Battle and Test range sections*; `MainMenu.is_hidden(section)`, `main.apply_hidden_sections()` on `SettingsScreen.sections_changed` hides the menu buttons (`MainMenu.refresh_sections`), the nav-bar buttons and Armies' *Start battle* (`ArmyBuilderScreen.refresh_sections`); `open_section` refuses hidden ones; smoke-tested), `language()` / `set_language(code, store)` (calls `Lang.apply`; section `[program]` of the cfg), `display_mode()` / `set_display_mode(mode, store)` / `apply_display_mode()` ("windowed" / "maximized" / "borderless" = `WINDOW_MODE_FULLSCREEN`, the default like project.godot mode 3 / "fullscreen" = exclusive; applied by `main.gd` at start, skipped headless; checked in a windowed run 2026-11-19: modes 0 / 2 / 3 / 4), title picture `user://title_image.png` (`title_texture`, `set_title_image`, `clear_title_image`); `PROGRAM_NAME` |

Unit JSON shape (one entry of `"units"`):

```json
{"id": "TU102", "name": "M1A1 Abrams Tank Platoon", "nation": "American", "category": "armored",
 "unit_type": "Tank Unit", "is_hit_on": 4, "skill": 4, "courage": 4, "remount": 3, "assault": 4, "counterattack": 4,
 "armour_front": 19, "armour_side": 9, "armour_top": 2, "tactical": 35, "terrain_dash": 40, "cross_dash": 60,
 "road_dash": 70, "cross_skill": 2, "special_rules": ["Thermal Imaging", "Chobham Armour"],
 "options": [{"label": "3x M1A1", "models": 3, "points": 29, "points_dynamic": 29,
              "composition": [{"count": 3, "name": "M1A1 Abrams"}]}],
 "upgrades": [{"text": "...", "cost": 1, "per_model": false}],
 "weapons": [{"name": "120mm M256 gun", "range_cm": 100, "rof_static": 2, "rof_moving": 2, "anti_tank": 22,
              "firepower": 2, "rules": ["Advanced Stabiliser", "Laser Rangefinder"]}]}
```

The values above illustrate the shape; check the real file for a card's numbers. Every unit also has the
hand-edited army-list fields `"max_copies"` (2 artillery / AA, 1 others), `"exclusive_with": [ids]` and
`"formation_only": bool`, plus `"hq": bool` (user request 2026-11-25: *HQ card* tick box in the card editor;
`UnitData.is_hq()` = `hq`; a card without the field gets `UnitData.guess_hq(type, name)` on load = the old rule: type
ends in "Formation" or name ends in " HQ" / has " HQ:"; `convert_units.py` keeps / guesses it like the other list
fields). Written into every main `_units.json` (151 HQ cards); the `_custom_units.json` files were deliberately left
without it (user request: do not touch already changed cards). Upgrade payment kinds come from `classify_upgrade(text, id)` in `tools/convert_units.py`
("per tank/team/two aircraft", "for every eight", "all ... each" -> per model; "any or all" / "up to" -> choice);
cases the text cannot tell go in its `UPGRADE_FIXES` (TB105 / TB204: Milan teams from another option, count 2).
`tools/convert_units.py` keeps the army-list fields when converting again (`--update-fields` adds missing
ones with the defaults; the artillery / AA rule is `is_artillery_unit` / `is_aa_unit` there).

### 4.2 Rules engine (`scripts/rules/`, no UI)

**Every roll is a coroutine.** With Settings > "Type in every dice result myself" on, `TYRules.d6(what, needed)` and
`TYRules.dice(count, what, needed)` wait for the autoload `DiceInput` (`await DiceInput.ask(count, what, needed)`).
So `d6`, `dice`, `roll_to_hit`, `score_dice`, `roll_test`, `cross_test`, every `Combat` function that resolves
anything (`fire_*`, `resolve_hit`, `_armour_save`, `_fp_test`, `_bail`, `_resolve_allocation`, `_hit_passengers`,
`volley_dice`, `range_in`, `bombard_*`, `assault_attack`, `defensive_fire`) and the panels' `fire()`, `range_in()`,
`defensive_fire()`, `roll_hits()`, `check_over()`, `shoot_and_scoot()` must be called with **`await`**. A new rule that
rolls must use `await TYRules.d6(...)`, never `randi_range`, and pass a `what` text the user understands. Planning
functions (`plan_*`, `max_shots`, `hit_from_roll`) never roll and stay synchronous. With the setting off nothing waits.

- **`TYRules`** — dice (`d6`, `roll_test`, `roll_to_hit` returning `{"hits", "results": [{"roll","second","hit"}]}`),
  rule lookups (`weapon_has`, `unit_has`, `is_mg`, `is_aa_weapon`, `is_bombardment`), `target_eligibility`,
  `effective_rof`, `to_hit_needed` (returns `{"needed", "parts"}`), `armour_value` / `armour_rule`, `cross_number`,
  `weapons_firing_modifier`, `bombard_needed`.
- **`Combat`** — resolution. Everything writes to the event log through `state.log_line(bbcode)`.
  - `plan_shot(shooter, widx, teams_firing, target, ctx)` -> `{"ok", "w", "rof", "teams", "dice", "needed", "parts", "warnings", "notes"}` or `{"ok": false, "error"}`. `notes` = special rules applied.
  - `plan_models(shooter, models, widx, target, target_models, ctx)` and `fire_models(state, ...)` — model-to-model shooting. `ctx.shots` = shots per target model; `ctx.defensive`; `ctx.fire_smoke`.
  - `split_volley(state, shooters, weapon_name, targets, shots)`, `plan_volley(split, ctx_for)`,
    `fire_volley(state, split, ctx_for)` — a volley by models of one kind from several units at models of several
    enemy units. It is split into parts (one shooting unit x one target unit) that each go through `fire_models`;
    weapons are matched by name across cards (`weapon_index`); `ctx_for` = target model (or target unit) -> ctx,
    read through `part_ctx(ctx_for, part)`; `split_volley(..., keys)` puts target models of one unit with different
    keys (situations) into different parts. Used by `ShootingPanel`.
    `volley_dice` rolls all to-hit dice at once and gives the highest to the parts with the highest to-hit number
    (passed to `fire_models` as `ctx.rolls`; `TYRules.hit_from_roll(r, needed)` scores one die, pass = `r >= needed`).
  - `fire_limit(shooter, model, widx)` — "which weapons can fire" rule.
  - `max_shots(shooter, models, widx)` — models x ROF.
  - `range_in_needed(spotter, battery)`, `range_in(state, spotter, needed, label)`, `bombard_problem(shooter)`,
    `bombard_models(state, shooter, models, widx, target, under, ctx)`, `bombard_under(...)`, `smoke_bombard(...)`.
  - `assault_attack(state, attacker, att_teams, defender, contact, needed, w, facing)`, `assault_top_weapon()`.
  - `resolve_hit` / `_armour_save` / `_fp_test` / `_bail` / `_resolve_allocation` / `_hit_passengers`.
  - Dice for the animation: `Combat.begin_rolls()` before resolving, then `Combat.roll_groups(to_hit_results)`.
  - Older unit-level functions `fire_weapon`, `bombard_group`, `defensive_fire` still exist and are only used by the smoke test's random battle.
- **`Odds`** (user request 2026-11-21) — chances before rolling, never rolls: `hit_chance(needed)` (7+ / 8+ too),
  `pass_chance`, `hit_effect(w, shooter, target, model, rctx)` -> `{destroy, bail, from_bailed}` (same rules as
  `resolve_hit` / `_armour_save`, Firepower re-roll vs Aircraft, Brutal, cover, Remount), `estimate(entries, bombard)`
  (entries `{unit, model, shots, p_hit, eff}`; per model exact Markov chain OK / Bailed / Destroyed, models independent;
  per unit `all_dead`, `all_out`, `expected`, `pin`, `whole`), `mix(results, weights)` (Range In attempts), `bbcode`.
  `pct_coloured`: green > 66 %, red < 33 %, dark yellow between (user request 2026-11-21). Shown as step 6 of `ShootingPanel.explain` (`chances(p)`) and step 4 of the Artillery preview (`ArtilleryPanel.chances()`).
  Ignores riders on top and the volley's "best dice to hardest numbers". Smoke-tested (numbers + shooting text);
  the artillery part only compiled (the random army has no artillery), not looked at on screen.
- **`ModelWeapons`** — which weapons each *kind* of model fires. `weapons_for(card, kind)` returns weapon indexes:
  the user's override from `model_weapons.json`, else a name-matching guess. `kinds`, `ref_card`, `is_vehicle`,
  `capacity` (the N of "Passengers N"), `set_override`, `clear_override`, `save`.
- **`RuleCode`** — where the code names each rule: scans `res://scripts/**/*.gd` for quoted texts that are rule
  names (matched with `RulesDB.candidates`; all-lower-case texts skipped, they are keys / searches), `refs(name)` ->
  `[{path, line, func, code, test}]`, `use_count`, `ref_text`. Run from the editor it writes
  `data/rules/rule_code_refs.json` (only when changed); a build that cannot read its scripts reads that file. Rules
  the code checks without quoting their name (e.g. through a helper) are not found.
- **`RulesDB`** — special rule descriptions. `find(name, nation)`, `link(...)` builds BBCode `[url=rule|Name|Nation]`,
  `summary_bbcode(unit, weapon)`, `describe_bbcode(name, nation)`. `RulePopup.connect_label(rich_text_label)`
  makes those links open the description.
- **`CoreRulesDB`** (2026-11-22) — the core rules of `data/rules/core_rules.json`: `chapters()`, `get_topic(id)`,
  `all_topics()`, `count()`, `search_text(id)`, `source_line(n)` ("Rulebook, page 46" / "Quick Reference (page 57)"),
  `topic_bbcode(id)` (+ `table_bbcode(table)`: RichTextLabel `[table]`, brown heading row, zebra rows; table cells are searched too). Ids are slugs of the path (`shooting/saves/armour-save`), so renaming a topic changes its id
  (the smoke test names a few). `forget_loaded()`, not `reload()` (see Gotchas). Only read by the Rule library section; the
  combat code does not use it.

Context dictionary used by shooting (`ctx`):

```gdscript
{"range_cm": 30, "facing": "front",          # "front" / "side" / "top"
 "concealed": false, "gone_to_ground": false, "out_of_command": false,
 "smoke": false, "night": false, "bulletproof": false,
 "target_stationary": true, "shots": [2, 1], "fire_smoke": false}
```

### 4.3 The model (`TeamState`)

Every unit is split into its models. Key fields:

```gdscript
var code: String            # "IA3"
var kind: String            # "M16 rifle team", "BMP-1" ...
var variant: String         # "IPM1 Abrams" when a bought "Replace ... with ..." upgrade changed it ("" = kind); shown_kind()
var armour: Dictionary      # the card's armour_variants entry for shown_kind() ({} = the card's armour)
var team_name: String       # code + shown_kind(), used in the log
var status: int             # Status.OK / BAILED_OUT / DESTROYED
var weapons: Array          # indexes into the unit's weapons this model can fire
var fired: Dictionary       # weapon index -> true, this turn
var is_vehicle, is_aircraft: bool
var capacity: int           # passengers inside
var rides_on_top_ok: bool   # an Armoured Tank Team
var carrier: TeamState      # null = on foot
var on_top: bool
var in_building: bool
var mounted_this_turn, dismounted_this_turn: bool
var move_mode, move_distance: int
var cross_failed: bool      # = Bogged Down
```

**Model codes**: type letter + unit letter + model number, e.g. `IA3`. Type letters (`BattleState.type_letter`):
`I` infantry and guns, `T` tanks, `A` artillery, `C` carriers / transports, `H` helicopters, `P` planes. With more
than two players the player number is put first (`2IA3`). Transports that have their own card are spawned as a
separate unit (`ArmyManager.spawn_units`) with `transport_of` set.

Armour per model (2026-11-25): `UnitInstance.armour(facing, model)` / `armour_rules(model)`, `TYRules.armour_value` /
`armour_rule` / `special_armour_vs_heat` take an optional model (Combat `_armour_save`, `Odds.hit_effect` and the
Shooting / Artillery explanations pass it; `TYRules.armour_mix_text` lists differing armours). `UnitInstance.set_variant`,
`apply_replacements([{text, qty}])` (called by `ArmyManager.spawn_units` for the bought upgrades, transports with their
own card too: "Replace all M2 Bradley with M2A2 Bradley [TU205]") and static `replacement(text)` -> `{from, to, all}`.
Weapons stay those of `kind`. Smoke-tested (`_test_armour_variants`, on a copy of TU102a).

Movement is recorded per model. `UnitInstance.sync_movement()` sets the unit's `move_mode` / `move_distance` to its
fastest model. `Combat.plan_models` temporarily swaps in the movement of the firing models.

### 4.4 Battle state (`scripts/battle/battle_state.gd`)

- Signals: `log_added(bbcode)`, `state_changed()`, `phase_changed()`.
- `Phase { STARTING, MOVEMENT, SHOOTING, ARTILLERY, ASSAULT }`.
- 2 to 4 players in **teams**. A turn belongs to a team; every other team is the enemy.
  `setup(names, teams)` (from `ArmyManager.armies`) or `setup_units(names, teams, lists, colors)` (ready-made units).
- **Round 0** is the transport set-up (`in_setup()`); `next_phase()` then starts round 1.
- Skipping steps (user request 2026-11-21): `skip_reason(phase)` = why the team playing has nothing to do in a step
  ("" = keep it): Starting = no Pinned / Bailed Out / Strike Aircraft; Shooting / Artillery = no OK, uncarried model
  with a direct-fire / bombardment weapon, or no enemy; Assault = no non-aircraft, non-Unarmoured OK model, or no enemy;
  Movement never. Only what the army has, not what it did this turn. `advance()` = `next_phase()` then past skipped
  steps (logged); only the battle screen's button uses it (`_update_next_button` names the skipped steps, via
  `next_stop()`); `next_phase()` itself never skips (the smoke test and Test range step through it).
- Alternating activations (user request 2026-11-21; Settings > *Alternating unit activations* =
  `AppSettings.alternate_activations()`, copied into `activation_mode` by `main._start_battle` only, so the Test range
  and tests keep whole turns): `activation_order` (players, teams interleaved), `active_player`, `active_unit` (null =
  choosing), `activated` (unit -> true this round). One unit + its `transport_of` transports (`activation_group`) play
  Starting..Assault, then `_end_activation` -> `next_activation_player()` (passes over players with no
  `waiting_units`); none left = round + 1 (`_start_round`). `activation_problem(u)`: HQ (`data.is_hq()`) only after
  every non-HQ unit of its player. `activate(u)` calls `begin_turn` on the group; then `skip_empty_steps()`. In this
  mode `friendly_living()` = the group only (every step panel follows), `active_team()` / `active_players()` /
  `active_name()` = the player; `next_phase()` with no unit chosen activates the first allowed one (tests). Battle
  screen: `_show_picker` (unit buttons), `_activation_strip`, Next disabled while choosing. Smoke-tested
  (`_test_activations`); not clicked through by hand yet.
- Battle statistics (user request 2026-11-22): `stats: BattleStats` (null = not recorded: Test range, tests; set by
  `main._start_battle` after `setup()` + `stats.begin(state)`), `over` (ended once). **`BattleStats`**
  (`scripts/battle/battle_stats.gd`): per-unit records keyed by UnitInstance (`_rec`): dice / hits (`record_roll`, called
  by `Combat._stats_roll` after every to-hit roll in `fire_models`, `fire_weapon`, `bombard_under`, `assault_attack`),
  kills / bails / points_destroyed / points_bailed / units_destroyed / weapons / hits_taken (`Combat._resolve_allocation`
  = `snapshot(state)` + `_resolve_allocation_inner` + `credit(...)`: every model of another player whose status changed,
  passengers too, goes to the shooter; admin kills credit nobody). `finish(state, winner, how)` -> plain record
  (players with losses from the models, units, events, result `{winner (-1 draw), how: last / chosen / points / draw}`),
  `points_winner` (smallest share of points lost), `teams_alive`, `awards(record)` (`kind` best / deadly / hunter /
  sharp / tough / weapon; Best unit = `score` = points destroyed + `BAIL_WEIGHT` x points bailed), `report_bbcode` /
  `global_bbcode` / `summary_line` (BBCode `[table]`s), files `user://battle_stats/battle_<id>.json` also from the editor
  (`folder`, `save_record` - same id replaces, `list` newest first with `_path`, `delete`, `dir_override`). UI:
  `BattleScreen` *End battle* (`ask_end`: on points / a side / draw), `_check_over` on `state_changed` ends by itself
  (deferred) when one side is left and not `over`; `finish_battle(winner, how)` saves and shows `BattleEndScreen`
  (inside the battle screen, hides top bar / strip / tabs; *< Back to the battle* = `show_battle_page`);
  `BattleStatsDialog.open(host, id)` (tabs Past battles / Global statistics, Delete, Open folder) from Settings
  (*Past battles...* / *Global statistics...*) and the end page. Smoke-tested (`_test_battle_stats`); end page and
  window checked on screenshots 2026-11-22 with Test range units, not with real armies.
- `friendly_living()`, `enemy_living()`, `living(player)`, `active_team()`, `team_players(team)`, `team_label`,
  `player_color(p)` (the nation colour of the player's army card), `tag(unit)`, `unit_of(model)`, `find_model(code)`.
- Transports: `passengers(carrier, on_top)`, `free_places`, `mount_problem`, `mount(model, carrier, on_top)`
  (carrier `null` = dismount), `set_in_building`.

### 4.5 UI (`scripts/ui/`)

`main.gd` opens on `MainMenu` ("TY helper" or the title picture, buttons Unit library / Rule library / Armies /
Battle / Test range / Settings; Unit library = the former Cards + Formations sections, Rule library = the former Rules
section, both renamed and put first at the user's request 2026-11-23; section names = `SECTIONS` in main.gd and
main_menu.gd = the page node names). The sections are pages of a `TabContainer` with `tabs_visible = false`, switched by `open_section(name)`;
a navigation bar (hidden on the menu) leads back. `SettingsScreen` has four boxes: Game options (dice input, no Morale, limit units, use formations), Battle statistics (`BattleStatsDialog`), Program settings (language drop-down, *Window* drop-down = `AppSettings.DISPLAY_MODES`, start menu title picture) and Program folders (`ProgramFolders.rows`).
`ProgramFolders` (static, user request 2026-11-19): `list()` -> `[{name, what, path}]` = program, unit data, saved armies, battle statistics, card pictures, model icons, flags and emblems, settings and logs (absolute paths; editor = project folders, exported = user://), `open(path)` (makes the folder, `OS.shell_open`), `rows(width, compact)` (also the Folders tab of `ExportDialog`, compact = what-text as tooltip so the window fits 900 px).
`DiceInput` (autoload, `scripts/ui/dice_input.gd`) is the exclusive window that asks for dice results.
The sections:

1. **Unit library** — `LibrarySection` (user request 2026-11-23: Cards and Formations in one section, then "2 separate
   submenus like in the battle menu"): a visible `TabContainer` `_tabs` like `BattleScreen` (`_add_tab`,
   `show_tab(TAB_CARDS / TAB_FORMATIONS)`, `current_tab()`), each tab its own submenu that keeps its page:
   `cards` (`CardsSection`) and `formations` (`FormationsSection`, item 2). `refresh_page()` = the tab shown (on
   opening the section and on `tab_changed`), `refresh_all()` (main's `on_data_changed`), signal `formations_changed`.
   **Cards tab** — `CardsSection`: page 1 nation cards (All nations card + one per nation with counts; `UIUtil.clickable_card`, also used by `FormationsSection`) + *Flags and emblems...*, page 2 `browser` (`CardBrowser`, `set_back_text("< Back to all nations")` -> `back_requested`); `show_cards(nation)`, `refresh_page()`. The browser's former *Formation editing* button is gone (the Formations tab replaces it).
   The browser (`card_editing = true` only here): filters plus a grid of `CardTile`, *New card...*,
   *Only my cards*, *Reload pictures* (`reload_pictures` -> `CardImages.forget_all()`: the folders are listed once into
   `CardImages._index`, so files added by hand need it). Tiles are built a slice per frame (`_start_building`,
   `BUILD_MS`; cards matching the filter first, the rest merged in at their sorted place; `_build_tiles()` = all at
   once, for the smoke test) and thumbnails are read and shrunk on `WorkerThreadPool` (`CardImages.request_thumbnail`,
   collected each frame by `_collect`; full-size textures are no longer cached just for tiles). Double-click opens the full `UnitSheet` in a window with *Attach picture*, *Remove picture*,
   *Weapons per model...*, *Edit card...*, *Copy card...*, *Restore original* (changed main cards) and *Delete card...* (every card; `_on_delete_card` asks in a `ConfirmationDialog` via `_confirm`, listing `card_uses`). *Deleted cards...* in the tools row (`_on_deleted_cards`) lists the hidden main cards of the filtered nation with Restore.
   `UnitEditor` (ConfirmationDialog, `Mode { NEW, EDIT, COPY }`, field `edit_mode` - `mode` clashes with Window)
   edits a unit-file dictionary: card / ratings by category / movement / rules / weapons / sizes with model rows
   (`unit_id` = transport card) / transport linking / upgrades. `finish()` fills models, transport_models, labels,
   `transport_id(s)`, the *Passengers N* rule. Transport cards link to units via `_link_units` (saved on OK).
   Ids of existing cards cannot change (armies and formations use them).
2. **Formations** (the Unit library's Formations tab) — `FormationsSection`: page 1 nation cards, page 2 formation cards
   of a nation (+ New formation), page 3 preview = `FormationScreen.open_preview(id)` (a scratch `Army`, nothing saved; Clear
   choices, *Edit formation* -> `edit_requested`), page 4 `FormationEditor` (only from Edit / New; Back returns to
   the preview or the nation). In `FormationScreen` (army and
   preview) only `_featured(key, slot, choices, entry)` is a full `CardTile`; every other card is a one-line
   `CardStrip`, also with nothing chosen: chosen card > last picked in the slot (`_last_pick`) > first free card; an
   exclusive group (`_exclusive_group`, partners of partners) shows a card in one slot only: filled slot > slot last
   picked from (`_last_slot`) > first slot. `_remember_pick` is called when a card is taken.
   The editor `reload()`s when shown. `FormationEditor`: `open_for(nation, id)`, `start_new(nation)`, `set_back_text`, `back_requested`.
   The editor: top bar nation + formation drop-down + New / Duplicate / Delete; left a `CardBrowser` (drag_cards, payload "catalog", `obey_hide_hq = false`
   so HQ cards always show); right name, division
   (+ *Pick...*), HQ `DropZone`, one `DropZone` column per slot (group, Compulsory, `<` `>` `X`, cards = OR choices,
   *+ Selected card*), exclusive groups as tick boxes. Every change calls `FormationDB.save_nation` (typing is
   debounced 0.6 s) and emits `formations_changed`; `main.gd` then calls `ArmyBuilderScreen.formations_changed()` the
   next time Armies opens.
3. **Armies** — `ArmyBuilderScreen`: page 1 players (name, main army, points limit, + / - buttons, 2 to 8 players),
   page 2 overview (`PlayerBlock` per player), page 3 `ArmyEditor` (card selector left, army as small cards right;
   it holds the support units and greys out cards the army cannot take via `CardBrowser.set_unavailable`).
   Page 5 `SavedArmiesPage` (from *Saved armies...* on pages 1 and 2; every overview column also has *Save army*).
   Page 1 has per army "Uses a formation" (always ticked and disabled while Settings > Use formations is on) + a formation drop-down of the main army (`Army.set_main_formation`, which
   auto-fills the HQ and every compulsory slot: `Army.autofill_formation` takes the first card of an OR slot that can
   be taken - in the data, not blocked, no `army_clash`; `FormationScreen.open_army` calls it too, so empty compulsory
   slots of older armies get filled when their screen opens). Page 2 shows a FORMATION section under each block with
   *Edit formation*, opening page 4 `FormationScreen`: formation drop-down, HQ + compulsory cards on top, additional
   slots below as columns of OR choices (red OR tags), chosen = gold outline (`CardTile.set_selected`), unavailable =
   greyed (`CardTile.set_greyed`, reasons from `slot_problem` / `army_clash`). Layout copied from the FowList force
   diagram (`relevant docs/FormationHtml.txt`). The model still allows several formations; the UI uses only
   `formations[0]` (the main formation).
   Drag a card to add one copy; double-click opens `UnitEditDialog` (size radios, upgrade check boxes with points,
   copies). `xN` badge for repeated cards, *Remove selected* mode. *Start battle* asks for teams when there are more
   than two players.
4. **Battle** — `BattleScreen`: top bar, turn-order strip, then a `TabContainer` `_tabs` (like `ExportDialog`; user
   request 2026-11-21) with three pages: *Armies* (team blocks with `ModelTile` grids, full width), *Current step*
   (the `StepPanel`, shown first) and *Event log* (+ *Clear log*); `show_tab(TAB_ARMIES / TAB_STEP / TAB_LOG)`.
   Turning Admin on switches to Armies. Checked on screenshots 2026-11-21. Top-bar **Admin** button (`toggle_admin`, `admin_mode`; user request
   2026-11-19): per unit an `_admin_row` (Moved / Shot / Pinned ticks, Kill all / Revive all), a click on a tile opens
   `_admin_model_menu` (Kill / Bail out / Revive, Moved / Shot ticks). `_admin_set_status` (killed carrier dismounts
   its passengers), `_admin_set_moved` (Tactical at full distance / Halted, then `sync_movement`), `_admin_set_shot`
   (model `fired` = all its weapons; unit `fired_weapons` / `shot_this_turn` rebuilt from the models); each logs
   `ADMIN ...` and `_admin_changed()` redraws the step panel + `state.touch()`. Smoke-tested (`_test_admin`); not
   clicked by hand yet.
5. **Test range** — `TestLab`: combat scenarios, a test per special rule (with / without comparison), two
   configurable test units (see 4.6). Its new pages (2026-11-17) have not been looked at on screen yet.
6. **Rule library** (was *Special rules*, then *Rules*, renamed and moved second 2026-11-23; user request 2026-11-22: special rules became part of a rules menu filled from
   `relevant docs/`) — `RuleLibrary`: left a search bar + a `Tree` of nested menus (`build_model()` -> plain nodes
   `{title, kind: group / folder / core / special, key, children}`): *Core rules* (`CoreRulesDB` chapters > topics >
   sub-topics) and *Special rules* (*General rules* by category, *National rules* by nation label, *Your own rules*,
   *All special rules A-Z*; a rule once per folder). Search (`_filter`): a node shows if it matches (title, special
   key via `RulesDB.make_key`, with *Search the rule texts too* (default ticked) also `RulesDB.search_text` /
   `CoreRulesDB.search_text`), if something inside matches, or if a non-group ancestor matches (a matching chapter
   shows all of it); *group* headings never match themselves. *Only rules the program applies* = core `applied` /
   `RuleCode.use_count > 0`. Right a `RichTextLabel`: special = `RulesDB.library_bbcode(name)` (every version) +
   `code_bbcode(name)` ("In the program's code", `file:line` links, meta `code|...` copies); core =
   `CoreRulesDB.topic_bbcode(id)` + "More on this"; a menu = its contents as links (meta `item|<n>` into `_links`).
   *Expand all* / *Collapse all*, `show_intro()` (called by `main.gd` on every opening). Smoke-test API:
   `search(q, in_texts, only_code)`, `shown_names()` (special, unique), `shown_topics()` (core ids), `select_rule`,
   `select_topic(id)`, `select_menu(title)`, `shown_text()`. `Tree` styled in `AppTheme` like `ItemList`.
   Checked on screenshots 2026-11-22.
**Import, export and print** (`ExportDialog`, user requests 2026-11-19: every export, then every import and New
nation, in one menu) — start menu button, the nav bar's right-hand *Import, export and print...* (`main.gd`, starts on
`ArmyBuilderScreen.current_army()` = the army open in the editor / formation screen) and each army's *Print /
export...* on the Armies overview (set to that army, Armies tab). Four tabs (the fourth, Folders = `ProgramFolders.rows`) (`_tab`; rows `_row(name, what,
[[button, action]...])`): Print = Print cards (`CardPrintDialog`), 3D print tokens (`TokenPrintDialog`); Armies =
Army drop-down, Model list (`ModelListDialog`), saved armies .zip export / import, Export army file (name +
description for the file, then a save box), Import army file; Cards and nations
= unit data and card pictures .zip export / import, Import cards (`CardImportDialog`), New nation (`NationDialog`).
`save_zip("data" | "images" | "armies", path)`, `read_zip` (asks with `UIUtil.confirm`) -> `write_import`.
After an import or new nation `_data_changed()` calls `on_data_changed` on group `ExportDialog.DATA_GROUP` (only
`main.gd`: refreshes Cards, Formations, saved armies, marks formations dirty). No other screen imports, exports or adds
nations (the card editor and the card import window keep their own *New nation* buttons). Checked on screenshots
2026-11-19. Shared helpers: `UIUtil.file_dialog(host, title, filters,
save, current_file, on_selected)` (native, frees itself; used by every export and the zip imports),
`UIUtil.message(host, title, text)`, `UIUtil.confirm(host, title, text, ok, action)`, `UIUtil.MUTED` (grey secondary text). Back buttons read "< Back to ...".
Category names are British ("Armoured").

7. **3D print tokens** (from Import, export and print, a window, not a section) — `TokenPrintDialog`: a `TokenPreview` per token
   (drawn from the same triangles as the meshes), one mm scale for every card (`PX_PER_MM` / size %), size in mm, *Background* drop-down Red / Blue / Own colour (`BACKGROUNDS`; default white text `TokenEmblem.TEXT_COLOUR` on red `BACKGROUND_COLOUR`, user request 2026-11-21; `default_filaments(analysis, background, text)` puts emblem colours close to either on filament 1 / 2), *Filament colours* pickers (`filament_colours()` -> pictures, `options()["colours"]` -> how-to text), `refresh_previews` (0.4 s timer after Size / colour changes), click -> `TokenViewDialog`, tick box + copies (Leader: *Emblem* drop-down = `UnitDatabase` nations with `PrintAssets.nation_emblem`, a swatch + filament drop-down per colour, `leader_extra()` -> `options()["extra"]["leader"]`), Size % / Thickness / Second colour depth /
   *Coloured face on the plate (mirrored)*, *Save files...* -> save-file box, the user names the .3mf (user request 2026-11-19: exported file names are
   the user's) -> `TokenMesh.export_files` (options `"name"`; `out_names(base)` = `<name>.3mf` + `<name> STL` folder +
   `<name> - how to print.txt`). Every other export (cards PDF, model list, data / pictures / armies zips) already
   used a save-file box with an editable name. Checked on a screenshot 2026-11-19. Menu buttons are `MainMenu.BUTTON_H` = 46 px so Exit still fits under
   a title picture.

Step panels (all extend `StepPanel`, build their controls in `build()`, call `rebuild()` to redraw; layouts checked on
 screenshots 2026-11-21 with the Test range units, not with a big army):

| Panel | Step | Works on |
|---|---|---|
| `DeployPanel` | round 0 | drag infantry `ModelTile`s onto carrier drop zones (top box = on top, bottom box = inside) |
| `StartingPanel` | Starting | Remount, Rally, Strike Aircraft rolls |
| `MovementPanel` | Movement | per unit a coloured *Distances:* row (`_distances_row`, `MODE_COLOURS`) and an *All models* row; per model one toggle button per kind of move (`_mode_buttons`: Stationary = Halted (`mode_name`), Tactical, three Dashes; parchment + coloured border, chosen = filled; kinds the card lacks greyed). **No distances** (user request 2026-11-21, replaced the slider): `set_mode` gives Tactical `min(Tactical, STAB_LIMIT_CM)` (so unstabilised weapons still fire) and a Dash its full distance; models of a non-aircraft unit with Tactical > 25cm that fire a Stabiliser / Advanced Stabiliser weapon themselves (`has_fast_tactical(u, models)` / `model_stabilised`; *All models* row only when every model qualifies; user request 2026-11-22) also get *Tactical over 25cm* (`FAST_TACTICAL` = 100, a button choice only, not a MoveMode: Tactical at full distance; `choice_of(m)` reads it back; teal `FAST_COLOUR`; user request 2026-11-22, smoke-tested with the Test range tank, checked on a screenshot); distances are no longer shown anywhere. Checked on a screenshot. Cross Check, "Where" drop-down; orders per unit |
| `ShootingPanel` | Shooting | no modes (user request 2026-11-21): click own model = shooter (one kind, any own units), click enemy model in the *Choose targets...* window (`open_targets`, needs shooters) = target, unit name (`StepPanel.unit_heading`) = all its models (`pick_unit_shooters` / `pick_unit_targets`); `shooter_problem` refuses at the click, reason in a red `_error` line (also the plan's error); shots per target with + / -; **range and situation per target model** (`_situ` keyed by TeamState, one row each in `_situ_box` with - xN + / *Copy to all*, `set_all_ranges`; no distance in cm (user request 2026-11-21): tick boxes `in_range` *In range* + `long` *Over 40cm*, `range_cm(m)` turns them into 20 / 41 cm (at least the min range) for the rules, `range_problem(m)` refuses impossible ticks in `plan()` / `fire()`, `range_text` in the explanation), explanation, FIRE (`Combat.fire_volley`, ctx keyed by model, split keys = `str(_ctx_model(m))`) |
| `ArtilleryPanel` | Artillery | no modes: click battery models / unit name, weapon, *Distance to the Aiming Point* (`range_problem` vs weapon range / min range, `_fit_aim` on weapon change), Range In, *Choose models under the Template...* (window, `open_targets`), per target unit Gone to Ground / Bulletproof Cover (`_situ` keyed by unit, `_ctx(a, later, u)`), FIRE. Checked by a scratch script on the MLRS rule-test battery (the random army has none) |
| `AssaultPanel` | Assault | pick assaulting and defending models, Charge, Defensive Fire, roll, Counterattack; Shoot and Scoot |

Printed cards (Import, export and print > *Print cards...* -> `CardPrintDialog`:
source drop-down = any roster army or any nation, a tick box per card, double-sided + flip edge, every unit (armies
only), PNG pages; no size is marked on printed cards (user request 2026-11-14); *Review cards one by one...* ->
`CardReviewDialog`: the ticked cards one at a time as a `CardFace` at 60 %, sliders picture size / left-right /
up-down saved per card with `PrintAssets.picture_layout` / `set_picture_layout` ("pictures" in emblem_choices.json),
*Print this card* = the card's tick box): `CardFace` (Control, `_draw()` only, 1100 x 800 px = 110 x 80 mm at 10 px/mm; styled like the card window
`UnitSheet` (user request 2026-11-14, replacing the earlier Helvetica / force-builder look): sizes are the card
window's pixel sizes times `K` (`px(n)`), fonts = `ThemeDB.fallback_font` as `FontVariation`s ("bold" = embolden 0.9
like `UnitSheet._bold`, "italic" slanted), parchment cells `CELL` / `ZEBRA` in nation-coloured frames (`_frame`),
tables as cells on the nation colour with 2 px gaps (`_table_frame`), rule names in the window's link blue `LINK`;
heading = TEAM YANKEE / name / "id - nation" with emblems; front = type line, picture in a framed box
(`_picture_box`: fits the box, times the card's scale, shifted by its offset, cut to the box) beside pills and
Is Hit On / save / armour, then movement / weapons; back = the window's options panel (name, framed size rows with
points badges, OPTIONS) + SPECIAL
RULES from `RulesDB.card_text` (rule's `"short"` field, else its text, shrunk to fit, then first sentences);
`card_rules(u)` adds the unit type rule for aircraft), `CardPrint` (`cards_of(army, every_unit)` incl. transport
cards, `cards_of_nation(nation)`, `places()` = 2 x 2 spots on A4 landscape `GAP_MM` 5 mm apart; every face is
drawn with its flag `BLEED_MM` 2.5 mm past the cut line (`CardFace.BLEED` px, drawn at negative positions; the
viewport in `render_faces` is that much bigger) so neighbouring flags meet in the gap (user request 2026-11-14), the
PDF / PNG pages place faces grown by the bleed and draw all cut lines afterwards on top, `layout(count, duplex, flip_long_edge)`
in mm: duplex = 4 a page, a back page after each front page at the mirrored place (short edge: left/right swap, long
edge: top/bottom), every back moved by `back_offset` (= `back_shift(AppSettings.print_back_offset(), flip_long)`:
the setting is "as seen through the sheet from the front", default 1 mm right because the user's printer put the
backs 1 mm left, 2026-11-14; set in `CardAlignDialog`: first page fronts + `seen_from_front(back page)` at 50 %
opacity, zoomed corner, sliders in 0.1 mm; `render_faces(host, cards)` draws the faces for it and for export_pdf); single = 2 a page, front + back side by side; `export_pdf(host, cards, duplex, path, progress,
png_pages, flip_long_edge)` awaits, renders each face in a SubViewport, refuses headless / host outside the tree;
`png_pages` also writes `<name> page N.png` via `page_image`, 10 px/mm),
`PdfDocument` (minimal PDF 1.4 writer: JPEG XObjects via DCTDecode, rectangles; page ops are a plain Array - as a
PackedStringArray inside the page Dictionary the appends went to a copy and every page came out white, fixed
2026-11-13, smoke-tested).
`PrintAssets`: flags `assets/flags/<prefix>.png`, emblems `assets/emblems/<prefix>/<name>.png` (several per nation),
`assets/emblems/emblem_choices.json` = default per nation + per-card choice; res:// from the editor, user:// exported
(user first); `dir_override` (smoke test). Also files the user drops straight in `assets/emblems/` / `assets/flags/`
named after the nation, its label or prefix (`_named_after`, case / space / - / _ ignored; the user keeps 19 nation
emblems there as `<Nation>.svg`, 2026-11-14). SVG allowed everywhere (`EXTENSIONS`); `load_svg(path, SVG_SIDE)`
draws it sharp, both when read from the folder and when added (then stored as PNG). The nation's default emblem is
also used in the interface (user request 2026-11-14): `PrintAssets.nation_emblem(nation)` / `emblem_icon(nation, px)`
(downscaled, cached); `UIUtil.title_bar(..., nation)` puts it on both sides (Cards / Formations nation cards,
`PlayerBlock`, battle team / player bars via `BattleScreen._player_nation`), `UIUtil.add_nation_item(opt, nation,
text)` in nation drop-downs (CardBrowser keeps the nation name as item text: its filter reads it), `UnitSheet._heading`
(card window) and the `CardTile` title strip. HQ cards (`UnitData.is_hq()`) show the nation emblem on the left and
the HQ emblem (`assets/hq_emblem.png`, white laurel + "HQ" on transparent, 1122x910, cleaned from the user's
high-resolution picture 2026-11-18; `PrintAssets.hq_emblem()` / `hq_icon(px)`) on the right: `CardTile`, `UnitSheet._heading`,
`CardFace._heading` (checked on a screenshot). No emblem = nothing changes. UI `FlagsEmblemsDialog` (Cards nations page, print dialog) and the card
window's *Emblem when printed* drop-down (Cards tab, nations with 2+ emblems). Checked by eye on rendered PNGs
(2026-11-13); the printed result not yet checked on paper.

Widgets: `ModelTile` (icon, code, name, state, tooltip with to-hit and armour, optional `- xN +`), `ModelSymbol`
(drawn fallback icon), `DiceTray` (`play(results)`, `play_groups(groups)`), `DropZone` (`accepts`, `dropped(payload)`),
`UnitSheet` (the card layout copied from the FowList web page), `ModelWeaponsDialog`, `RulePopup`.

Shooting panel flow (the Artillery panel works the same way; the Assault panel still has modes):

```gdscript
func shooter_problem(u: UnitInstance, m: TeamState) -> String   # checked at the click
func pick_shooter(u: UnitInstance, m: TeamState) -> String   # "" or why not (shown in red)
func pick_target(u: UnitInstance, m: TeamState) -> String
func change_shots(m: TeamState, delta: int) -> String
func fire() -> Dictionary:
	Combat.begin_rolls()
	var res: Dictionary = Combat.fire_models(state, _shooter_unit, _shooters, _weapon, _target_unit, _targets, _ctx())
	_dice.play_groups(Combat.roll_groups(res["results"]))
```

Drag and drop: `_get_drag_data` on the tile returns a payload dictionary with a `"kind"`; `DropZone.accepts` must
equal that kind. Controls between the tile and the zone must be `MOUSE_FILTER_PASS` or the drop never arrives.

### 4.6 Test range (`TestLab`)

Three pages (`_show_page`): 1. *choose what to test* = TabContainer "Combat scenarios" (`TestUnits.SCENARIOS`:
match-ups incl. ground-to-air, air-to-ground, air-to-air, artillery, assaults; per side a preset from
`a_choices` / `b_choices` or a real card id, models, movement, Pinned / Foxholes / building, step, who plays;
`scenario_configs()`, `use_scenario()`) and "Special rules" (`RuleTests.all_rules()`: the tested rules, then every
other rule of `RulesDB.names()` in grey; `use_rule_test(test, with_rule)`; *Roll it 300 times* = `RuleTests.compare`)
+ a *Free test* button; 2. the form of two units, A and B: preset or *Copy card* by id, then any stat, special rules
(comma separated), up to three weapons, and a starting situation (moved, Pinned Down, Foxholes, building, already
shot, Bailed Out and Bogged Down counts); 3. the battle. Units are plain dictionaries ("configurations") handled by
the static `TestUnits` (`scripts/data/test_units.gd`: `PRESETS`, `SCENARIOS`, `unit_from_config`, `config_from_card`,
`apply_situation`); the form converts with `set_config` / `get_config`; `make_unit(side)` = `unit_from_config(get_config(side))`.
`start_test(step, active_player)` builds the units, calls `BattleState.setup_units`, advances to the chosen step and
embeds a normal `BattleScreen`. The smoke test's `_test_rulebook()` uses it to get deterministic units, then
`_test_range_scenarios` / `_test_rule_tests` start every scenario and check every rule test changes a dice-free number.

`RuleTests` (`scripts/rules/rule_tests.gd`, no UI): `TESTS` = one entry per applied special rule (`on` = A's first
weapon / A / B, presets + `a_set` / `b_set` changes, `sim` = "shoot" / "bombard" / "range_in" / "" (play it), `ctx`,
`volleys`, `text`). `configs(test, with_rule)` adds or strips the rule; `build` -> [state, A, B]; `compare(test,
trials)` switches typed-in dice off for its run (restores the setting), fires A's weapon 0 from every model at every
model of B, and averages hits / destroyed / Bailed Out (Range In: share per attempt); `result_bbcode`. A new rule the
engine applies should get an entry in `TESTS`.

## 5. Rules sources and what is implemented

Order of authority: **`Rules_clean.txt`** (OCR of the rulebook, pages 28-56: Starting Step, movement, transports,
shooting, saves, Pinned Down, Smoke, Artillery) > the Special Rules PDF (special rules) > the Quick Reference
(only for assaults, which the rulebook text does not contain).

Implemented:

- Movement: Tactical and three Dash speeds per model; Cross Check, a fail = Bogged Down until the model's next turn;
  orders Blitz Move, Follow Me, Cross Here, Dig In (Foxholes), Shoot and Scoot.
- Transports: inside up to "Passengers N"; on top up to 3, Armoured Tank Teams only; cannot Mount and Dismount in the
  same turn; dismount before the transport moves; riders on top are hit with their tank; passengers of a destroyed
  transport roll a save and get out Pinned Down (destroyed in an aircraft).
- Which weapons fire: infantry one weapon per turn; tank / aircraft all MGs or one other weapon.
- To hit: Is Hit On, +1 over 40cm, +1 Concealed, +2 Concealed and Gone to Ground, +1 Out of Command, +1 Smoke,
  +1 Night, 7+ / 8+ second roll, ROF 1 against aircraft for non Dedicated AA weapons.
- Saves: armour (die + armour, +1 over 40cm) against Anti-tank then Firepower; Bailed Out, Remount when bailed again;
  Infantry Save with Firepower in Bulletproof Cover (ticked, building or Foxholes); Unarmoured and Aircraft saves.
- Pinned Down: 5 hits in one Shooting Step (8 for 12+ models); Moving ROF; no shooting if it moved.
- Firing Smoke (weapons with the Smoke rule); Smoke Bombardments.
- Artillery: who may bombard, spotter limits, worse Skill, Observer -1, three attempts, to-hit modifiers, Top armour,
  automatic Pin Down, Repeat Bombardment.
- Special rules applied and named in the log: HEAT, Brutal, Guided, Guided AA, Dedicated AA, Anti-helicopter, Radar,
  Laser Rangefinder, NLOS, Accurate, Stabiliser, Advanced Stabiliser, Slow Firing, Overworked, Pinned ROF 1,
  One Shot, Heavy Weapon, Overhead Fire, Tandem Warhead, Thermal Imaging, Scout, Hunter-Killer, Observer, MLRS,
  Passengers N, special armour against HEAT (Chobham, ERA, BDD, Bazooka Skirts, Applique, Slat).

**Known uncertain number.** The OCR lost most of the "Number of Weapons Firing" table. The code uses a
reconstruction; confirm against the printed rulebook:

```gdscript
# scripts/rules/ty_rules.gd   [most weapons, to-hit modifier]
const WEAPONS_FIRING_TABLE := [[2, 1], [4, 0], [6, -1], [9999, -2]]
```

Not implemented: Line of Sight, Concealment and range are what the user ticks or sets; Commanders and Unit Leaders;
Out of Command movement; Mistaken Target; Unit and Formation Morale; Ambushes; Reserves; Minefields; landing
Transport Aircraft; Bomblets, Minelets, Laser-Guided Projectiles; weapon rules "Assault N" on individual weapons.

## 6. Decisions and why

| Decision | Reason |
|---|---|
| One JSON file per nation, converted from FowList text | FowList's GitHub data could not be fetched; the user supplied text copies |
| UI built in code, no UI scenes | Written without the Godot editor |
| Card sheet (`UnitSheet`) copies the FowList web page layout | User request, from `American_Force.html` |
| Parchment look for the whole app (`AppTheme`, `Paper`) | User request |
| No `clip_children`; pictures rounded with a small shader (`UIUtil.round_texture`), tables kept inside a margin | Nested `clip_children` made table cells vanish for the user |
| Army editor: drag adds one copy, double-click edits size / upgrades / copies on the card | User request; replaced an earlier separate dialog |
| Picture buttons only in the Cards tab | User request |
| Same unit with different upgrades = different card (`ArmyEntry.key()`) | Needed for the `xN` grouping |
| Players 2 to 8 in the roster, 2 to 4 in a battle, grouped in teams A-D | User request; any split into at least two teams |
| A turn belongs to a team, in order A, B, C, D | Simplest reading of multi-player Team Yankee |
| Units split into models with codes; weapons assigned per *kind* of model, guessed then user-overridable | User request; cards list all weapons of the unit |
| Round 0 for transport set-up with drag and drop; later mounting in the Movement step via a drop-down | User request |
| Mount rules follow the rulebook (same-turn limit) | The rulebook file was declared authoritative. **This replaced the user's earlier wish** that infantry never remount after dismounting; ask before changing either way |
| Shooting, artillery and assault are model against model | User request |
| Shots per target with + / -, capped at models x ROF | User request |
| Shooting: same kind of model from any own units, targets from any enemy units; distance and situation per target model; no Shoot / Choose targets modes (own click = shooter, enemy click = target), wrong clicks refused in red | User requests (per model + no modes 2026-11-21). Shots go to the shooting units in pick order. Artillery uses one battery unit; Assault still has modes |
| `Combat.rolled` recorder feeding `DiceTray.play_groups` | User wanted save, armour and Firepower dice animated too |
| Artillery to-hit modifier table instead of re-rolls | The rulebook file uses a modifier; the older Quick Reference used re-rolls |
| Start menu "TY helper" with optional title picture; Settings section | User request |
| Unit limits in the unit JSON (`max_copies`, `exclusive_with`, `formation_only`); formations in separate per-nation files | User request. Formation units do not count towards limits; one slot = one unit, repeated slots for repeats |
| Formations chosen per army; the global Use formations setting forces one on every army | User request. Ticking it is refused while an army without a formation has unsaved units; saved / empty ones are closed |
| Saved armies: one JSON per army, `NAME_NATION_army.json` in `saved_army/`; Hide HQ units ticked in the Cards tab | User request. "Saved" = unchanged since the file was written (`state_key`, so the points switch does not count) |
| With formations, HQ cards only inside their formation; without, HQ cards are normal units | User request |
| Cards made / changed in the program go to `<prefix>_custom_units.json`, not into the main unit files | Regenerating with `convert_units.py` must not wipe them, and a changed main card can be restored. Copies get a free id (TS123c) so ids never repeat (user request) |
| One blank formation per HQ card, made automatically; HQ cards always visible in the Formations section | User request ("each HQ unit corresponds to a different formation"). Blank = no division, no slots |
| Formations section edits the per-nation JSON files and saves on every change; formations have a `division` | User request ("BTR-60 Motor Rifle Battalion is part of the 228th Guards"). Saving at once means nothing is lost when leaving the screen; the id never changes so saved armies keep their formation |
| Formations = nations -> formations -> preview -> editor; greyed cards folded to one line | User request. The preview reuses `FormationScreen` on a scratch army so both screens fold cards the same way |
| Cards and Formations are one **Unit library** section with two tabs (visible `TabContainer` like the battle screen), each its own submenu with its own nation cards (the "Cards tab" / "Formations section" in older notes = these tabs) | User request 2026-11-23 (a first version with shared nation cards and per-nation tabs was replaced the same day). Replaced the browser's *Formation editing* button |
| Cards for any nation from FowList text inside the program; nations can be added | User request. Ported `convert_units.py` to GDScript (`CardTextImport`) instead of calling Python, so it works in an exported program |
| BSData (BattleScribe) integration tried and undone (2026-11-12); data in one folder per nation | User request: BSData has no FowList card ids (TU102 ...), so its cards got made-up ids. All files of a nation live in `data/<prefix>/`; shared files (`rules/`, `nations.json`, `model_weapons.json`) stay in `data/` |
| Cards and formations of 21 nations fetched from fowlist.com by a tool; the user's filled-in formations and custom cards win | User request (2026-11-12) |
| Settings = Game options (dice input merged in) + Program settings (language, title picture); one JSON file per language with English texts as keys, loaded into Godot's TranslationServer | User request (2026-11-12): language setting with a file per language, Spanish as proof of concept. Godot's own .po / .csv import was not used so files work the same from res:// and user:// and need no import step |
| Optional typed-in dice; rolls made awaitable instead of pre-entering dice | User request. Saves / armour / Firepower are asked one hit at a time (their count depends on earlier dice). Closing the dice window rolls the missing dice so a step never hangs half done |

## 7. Active todo list

Highest priority first.

1. **Click through it in Godot.** The smoke test passes headless; nobody has clicked through every section yet
   (Cards, Battle, Test range, Settings, the dice-input window). The Armies pages and the formation screen were
   checked on screenshots (2026-11-11). Screenshots can be taken by running a temporary scene in a window that calls
   `get_viewport().get_texture().get_image().save_png(...)`; delete it afterwards.
2. **Look at the layouts**: every section and popup was reviewed on screenshots at 1600x900 (2026-11-12): popups
   themed and fitted, Test range fits both sides, Cards filter bar on one row, step panels have one scrollbar. Not yet
   looked at: round 0 drag and drop, the Artillery and Assault panels with many models, the movement rows of a big unit.
3. **Confirm with the user**: the Number of Weapons Firing table; whether to keep the rulebook's mount rule or
   restore "never remount after dismounting".
4. Check the white-on-light text report is really fixed (flat buttons use `UIUtil.ink_text`; `ItemList` hover colour
   set in `AppTheme`).
5. Assault rules from the rulebook when the user supplies those pages; apply weapon rules "Assault N".
6. Animate the remaining rolls if wanted: Remount, Rally, Cross Check, order tests, Range In.
7. Special ammunition: Bomblets, Minelets, Laser-Guided Projectiles; Mistaken Target (3+ swap).
8. Per-model overrides of weapons (today it is per kind of model on a card).
9. Morale, Reserves, Ambushes, Commanders, Minefields. Morale must be skipped when `AppSettings.no_morale()` is on.
10. **Formations**: army building is done (per army, `Army.use_formations`), and formations are made in the
    Formations section (checked on screenshots 2026-11-11; drag and drop not clicked by hand yet). Still to do: the
    user fills the other nations' formations; TS128 (in the example) has no card yet; editing a formation that a
    roster army uses can leave army entries in slots that no longer exist (not cleaned up); Formation Command in the battle rules
    (leadership bonuses only for units of the commander's own formation: `UnitInstance.formation` is already set);
    Formation Morale. `AppSettings.use_formations()` was re-enabled 2026-11-12 (forces a formation on every army).
11. Remove dead code: `UnitSheet` option-selection code paths no longer used by the Cards tab; the unit-level
    `Combat.fire_weapon` / `bombard_group` / `defensive_fire` once the smoke test's random battle is ported to models.
12. Performance: `BattleScreen._update_teams()` rebuilds every `ModelTile` on each `state_changed`. Update in place
    if large battles feel slow.
13. **Spanish** lacks 62 of 1612 texts (2026-11-29): examples / units, plus the 3D view, Render picture, Export 3D
    print, commander and HQ card texts, which still need translating. Texts were made translatable
    by script passes (`Lang.t` around `%` / `+` texts in ui, rules, battle, data); a formatted text added without `Lang.t`
    is invisible to `python tools/lang_strings.py --missing es`, so look at new screens in Spanish. Card data stays English.
    Still English: the scenario / rule test texts in `TestUnits.SCENARIOS` and `RuleTests.TESTS` (dictionary values
    the scanner does not pick up).
14. **Armour variants** (2026-11-25). fowlist.com gives every version of a card the main card's armour, so the
    numbers came from the official force builder forces.team-yankee.com (the user's account there opens only the US
    and USSR books; its card pages say "IPM1 Abrams tanks have Front armour 19 instead of 18 ..."): IPM1 Abrams
    19/10/2 (TU102a, TU101b, TU180; TU180z set to it), M1A1HC Abrams 21/11/2 (TU181; the whole-HC cards TU181z /
    TU201z / TU202z set to it), M3A2 Bradley 5/4/1 + Appliqué Armour (TU171, TU170) and M2A2 Bradley 5/4/1 + Appliqué
    (TU205): the plain M3 / M2 have no Appliqué, so that rule was moved from the card into the variant. M60 Patton
    (ERA) 16/8/2 + ERA (TU142a; the site's card has plain and ERA sizes, ours only ERA ones; TU142 is the plain one).
    Every US (237) and USSR (198 + support) unit page of the site was scanned for "instead of": nothing else.
    **Re-converting `us_units.txt` puts "Appliqué Armour" back into TU171 / TU170 / TU205's special rules** (the
    variants themselves are kept): remove it again. Challenger 2 (CAM) 23/12/2 (TB302 / TB301) is from fowlist's TB302c.
    Not filled in (British book not available): Chieftain Stillbrew (TB102, TB101a), Challenger (ROMOR) (TB201,
    TB201a). The USSR book has no card with a second armour type. Other mixed cards differ only in weapons.

## 8. Gotchas

- **`tools/fetch_fowlist.py`** (2026-11-12). fowlist.com has no TY data dump (github.com/fowlist/FowList holds only the
  PHP and a Flames of War SQL file). The tool reads `index.php?pd=TY&ntn=<nation>[&Book=..&nOF=1[&F1=<formation>]]`
  pages with `html.parser` (the HTML mixes ' and " quotes): Book options, support inputs `Sup-N`, formation buttons
  `name=F1` (HQ code, name, `div_title` = division), formation boxes `div#F1-Nbox` (heading `<b>`, `blackbox` =
  compulsory, inputs `name=F1-N` = OR choices; the Headquarters box becomes `hq`). Cards come from
  `fetchPlatoonDetails.php` (POST `{"codes": [...]}` -> `platoon` stats, `config` sizes, `options`, `weapons` by team
  name), written as FowList list text and converted with `convert_units.convert_files`. A card belongs to the nation
  whose own cards use its letters (TB.. British even when ANZAC lists it). Formations merge by HQ: blank or tool-made
  (`_source` = SOURCE_NOTE) ones are replaced keeping their id; hand-made ones are kept. No exclusive groups on the site.
  Every page is a plain GET without cookies (a browser session carries the last formation over and hides the
  formation list); pages are cached by URL. Card data quirks handled: transports list no team (or "BTR-60
  Transport"), so their weapons come from the name the carrying card gives them ("4x M2 Bradley (TU205)",
  "with BTR-60 (TIR108)"); second stat cards (TU180z, TB102a) take the main card's other teams; keyword lines
  missing the unit type get it from `teamType`; "Gun Unit 4+" -> "Gun Save 4+"; "0x" sizes dropped; stat-only
  non-HQ cards become attachments; team names match case-insensitively. Cards of the old file that the site lacks
  are kept (TU117a-2 / -3). A card goes to the nation of its letters (`CARD_LETTERS`), so `--nations` runs never
  copy another nation's card. Unarmed on the site: TB119, TU123a, TU123b, TU183.

- **3D-printed tokens** (2026-11-19). The user prints with a 0.4 mm nozzle, two colours, 0.6 mm tokens, Bambu Studio
  (printer profile Bambu Lab X2D, 256 x 256 plate). Bambu Studio is installed (`C:\Program Files\Bambu Studio\bambu-studio.exe`); its
  command line checks a 3MF: `--outputdir D --export-3mf out.3mf in.3mf` then read `Metadata/model_settings.config`
  of out.3mf (part extruders, `mesh_stat` repairs); `--slice 0 --outputdir D in.3mf` slices (its `--load-filaments`
  was ignored, so it always slices with one filament). Bambu turns every build item into its own object and gave the
  part settings only to the first instance, hence one object per copy. Font: Impact's counters are < 0.4 mm,
  Arial Bold too wide, Bahnschrift (variable) has overlapping contours -> DejaVu Sans Condensed Bold. A scratch
  check that rasterises a design and marks parts under 0.4 mm (morphological opening) was used to choose sizes; keep
  capitals >= ~2.2 mm. `godot --script` runs without autoloads (anything reaching `UnitDatabase` fails to compile):
  `TokenMesh` / `TokenDesigns` deliberately use none.
- Every nation's files live in `data/<prefix>/` (prefix = `UnitDatabase.prefix_of(nation)`); loaders scan one folder
  level deep (`UnitDatabase.files_in_nation_dirs`). Exported builds write to flat `user://custom_units` /
  `user://formations` instead, because res:// is read-only there.
- **Never name a static function `reload()`** on a class: `ClassName.reload()` may call Godot's own `Script.reload()`,
  which resets every static variable of the class (found 2026-11-13: `PrintAssets.reload()` silently cleared the smoke
  test's `dir_override`, so the test wrote into the real `assets/` folder; renamed `forget_loaded()`). `NationDB`,
  `FormationDB`, `ModelWeapons` and `RulesDB` still have a static `reload()`; it seems to work only because resetting
  their statics has the same effect. Rename them if a static var must survive a reload.
- **Popups with wrapped labels** must give those labels a fixed width (`UIUtil.wrap_label(label, width)`) and fit with
  `UIUtil.settle_popup(dlg)` after `popup_centered()`. A label with only `autowrap_mode` can be measured before its
  first layout as one word per line; the print window then came out taller than the screen, empty-looking, "broken
  the third time" (timing-dependent; reproduced by opening it 4 times from the real overview, fixed 2026-11-14).
- **Godot keeps only the last 5 run logs**: headless test runs push the user's own session logs out. Read
  `godot.log` *before* running tests when the user reports a bug.
- **Packed arrays are values**: `(dict["key"] as PackedStringArray).append(x)` changes a copy, not the array in the
  Dictionary. Keep growing lists in a Dictionary as plain `Array` (bit DataTransfer's skipped list and PdfDocument).
- `state.touch()` emits `state_changed`, which rebuilds the left column. Do not call it from slider drags.
- After changing a model's movement call `unit.sync_movement()`.
- `UnitInstance.alive_teams()` leaves out carried models unless that would leave none.
- `TeamState.mounted()` is false when the carrier is destroyed, even if `carrier` is still set.
- `UnitData.AUTO` (-1) is used for "no Cross Check" and unlimited movement; sliders use `slider_limit()`.
- Buttons added with `AcceptDialog.add_button(text, false, "action")` arrive through `custom_action`.
- Files written at runtime go to `res://` when run from the editor and to `user://` in an exported game
  (`CardImages`, `ModelIcons`, `ModelWeapons`).
- Forgetting `await` on a rolling call does not fail with the setting off but breaks it on: the caller gets no value
  and carries on before the user answers. Grep for un-awaited calls after touching the rules.
- The smoke test switches typed-in dice off for its run (`AppSettings.set_manual_dice(false, false)`, not saved).
- The smoke test seeds the RNG (`seed(20260101)`) and builds random armies; some model tests print a "not tested"
  line when the random army lacks the unit type they need.
