class_name ArmoredUnitData
extends UnitData
## Tanks, IFVs, APCs, self-propelled guns, armored recon.

@export var armour_front: int = 0
@export var armour_side: int = 0
@export var armour_top: int = 0
## Second (third ...) armour types on one card (user request 2026-11-25: M1 / IPM1 Abrams, M3 / M3A2 Bradley):
## [{"name": "IPM1 Abrams", "front": 19, "side": 8, "top": 2, "rules": ["ERA"]}]. `name` = the model it is for
## (a size row or the "with ..." of a "Replace ... with ..." upgrade); `rules` = special armour rules the model has
## on top of the card's (optional). Every other model uses armour_front / side / top.
@export var armour_variants: Array = []


func _init() -> void:
	category = Category.ARMORED


## The armour entry for a kind of model ({} = the card's own armour). Names match without case or extra spaces.
func armour_variant(kind: String) -> Dictionary:
	var k: String = ArmoredUnitData.norm_name(kind)
	if k == "":
		return {}
	for v in armour_variants:
		if v is Dictionary and ArmoredUnitData.norm_name(str((v as Dictionary).get("name", ""))) == k:
			return v
	return {}


## The rating of one facing for a kind of model.
func armour_of(kind: String, facing: String) -> int:
	var v: Dictionary = armour_variant(kind)
	if not v.is_empty() and v.has(facing):
		return int(v[facing])
	return int(get("armour_" + facing))


## Name of the models that use the card's own armour: the first size row that is not an armour variant (and is
## not a transport with its own card), else the card's name.
func main_armour_name() -> String:
	for o: UnitOption in options:
		for item in o.composition:
			var n: String = str(item.get("name", ""))
			if n != "" and str(item.get("unit_id", "")) == "" and armour_variant(n).is_empty():
				return n
	return display_name


## False when every model of every size is an armour variant (TU142a: all sizes are "M60 Patton (ERA)"), so the
## card's own ratings are never used and are not shown. Cards without variants or sizes always use them.
func uses_main_armour() -> bool:
	if armour_variants.is_empty():
		return true
	var any_row: bool = false
	for o: UnitOption in options:
		for item in o.composition:
			var n: String = str(item.get("name", ""))
			if n == "" or str(item.get("unit_id", "")) != "":
				continue
			any_row = true
			if armour_variant(n).is_empty():
				return true
	return not any_row


## The armour types of a card for showing it: [{"name", "front", "side", "top", "rules"}], the card's own first.
## One row for a card without variants (and none for a card without armour).
static func armour_rows(u: UnitData) -> Array:
	if not (u is ArmoredUnitData):
		return []
	var a: ArmoredUnitData = u
	var rows: Array = []
	if a.uses_main_armour():
		rows.append({"name": a.main_armour_name(), "front": a.armour_front, "side": a.armour_side, "top": a.armour_top, "rules": []})
	for v in a.armour_variants:
		rows.append({"name": str(v.get("name", "")), "front": int(v.get("front", 0)), "side": int(v.get("side", 0)),
				"top": int(v.get("top", 0)), "rules": Array(v.get("rules", []))})
	var names: Array = []
	for row: Dictionary in rows:
		names.append(row["name"])
	var shorts: Array = ArmoredUnitData.short_names(names)
	for i in rows.size():
		rows[i]["short"] = shorts[i]
	return rows


## The three cells of the armour table as the official force builder draws them: [front, side, top], each a
## PackedStringArray with a line per armour type; with two or more types the front lines start with the short name
## ("M1 18", "IPM1 19"). Empty arrays for a card without armour.
static func armour_columns(u: UnitData) -> Array:
	var rows: Array = armour_rows(u)
	var front: PackedStringArray = []                 # local packed arrays (one taken out of an Array is a copy)
	var side: PackedStringArray = []
	var top: PackedStringArray = []
	for row: Dictionary in rows:
		var f: String = str(row["front"])
		if rows.size() > 1:
			f = "%s %s" % [row["short"], f]
		front.append(f)
		side.append(str(row["side"]))
		top.append(str(row["top"]))
	return [front, side, top]


## "IPM1: ERA" lines for armour types with extra armour rules ("" when none), shown under the armour table.
static func armour_rules_note(u: UnitData) -> String:
	var parts: PackedStringArray = []
	var rows: Array = armour_rows(u)
	for row: Dictionary in rows:
		if not (row["rules"] as Array).is_empty():
			parts.append("%s: %s" % [row["short"] if rows.size() > 1 else row["name"], ", ".join(PackedStringArray(row["rules"]))])
	return "\n".join(parts)


## Names shortened like the official force builder's armour table ("M1 18 / IPM1 19"): words every name shares are
## dropped, except each name's first word and numbers ("M1 Abrams", "IPM1 Abrams" -> "M1", "IPM1"; "M60 Patton",
## "M60 Patton (ERA)" -> "M60", "M60 (ERA)"; "Challenger 2 (CAM)" keeps its 2).
static func short_names(names: Array) -> Array:
	var common: Dictionary = {}
	for i in names.size():
		var words: PackedStringArray = str(names[i]).split(" ", false)
		var here: Dictionary = {}
		for w in words:
			here[w] = true
		if i == 0:
			common = here
		else:
			for w in common.keys():
				if not here.has(w):
					common.erase(w)
	var out: Array = []
	for n in names:
		var words: PackedStringArray = str(n).split(" ", false)
		var kept: PackedStringArray = []
		for j in words.size():
			var w: String = words[j]
			if j == 0 or not common.has(w) or w.is_valid_int() or names.size() < 2:
				kept.append(w)
		out.append(" ".join(kept))
	return out


## Lower case, single spaces: "M1A1HC  Abrams" = "m1a1hc abrams".
static func norm_name(s: String) -> String:
	return " ".join(s.to_lower().split(" ", false))
