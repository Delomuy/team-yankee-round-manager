class_name MainMenu
extends CenterContainer
## The start menu: the program name "TY helper" (or the title picture chosen in Settings) and one big button per
## section. A press emits open_requested with the section name ("Unit library", "Rule library", "Armies", "Battle", "Test range", "Settings").
## *Import, export and print* opens ExportDialog instead (a window, not a section: every print, export, import and new nation).

signal open_requested(section: String)

const BUTTON_H := 46          # 8 buttons + Exit must fit under a title picture in 900 px
const SECTIONS := ["Unit library", "Rule library", "Armies", "Battle", "Test range", "Settings"]
const HINTS := {
	"Unit library": "Every nation's unit cards and formations: browse, try out and edit them",
	"Rule library": "Look up the core rules and every special rule",
	"Armies": "Build the armies of 2 to 8 players",
	"Battle": "Run the battle step by step",
	"Test range": "Try any rule with two test units",
	"Settings": "Game options (dice input ...), language and title picture",
}

var _title_box: VBoxContainer
var _buttons: Dictionary = {}                   # section name -> Button


func _init() -> void:
	set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	var col: VBoxContainer = UIUtil.vbox(14)
	col.custom_minimum_size = Vector2(460, 0)
	_title_box = UIUtil.vbox(0)
	col.add_child(_title_box)
	col.add_child(UIUtil.bold_label("Team Yankee unit, army and battle manager", 15, UIUtil.INK))
	var gap: Control = Control.new()
	gap.custom_minimum_size = Vector2(0, 10)
	col.add_child(gap)
	for s: String in SECTIONS:
		var b: Button = _big_button(s, _on_pressed.bind(s), str(HINTS[s]))
		_buttons[s] = b
		col.add_child(b)
	col.add_child(_big_button("Import, export and print", func() -> void: ExportDialog.open(self),
			"Print cards and 3D tokens, model lists, .zip backups, imports and new nations"))
	var exit_gap: Control = Control.new()
	exit_gap.custom_minimum_size = Vector2(0, 10)
	col.add_child(exit_gap)
	col.add_child(_big_button("Exit", _on_exit, "Close the program"))
	add_child(col)
	refresh_title()
	refresh_sections()


## Hides the sections the user chose to hide (Settings > Hide the Battle and Test range sections).
func refresh_sections() -> void:
	for s: String in _buttons:
		(_buttons[s] as Button).visible = not is_hidden(s)


## true = this section is hidden by AppSettings.hide_battle().
static func is_hidden(section: String) -> bool:
	return AppSettings.hide_battle() and section in ["Battle", "Test range"]


func _big_button(text: String, action: Callable, tip: String) -> Button:
	var b: Button = UIUtil.button(text, action)
	b.custom_minimum_size = Vector2(460, BUTTON_H)
	b.add_theme_font_size_override("font_size", 22)
	b.tooltip_text = tip
	return b


## Shows the title picture if there is one, else the program name.
func refresh_title() -> void:
	UIUtil.clear_children(_title_box)
	var tex: Texture2D = AppSettings.title_texture()
	if tex != null:
		var pic: TextureRect = TextureRect.new()
		pic.texture = tex
		pic.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		pic.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
		var w: float = 460.0
		var h: float = clampf(w * float(tex.get_height()) / maxf(float(tex.get_width()), 1.0), 60.0, 300.0)
		pic.custom_minimum_size = Vector2(w, h)
		_title_box.add_child(pic)
	else:
		_title_box.add_child(UIUtil.bold_label(AppSettings.PROGRAM_NAME, 64, AppTheme.BROWN))


func _on_pressed(section: String) -> void:
	open_requested.emit(section)


## Closes the program.
func _on_exit() -> void:
	get_tree().quit()
