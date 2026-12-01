class_name StlChoiceDialog
extends RefCounted
## "Export 3D print..." of a card whose vehicles have STL files (StlLibrary, user request 2026-11-28: "when having
## multiple model options let me decide what models to use"): per vehicle a tick box (export it or not), the model
## option (kit) and its parts - one hull, one turret / gun (or none), any extras - preset from the library or from
## the last choice for that vehicle (StlLibrary.choice), which OK stores again.
## open(host, unit, on_ok): on_ok(picks) with picks = {vehicle: {"kit": id, "files": [paths in the STL folder]}}.

const WIDTH := 640.0


static func open(host: Node, unit: UnitData, on_ok: Callable) -> void:
	var vehicles: PackedStringArray = StlLibrary.vehicles_of(unit)
	var dlg: ConfirmationDialog = ConfirmationDialog.new()
	dlg.title = Lang.t("Export 3D print: choose the STL models")
	dlg.ok_button_text = Lang.t("Export...")
	var scroll: ScrollContainer = ScrollContainer.new()
	scroll.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
	scroll.custom_minimum_size = Vector2(WIDTH + 30.0, 200)
	var content: VBoxContainer = UIUtil.vbox(10)
	content.custom_minimum_size.x = WIDTH
	scroll.add_child(content)
	var intro: Label = UIUtil.note(Lang.t("These vehicles have STL files in %s. Every part you pick is its own object "
			+ "in the .3mf (hull, turret, gun and extras side by side on the plate).") % StlLibrary.folder())
	intro.custom_minimum_size.x = WIDTH
	content.add_child(intro)
	var rows: Array = []                                  # per vehicle: {name, use, model, groups (filled by _fill)}
	for name: String in vehicles:
		var row: Dictionary = {"name": name, "groups": []}
		var box: VBoxContainer = UIUtil.vbox(4)
		var use: CheckBox = UIUtil.check(name, bool(StlLibrary.choice(name).get("export", true)))
		use.add_theme_font_size_override("font_size", 17)
		UIUtil.ink_text(use)
		box.add_child(use)
		var line: HBoxContainer = UIUtil.hbox(6)
		line.add_child(UIUtil.label(Lang.t("Model:")))
		var model: OptionButton = UIUtil.narrow(OptionButton.new(), WIDTH - 70.0)
		var opts: Array = StlLibrary.options(name)
		for o: Dictionary in opts:
			model.add_item(StlLibrary.option_title(o))
		line.add_child(model)
		box.add_child(line)
		var parts: VBoxContainer = UIUtil.vbox(3)
		box.add_child(parts)
		row["use"] = use
		row["model"] = model
		row["parts"] = parts
		var saved: Dictionary = StlLibrary.choice(name)
		var start: int = int(saved.get("option", 0))
		if start < 0 or start >= opts.size():
			start = 0
		model.select(start)
		_fill(row, opts[start], saved.get("pick", {}) if int(saved.get("option", -1)) == start else {})
		model.item_selected.connect(func(i: int) -> void: _fill(row, opts[i], {}))
		use.toggled.connect(func(on: bool) -> void:
			model.disabled = not on
			parts.modulate.a = 1.0 if on else 0.4)
		model.disabled = not use.button_pressed
		parts.modulate.a = 1.0 if use.button_pressed else 0.4
		content.add_child(UIUtil.paper_frame(box, Color(0.55, 0.45, 0.3), 8, 8, 6, 1))
		rows.append(row)
	dlg.add_child(scroll)
	dlg.confirmed.connect(func() -> void:
		var picks: Dictionary = {}
		for row: Dictionary in rows:
			var name: String = row["name"]
			var oi: int = (row["model"] as OptionButton).selected
			var opt: Dictionary = StlLibrary.options(name)[oi]
			var chosen: Dictionary = _picked(row)
			var on: bool = (row["use"] as CheckBox).button_pressed
			StlLibrary.set_choice(name, {"option": oi, "kit": opt["kit"], "pick": chosen, "export": on})
			var files: PackedStringArray = []
			for g: String in chosen:
				for f: String in chosen[g]:
					files.append(f)
			if on and not files.is_empty():
				picks[name] = {"kit": str(opt["kit"]), "files": files}
		dlg.queue_free()
		on_ok.call(picks))
	dlg.canceled.connect(dlg.queue_free)
	(host.get_tree().root if host.is_inside_tree() else host).add_child(dlg)
	dlg.popup_centered()
	UIUtil.fit_popup(dlg, scroll, content, 700.0)


## The part pickers of one model option. `pick` = {group: [files]} to show ticked ({} = the option's defaults).
static func _fill(row: Dictionary, opt: Dictionary, pick: Dictionary) -> void:
	var parts: VBoxContainer = row["parts"]
	for c: Node in parts.get_children():
		c.queue_free()
	var want: Dictionary = pick if not pick.is_empty() else opt.get("pick", {})
	var groups: Array = []
	for g: Dictionary in StlLibrary.kit(str(opt["kit"])).get("groups", []):
		var gname: String = str(g["name"])
		var files: Array = g.get("files", [])
		var chosen: Array = want.get(gname, [])
		var line: HBoxContainer = UIUtil.hbox(6)
		var title: Label = UIUtil.label(Lang.t(gname) + ":")
		title.custom_minimum_size.x = 70
		title.size_flags_vertical = Control.SIZE_SHRINK_BEGIN
		line.add_child(title)
		var entry: Dictionary = {"name": gname, "files": files, "pick": str(g.get("pick", "one"))}
		if entry["pick"] == "one":
			var o: OptionButton = UIUtil.narrow(OptionButton.new(), WIDTH - 90.0)
			var first: int = 0
			if bool(g.get("optional", true)):
				o.add_item(Lang.t("(none)"))
				first = 1
			for f: String in files:
				o.add_item(part_name(f))
				o.set_item_tooltip(o.item_count - 1, f)
			var sel: int = 0
			if not chosen.is_empty() and files.has(chosen[0]):
				sel = files.find(chosen[0]) + first
			o.select(sel)
			entry["option"] = o
			entry["first"] = first
			line.add_child(o)
		else:
			var flow: HFlowContainer = HFlowContainer.new()
			flow.custom_minimum_size.x = WIDTH - 90.0
			flow.size_flags_horizontal = Control.SIZE_EXPAND_FILL
			var ticks: Array = []
			for f: String in files:
				var cb: CheckBox = UIUtil.check(part_name(f), chosen.has(f))
				cb.tooltip_text = f
				UIUtil.ink_text(cb)
				flow.add_child(cb)
				ticks.append(cb)
			entry["ticks"] = ticks
			line.add_child(flow)
		parts.add_child(line)
		groups.append(entry)
	row["groups"] = groups


## {group: [files]} as picked in the row now.
static func _picked(row: Dictionary) -> Dictionary:
	var out: Dictionary = {}
	for g: Dictionary in row["groups"]:
		var files: Array = g["files"]
		var got: Array = []
		if g.has("option"):
			var i: int = (g["option"] as OptionButton).selected - int(g["first"])
			if i >= 0 and i < files.size():
				got.append(files[i])
		else:
			for k in (g["ticks"] as Array).size():
				if ((g["ticks"] as Array)[k] as CheckBox).button_pressed:
					got.append(files[k])
		out[g["name"]] = got
	return out


## A part's name for the lists: the file name without the "1-100 " start and the extension.
static func part_name(path: String) -> String:
	var n: String = path.get_file().get_basename()
	if n.to_lower().begins_with("1-100 "):
		n = n.substr(6)
	return n
