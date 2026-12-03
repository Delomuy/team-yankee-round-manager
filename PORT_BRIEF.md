# Brief for every porting subagent (GDScript -> C#, Godot 4.7.2 .NET)

## Where
- Work ONLY in the copy: `C:\Users\Public\Documents\Unai\GODOT\CLAUDE ASISTED\team-yankee-round-manager\team-yankee-round-manager_C`
- Never touch the original `...\team-yankee-round-manager\team-yankee-round-manager` (the user's project), and never
  `..\STL for Team Yankee`.
- Read first: `PORT_PLAN.md` (state + every earlier step and its lessons) and `CLAUDE.md` in the copy.
- Scratch files: `C:\Users\Admin\AppData\Local\Temp\claude\b0b471daf6055210\dc3b8660-1755-4141-94d7-c02ccea32ddc\scratchpad`

## Rules you must keep
- No git commits, no uploads, no downloads, never send anything anywhere. `relevant docs/` is copyrighted: never copy it out.
- Your own test dumps / harnesses write only under `user://<something>_dump` temporary folders (delete them after),
  never into `data/`, `saved_army/`, `card_images/`, `assets/`, and never call setters with `store = true`
  (user://settings.cfg is shared with the user's real program). Check afterwards that no file in `data/`, `saved_army/`,
  `card_images/`, `assets/` changed (e.g. `find data saved_army card_images assets -newer <a file you made at start>`).
- The user may have their own Godot editor open (processes without arguments). Never kill those. Only kill Godot
  processes whose command line is one of your own runs. Always run Godot with `timeout N` and `--quit-after`.
- Do not change behaviour. If you see a bug, keep it identical and note it in your report.

## Commands (Git Bash)
```
cd "/c/Users/Public/Documents/Unai/GODOT/CLAUDE ASISTED/team-yankee-round-manager/team-yankee-round-manager_C"
G="/c/Users/Public/Documents/Unai/Aplicaciones/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe"
export DOTNET_CLI_TELEMETRY_OPTOUT=1; "/c/Program Files/dotnet/dotnet.exe" build TYHelper.csproj --no-incremental   # "Compilación correcta" = OK (Spanish Windows)
timeout 200 "$G" --headless --path . --import                       # after adding/removing classes (registers class names)
timeout 590 "$G" --headless --path . res://scenes/smoke_test.tscn --quit-after 3000 > log 2>&1   # ~5 min; must print === finished: 13061 checks, 0 problem(s) ===
timeout 120 "$G" --headless --path . --quit-after 200               # main scene starts, no ERROR lines
python tools/lang_strings.py                                        # then check no key was lost from lang/en.json (copy it before, compare keys)
```
The Bash tool collapses `\\` even inside quoted heredocs: write files containing backslashes with the Write/Edit tools.
Redirect Godot output to a file and grep it (piping straight into grep made a run look hung once).

## Method (for every class / screen you port)
1. Before changing anything, write a temporary dump scene (`_dump/xxx.gd` + `.tscn`) that records what the code
   produces (return values, texts, dictionaries, node trees: names/types/texts/visibility/sizes for screens) to a file
   given on the command line (`OS.get_cmdline_user_args()[0]`, run `... res://_dump/x.tscn --quit-after N -- <file>`).
   Run it twice: both runs must be identical (sort anything from StringName keys as text first; StringName sort order
   varies between runs). For screens also compare screenshots if possible (a windowed, non-headless run that saves
   `get_viewport().get_texture().get_image()`), pixel by pixel.
2. Port to C#, delete the `.gd` (and its `.gd.uid`), update callers, build, `--import`, run the dump again, compare
   (`cmp`). Must be identical; explain any intended difference.
3. Smoke test, main-scene start, translation check. Then delete `_dump/`.
4. Add a dated section (2026-12-02 or today's date) to `PORT_PLAN.md` in the same style as the earlier ones (files, interop
   changes for callers, how it was verified with line counts), and update its "Next:" line. Keep CLAUDE.md alone.

## C# / Godot interop rules learned so far (follow them)
- No namespace for Godot classes; members keep the GDScript snake_case names so GDScript callers keep working.
  `[GlobalClass]` on classes GDScript names; Godot registers a C# class only when the file name = class name.
  Autoloads: no [GlobalClass] (name clash), static `Instance` set in the constructor.
- GDScript sees NO C# default arguments and NO overloads: every public method takes all arguments; update the callers
  that relied on defaults (a missing argument shows as "Nonexistent function" at run time, not at build).
- GDScript cannot read C# constants or static properties: use static functions (e.g. `AppSettings.program_name()`),
  instance get-only properties, or `scripts/data/unit_defs.gd` / `scripts/battle/battle_defs.gd`. GDScript cannot set
  C# static fields: add `set_*` methods. A property `x` reserves `get_x` / `set_x`.
- Never name a static method `reload` (use `forget_loaded`).
- C# signals keep the C# name: `[Signal] public delegate void cards_changedEventHandler(...)` -> signal `cards_changed`.
- C# calls code still in GDScript with `GdApi.Script(path).Call(...)` (csharp/data/GdApi.cs) and reads its constants
  with `GetScriptConstantMap()`.
- GDScript lambdas passed to C# as Callable arrive null: functions that take a Callable from GDScript stay GDScript
  (see `scripts/data/army_names.gd`) until their callers are C#.
- C# properties without [Export] are not in `get_property_list()`; `Get(name)` still reaches them.
- Godot's `sort_custom` is unstable: use `GdSort.SortCustom` (csharp/GdSort.cs) to get the same order;
  `GdMath.Round` / `Fixed` / `NaturalNoCaseCompare` for GDScript-identical rounding, "%.Nf" and naturalnocasecmp_to;
  `Lang.T` / `Lang.Fill` (csharp/Lang.cs) for translated texts with GDScript `%` placeholders. Plain `Array.sort()` on
  a Godot Array: use the Godot Array's own `Sort()`.
- Async dice rolls: C# `async Task` + `RollJob` (csharp/rules/RollJob.cs); GDScript waits with `TYRules.job_result(job)`.
  Never `ConfigureAwait(false)` (moves code off the main thread).
- UI: layouts are scenes made by `tools/scene_gen/*.py` (scene_lib.py); scripts bind nodes in
  `_Notification(NOTIFICATION_SCENE_INSTANTIATED)` and offer `static make()`. Keep using the scenes; when porting a
  screen script, the C# class replaces the .gd attached to the scene (update the scene's script path and the generator).
  Keep "make extensive use of Godot nodes": UI built from scenes/nodes, not drawn by hand.
- `tools/lang_strings.py` scans .gd, .cs and .tscn; English texts are the translation keys: write fixed texts as whole
  literals inside `Lang.T("...")` / `Tr("...")` so the scanner finds them.
- New/removed class_name or C# classes: run `--import` before the smoke test.

## Lessons from the agents before you (2026-12-02)
- Your shell starts in the user's ORIGINAL project, which holds someone else's uncommitted work: never write, build or
  run anything there. `cd` into the _C copy in every command; absolute _C paths with Read/Edit/Write.
- Already C#: the rule libraries (RulesDB, CoreRulesDB, RuleCode, RuleTests, TestUnits, Lang) and the shared UI helpers
  (UIUtil, AppTheme, Paper, PrintAssets, CardImages, ModelIcons, ProgramFolders, ModelSymbol, DropZone, DiceTray).
  GDScript-only leftovers you may need: `scripts/ui/ui_defs.gd` (UIDefs: colours/constants GDScript reads in const
  expressions), `scripts/ui/ui_actions.gd` (UIActions.button / confirm / file_dialog / clickable_card: they take
  GDScript lambdas). Once a caller is C#, it can use C# delegates instead and the GDScript wrapper can shrink.
- `csharp/GdPath.cs` = GDScript-exact get_extension / get_basename / strip_edges (Godot's C# ones differ for names
  without a dot or starting with one): use it when porting path code.
- `CardImages.request_thumbnail(id, done)` is C#: `done` must be a plain object+method Callable (no lambda, no .bind()).
- `x.call_deferred(...)` on a C# static from GDScript: wrap it, `(func(): X.f(...)).call_deferred()`.
- `data/rules/rule_code_refs.json` is rewritten by runs when code lines move: expected, mention it.
- Connecting to signals of an object that outlives the node (e.g. BattleState, UnitDatabase, ArmyManager): use
  `obj.Connect(name, Callable.From(Method))` like GDScript's connect, NOT C# `+=` (a freed node's `+=` handler kept
  firing: 48 ObjectDisposedException errors in the smoke test).
- Already C# too: BattleScreen, BattleEndScreen, StepPanel and every step panel, ModelTile (csharp/ui/battle/).
  Rolling functions GDScript calls return a RollJob (await TYRules.job_result(...)); after each C# await check the
  node still exists. Still GDScript and called from C# via GD.Load<GDScript>(...).Call: card_view.gd, rule_popup.gd,
  model_weapons_dialog.gd, battle_stats_dialog.gd; bridges combat.gd / ty_rules.gd / battle_defs.gd remain for the
  smoke test, army_builder and test_lab.

## Lessons from step 4 (card screens and printing, 2026-12-03)
- Already C# too: every card screen / card window / editor / print / export / import / token window
  (csharp/ui/cards/), RulePopup, ModelWeaponsDialog, TokenDesigns / TokenEmblem / TokenMesh / PdfDocument.
  `scripts/ui/card_defs.gd` (CardDefs) mirrors their constants for GDScript. `CardActions` (C#, internal) = file dialog,
  confirm, button, clickable card helpers for C# callers.
- A C# `string[]` / `int[]` field reaches GDScript as a COPY: `obj.list.append(x)` from GDScript is lost. Fields that
  GDScript (the smoke test) appends to must be Godot `Array`s.
- Async C# functions GDScript awaits: public wrapper returns a RollJob (`await TYRules.job_result(...)`), C# callers use
  the `*_async` version.
- When a scene's script changes, update the generator in `tools/scene_gen` and check it reproduces every scene
  byte-identically.
- `tools/lang_strings.py` may need teaching new C# patterns (it now reads `_cells(new[]{...})` and `CardActions.button`);
  compare lang/en.json keys before / after.

## Lessons from step 5 (3D view, 2026-12-03)
- Already C# too: CardModels, CardScenery, InfantryRig, ModelView, ModelViewerDialog, StlChoiceDialog (csharp/ui/model3d/)
  and PrintExport. `PrintExport.export_card` returns a RollJob for GDScript, C# uses `export_card_async`.
- Harnesses that wait for worker-thread loads must wait by time, not by a frame count: a windowed run can render
  thousands of frames a second, and 400-2,000 frames ran out before a model was read (looked like a broken port).
- Windowed 3D screenshots are not byte-identical between two runs of the same code (shadows, the moving grass field):
  record the original twice and compare the port against that noise, plus a difference picture to see where.
- card_models/ is data from the Asset Explorer: change it with a script that moves old files to a dated `_backup_*`
  folder inside card_models (it has a .gdignore), and keep index.json in export_models.py's format (`indent=0`).

## Report back (short)
What was ported (files), what callers changed, the dump line counts and that they matched, smoke-test result, anything
odd or not verified, anything you left in GDScript and why.
