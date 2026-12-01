class_name ArmyNameDialog
extends ConfirmationDialog
## Asks for an army's name and description before it is saved, exported or imported under another name. The name
## is checked while typing (`check`: name -> "" or where it is already used, normally ArmyFiles.name_use): a repeated
## or empty name cannot be OK'd, and "Use <free name>" fills in one that is free. An optional extra button (`extra`)
## is for a second way out, like replacing the saved army with that name when importing.

const WIDTH := 480.0

var _name: LineEdit
var _desc: TextEdit
var _problem: Label
var _free: Button
var _check: Callable
var _on_ok: Callable
var _on_extra: Callable


## `on_ok` gets (name, description); `on_extra` () when the extra button (text `extra`, "" = none) is pressed.
static func open(host: Node, title_text: String, ok_text: String, intro: String, army_name: String, description: String,
		check: Callable, on_ok: Callable, extra: String = "", on_extra: Callable = Callable()) -> ArmyNameDialog:
	var d: ArmyNameDialog = ArmyNameDialog.new()
	d._build(title_text, ok_text, intro, army_name, description, check, on_ok, extra, on_extra)
	(host.get_window() if host.is_inside_tree() else host).add_child(d)
	d.popup_centered()
	UIUtil.settle_popup(d)
	d._name.grab_focus()
	d._name.select_all()
	return d


func _build(title_text: String, ok_text: String, intro: String, army_name: String, description: String,
		check: Callable, on_ok: Callable, extra: String, on_extra: Callable) -> void:
	title = title_text
	ok_button_text = ok_text
	_check = check
	_on_ok = on_ok
	_on_extra = on_extra
	var v: VBoxContainer = UIUtil.vbox(6)
	if intro != "":
		v.add_child(UIUtil.wrap_label(UIUtil.label(intro), WIDTH))
	v.add_child(UIUtil.label(Lang.t("Name")))
	_name = LineEdit.new()
	_name.text = army_name
	_name.custom_minimum_size = Vector2(WIDTH, 0)
	_name.text_changed.connect(func(_t: String) -> void: _update())
	_name.text_submitted.connect(func(_t: String) -> void:
		if not get_ok_button().disabled:
			_take())
	v.add_child(_name)
	var prow: HBoxContainer = UIUtil.hbox(8)
	_problem = UIUtil.wrap_label(UIUtil.label("", UIUtil.BAD), WIDTH - 170.0)
	_problem.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	prow.add_child(_problem)
	_free = UIUtil.button("", func() -> void:
		_name.text = suggestion()
		_update())
	_free.size_flags_vertical = Control.SIZE_SHRINK_CENTER
	prow.add_child(_free)
	v.add_child(prow)
	v.add_child(UIUtil.label(Lang.t("Description")))
	_desc = TextEdit.new()
	_desc.text = description
	_desc.wrap_mode = TextEdit.LINE_WRAPPING_BOUNDARY
	_desc.placeholder_text = Lang.t("Description (what this army is for, tactics, notes ...)")
	_desc.custom_minimum_size = Vector2(WIDTH, 110)
	v.add_child(_desc)
	add_child(v)
	if extra != "":
		add_button(extra, true, "extra")
		custom_action.connect(func(action: StringName) -> void:
			if action == &"extra":
				hide()
				queue_free()
				if _on_extra.is_valid():
					_on_extra.call())
	get_ok_button().pressed.connect(_take)
	dialog_hide_on_ok = false
	canceled.connect(queue_free)
	_update()


## What is wrong with the typed name: "" when it can be used.
func problem() -> String:
	var n: String = _name.text.strip_edges()
	if n == "":
		return Lang.t("The army needs a name.")
	var used: String = str(_check.call(n))
	return Lang.t("This name is already used by %s.") % used if used != "" else ""


## A free name made from the typed one ("Red Guard (2)").
func suggestion() -> String:
	return ArmyFiles.free_name(_name.text, _check)


func set_values(army_name: String, description: String) -> void:
	_name.text = army_name
	_desc.text = description
	_update()


func _update() -> void:
	var p: String = problem()
	_problem.text = p
	_problem.visible = p != ""
	get_ok_button().disabled = p != ""
	_free.visible = p != "" and _name.text.strip_edges() != ""
	if _free.visible:
		_free.text = Lang.t("Use \"%s\"") % suggestion()


## OK: hands the name and description over (only while the name is free).
func _take() -> void:
	if problem() != "":
		_update()
		return
	var n: String = _name.text.strip_edges()
	var d: String = _desc.text
	hide()
	queue_free()
	_on_ok.call(n, d)
