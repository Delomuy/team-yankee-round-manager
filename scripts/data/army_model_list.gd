class_name ArmyModelList
extends RefCounted
## The models of an army as a plain list ("6x M1A1 Abrams"), to know which miniatures to bring. Counts every model of
## the chosen sizes (transports included) plus the models that ticked "Add ..." upgrades bring ("Add 1x M47 Dragon
## missile team", "Add a PKM LMG team & BTR-D (TS159)"). Upgrades that change weapons ("Add AT-11 Sniper missiles")
## add no models. Shown and saved as text by ModelListDialog (Armies overview, *Model list...*).

## "Add 2x Name (TS1) & Other (TS2) for +1 point." -> the part between "Add" and "for".
static var _add_re: RegEx = RegEx.create_from_string("^\\s*Add\\s+(.+?)\\s+for\\s+[+\\d]")
## One part: optional "2x" / "a" / "an", the name, optional card reference in brackets.
static var _part_re: RegEx = RegEx.create_from_string("^(?:(\\d+)\\s*x\\s+|(?:a|an)\\s+)?(.+?)\\s*(?:\\(([A-Z]{1,3}\\d+[a-z0-9-]*)\\))?$")


## [{"name": String, "count": int}] for the whole army, in order of first appearance.
static func models(army: Army) -> Array:
	var totals: Dictionary = {}               # name -> count (Dictionary keeps insertion order)
	for e: ArmyEntry in army.entries:
		for m: Dictionary in entry_models(e):
			totals[m["name"]] = int(totals.get(m["name"], 0)) + int(m["count"])
	var out: Array = []
	for n: String in totals:
		out.append({"name": n, "count": totals[n]})
	return out


## The models of one army entry: its size's composition plus models added by ticked upgrades.
static func entry_models(e: ArmyEntry) -> Array:
	var out: Array = []
	var u: UnitData = e.get_unit()
	var o: UnitOption = e.get_option()
	if u == null or o == null:
		return out
	for c in o.composition:
		var cd: Dictionary = c
		var n: String = str(cd.get("name", "")).strip_edges()
		if n != "":
			out.append({"name": n, "count": int(cd.get("count", 1))})
	for idx in e.upgrades:
		var i: int = int(idx)
		if i < 0 or i >= u.upgrades.size() or u.upgrade_kind(i) == "model":
			continue                           # per-model upgrades change what the models carry
		var qty: int = maxi(int(e.upgrades[idx]), 1)
		for m: Dictionary in upgrade_models(str((u.upgrades[i] as Dictionary).get("text", ""))):
			out.append({"name": m["name"], "count": int(m["count"]) * qty})
	return out


## Models an upgrade text adds: [{"name", "count"}], empty when it adds none. The first part counts only with a
## number ("1x"), a card reference or a name with "team"; parts after "&" (its transport) only when the first counts.
static func upgrade_models(text: String) -> Array:
	var out: Array = []
	var m: RegExMatch = _add_re.search(text)
	if m == null:
		return out
	var parts: PackedStringArray = m.get_string(1).split("&")
	for k in parts.size():
		var p: RegExMatch = _part_re.search(parts[k].strip_edges())
		if p == null:
			return out
		var name: String = p.get_string(2).strip_edges()
		var has_count: bool = p.get_string(1) != ""
		if k == 0 and not (has_count or p.get_string(3) != "" or name.to_lower().contains("team")):
			return out
		if name == "":
			continue
		out.append({"name": name, "count": int(p.get_string(1)) if has_count else 1})
	return out


## The list as text: heading, every model with its count, then the units with their models.
static func text(army: Army) -> String:
	var lines: PackedStringArray = []
	var head: String = army.army_name if army.army_name != "" else Lang.t("Army")
	if army.nation != "":
		head += " - " + RulesDB.nation_label(army.nation)
	lines.append(head + "  " + Lang.t("(%d pts)") % army.total_points())
	lines.append("")
	lines.append(Lang.t("MODELS"))
	var total: int = 0
	for m: Dictionary in models(army):
		lines.append("%dx %s" % [int(m["count"]), str(m["name"])])
		total += int(m["count"])
	lines.append(Lang.t("Total: %d models") % total)
	lines.append("")
	lines.append(Lang.t("UNITS"))
	for e: ArmyEntry in army.entries:
		var u: UnitData = e.get_unit()
		if u == null:
			lines.append("? " + str(e.unit_id))
			continue
		var parts: PackedStringArray = []
		for m: Dictionary in entry_models(e):
			parts.append("%dx %s" % [int(m["count"]), str(m["name"])])
		lines.append("%s (%s, %d pts): %s" % [u.display_name, u.id, e.get_points(), ", ".join(parts)])
		for up: String in e.upgrade_lines():
			lines.append("    + " + up)
	return "\n".join(lines) + "\n"
