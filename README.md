# TY helper - Team Yankee round manager (Godot 4)

## How to run

### Ready-made program (no Godot needed)

If the repository has a **Release** (on GitHub: *Releases*, on the right of the repository page), download the zip,
unpack it into a folder and run `TY helper.exe`. Your armies, cards, formations and nations are saved in your own user
folder (`%APPDATA%\Godot\app_userdata\TY helper` on Windows), not next to the program.

### From the source (with Godot)

1. Install **Godot 4.7** (the standard version, not .NET) from godotengine.org.
2. Get the project: on the repository page, **Code > Open with GitHub Desktop** (or *Download ZIP* and unpack it into
   an empty folder). Keep the folders as they are: `project.godot`, `data/`, `scripts/`, `scenes/` and `tools/` sit
   side by side.
3. Start Godot, **Import**, pick `project.godot`. The first opening takes a few seconds: Godot rebuilds its `.godot`
   cache, which is not in the repository.
4. Press **F5**. To check everything works, open `scenes/smoke_test.tscn` and press **F6**: the Output panel ends with
   `=== finished: N checks, 0 problem(s) ===`.

To get later changes, press **Fetch origin / Pull** in GitHub Desktop (or download the ZIP again).

What the repository does **not** contain: the rulebook files the program was written from (the Special Rules PDF, the
Quick Reference and the rulebook text, in `relevant docs/` on the author's computer) and the author's saved armies.
The program does not need them. The cards and formations (one folder per nation in `data/`, including the cards and
nations made in the program), the special rule descriptions (`data/rules/`) and the card pictures (`card_images/`)
are included.

### Making a ready-made program (for the author)

In Godot: **Editor > Manage Export Templates > Download and Install** (once), then **Project > Export > Add... >
Windows Desktop**, tick *Embed PCK*, on the *Resources* tab put `*.json, *.txt` in *Filters to export non-resource
files* (the cards, formations, rules and `lang/` language files), and **Export Project** into an `export/` folder (it is left out of the repository).
Zip the `.exe` and attach it to a new release on GitHub (*Releases > Draft a new release*).

## Using the program

Open `project.godot` in Godot 4.7 and press F5. The program opens on its **start menu**: the name **TY helper** (or a
picture of your own, see Settings) and one button per section: **Unit library** (cards and formations), **Rule library**, **Armies**,
**Battle**, **Test range** and **Settings**, then **Import, export and print**. Inside a section, the bar at the top leads back to the menu (**< Menu**) or straight
to another section; its **Import, export and print...** button on the right opens the same window as the start menu.

**Import, export and print** is the one place for everything the program prints, saves as a file or reads from one,
and for adding nations. It has four tabs:

* *Print*: **Print cards...** (unit cards as an A4 PDF, see "Printing cards") and **3D print tokens...** (see
  "3D printing the tokens").
* *Armies*: an **Army** drop-down and **Model list...** (see "Model list"); the army is also the one *Print cards*
  starts on. **Export saved armies... / Import saved armies...** (every saved army as one `.zip`), **Export army
  file...** (the army in the drop-down as one file; you first type the name and description the file gets, filled in
  with the army's own - the army itself keeps its name and description) and **Import army file...** (one saved army
  file from anywhere). Opened from the Armies section (or an army's *Print / export...*
  button on the overview) it starts on this tab and that army.
* *Cards and nations*: **Export / Import unit data...** and **Export / Import card pictures...** (`.zip` files, see
  the Unit library section below), **Import cards...** (cards from FowList text, see "Importing cards and adding nations")
  and **New nation...**.
* *Folders*: every folder where the program keeps its files (the program, unit data, saved armies, card pictures,
  model icons, flags and emblems, settings and logs), each with its full path and **Open folder**, which shows it in
  the file explorer. The same list is in Settings > Program folders.

Saving asks where and under which name; importing says what the file holds and asks before replacing anything.
The pages that show cards, nations, formations and saved armies are redrawn after an import or a new nation.

* **Unit library** - every nation's cards and formations, in two tabs (like the battle screen's): **Cards** and
  **Formations** (see "Formations" below). Each tab is its own menu and keeps its page while you look at the other.
  **Cards** opens on one card per nation (how many cards of each kind, your own and deleted ones) and an
  **All nations** card. Click a nation to see its cards (or All nations for every card); **< Back to all nations**
  goes back. The cards are drawn as real cards in a wrapping grid
  (nation-coloured title strip, picture, key stats). Filter by nation, type or name. **Double-click** a card to open its full unit card in a window (click a special rule
  there to read it). That window is also where a card gets its **picture**: *Attach picture...* / *Remove picture*, or
  drag an image file onto the game window while it is open. A single click only highlights a card.
  Pictures are stored as `card_images/<card id>.png` (see below) and also appear in every card pop-up during battle.
  **3D models:** when a card has a 3D model (`card_models/`, made by the Asset Explorer's card renderer: *Make 3D
  models*), the card window shows the model in the picture's place, painted and lit like the card picture (its
  camouflage, camera angle, turret turn, lights, the picture's own sky, the moss and the blurred background).
  Infantry cards show a team on its base (earth and static grass) with the card's transport behind it; the *Team*
  drop-down (under the picture, and at the top of *3D view...*) switches between all the card's team options. The
  model files are at 1:100 in millimetres (1 unit = 1 mm on the printed miniature). Drag to turn it, right-drag to move it, mouse
  wheel to zoom, double-click to centre it; *Picture* swaps to the card picture. *3D view...* opens a big view with
  the settings: quick angles (Card = the picture's angle, Front, Right, Back, Left, Top), camera angle, height,
  distance and lens, light direction and strength, ambient light, exposure, *Open every card at its picture's
  angle*, *Turret turned as on the card picture*, shadows, ground, *The card picture's sky*, *Moss like the card
  pictures*, *Depth of field*, sky / ground colours (used when those are off), slow turning, wireframe,
  and *Save picture...*. The settings are kept for every card (`user://model_viewer.cfg`).
  The program looks for models in `card_models/` next to the program, in the project (from the editor) and in
  `user://card_models`; *Reload pictures* also finds new ones.
  **Import, export and print > Cards and nations** saves and reads the unit data and the card pictures as two `.zip`
  files. The unit data zip holds every
  nation's files (`data/<prefix>/`: cards, your own cards, formations) plus `nations.json` and `model_weapons.json`;
  the pictures zip holds `card_images/<card id>.png` (or .jpg / .webp). Importing says what the zip holds and asks
  first; its files replace the files of the same name and every other file stays. After a unit data import the cards
  and formations are read again at once.
* **Rule library** - every rule of the game in nested menus on the left, the chosen rule filling the
  rest of the screen. Opening it shows what the page is for (*What is this page?* shows that again).
  * **Core rules**: the rulebook pages the program has and the Quick Reference, written out in plain words
    (`data/rules/core_rules.json`), by chapter (Turn sequence, Commanders and leaders, Terrain, Movement, Movement
    Orders, Transports and passengers, Shooting, Artillery, Assault, Morale, Reserves / ambushes / minefields), topic
    and sub-topic. *Terrain > Terrain features* is a table of every kind of terrain (going, Dash speed, height, Bulletproof Cover, notes). Each topic shows the page it comes from and whether the program plays it (*Played by the program*) or
    the players apply it. Assaults, morale, reserves, ambushes and minefields come from the Quick Reference only.
  * **Special rules**: *General rules* by kind (Ability, Equipment, Weapon), *National rules* by nation, *Your own
    rules* (`extra_rules.json`) and *All special rules A-Z*. A rule printed in several national versions shows every
    version with its source and page, and under it where the program's code applies it.
  * Click the arrows (or double-click a name) to open a menu; click a menu to list what is inside it as links.
    **Expand all** / **Collapse all**.
  * Type in the **search bar** and the menus shrink to the matching rules, opened, with the menus around them (a
    matching chapter shows everything in it). *Search the rule texts too* (ticked) also searches inside the texts;
    *Only rules the program applies* keeps the rules the program plays.
* **Armies** - build the armies in three steps (see "Building armies" below).
* **Battle** - the round manager. Each player turn runs through
  Starting -> Movement -> Shooting -> Artillery -> Assault, with every dice roll logged.
* **Test range** - two configurable test units to try any rule (see "The Test range" below).
* **Settings** - see below.

## Settings

Settings are saved at once (in `user://settings.cfg`) and kept for the next start. The page has four boxes: Game
options, Program settings, Battle statistics (**Past battles...** / **Global statistics...**, see "End of the battle
and battle statistics" below) and Program folders.

### Game options

* **Type in every dice result myself (roll real dice).** When ticked, every roll the program would make - to hit,
  saves, armour saves, Firepower, Remount, Rally, Strike Aircraft arrival, Cross Checks, Movement Order and Shoot and
  Scoot tests, Range In, Counterattack - stops and opens a window asking for the results. It says what the dice are for
  and what they need (for example "Each die needs 4+"). Click **1** to **6** for each die or type the digits
  (`6 5 3 1` or `6531`), then **Use these results** (or Enter). A single die is taken as soon as you click its number.
  **Roll for me** lets the program roll the dice still missing; closing the window does the same. Dice for one shot are
  asked together; saves, armour saves and Firepower tests are asked one hit at a time, in the order they are resolved.
* **Alternating unit activations.** Battles alternate single units instead of whole turns (see "Teams" below).
* **Hide HQ units** has moved to **Unit library > Cards** (a tick box above the cards). The HQ cards of every formation
  (card type "Tank Formation" / "Infantry Formation") are left out of the card list and of the army editor's card
  selector; the formation editor always shows them. HQ cards already in an army stay.
* **Don't use Morale.** Remembered for when Unit and Formation Morale are added; nothing changes yet.
* **Limit unit quantities** (on by default). Outside formations an army may take each artillery and AA unit at most
  twice and every other unit once, and never two units that are exclusive with each other. Units inside formations do
  not count. The numbers live in the unit files (see "Unit limits and formations in the data" below).
* **Use formations (every army must have one).** When ticked, every army has a formation: new armies get the first
  formation of their nation, *Uses a formation* on the Armies set-up page is always ticked (pick the formation beside
  it), armies without a formation cannot be loaded from the saved armies, and *Start battle* refuses one. It can only
  be ticked when no army without a formation has units that are not saved; the message names them. Save them first
  (Armies > Saved armies). When it is ticked, the armies without a formation are closed (they stay in their saved
  files) and new empty ones take their place if fewer than two players are left.

### Program settings

* **Language.** The drop-down lists every language file in the `lang` folder; the program switches at once (a few
  texts only change when their screen is opened again or after a restart). English is the language of the code;
  **Español** translates the whole program: every screen and window, the battle panels, the explanations of each
  roll, the event log, the army-list checks and the nation names. Card names, keywords, weapon names and the special
  rule texts are card data and stay as they are.
* **Window.** How the program is shown, changed at once and kept for the next start:
  *Windowed* (a normal window you can move and resize, 1600 x 900 when it comes out of fullscreen), *Windowed,
  maximised*, *Fullscreen windowed (borderless)* (the default: the whole screen without borders, quick to switch to
  other programs) and *Fullscreen (exclusive)* (the program takes the screen over).
* **Hide the Battle and Test range sections.** For using the program only for cards, rules and army building: the
  two sections leave the start menu and the bar on top, and Armies has no *Start battle* button. Untick it to bring
  them back; a battle already started is kept.
* **Start menu title.** *Choose picture...* shows a picture (PNG, JPG or WEBP) on the start menu instead of the name
  "TY helper"; *Remove picture* brings the name back. The picture is stored as `user://title_image.png`.

### Program folders

Every folder where the program keeps its files, with its full path and **Open folder** (shows it in the file
explorer; a folder that does not exist yet is made first): the program itself, unit data (one folder per nation),
saved armies, battle statistics, card pictures, model icons, flags and emblems, and settings and logs (`settings.cfg`, the title
picture, `logs/godot.log`). Run from the Godot editor most of these are inside the project; an exported program keeps
them in its user folder. The same list is in Import, export and print > Folders.

### Language files

One file per language, `lang/<code>.json`:

```json
{"code": "es", "name": "Español", "strings": {"Cards": "Cartas", "Program settings": "Ajustes del programa"}}
```

The keys are the English texts exactly as the program shows them; a text that is not in the file stays English.
`lang/en.json` lists every text and is the template for a new language: copy it to `<code>.json`, set `code` and
`name` and translate the texts. After changing texts in the code, refresh it and see what each language still lacks:

```bash
python tools/lang_strings.py
```

`--missing es` lists the Spanish texts still to translate (only examples like "228th Guards" and distance units
are left). Texts with numbers in them ("from %d pts", "%d card(s)") are keys too: the code passes them through
`Lang.t()` before filling in the numbers, so a translation must keep the same `%d` / `%s` in the same order. In an
exported program, extra language files can be put in `user://lang`.

## Saving and loading armies

Every army can be saved as its own file, `NAME_NATION_army.json` (for example `Red Guard_Soviet_army.json`), in the
`saved_army` folder of the project (`user://saved_army` in an exported program). Characters a file name cannot hold
(and `_`, which separates the parts) become `-`. The file holds the name, nation, points limit, the formation (if the
army has one) and every unit with its size, upgrades and formation slot; it also lists each card's name, size and
points so it can be read.

* On the armies overview, **Save army** under each army saves it; the text beside it says *Saved as ...*,
  *Changed since it was saved* or *Not saved yet*. Saving first asks for the army's name and description (filled in
  with the current ones; what you type becomes the army's). Saving a renamed army replaces its old file.
* **No two armies share a name** (any case, any nation; "Red/Guard" and "red-guard" count as the same): a name used by
  a saved army or another player's army is refused when saving or exporting, with a **Use "Name (2)"** button that
  fills in a free one. The Players page refuses two players with one name, and the army editor shows a used name in
  red. Importing a file whose name is used asks for another name (or offers to replace the saved army when it is the
  same file, same name and nation); importing a zip offers new names for all of them or replacing the same-named
  saved armies (the rest are still renamed). Two armies with one name inside a zip get "(2)" ... *Save all* leaves out
  armies whose name is used elsewhere.
* **Saved armies...** (overview and the Players page) opens the list of saved armies: name, nation, formation,
  points, units and when it was saved. **Load** puts one into a player (or *as a new player*); loading over an army
  with unsaved changes asks first. **Delete** removes the file. **Save all** saves every player's army.
  **Open folder** shows the folder (*Import, export and print > Armies > Import army file...* copies a saved army
  file from anywhere into it).
* Every saved army has a **description** box under it. What you type is written into its file (`"description"`)
  a moment after you stop typing; it does not count as a change to the army, and a player's army loaded from that
  file keeps it when saved again.
* **Import, export and print > Armies > Export saved armies...** saves every saved army in one `.zip` file chosen in a
  file explorer; **Import saved armies...** next to it reads such a file, says how many armies it holds and which saved armies with the same name and
  nation it would replace, and copies them into the folder after you agree.
* Cards or formations that are no longer in the data are left out when loading, and the page says which.

## Model list

**Import, export and print > Armies > Model list...** (for the army chosen in its drop-down) opens a window with every model of the army and how many of each
(for example `6x M1A1 Abrams`, transports included), the total, and below it each unit with its models and ticked
upgrades. Models that "Add ..." upgrades bring (an extra Dragon team, a team with its BTR-D) are counted; upgrades
that only change weapons are not. **Copy to clipboard** copies the text, **Save as .txt...** saves it as a text file.

## Printing cards

**Import, export and print > Print > Print cards...** opens the print window: **Cards of** picks one of the players' armies or every card of a nation, and every card has a
tick box (*Tick all* / *Untick all*) so cards can be left out. *Save PDF...* saves the ticked cards as an A4 PDF,
chosen in a file explorer. Each card is 11 x 8 cm and looks like the card window (double-click a card): a
**front** (the name between two emblems, the unit type, the picture in its box, Courage / Skill, Is Hit On and the
save or armour, movement and weapons) and a **back** (sizes with their points, upgrades and the special rules with
their text), both on the nation's flag.

* **Double-sided printing** (on by default): pages are A4 landscape with 4 cards; a page of fronts is followed by a
  page of their backs. Set the printer to double-sided and pick in **The printer turns the sheet over its** the edge
  the printer uses (*short edge* is usual for landscape pages); if the backs come out swapped, use the other one.
  Off: front and back are side by side (2 cards a page) to cut out and fold.
* **Check front / back alignment...** (double-sided) shows the first page of fronts with its backs laid over it at
  half strength, as seen when holding the sheet against the light, plus an enlarged card corner. If your printer
  prints the backs a little off, move them with the **left / right** and **up / down** sliders (0.1 mm steps) the
  same amount the other way. The shift is saved and used for every double-sided print; it starts at 1 mm to the
  right (a printer that put the backs 1 mm to the left). If the backs come out worse, move the slider the other way.
* **One card for every unit** (armies): a card taken twice is printed twice (off: once). Transports with their own
  card are listed too.
* **Review cards one by one...** shows every ticked card as it will be printed, with *< Previous* / *Next >*. For
  each card, sliders set the **picture size** and move it **left / right** and **up / down** inside its box (it
  is cut where it leaves the box). The settings are kept for that card (in
  `assets/emblems/emblem_choices.json`) and used every time it is printed; *Reset the picture* goes back to the
  default. *Show the back* shows the other side, and *Print this card* leaves a card out.
* **Also save every page as an A4 PNG picture**: next to the PDF, `<name> page 1.png` ... (254 dpi), in case the PDF
  does not print well. Print the pictures at actual size too.
* Print at actual size (100%), not "fit to page". Every card has a thin grey line to cut along. The cards are 5 mm
  apart and each card's flag runs 2.5 mm past its cut line, so the flags meet between the cards and a cut a little
  off the line shows flag instead of white paper.

**Flags and emblems...** (Unit library, and in the print window) gives each nation a flag for the card background
and any number of emblems (for example the US army star and the navy emblem). The default emblem is printed beside
every card name; the card window's *Emblem when printed* picks another one for that card. They are kept in
`assets/flags/<nation>.png` and `assets/emblems/<nation>/<name>.png` (`user://assets` in an exported program).
Pictures may be PNG, JPG, WEBP or **SVG** (drawn sharp at 1200 pixels). Files can also be put straight into
`assets/emblems/` or `assets/flags/` by hand, named after the nation, its shown name or its file prefix (for
example `Soviet.svg`, `Israel.svg`, `us.png`; capitals, spaces, `-` and `_` do not matter); they are found
without using the window. The default emblem of a nation also appears in the program: on the nation cards of the
Unit library (nation cards), the army blocks of the Armies overview, the player bars in battle, the card window,
the card tiles and the nation drop-downs.
A nation without a flag gets a plain background in its colour. The rule texts come from the Special Rules PDF; a
`"short"` text for a rule in `data/rules/extra_rules.json` is printed instead.

## 3D printing the tokens

**Import, export and print > Print > 3D print tokens...** makes the game's tokens as files for a two-colour 3D print: Ranged In,
Foxholes, Bailed Out, Pinned Down, Bogged Down, Gone to Ground, Minefield, Anti-aircraft, an HQ token, a
triangular Leader token and an arrow-shaped Move token (30 x 16 mm, 6 copies by default). Their shapes and texts follow the Team Yankee token sheet (round tokens 24 mm across).

The pictures in the window show the tokens **as they will be printed**. They are made from the same shapes as the
files, with the window's *Size* and the Leader's emblem. All tokens are drawn at the same scale, so their sizes
compare as on the table, and each one's size in mm is written under it. They use the colours set in *Filament
colours* (also listed in the how-to text). By default the tokens are **white text on a red background**; *Background*
switches to blue, or pick any colour for filament 1 (or the text's filament 2) with the colour boxes. The detail is drawn the way Bambu Studio's default walls print it with a
0.4 mm nozzle: parts narrower than 0.1 mm are left out, and parts narrower than 0.34 mm come out 0.34 mm wide. Click
a picture to see it large. *Mark what the nozzle changes* then shows those places in light blue; on most tokens
they are only sharp tips and corners.

The **Leader** token shows a star, or a nation's emblem (the *Emblem* drop-down on its card lists every nation that
has one, see *Flags and emblems...*). The emblem is reduced to at most 4 colours, and each colour goes on a
filament, at most 4 filaments in all. By default white parts are left in the background colour (filament 1), a red
close to the text colour shares filament 2, and the other colours get filaments 3 and 4. The drop-down beside each
colour changes that, and the picture shows the result. Parts of the emblem thinner than 0.4 mm are given to the
colour around them. The how-to text lists the colours of filaments 3 and 4. The window shows each token as it
will be printed; tick the ones you want and set the copies (the sheet's numbers are filled in). *Save files...* asks
where to save and for a file name (default `TY tokens`; below, `NAME` = the name you typed) and writes:

- `NAME.3mf`: every copy on one 256 x 256 mm plate. Each copy is one object of two parts, the **background on
  filament 1** and the **text and pictures on filament 2**. Open it in Bambu Studio, pick the two filament colours
  and slice. If the project shows only one filament, add a second one: the marks are already set to filament 2.
- `NAME STL/`: one STL file per filament and token (`... - background.stl`, `... - marks.stl`, and for a Leader
  with an emblem `... - filament 3.stl` / `... - filament 4.stl`) for other slicers. Load a token's files at once
  and answer Yes to "a single object with multiple parts".
- `NAME - how to print.txt`.

The second colour is set into the face, so the face is flat. Defaults: 0.6 mm thick, second colour in the top 0.4 mm
(two 0.2 mm layers over one background layer). *Size*, *Thickness* and *Second colour depth* can be changed.
*Coloured face on the plate (mirrored)* prints the face against the build plate, which gives a smooth face and
sharp letters; the drawing is then mirrored so it reads right when the token is turned over.

Everything is sized for a **0.4 mm nozzle**: letters, gaps and holes are at least about 0.4 mm wide, apart from
sharp tips and corners. The letters use DejaVu Sans Condensed Bold (`assets/fonts/`, licence next to it), because
heavier fonts such as Impact close up the inside of the O and the slit of the H at this size. To fit readable
letters, Bogged Down has its text on two lines and Gone to Ground is a little wider than on the sheet. The files
were checked with Bambu Studio's command line: every part is read with no repairs, and the marks are on filament 2.

## 3D printing the models

The card window's **Export 3D print...** saves a `.zip` named after the unit with a `.3mf` (every part its own object,
side by side on the plate, in mm at 1:100) and, for infantry, an `.obj` per soldier.

- **Your STL files come first.** Put them in `STL for Team Yankee` next to the program's folder (one folder per
  nation) and describe them in `tools/build_stl_library.py`, then run `python tools/build_stl_library.py`: it writes
  `stl_library.json` into that folder. When a card's vehicles have STL files, a window asks which **model** to use
  (when there are several) and which **parts**: hull, turret, gun and any extras (cupolas, machine guns ...). Untick
  a vehicle to leave it out. The choice is remembered for next time.
- Without STL files the card's own **WARNO** model is used, as two objects: the hull and the turret with its gun.
- Models taken from **War Thunder** are never exported; the window says so.

## Formations

On the first Armies page (*Main army of each player*) every army has a **Uses a formation** tick box. Tick it and a
drop-down appears beside it with the formations of that row's main army; pick one and press *Create armies*. The HQ
and every compulsory unit are put in at once (first size, no upgrades); where a compulsory slot offers several cards
(OR), the first one is preselected - click another card of the slot on the formation screen to swap. The same happens
when a formation screen or the Formations preview opens and a compulsory slot is still empty. Unticking removes the
formation and its units; picking another formation replaces it.

On the overview, an army with a formation has a **FORMATION** section under its block (name, points, what is still
missing) with **Edit formation**, which opens the formation screen, laid out like the FowList force diagram:

* **Top bar** - the **Formation** drop-down changes the formation (the old one's units are removed).
* **Headquarters and compulsory units** (top) - always in the formation, shown as cards. Click one to set its **size
  and upgrades**. Where a compulsory slot offers several cards, click another card to swap.
* **Additional units** (bottom) - one column per slot; the cards of a column are OR choices with a red **OR** between
  them. Click a card to take it: it gets a **gold outline**, and the other cards of its column, the cards of slots that
  are exclusive with it and cards exclusive with any unit in the army are **greyed out** (the tooltip says why).
  Click a chosen card again to change its size and upgrades, or **Remove from formation**.

Units outside the formation (support units) are still added in the army editor (click the army's block). There too,
cards the army cannot take are greyed out: units exclusive with one already in the army, units at their limit,
formation-only cards and, with a formation, HQ cards.

Every formation follows the Anatomy of a Formation:

* **HQ Unit** - every formation is led by its Headquarters unit, which commands the platoons of that formation.
* **Compulsory Units** (black tag) - must be filled to field the formation.
* **Optional Units** (grey tag) - extra combat or support platoons that scale it up.
* **Formation Command** - the commander only gives leadership bonuses to units of their own formation (not programmed
  in the battle rules yet; every battle unit already knows its formation).

With a formation, HQ cards and *formation-only* cards can only be taken inside the formation. Without one, HQ cards
are ordinary units (unless Settings hides them) and formation-only cards cannot be taken. *Start battle* refuses an
army whose list breaks these rules and says what to fix.

### Looking at, trying and changing formations (Unit library > Formations)

The **Formations** tab of the **Unit library** opens on **one card per nation**: its colour, how many formations it has
(and how many are still blank), its divisions and how many cards it has. New nations are added in
**Import, export and print**.

Click a nation to see **one card per formation**: division, name, HQ card, compulsory and optional slots, and whether
it is *Ready* or something is *To check*. **+ New formation** makes one and opens the editor.

Click a formation to open its **preview**, laid out like an army's formation screen: HQ and compulsory units on top,
additional units below, the OR choices of a slot in one column. Click cards to try out a list and see the points
(*Chosen: N pts*); nothing is saved (**Clear choices** starts again). Of every choice only **one card is shown in
full**, also before anything is chosen; the others are **folded to one line**:
* in a slot with several cards (OR): the chosen card, else the card you picked there last, else the first card that
  can be taken;
* in slots that are "only one of" each other: only one of those slots shows a card - the filled one, else the one you
  picked from last, else the first - and the other slots are folded completely.
Click a folded card to take it instead, double-click it to read the card. The army's own formation screen
(Armies > Edit formation) folds cards the same way.

**Edit formation** opens the formation editor (described below); its *Back* button returns to the preview. Switching
to the *Cards* tab and back keeps the preview or editor open.


In the editor, on the left is the card selector with every card of every nation (the nation filter starts on the
nation picked in the top bar). HQ cards are always shown here, even with *Hide HQ units* on. On the right is the
formation being edited.

Every HQ card leads its own formation, so the program makes a **blank formation for each HQ card** that no formation
uses yet: named after the card without "HQ" (*T-80 Shock Tank Company HQ* -> *T-80 Shock Tank Company*), with that
card as its HQ, no division and no slots. Fill in the division and the slots here. This happens once, the first time
the formations are read; a new HQ card added to the unit data gets its formation the next time the program starts.
Deleting such a formation brings it back blank at the next start.

* **Top bar** - **Nation**, the **Formation** drop-down (shown as *Division - Name*, e.g. *228th Guards - BTR-60
  Motor Rifle Battalion*), **New** (an empty formation of that nation, keeping the division of the one shown),
  **Duplicate** and **Delete** (asks first; armies using it lose their formation).
* **Name** and **Division** - type them; *Pick...* offers the divisions the nation's formations already use. The id
  under them is made once and never changes, so saved armies keep finding the formation.
* **Headquarters** - drag the HQ card onto the box (or click a card on the left, then *+ Selected card*).
* **Slots** - *+ Add slot* adds a column. Drag cards onto it; two or more cards in one slot are the OR choices. Give
  it a group name (type it, or pick a common one with *v*), tick **Compulsory** for a black box (must be filled), leave
  it unticked for an additional unit. `<` `>` move the slot, `X` deletes it, *Remove* under a card takes it out.
  A unit that may be taken three times needs three slots.
* **Only one of (exclusive slots)** - *+ Add group*, then tick the slots of which only one may be filled.

Double-click a card in a slot to see the full card. Red text under the name lists anything to check (no HQ, a slot
without cards, a card id that is not in the unit data). Every change is saved at once to the nation's formation file in
its folder `data/<nation>/` (in an exported program to `user://formations/`, which is then used instead).

## Unit limits and formations in the data

Every unit in `data/<nation>/<nation>_units.json` has three hand-editable fields:

```json
"max_copies": 2,             // times the unit may be taken outside formations (2 for artillery / AA, 1 for the rest)
"exclusive_with": ["TS102"], // ids of units that cannot be in the same army (outside formations)
"formation_only": false      // true = only inside a formation
```

They were added with `python tools/convert_units.py --update-fields` (artillery = a unit with an Artillery or Salvo
weapon; AA = a name with AA / SAM / Anti-Aircraft / Flak / Air Defence, or only Dedicated AA / Guided AA weapons;
aircraft and HQ cards are never counted as either). Converting the cards again keeps the values you edited.

Formations live in `data/<prefix>/<prefix>_formation_data.json`, one file per nation in its folder next to the
unit file (`data/us/us_formation_data.json`, `data/ussr/ussr_formation_data.json` ...). `ussr_formation_data.json` holds a complete
example (the BTR-60 Motor Rifle Battalion of the 228th Guards) and a `_help` list explaining every field: the name,
the optional `division`, the HQ card, the slots (group,
compulsory or optional, the card ids that may fill it) and `exclusive` groups of slots of which only one may be filled.
A unit that can be taken three times is three slots. Card ids that are not in the unit data yet are shown as
"no card" and cannot be chosen (TS128 BRDM-2 Recon in the example). Unit library > Formations writes these files for
you; editing them by hand still works.

## Folder layout

    data/<nation>/   one folder per nation, named by its prefix (us, ussr, britain, wgermany, french ...):
                       <nation>_units.txt             the FowList copy
                       <nation>_units.json            the cards made from it (tools/convert_units.py)
                       <nation>_custom_units.json     the cards you made, copied or changed in Unit library > Cards
                       <nation>_formation_data.json   the formations (made in Unit library > Formations)
                     A nation made in the program has only the files it needs (France: custom cards and formations).
    data/nations.json  the nations added in the program
    lang/            one file per language: en.json (every text, the template) and es.json (Spanish)
    data/rules/      special_rules.json (generated from the Special Rules PDF) and extra_rules.json (your own descriptions)
    saved_army/      NAME_NATION_army.json: the saved armies (Armies > Saved armies)
    tools/     convert_units.py  (python tools/convert_units.py --all) and extract_special_rules.py (the rules PDF -> JSON)
    scripts/data      cards, armies, unit instances (UnitInstance = a unit on the table, with its teams)
    scripts/rules     ty_rules.gd (dice, to-hit modifiers, armour tables), combat.gd (shots, saves, bombardments, assaults)
                      and rules_db.gd (what a special rule does)
    scripts/battle    battle_state.gd (round / turn / step / log)
    scripts/ui        main, theme, card browser / sheet / tiles, the army screens (builder, player block, editor), battle screen and one panel per step
    scripts/tests     smoke_test.gd  (open scenes/smoke_test.tscn and press F6)
    assets/           parchment.jpg, the background of the cards
    card_images/      optional card pictures, one file per card id (TU102.png, TS114a.jpg ...)

## Fetching cards and formations from fowlist.com

`tools/fetch_fowlist.py` reads the cards and formations of every Team Yankee nation on
[fowlist.com](https://fowlist.com/ty/index.php?pd=TY) (ANZAC, American, Belgian, British, Canadian, Cuban,
Czechoslovak, Danish, Dutch, East German, Finnish, French, Iranian, Iraqi, Israeli, Norwegian, Polish, Soviet, Swedish,
Syrian, West German) and writes them into the nation folders:

```bash
python tools/fetch_fowlist.py
```

* `data/<nation>/<nation>_units.txt` and `_units.json` - every card of the nation's books, the transports and the cards
  its options name. The army-list fields you edited (max copies, exclusive with, formation only) are kept.
* `data/<nation>/<nation>_formation_data.json` - the formations: compulsory (black) and optional boxes, their heading
  and their OR choices. A formation you made or filled in yourself is **kept**; blank ones are filled in; new ones are
  added. "Only one of" groups are not shown on the site, so add those yourself in Unit library > Formations.
* Your own cards (`_custom_units.json`) are never touched and still win over the fetched ones.

`--nations Canadian Dutch` fetches only those (names as on the site), `--dry-run` only reports, `--refresh` asks the site
again. Pages are cached in `fowlist_cache/` (with `report.txt` of the last run, and a copy of every file it replaced in
`fowlist_cache/backup/`), so running it again is quick and does not load the site.

### Model icons from fowlist.com

```bash
python tools/fetch_icons.py
```

downloads the silhouette fowlist.com shows next to each card into `model_icons/fowlist/` (one SVG per picture) and
writes `model_icons/fowlist/card_icons.json` (card id -> picture). Cards the site shows without a picture of their
own (transports, second stat cards) borrow the picture of a card of the same nation with a matching name; the few left
over keep the drawn symbol (listed in `fowlist_cache/icons_report.txt`). A picture of your own (`model_icons/TU102.png`
or **Set icon...** in the Battle tab) always wins. It reads the same pages as `fetch_fowlist.py`, so after that tool
has run only the pictures are downloaded. `--nations` and `--refresh` work as above.

The same pictures tell **formations** apart: formation cards (Unit library > Formations), every formation drop-down and the
FORMATION box of the Armies overview show the silhouettes of the formation's HQ and compulsory units, with the
infantry's transport (so a BMP battalion and a BTR-60 battalion look different).

## Importing cards and adding nations

In **Import, export and print > Cards and nations**:

* **Import cards...** makes cards from text copied from FowList's list view, for any nation (also a new one). Pick the
  nation, paste the text (or **Load text file...**), press **Read the cards**: every card found is listed with what
  will happen to it (*new*, *replaces original* - a card of the original files, *Restore original* brings it back -
  or *replaces yours*) and anything the reader was unsure about. Untick what you do not want and press **Import
  ticked cards**. The reading rules are the ones of `tools/convert_units.py` (sizes with `(N points)` or
  `(14/dynamic: 13 points)`, a transport written `(TS126)` after its size line, options paid once / each / per model,
  HQs made of several stat cards ...); `data/ussr/ussr_units.txt` is a complete example. Card ids can start with any 1 to 3
  capital letters, so a new nation can have its own (e.g. FR101).
* **New nation...** adds a nation: the name the cards use, the name shown, the file prefix of its files and the colour
  of its cards. It is kept in `data/nations.json`, its files go in the folder `data/<prefix>/`, and it appears in every nation list (cards, card editor, import,
  Unit library, Armies). The card editor and the import window have the same button.

## Making, changing and copying cards

In **Unit library > Cards**:

* **New card...** (top right) starts an empty card of the nation picked in the filter.
* Double-click a card, then **Edit card...** changes it, or **Copy card...** makes a new card from it. A copy gets a
  free id straight away (TS123 -> **TS123c**, then TS123c2 ...) and you can change it in the *Card id* box. An id
  that is already used is refused, so two cards never share an id. The copy also gets the original's picture.
* A changed card from the original files gets **Restore original** in its window (throws your changes away).
* Every card has **Delete card...**. A window asks first and names the formations, armies and cards that still use
  it; nothing is deleted until you press *Delete*. A card you made is gone for good. A card from the original files is
  only hidden (its id is listed under `"deleted"` in `data/<nation>/<nation>_custom_units.json`, so fetching or
  converting the cards again does not bring it back): **Deleted cards...** under the filters lists the deleted cards
  of the nation in the filter, each with **Restore**.
* *Only my cards* (under the search box) shows just the cards you made or changed.

The card editor has these parts:

* **Card** - id, name, nation, **kind of unit** and card type. *Armored* has armour (tanks, APCs, SP guns), *Ground*
  is infantry and guns (Save, Rally), *Air* is helicopters and planes (aircraft type, movement Auto). Changing the kind
  shows the fields that kind has. Tick **Transport / attachment card** for a transport (BTR-60 Transport, M113 ...): it
  has no sizes or points of its own. **Passengers** is how many teams fit inside; it becomes the *Passengers N* rule.
* **Ratings** (Is hit on, Skill, Courage, Morale, Rally or Remount, Assault, Counterattack, Save, Armour) are the
  "n+" numbers of the card; 0 = the card does not have it. **Movement** in cm, -1 = Auto.
* **Other armour types** (armoured cards) - for a card whose models do not all have the same armour (M1 and IPM1
  Abrams, M3 and M3A2 Bradley): one row per other model, with its name, Front / Side / Top and any extra armour rules
  (ERA ...). The name is the one in a size row ("2x M3A2 Bradley") or the model a *Replace ... with ...* upgrade
  brings ("IPM1 Abrams"). The card window, the tiles and the printed cards show every armour type; in a battle the
  bought models are called by their new name ("TA1 IPM1 Abrams") and use their own armour.
* **Special rules** and the **army list** limits (copies allowed, exclusive with, formation only), comma separated.
* **Weapons** - one row each: range, ROF halted / moving (0 = cannot fire), Salvo, Artillery, AT, FP, rules.
* **Sizes and points** - one box per size: points, dynamic points and its rows of models. A row can be linked to a
  **transport card** in its drop-down; those vehicles come into the battle as the unit's transport. The label is made
  from the rows when left empty.
* **Upgrades** - the text, the points and how they are paid: *once for the unit*, *each one picked*, or *for every
  model*. For every model you can count only models whose name has a word (e.g. *Milan*), use a fixed number (when
  the models come from another option), and charge once per group ("per two aircraft" = 2, "every eight teams" = 8).

**Linking transports.** On a unit's card, *Transport* > **Link transport card** picks a transport and **Add to every
size** puts that many vehicles into every size (adjust each size afterwards). On a transport card, *Units that ride in
this transport* lists who uses it, and **Link to unit** gives it to another unit (one vehicle per size; set the right
number in that unit's card).

Your cards are saved in `data/<nation>/<nation>_custom_units.json` (in an exported program `user://custom_units`). They are
read after the original card files and replace a card with the same id, so running `tools/convert_units.py` again
never loses them.

## Card pictures

Every card can have one picture (a photo of the model, artwork, anything). Three ways to give a card its picture:

1. Double-click the card in Unit library > Cards -> **Attach picture...** (a normal file dialog opens).
2. Double-click the card, then **drag an image file onto the game window**.
3. Copy a file named after the card id into `card_images/`, for example `TU102.png`, `TS114a.jpg` or `TU105.webp`.
   The id is printed on every card. Then press **Reload pictures** (Unit library > Cards, under the filters) so the program
   reads the folder again; that button also picks up pictures you changed or removed there.

Where pictures are stored:

* Running from the Godot editor: `card_images/<id>.png` inside the project (so they stay in your project and in git).
* In an exported game: the `user://card_images` folder (on Windows `%APPDATA%\Godot\app_userdata\<project name>\card_images`).
* Lookup order is `user://card_images` first, then the project's `card_images/`.

Large pictures are shrunk to 1024 px and saved as PNG; the cards in the grid use a smaller copy so hundreds of pictures
stay light. *Remove picture* deletes the file again. A picture shows on the card in the grid, in the card window and
in every other large card pop-up (also the ones opened from the Battle tab).

## Building armies

1. **Main army of each player**: name, nation (the "main army") and an optional points limit for every player. The
   **+** and **-** buttons under the list add a player to the list or remove the last one (2 to 8 players). The list
   starts with two armies: Player 1 American, Player 2 Soviet.
2. **Overview**: one block per player with the main army, number of units, points (and what is left of the limit),
   models and the split between Armored / Ground / Air. Click a block to build that army. *Start battle* is here too
   (with more than two players it asks who fights and in which team, see "Teams" below).
3. **Army editor**: the card selector (same grid and filters as Unit library > Cards, starting on the main army's nation)
   on the left and the army as small cards on the right.
   * Drag a card from the selector onto the army list to add one copy (the whole card follows the mouse; it is added
     with its first size and no upgrades).
   * **Double-click** a card, in the selector or in the army list, to open the full card. There you click the **size**,
     **tick the upgrades** you want (each check box shows its points) and set the **number of copies**. Options are
     paid in one of three ways, shown after their text:
     * **+1 pt** - once for the unit ("Add AT-11 Sniper missile for +1 point", "Fit up to three tanks ... +1 point").
     * **+1 pt each** - for each one you pick: a box asks how many ("Replace any or all ... +1 point each",
       "Add up to two ... +1 point each"; the most is the "up to" number or one per model).
     * **+1 pt per model** - for every model it covers in the size you chose, counted for you ("... to all T-80
       tanks for +1 point per tank": 10 tanks = 10 points; "Milan 2 ... per team": the Milan teams of that size;
       "+3 points per two aircraft"; "one Mi-8 for every eight infantry teams": 15 teams = 2).
     The price line adds it all up. The price line adds it all up. From the selector the button is *Add to army*; from the
     army list it is *Apply changes* (it replaces that card). There are no picture buttons here (they are only in the
     Unit library > Cards). The army total, the player block, the card footer and the points lost in battle all include the upgrades.
     The same unit with different upgrades is a different card.
   * Drag a card from the army list back onto the card selector to take one copy out.
   * A unit bought several times is one card with **xN** in a black circle at its top right.
   * **Remove selected** is a mode: click cards to mark copies (a red circle at the top left shows how many; click
     again for one more, right-click for one less), then press **Accept** (it appears to the left of the button).
     Pressing the button again cancels the mode. **Clear army** empties the list (and removes the formations).
   * Points limit and name can be changed at the top.
   * With Settings > *Limit unit quantities* a card that may not be taken again is refused with the reason, and the
     copies box of the card window stops at what is still allowed. What still has to be fixed is listed in the pane.
   * With a formation, this list holds the support units; the formation itself is edited on the formation screen
     (see "Formations" above). **Clear army** then only clears the support units.

The whole interface uses the look of the card sheet: parchment pages, dark ink text, brown buttons and tabs, nation-coloured
title bars (the theme is built in `scripts/ui/app_theme.gd`).

## Teams (2 to 4 players in a battle)

With two players *Start battle* starts a normal 1v1. With more players a window asks, for every player, **Not playing**
or **Team A / B / C / D**. Players with the same team fight together, so 2v2, 3v1, 2v1, 1v1v1, 2v1v1 and everyone
against everyone are all possible (any split of 2 to 4 players into at least two teams).

A turn belongs to a **team**: all its players play each step together (their units are listed together in the step
panels, prefixed with the player's name), and every other team is the enemy that can be targeted. Teams play in the
order A, B, C, D; a round ends when every team has had its turn. The Battle tab shows the turn order with the team
playing now highlighted, and one block per team with each player's points, points lost and the state of every unit.
Under the turn order the Battle tab has three tabs: **Armies** (the team blocks and every unit), **Current step** (the
panel of the step being played, shown first) and **Event log** (every roll and every special rule applied, with
*Clear log*). Turning Admin mode on opens the Armies tab, where its changes are made.

**Steps with nothing to do are skipped.** The button at the top goes past a step the team playing has no unit for, and
says so on the button ("skips Artillery Step: nothing to do") and in the event log: the Starting Step when nothing is
Pinned Down, Bailed Out or a Strike Aircraft; the Shooting Step when no model that is OK and not carried has a weapon
that shoots; the Artillery Step when none has an Artillery or Salvo weapon; the Assault Step when only aircraft and
Unarmoured tanks are left; and every step but Movement when no enemy is left. Only what the army has counts, not what
it did this turn: a battery that moved still gets its Artillery Step, which says why it cannot bombard. The Movement
Step is never skipped, and the Test range still starts at the step you chose.

**Alternating unit activations** (Settings > Game options, used by battles started afterwards). Instead of whole turns,
the players take turns choosing one unit (card): the panel on the right lists the units of the player choosing, and
the unit chosen plays all its steps - Starting, Movement, Shooting, Artillery, Assault - together with the transports
that came with it. Then **End activation** passes to the next player, who chooses one of theirs. HQ units act after
every other unit of their army (greyed until then, with the reason). A player whose units have all acted is passed
over; the round ends, and the next one is counted, when every unit on the table has acted. The strip at the top shows
how many units of each player have acted, and units that have acted say "acted" on the left. With teams, the first
player of each team chooses, then the second of each team, and so on.

## Models, their codes, icons and weapons

In the Battle tab every unit is split into its **models** (each vehicle, aircraft, gun or infantry team), also when
several models are the same kind. The models are shown as a grid of small tiles: **icon, code and name**
(for example an icon, `IA3`, "M16 rifle team"). The code is:

    I A 3      I = type of unit:  I infantry, T tanks, A artillery, C carriers / transports,
                                  H helicopters, P planes
               A = which unit of that type (A, B, C ... per player)
               3 = the third model of that unit

With more than two players the player number comes first (`2IA3`). Transports that have their own card (for example
the BMP-1s of a Soviet company) are a unit of their own (`C...`), listed right after the unit they came with. Tiles
and names use the colour of the player's army card.

**Icons** are configurable. Click a unit's name in the Battle tab -> **Set icon...** to choose a picture for the models
of that card (**Remove icon** undoes it), or put pictures in the `model_icons` folder named after a card id
(`TU102.png`, `.svg` works too) or a type letter (`I.png`, `T.png`, `A.png`, `C.png`, `H.png`, `P.png`). Cards without
a picture of their own use the fowlist.com silhouette from `model_icons/fowlist/` (see *Model icons from fowlist.com*).
Models without any picture show a drawn symbol for their type.

**Which weapons a model fires.** A card lists every weapon of the unit, but each model only fires its own. The program
guesses this from the names; to specify it yourself use **Weapons per model...** (Unit library > Cards -> double-click a card, or
Battle tab -> click a unit's name). Tick, for every kind of model, the weapons it can fire. It is saved in
`data/model_weapons.json` (`user://model_weapons.json` in an exported game) as
`{ "card id": { "kind of model": ["weapon name", ...] } }` and can also be edited by hand.

## Round 0 and transports

A battle starts with **round 0**, which only sets up who is carried. Every player has two sets, the **infantry** and
the **carriers**. Drag an infantry model onto a carrier: on the **top** box to ride on the outside (up to 3, ground
vehicles only), on the **bottom** box to ride inside (as many as "Passengers N" on the vehicle's card). Drag it back
to the infantry box to leave it on foot. Then press *Start round 1*.

## Movement, model by model

The Movement step lists every model of every unit. For each model press **how it moved**: *Stationary*, *Tactical*,
*Terrain Dash*, *Cross-Country Dash* or *Road Dash* (the chosen one is filled in its colour; kinds the card cannot do
are grey). There are no distances: Tactical counts as a move of up to 25cm, so every weapon may still shoot (Moving
ROF). Only models that move more than 25cm at Tactical and carry a Stabiliser or Advanced Stabiliser weapon
themselves get one more button, **Tactical over 25cm** (teal; their Tactical button then reads *Tactical up to
25cm*; not on aircraft; on the *All models* row only when every model of the unit has it): the model moved its
full Tactical distance, so only its stabilised weapons can shoot (Stabiliser +1 to hit) and it cannot Assault. Cross tests are rolled per model. *All models* sets the same kind of move for the whole unit; Movement Orders
stay per unit. The unit as a whole counts as having moved as much as its fastest model; a shot uses the movement of
the models that fire.

The **Where** column of an infantry model: *On foot*, *In a building*, *Inside <vehicle>* or *On top of <vehicle>*.
A unit can move and mount, or ride with its carrier, dismount and then move on its own. As in the rulebook, a model
**cannot Mount and Dismount in the same turn** and it **dismounts before its Transport moves**. Inside: as many as
"Passengers N" on the card; on top: up to three, on Armoured Tank Teams only. Carried models cannot shoot, assault or
be shot at. Riders on top are hit every time their tank is hit; when a transport is destroyed each passenger rolls an
Infantry Save and the survivors get out Pinned Down (in an aircraft they are destroyed with it). Infantry in a
building or in Foxholes is in Bulletproof Cover automatically.

## Shooting, model against model

The step fits on one screen: your models and the weapon on the left; on the right the targets, the ticks for the whole
volley, the explanation and FIRE. Enemy models are not shown all the time: **Choose targets...** opens a window with
them (with several enemy players you first pick the army, then its models). *How it works* shows the step's help;
every unit name has a **Card** button that shows the unit's card (also in the Armies tab and the other steps).

There are no modes to choose first: a click on one of your models chooses it to shoot, a click on an enemy model (in the
target window) aims a shot at it, and a second click drops it. A click on a **unit's name** takes all of its models (your unit: every
model of one kind that can shoot; an enemy unit: one shot at each model while shots are left); clicking the name again
drops them. A model that cannot be chosen is refused at once and the reason is shown **in red** under the buttons
(already fired, Dashed, Bogged Down, Pinned Down and moved, another kind than the chosen ones, a target the weapon cannot
shoot at, no shots left, ...). When the volley as set up cannot be fired (out of range, moved too far for an
unstabilised weapon, ...) the red line says why and FIRE stays grey. *Start again* forgets everything, *Clear targets*
only the targets.

1. Click the models that fire (gold frame). The models must be of the same kind (for example all M1A1 Abrams) but may
   come from any of your units.
2. Press **Choose targets...** and click the enemy models that are shot at (red frame), from any enemy units; press
   *Done* when finished. Every click aims one shot; a chosen model shows **- xN +** (in the window and on its target row)
   to aim more or fewer shots at it. The shots can never be more than the combined ROF of the
   shooters (models x ROF), and each model takes the hits of the shots aimed at it.
3. Pick the weapon (only the weapons all those models have) and tick what counts for the whole volley (Out of Command,
   Smoke, Night, Fire Smoke instead).
4. **Range and situation of each target**: every chosen enemy model gets a row with two tick boxes, **In range**
   (ticked at first; unticked = it cannot be shot at) and **Over 40cm** (+1 to hit, +1 armour unless HEAT;
   next to them the weapon's reach, in red when the ticks cannot be right, e.g. more than 40cm for a 40cm weapon), the
   armour it is hit on (armoured targets), Concealed, Gone to Ground and Bulletproof Cover (infantry; ticked and greyed in
   a building or Foxholes). A new target starts with the situation of a model of its unit already chosen, else the last
   Over 40cm tick. *Copy to all* copies one
   row to every other target. Models of one unit in different situations are rolled as separate parts of the volley.
5. Read the explanation: how many dice and why, what each die needs and why (one line per shooting unit and group of
   target models at one distance and situation), what the target rolls for every hit and who takes the hits.
   Under it, **6. Chances** estimates before any die is rolled, per target unit: the chance to destroy every chosen
   model (or *the whole unit* when all its models are targeted), for tanks also the chance to destroy or Bail Out every
   one, how many are destroyed on average, the chance it is Pinned Down, and the chance for each model, each coloured:
   **green** above 66%, **yellow** from 33% to 66%, **red** below 33%. It is an
   estimate: each model's own dice are worked out exactly, but passengers on top and the "best dice to the hardest
   numbers" rule are left out.
   When the volley has different to-hit numbers (for example 3+ against one unit and 5+ against another), all dice are
   rolled together and the **highest results go to the hardest numbers first**. A roll passes when it is equal to or
   higher than the number: a 3+ is passed by a 3, 4, 5 or 6. Then **FIRE!**: the to-hit dice tumble and turn green (hit) or red (miss), followed by rows for the saves or armour saves and the Firepower tests; saves and
   results are written to the event log. Each model can fire each of its weapons once per turn.

Hovering a model shows its to-hit number (Is Hit On), its front / side / top armour (or its Save), its state and its
weapons.

## The rules the program follows

The core rules follow the rulebook text you supplied (`Rules_clean.txt`, pages 28-56): Starting Step, movement and
Movement Orders, transports, shooting, saves, Pinned Down, Smoke and Artillery. Special rules come from the Special
Rules PDF. Whenever a special rule changes a number or allows something, **its name is written** in the explanation
before the roll and in the event log ("special rule Thermal Imaging", "special rule Brutal", ...).

What is applied:

* **Movement**: Tactical and the three Dash speeds per model, Cross Checks (a fail = **Bogged Down** until the model's
  next turn: no moving, shooting or assaulting), the orders Blitz Move, Follow Me, Cross Here (Cross number -1, no
  shooting or assaulting), Dig In (Foxholes = Bulletproof Cover until the unit moves, Moving ROF, no bombardment) and
  Shoot and Scoot (button in the Assault step).
* **Which weapons fire**: an Infantry model fires one of its weapons per turn; a Tank or Aircraft model fires all its
  MGs or one other weapon; a Bombardment is fired instead of the other weapons.
* **To hit**: Is Hit On, +1 over 40cm, +1 Concealed (+2 Concealed and Gone to Ground), +1 Out of Command, +1 Smoke,
  +1 Night, 7+ and 8+ needing a 6 and a second roll, ROF 1 against Aircraft for weapons that are not Dedicated AA.
* **Two armour types on one card**: each model saves with its own armour (IPM1 Abrams bought with the upgrade, a
  Challenger 2 (CAM) in a Challenger 2 troop); the shooting explanation lists both when the targets differ.
* **Saves**: Armour Save (die + armour, +1 over 40cm) against Anti-tank, then Firepower; Bailed Out and the Remount
  roll when Bailed Out again; Infantry Save with Firepower against Bulletproof Cover; Unarmoured and Aircraft Saves.
* **Pinned Down**: 5 hits in one Shooting Step (8 for units of 12 or more); Pinned Down Infantry and Unarmoured units
  shoot with Moving ROF and cannot shoot at all if they moved. **Firing Smoke** with weapons that have the Smoke rule.
* **Artillery**: who may bombard (not after Moving unless Aircraft, not while Pinned Down unless Armoured), the
  Spotting Team (one bombardment per turn, did not move or shoot; the worse Skill is used; Observer -1), three
  attempts to Range In, to hit = Is Hit On + number of weapons firing + 2nd / 3rd attempt (+1 / +2) + Gone to Ground,
  no Line of Sight from the spotter, Smoke, Night (+1 each), never better than 2+, Top armour, automatic Pin Down,
  Repeat Bombardments and Smoke Bombardments.

**One number is a reconstruction.** The scan lost most of the "Number of Weapons Firing" table; only "5 or 6", "7 or
more" and the worked example (five or six guns = -1) survive. The program uses 1-2 weapons +1, 3-4 none, 5-6 -1, 7 or
more -2. If your rulebook says otherwise, change `WEAPONS_FIRING_TABLE` at the top of `scripts/rules/ty_rules.gd`.

Not automated (do these by hand): Line of Sight, Concealment and ranges are what you tick or set; Commanders and Unit
Leaders, Out of Command movement, Mistaken Target, Formation Morale, Ambushes, Reserves, landing Transport Aircraft,
and the special ammunition Bomblets, Minelets and Laser-Guided Projectiles. The assault rules were not in the
document, so the Assault step still follows the Quick Reference.

## The Test range

The **Test range** tab lets you try any situation without building armies. It has two test units, A (yours) and B
(the enemy). It opens on **Test range: choose what to test**, with two tabs:

* **Combat scenarios**: tanks against tanks, infantry against infantry, tanks against infantry, infantry against tanks,
  ground to air (against helicopters / against strike aircraft), air to ground (helicopters / strike aircraft), air to
  air (helicopters), artillery against infantry / tanks, assaults (infantry against infantry, tanks against
  infantry), movement and Cross Checks. Click one, then choose before anything is shown: which unit each side uses (the
  presets that fit the scenario, or *Real card (type its id)*), how many models, how each moved and how far, Pinned
  Down / Foxholes / building, the step to start at and who plays. **Show the units >** opens both units in full (step
  1-3 below) where everything can still be changed; **Start the test** goes straight to the round manager.
* **Special rules**: every special rule, with a filter. The rules the program applies (HEAT, Brutal, Guided, Guided AA,
  Dedicated AA, Anti-helicopter, Radar, Laser Rangefinder, NLOS, Accurate, Stabiliser, Advanced Stabiliser, Slow
  Firing, Overworked, Pinned ROF 1, Heavy Weapon, Overhead Fire, One Shot, Tandem Warhead, Thermal Imaging, Scout,
  Hunter-Killer, Observer, MLRS, Chobham / ERA / BDD / Bazooka Skirts / Appliqué / Slat armour, Smoke, Smoke
  Bombardment, Jump Jet, Passengers) each have a ready-made test: two units set up so the rule matters, shown with
  the rule's description and what to look at. **Roll it 300 times with and without the rule** fires the same shot (or
  bombardment, or Range In) 300 times each way with random dice and shows the to-hit number, ROF, special rules
  applied, and the average hits, models destroyed and Bailed Out - or why the shot is not allowed at all. **Open the
  test with / without the rule >** puts the same units in the form so you can play it by hand. Rules in grey only have
  a description: the program does not apply them yet; opening one puts it on unit A for a test by hand.
* **Free test: fill in both units yourself >** (top right) goes straight to the form.

The form with the two units:

1. Fill in each unit: choose a **preset** (infantry platoon, anti-tank / anti-aircraft missile team, main battle tank,
   IFV with Passengers, artillery battery, rocket launcher battery, AA gun, truck, attack helicopter, strike aircraft)
   or type a **card id** and press *Copy card*, then change anything:
   type, number of models, Is Hit On, Save, armour, Skill, Courage, Rally / Remount, Assault, Counterattack, Cross,
   the four movement distances, the unit's special rules, and up to three weapons (range, minimum range, ROF halted /
   moving, Anti-tank, Firepower, direct fire / Artillery / Salvo, weapon rules). Special rules are typed as on the
   cards, separated by commas.
2. Set the **situation** of each unit: how it moved and how far, Pinned Down, in Foxholes, in a building, already
   shot, and how many models are Bailed Out or Bogged Down.
3. Choose the step to start at (round 0, Starting, Movement, Shooting, Artillery or Assault) and who plays, and press
   **Start the test**.

The normal round manager opens on the two units. Each panel explains its numbers before you roll and the event log
shows every roll and every special rule applied. *Test settings* returns to the form so you can change one thing and
start again; *< Choose another test* goes back to the scenarios and rules. Things to try: move a tank more than 25cm and shoot with and without Stabiliser; shoot through Smoke
with and without Thermal Imaging; Pin Down the infantry and let it shoot; put B in Foxholes or a building and compare
the saves; bombard with 2, 4 and 6 guns; fire HEAT at a tank with Chobham Armour or ERA.

## Artillery and assaults, model against model

**Artillery** works like shooting, also without buttons to press first. Click the models that fire (same kind, same
unit, with an Artillery or Salvo weapon; the unit's name takes all of them), pick the weapon, set the **Distance to the
Aiming Point** (checked against the weapon's range and minimum range: out of range is shown in red and FIRE stays grey)
and **Range In**, then press **Choose models under the Template...** and click every enemy model under it in that window
(army first when there are several enemy players; they may belong to several units; an enemy unit's name takes all of
its models). Each unit under the Template gets a row with **Gone to Ground** (+1 to hit) and
**Bulletproof Cover**. Wrong clicks are refused with the reason in red. The explanation shows the number of weapons
firing and its to-hit modifier, the score to hit each unit and what every hit does, then **4. Chances** (as in the
Shooting step; before Ranging In it includes the chance of Ranging In on each attempt with its penalty, and every
hit Infantry or Unarmoured unit counts as Pinned Down). **FIRE** rolls one die per model
under the Template. Smoke Bombardments need no targets.

**Assaults.** Press **1. Assaulting models** and click the models that charge (one unit), then **2. Defending models**
and click the enemy models in contact or within 20cm (one unit). Then: **3. Charge**, **4. Defensive Fire** (tick the
weapons; every chosen defender that has the weapon fires it at the assaulting models), **5. Roll** (one die per
assaulting model that is still OK, hits go on the defending models), **6. Is it over?** If the defenders pass their
Counterattack test the roles swap (the frames swap colour) and you repeat 5 and 6.

## Admin mode (fixing the battle by hand)

The **Admin** button in the battle's top bar turns admin mode on (the button reads *Admin: ON* and the heading says
ADMIN MODE); press it again to turn it off. While it is on:

- under every unit's name: tick boxes **Moved**, **Shot** and **Pinned** (units that can be Pinned Down), and the
  buttons **Kill all** and **Revive all**;
- click a model tile for its own menu: **Kill** (Destroyed), **Bail out**, **Revive** (OK), and the ticks **Moved this
  turn** / **Shot this turn**.

Moved = a Tactical move at the card's full Tactical distance; un-ticking makes the models Halted. Shot = the models have
fired every weapon they carry this turn; un-ticking lets them fire again. Killing a transport lets its passengers out
on foot (alive); a revived passenger whose transport is gone stands on foot. Every change is written to the event log
marked **ADMIN**, and the step panel is redrawn so it no longer offers killed models.

## End of the battle and battle statistics

While a battle is played the program counts, for every unit, the to-hit dice it rolled and the hits it scored, the
enemy models it destroyed or bailed out (passengers that die with their transport count too), the enemy units it
finished off, the weapon that did it and the hits it took. Kills made by hand in Admin mode count as losses but give
no unit the credit.

**How a battle ends.** When only one side has units left the battle ends by itself. Otherwise press **End battle** in
the top bar and say who won: *Decide on points lost* (the side that lost the smallest share of its points wins; equal
shares are a draw), one of the sides, or *Draw*. The Test range never ends a battle or saves statistics.

**The end page** replaces the battle: the result, a table of the sides (units, models and points lost, enemy models
and units destroyed, dice, hits, hit rate), the **awards** - *Best unit* (points of enemy models destroyed, plus a
quarter of the points of those bailed out), *Deadliest unit* (most models destroyed), *Unit hunter* (most units
finished off), *Sharpest shooting* (best hit rate with at least 6 dice), *Toughest unit* (most hits taken and still
fighting) and *Weapon of the battle* - every unit with its numbers, and the units destroyed in order. **< Back to the
battle** shows the battle again (you can play on; the button then reads *End battle again* and ending it again
replaces that battle's saved statistics).

**Saved battles.** Every ended battle is saved as `battle_<date>_<time>.json` in the user folder's `battle_stats`
(Settings > Program folders > Battle statistics). **Settings > Battle statistics** has **Past battles...** (the list
of saved battles, newest first, with the end page of the one you pick, *Delete this battle...* and *Open folder*) and
**Global statistics...** (every saved battle together: battles, draws, rounds, dice and hit rate; per player battles
won / lost / drawn, models and points destroyed and lost; per nation the times played and won; the cards that
destroyed most and were Best unit most often). The end page's **Battle statistics...** opens the same window.

## The card sheet

The selected card (right side of Unit library > Cards) and the large card pop-up use the same layout as the Team Yankee
force-builder page: a nation-coloured title bar; on the left the purchase options with their points badges, then the
upgrades and notes; on the right the unit-type line, the picture, the red Courage / Skill pills with Morale, Rally or
Remount, Assault and Counterattack (not shown for aircraft and helicopters; ground units always show them, as "-" when
they have none), the Is Hit On and Save boxes (or the Front / Side / Top armour box for vehicles), the
movement table and the weapons table with the notes in italics. In a narrow window the options move under the card.
Colours: American is the web page's green; other nations use the colour of their tile (edit `CardTile.nation_color_for`).
Everything sits on the parchment picture `assets/parchment.jpg` (the sheet, the picture frame, and behind the card
grid and the pictures on the tiles); replace that file to change the look. Everything that sits on a rounded frame is
rounded to match (pictures and the parchment get a small rounding shader, tables and boxes keep a margin so their square
cells stay inside the rounded corners): see `UIUtil.round_holder` and `UIUtil.round_texture`.
The two pictures that came with the web page (TU104, TU105) are already in `card_images/`.

## Special rules: click one to read it

Every special rule on a card is a blue link: the unit's rules under its name, and the weapon rules in the *Notes*
column. Click one (in Unit library > Cards, in a large card pop-up, or in the *Weapon rules / Unit rules* box of the Shooting
and Artillery steps) and a window shows the rule text from the **Special Rules PDF**: the italic flavour text, the rule,
and where it comes from (general rule, or the nation's own rule, with the PDF page).

* The unit's own nation comes first; if the PDF also has a general rule with that name it is shown below it
  (for example Radar, or Bazooka Skirts).
* Card names are matched loosely: `Assault +1` / `Assault 5+` find "Assault #", `Passengers 2` finds "Passengers #",
  `ERA` finds "ERA Armour", `Infra-Red (IR)` finds "Infra-Red", `Advanced Stabiliser` finds "Advanced Stabilisers".
* Rules the PDF does not describe (Bomblets, Minelets, Krasnopol Projectile, Laser Guided Projectiles, Landing Company)
  are grey links; the window says there is no description. To add one, put it in `data/rules/extra_rules.json`
  (the note at the top of that file explains the format). Your text is shown before the PDF text for the same rule.
* The PDF prints the Soviet Army section twice (pages 10 and 11); identical rules are merged and list both pages.
* To rebuild the data from the PDF (needs `pip install pdfplumber`):
  `python tools/extract_special_rules.py "World-War-III-Complete-Special-rules.pdf"`
  The PDF does not say which book each national rule is from, so the book is left empty (only the American militia
  rules on page 6 state "Red Dawn").

## Adding a nation

A nation on fowlist.com: add it to `NATIONS` in `tools/fetch_fowlist.py` and run that tool. Otherwise:

1. Make the folder `data/<name>/` and copy the FowList text into `data/<name>/<name>_units.txt`.
   (Or use **Import cards...** and **New nation...** in Import, export and print, no Python needed.)
2. Add the prefix to `NATION_BY_PREFIX` in `tools/convert_units.py` (or pass `--nation`).
3. `python tools/convert_units.py --all` and read the warnings.

## What the round manager does

* **Movement** - mode (Halted / Tactical / Terrain Dash / Cross-Country Dash / Road Dash), distance in cm against the
  card's limit, Cross test (D6 vs the card's Cross rating, result shown), Movement Orders (Blitz, Follow Me!, Cross Here,
  Dig In) with their Skill / Courage tests.
* **Shooting** - choose shooter, weapon, target team, range, facing and conditions. The preview shows dice and the
  score needed. Rolls to hit (7+/8+ handled), hit allocation, Armour Saves (Anti-tank, Firepower tests, Bail Out, Remount
  if bailed again), Infantry / Aircraft Saves, Brutal, HEAT vs special armour, Tandem Warhead, Pinned Down, anti-aircraft
  restrictions and ROF 1, Guided / Laser Rangefinder / Accurate / Radar range rules, Stabiliser limits.
* **Artillery** - Range In (three attempts on the spotter's Skill), Template groups per target unit, re-rolls by number of
  weapons firing, Top armour saves, Repeat Bombardments, Smoke Bombardments, aircraft Salvo weapons.
* **Assault** - Charge, Defensive Fire (and Fall Back), roll to hit on Assault, no saves for Infantry / Unarmoured,
  Side or Top armour attacks on tanks, Test to Counterattack with role swap, Break Off.
* **Starting Step** - Remount, Rally, Strike Aircraft arrival.

## Not implemented (do these by hand)

Unit / Formation Morale, Reserves and Ambushes, Minefields, Night visibility rolls (Night is a +1 toggle), hull / turret
roll (pick the facing), special ammunition (Bomblets, Minelets, Laser-Guided), Napalm, Command Leadership re-rolls,
passenger saves when a transport is destroyed.

Rules sources: TY Quick Reference, Complete Special Rules download, Field Manual 101 (March 2024).
