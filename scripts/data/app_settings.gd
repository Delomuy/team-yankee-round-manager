class_name AppSettings
extends RefCounted
## The user's settings, kept in user://settings.cfg. Game options: whether dice results are typed in by the user,
## hide HQ cards, no morale, limit units, formations. Program settings: the language (Lang), the window mode (display_mode) and the optional picture
## shown on the start menu instead of the program name.
## Game options: hide_hq() is applied by the card lists (CardBrowser; its tick box is in the Cards section),
## limit_units() by the army list (Army). no_morale() is only stored (Morale is not programmed yet).
## use_formations() forces a formation on every army (Army.require_formation, ArmyManager.apply_use_formations,
## ArmyFiles.load_file, Army.list_problems).
## alternate_activations() = new battles use alternating unit activations (BattleState.activation_mode, set by main.gd).
## hide_battle() = the Battle and Test range sections are left out of the start menu and the navigation bar, and
## Armies has no Start battle button (main.gd apply_hidden_sections).

const PROGRAM_NAME := "TY helper"
const FILE := "user://settings.cfg"
const TITLE_IMAGE := "user://title_image.png"
const TITLE_MAX_SIDE := 1600
const WINDOW_ICON_SIDE := 256      # the title picture is also the window / taskbar icon (apply_window_icon)

static var _loaded: bool = false
static var _manual_dice: bool = false
static var _hide_hq: bool = false
static var _no_morale: bool = false
static var _use_formations: bool = false
static var _limit_units: bool = true
static var _alternate: bool = false
static var _hide_battle: bool = false
static var _language: String = "en"
static var _display_mode: String = "borderless"   # DEFAULT_DISPLAY; see DISPLAY_MODES
## Double-sided card printing: how far (mm, + = right / down) every back is moved on the back pages to make up for
## the printer (CardPrint.layout). Starts at 1 mm right: the user's printer put the backs 1 mm to the left.
static var _print_back_offset: Vector2 = Vector2(1.0, 0.0)


static func _ensure() -> void:
	if _loaded:
		return
	_loaded = true
	var cfg: ConfigFile = ConfigFile.new()
	if cfg.load(FILE) == OK:
		_manual_dice = bool(cfg.get_value("dice", "manual", false))
		_hide_hq = bool(cfg.get_value("game", "hide_hq", false))
		_no_morale = bool(cfg.get_value("game", "no_morale", false))
		_use_formations = bool(cfg.get_value("game", "use_formations", false))
		_limit_units = bool(cfg.get_value("game", "limit_units", true))
		_alternate = bool(cfg.get_value("game", "alternate_activations", false))
		_hide_battle = bool(cfg.get_value("program", "hide_battle", false))
		_language = str(cfg.get_value("program", "language", "en"))
		_display_mode = str(cfg.get_value("program", "display_mode", DEFAULT_DISPLAY))
		_print_back_offset = cfg.get_value("print", "back_offset", Vector2(1.0, 0.0))


static func save() -> void:
	_ensure()
	var cfg: ConfigFile = ConfigFile.new()
	cfg.set_value("dice", "manual", _manual_dice)
	cfg.set_value("game", "hide_hq", _hide_hq)
	cfg.set_value("game", "no_morale", _no_morale)
	cfg.set_value("game", "use_formations", _use_formations)
	cfg.set_value("game", "limit_units", _limit_units)
	cfg.set_value("game", "alternate_activations", _alternate)
	cfg.set_value("program", "hide_battle", _hide_battle)
	cfg.set_value("program", "language", _language)
	cfg.set_value("program", "display_mode", _display_mode)
	cfg.set_value("print", "back_offset", _print_back_offset)
	cfg.save(FILE)


# ------------------------------------------------------------------ printing

## How far every back is moved on the back pages of a double-sided print, in mm (+ x = right, + y = down).
static func print_back_offset() -> Vector2:
	_ensure()
	return _print_back_offset


static func set_print_back_offset(mm: Vector2, store: bool = true) -> void:
	_ensure()
	_print_back_offset = mm
	if store:
		save()


# ------------------------------------------------------------------ hidden sections

## true = the Battle and Test range sections are hidden (start menu, navigation bar, Armies' Start battle button).
static func hide_battle() -> bool:
	_ensure()
	return _hide_battle


static func set_hide_battle(on: bool, store: bool = true) -> void:
	_ensure()
	_hide_battle = on
	if store:
		save()


# ------------------------------------------------------------------ game options

## true = HQ (commander) cards are left out of the card lists (Cards and the army editor). Armies keep the HQ cards
## they already have.
static func hide_hq() -> bool:
	_ensure()
	return _hide_hq


static func set_hide_hq(on: bool, store: bool = true) -> void:
	_ensure()
	_hide_hq = on
	if store:
		save()


## true = play without Unit and Formation Morale. Stored only: Morale is not programmed yet.
static func no_morale() -> bool:
	_ensure()
	return _no_morale


static func set_no_morale(on: bool, store: bool = true) -> void:
	_ensure()
	_no_morale = on
	if store:
		save()


## true = battles started from the Armies tab use alternating unit activations: one unit plays all its steps, then a
## unit of the next player (BattleState.activation_mode).
static func alternate_activations() -> bool:
	_ensure()
	return _alternate


static func set_alternate_activations(on: bool, store: bool = true) -> void:
	_ensure()
	_alternate = on
	if store:
		save()


## true = each army may take a support unit only UnitData.max_copies times (2 for artillery and AA, 1 for the rest
## by default) and never together with a unit it is exclusive with (UnitData.exclusive_with). Formation units do
## not count. Used by Army.support_problem / room_for / list_problems.
static func limit_units() -> bool:
	_ensure()
	return _limit_units


static func set_limit_units(on: bool, store: bool = true) -> void:
	_ensure()
	_limit_units = on
	if store:
		save()


## true = every army must have a formation: new armies get one, armies without one cannot be loaded or fielded.
## Switched on in Settings only when no army without a formation has unsaved units (ArmyManager).
static func use_formations() -> bool:
	_ensure()
	return _use_formations


static func set_use_formations(on: bool, store: bool = true) -> void:
	_ensure()
	_use_formations = on
	if store:
		save()


## true = every dice roll asks the user for the result (real dice on the table).
static func manual_dice() -> bool:
	_ensure()
	return _manual_dice


## Changes the setting. `store` = false changes it for this run only (the smoke test uses that).
static func set_manual_dice(on: bool, store: bool = true) -> void:
	_ensure()
	_manual_dice = on
	if store:
		save()


# ------------------------------------------------------------------ program settings

## The language code of the program ("en", "es" ...; see Lang). main.gd applies it at start.
static func language() -> String:
	_ensure()
	return _language


## Changes the language and switches the program to it (Lang.apply). `store` = false: for this run only.
static func set_language(code: String, store: bool = true) -> void:
	_ensure()
	_language = code
	Lang.apply(code)
	if store:
		save()


# ------------------------------------------------------------------ display mode

## The window modes the Settings drop-down offers, in its order: [id, shown text].
const DISPLAY_MODES := [["windowed", "Windowed"], ["maximized", "Windowed, maximised"],
		["borderless", "Fullscreen windowed (borderless)"], ["fullscreen", "Fullscreen (exclusive)"]]
const DEFAULT_DISPLAY := "borderless"      # = project.godot window/size/mode=3


## How the program's window is shown: "windowed", "maximized", "borderless" or "fullscreen".
static func display_mode() -> String:
	_ensure()
	return _display_mode


## Changes the window mode and applies it at once. `store` = false: for this run only.
static func set_display_mode(mode: String, store: bool = true) -> void:
	_ensure()
	var ok: bool = false
	for m: Array in DISPLAY_MODES:
		ok = ok or m[0] == mode
	_display_mode = mode if ok else DEFAULT_DISPLAY
	apply_display_mode()
	if store:
		save()


## Puts the window in the stored mode (main.gd at start, and every change). Does nothing without a real window
## (headless runs). Windowed mode gets the 1600 x 900 size, centred, when it would not fit or was fullscreen.
static func apply_display_mode() -> void:
	_ensure()
	if DisplayServer.get_name() == "headless":
		return
	match _display_mode:
		"windowed":
			var was_full: bool = DisplayServer.window_get_mode() != DisplayServer.WINDOW_MODE_WINDOWED
			DisplayServer.window_set_mode(DisplayServer.WINDOW_MODE_WINDOWED)
			DisplayServer.window_set_flag(DisplayServer.WINDOW_FLAG_BORDERLESS, false)
			if was_full:
				var screen: Rect2i = DisplayServer.screen_get_usable_rect(DisplayServer.window_get_current_screen())
				var want: Vector2i = Vector2i(mini(1600, screen.size.x - 40), mini(900, screen.size.y - 60))
				DisplayServer.window_set_size(want)
				DisplayServer.window_set_position(screen.position + (screen.size - want) / 2)
		"maximized":
			DisplayServer.window_set_mode(DisplayServer.WINDOW_MODE_WINDOWED)
			DisplayServer.window_set_flag(DisplayServer.WINDOW_FLAG_BORDERLESS, false)
			DisplayServer.window_set_mode(DisplayServer.WINDOW_MODE_MAXIMIZED)
		"fullscreen":
			DisplayServer.window_set_mode(DisplayServer.WINDOW_MODE_EXCLUSIVE_FULLSCREEN)
		_:
			DisplayServer.window_set_mode(DisplayServer.WINDOW_MODE_FULLSCREEN)


# ------------------------------------------------------------------ title picture

static func has_title_image() -> bool:
	return FileAccess.file_exists(TITLE_IMAGE)


static func title_texture() -> Texture2D:
	if not has_title_image():
		return null
	var img: Image = Image.load_from_file(TITLE_IMAGE)
	if img == null or img.is_empty():
		return null
	return ImageTexture.create_from_image(img)


## Copies any image file to be the title picture (re-saved as PNG, shrunk to TITLE_MAX_SIDE). Returns an Error code.
static func set_title_image(source_path: String) -> Error:
	var img: Image = Image.load_from_file(source_path)
	if img == null or img.is_empty():
		return ERR_FILE_UNRECOGNIZED
	var longest: int = maxi(img.get_width(), img.get_height())
	if longest > TITLE_MAX_SIDE:
		var f: float = float(TITLE_MAX_SIDE) / float(longest)
		img.resize(maxi(int(img.get_width() * f), 1), maxi(int(img.get_height() * f), 1), Image.INTERPOLATE_LANCZOS)
	var err: Error = img.save_png(TITLE_IMAGE)
	if err == OK:
		apply_window_icon()
	return err


static func clear_title_image() -> void:
	if has_title_image():
		DirAccess.remove_absolute(TITLE_IMAGE)
	apply_window_icon()


## Sets the program's window / taskbar icon: the title picture (centred on a transparent square), else res://icon.svg.
static func apply_window_icon() -> void:
	if DisplayServer.get_name() == "headless":
		return
	var img: Image = null
	if has_title_image():
		var src: Image = Image.load_from_file(TITLE_IMAGE)
		if src != null and not src.is_empty():
			img = _square_icon(src, WINDOW_ICON_SIDE)
	if img == null:
		var tex: Texture2D = load("res://icon.svg") as Texture2D
		if tex != null:
			img = tex.get_image()
	if img != null:
		DisplayServer.set_icon(img)


static func _square_icon(src: Image, side: int) -> Image:
	var pic: Image = src.duplicate() as Image
	pic.convert(Image.FORMAT_RGBA8)
	var f: float = float(side) / float(maxi(pic.get_width(), pic.get_height()))
	var w: int = maxi(int(pic.get_width() * f), 1)
	var h: int = maxi(int(pic.get_height() * f), 1)
	pic.resize(w, h, Image.INTERPOLATE_LANCZOS)
	var out: Image = Image.create_empty(side, side, false, Image.FORMAT_RGBA8)
	out.fill(Color(0, 0, 0, 0))
	out.blit_rect(pic, Rect2i(0, 0, w, h), Vector2i((side - w) / 2, (side - h) / 2))
	return out
