class_name BattleStats
extends RefCounted
## Statistics of one battle (user request 2026-11-22): what every unit rolled, hit, destroyed and bailed out, which
## units were lost and when, and at the end the result, the awards (Best unit ...) and every side's losses.
##
## Recording: main._start_battle gives the BattleState a BattleStats (state.stats; null = not recorded, like the Test
## range) and calls begin(). Combat calls record_roll() after every to-hit roll and wraps every hit resolution
## (_resolve_allocation) in snapshot() / credit(): every model whose state changed (passengers too) is credited to the
## shooting unit. Losses themselves are read from the models at the end, so admin kills count as losses but give no
## one credit.
##
## finish() turns everything into a plain Dictionary (the "record"), which is saved as one JSON file per battle in
## folder() and read back by list(). report_bbcode(record) is the end-of-battle page (also shown for past battles),
## global_bbcode(records) the statistics of every saved battle.

const FORMAT := "TY helper battle"
const VERSION := 1
const BAIL_WEIGHT := 0.25            # a bailed-out enemy model counts a quarter of its points towards Best unit
const MIN_DICE_ACCURACY := 6         # Sharpest shooting needs at least this many to-hit dice
const WIN_COLOR := "#1a6b2a"
const LOSS_COLOR := "#a82a1a"

## Folder of the saved battles (the smoke test points it elsewhere).
static var dir_override: String = ""

var id: String = ""                  # "20261122_153012": also the file name
var started: String = ""             # "2026-11-22 15:30"
var _started_unix: float = 0.0
var _units: Dictionary = {}          # UnitInstance -> record Dictionary (see _new_record)
var _events: Array = []              # [{"round", "text"}]: units destroyed, in order


# ------------------------------------------------------------------ recording

## Starts recording `state` (after state.setup: units have their codes and labels).
func begin(state: BattleState) -> void:
	var now: Dictionary = Time.get_datetime_dict_from_system()
	id = "%04d%02d%02d_%02d%02d%02d" % [now["year"], now["month"], now["day"], now["hour"], now["minute"], now["second"]]
	started = "%04d-%02d-%02d %02d:%02d" % [now["year"], now["month"], now["day"], now["hour"], now["minute"]]
	_started_unix = Time.get_unix_time_from_system()
	_units.clear()
	_events.clear()
	for list in state.units:
		for u: UnitInstance in list:
			_rec(u)


func _rec(u: UnitInstance) -> Dictionary:
	if not _units.has(u):
		_units[u] = {"player": u.owner_id, "code": u.code, "label": u.label, "card_id": String(u.data.id),
				"card": u.data.display_name, "nation": u.data.nation, "points": unit_points(u), "models": u.teams.size(),
				"dice": 0, "hits": 0, "kills": 0, "bails": 0, "units_destroyed": 0, "points_destroyed": 0.0,
				"points_bailed": 0.0, "hits_taken": 0, "weapons": {}, "destroyed_round": -1, "destroyed_by": ""}
	return _units[u]


## Points of a unit in the battle (size + upgrades).
static func unit_points(u: UnitInstance) -> int:
	return (u.option.cost(ArmyManager.use_dynamic_points) if u.option != null else 0) + u.upgrade_points


## What one model of `u` is worth: its share of the unit's points (1 when the unit has no points, like test units).
static func model_value(u: UnitInstance) -> float:
	var pts: int = unit_points(u)
	if pts <= 0 or u.teams.is_empty():
		return 1.0
	return float(pts) / float(u.teams.size())


## `shooter` rolled `dice` to-hit dice and scored `hits` (shooting, Defensive Fire, Bombardment, Assault).
func record_roll(shooter: UnitInstance, dice: int, hits: int) -> void:
	if shooter == null:
		return
	var r: Dictionary = _rec(shooter)
	r["dice"] = int(r["dice"]) + dice
	r["hits"] = int(r["hits"]) + hits


## The state of every model and unit before a hit resolution (see credit).
static func snapshot(state: BattleState) -> Dictionary:
	var models: Dictionary = {}
	var gone: Dictionary = {}
	for list in state.units:
		for u: UnitInstance in list:
			gone[u] = u.is_destroyed()
			for m: TeamState in u.teams:
				models[m] = m.status
	return {"models": models, "units": gone}


## After a hit resolution by `shooter` with `weapon_name` on `target` (`hits` hits): every model destroyed or bailed
## out since `before` (passengers and riders too) and every unit wiped out is credited to the shooter.
func credit(state: BattleState, shooter: UnitInstance, weapon_name: String, target: UnitInstance, hits: int, before: Dictionary) -> void:
	if target != null:
		var tr_: Dictionary = _rec(target)
		tr_["hits_taken"] = int(tr_["hits_taken"]) + hits
	if shooter == null:
		return
	var s: Dictionary = _rec(shooter)
	var models: Dictionary = before.get("models", {})
	var gone: Dictionary = before.get("units", {})
	for list in state.units:
		for u: UnitInstance in list:
			if u.owner_id == shooter.owner_id:
				continue
			for m: TeamState in u.teams:
				var was: int = int(models.get(m, m.status))
				if was == m.status:
					continue
				if m.status == TeamState.Status.DESTROYED:
					s["kills"] = int(s["kills"]) + 1
					s["points_destroyed"] = float(s["points_destroyed"]) + model_value(u)
					var w: Dictionary = s["weapons"]
					w[weapon_name] = int(w.get(weapon_name, 0)) + 1
				elif m.status == TeamState.Status.BAILED_OUT and was == TeamState.Status.OK:
					s["bails"] = int(s["bails"]) + 1
					s["points_bailed"] = float(s["points_bailed"]) + model_value(u)
			if u.is_destroyed() and not bool(gone.get(u, false)):
				s["units_destroyed"] = int(s["units_destroyed"]) + 1
				var r: Dictionary = _rec(u)
				r["destroyed_round"] = state.round_number
				r["destroyed_by"] = shooter.label
				_events.append({"round": state.round_number, "player": u.owner_id, "by_player": shooter.owner_id,
						"text": Lang.t("%s destroyed by %s") % [u.label, shooter.label]})


# ------------------------------------------------------------------ the end

## Who won when the battle is decided on points: the side that lost the smallest share of its points (-1 = a draw).
static func points_winner(state: BattleState) -> int:
	var best: int = -1
	var best_share: float = 2.0
	var tie: bool = false
	for t in state.turn_order:
		var total: int = state.team_points_total(int(t))
		var share: float = float(state.team_points_lost(int(t))) / float(total) if total > 0 else _model_share(state, int(t))
		if absf(share - best_share) < 0.0001:
			tie = true
		elif share < best_share:
			best_share = share
			best = int(t)
			tie = false
	return -1 if tie else best


## Share of the team's models destroyed (for armies without points).
static func _model_share(state: BattleState, team: int) -> float:
	var all: int = 0
	var lost: int = 0
	for p in state.team_players(team):
		for u: UnitInstance in state.units[p]:
			all += u.teams.size()
			lost += u.count_status(TeamState.Status.DESTROYED)
	return float(lost) / float(all) if all > 0 else 0.0


## The teams that still have a unit left.
static func teams_alive(state: BattleState) -> Array:
	var out: Array = []
	for t in state.turn_order:
		for p in state.team_players(int(t)):
			if not state.living(p).is_empty():
				out.append(int(t))
				break
	return out


## The whole battle as a Dictionary for the file. `winner` = team id or -1 (draw); `how` = "last" (the only side
## left), "chosen" (the players said who won), "points" (smallest share of points lost) or "draw".
func finish(state: BattleState, winner: int, how: String) -> Dictionary:
	var now: Dictionary = Time.get_datetime_dict_from_system()
	var players: Array = []
	for p in state.player_count():
		var pr: Dictionary = {"name": str(state.player_names[p]), "team": state.team_of(p), "color": state.color_hex(p),
				"nation": _nation_of(state, p), "points": state.points_total(p), "points_lost": state.points_lost(p),
				"models": 0, "models_lost": 0, "units": 0, "units_lost": 0, "dice": 0, "hits": 0, "kills": 0, "bails": 0,
				"units_destroyed": 0, "points_destroyed": 0.0}
		for u: UnitInstance in state.units[p]:
			var r: Dictionary = _rec(u)
			pr["models"] = int(pr["models"]) + u.teams.size()
			pr["models_lost"] = int(pr["models_lost"]) + u.count_status(TeamState.Status.DESTROYED)
			pr["units"] = int(pr["units"]) + 1
			if u.is_destroyed():
				pr["units_lost"] = int(pr["units_lost"]) + 1
			for k in ["dice", "hits", "kills", "bails", "units_destroyed"]:
				pr[k] = int(pr[k]) + int(r[k])
			pr["points_destroyed"] = float(pr["points_destroyed"]) + float(r["points_destroyed"])
		players.append(pr)
	var units_out: Array = []
	for list in state.units:
		for u: UnitInstance in list:
			var r: Dictionary = _rec(u).duplicate(true)
			r["models_lost"] = u.count_status(TeamState.Status.DESTROYED)
			r["destroyed"] = u.is_destroyed()
			units_out.append(r)
	var teams: Array = []
	for t in state.turn_order:
		teams.append({"team": int(t), "label": state.team_label(int(t)), "players": state.team_players(int(t))})
	var text: String = Lang.t("Draw")
	if winner >= 0:
		text = Lang.t("%s wins") % state.team_label(winner)
	return {"format": FORMAT, "version": VERSION, "id": id, "started": started,
			"ended": "%04d-%02d-%02d %02d:%02d" % [now["year"], now["month"], now["day"], now["hour"], now["minute"]],
			"minutes": int((Time.get_unix_time_from_system() - _started_unix) / 60.0),
			"rounds": state.round_number, "activations": state.activation_mode,
			"result": {"winner": winner, "how": how, "text": text},
			"teams": teams, "players": players, "units": units_out, "events": _events.duplicate(true)}


static func _nation_of(state: BattleState, p: int) -> String:
	for u: UnitInstance in state.units[p]:
		if u.data != null and u.data.nation != "":
			return u.data.nation
	return ""


# ------------------------------------------------------------------ awards

## Best-unit score of a unit record: points of enemy models destroyed + a quarter of the points of those bailed out.
static func score(r: Dictionary) -> float:
	return float(r.get("points_destroyed", 0.0)) + BAIL_WEIGHT * float(r.get("points_bailed", 0.0))


## [{"title", "label", "player", "value"}]: Best unit, Deadliest, Unit hunter, Sharpest shooting, Toughest,
## Weapon of the battle. Awards nobody earned are left out.
static func awards(record: Dictionary) -> Array:
	var units: Array = record.get("units", [])
	var out: Array = []
	var best: Dictionary = _top(units, func(r: Dictionary) -> float: return score(r) * 1000.0 + float(r["kills"]))
	if not best.is_empty() and score(best) > 0.0:
		out.append(_award(record, "best", Lang.t("Best unit"), best, Lang.t("%d destroyed, %d bailed out, %s points of enemy models") % [
				int(best["kills"]), int(best["bails"]), _num(float(best["points_destroyed"]))]))
	var deadly: Dictionary = _top(units, func(r: Dictionary) -> float: return float(r["kills"]))
	if not deadly.is_empty() and int(deadly["kills"]) > 0:
		out.append(_award(record, "deadly", Lang.t("Deadliest unit"), deadly, Lang.t("%d enemy models destroyed") % int(deadly["kills"])))
	var hunter: Dictionary = _top(units, func(r: Dictionary) -> float: return float(r["units_destroyed"]))
	if not hunter.is_empty() and int(hunter["units_destroyed"]) > 0:
		out.append(_award(record, "hunter", Lang.t("Unit hunter"), hunter, Lang.t("finished off %d enemy units") % int(hunter["units_destroyed"])))
	var sharp: Dictionary = _top(units, func(r: Dictionary) -> float:
		return float(r["hits"]) / float(r["dice"]) if int(r["dice"]) >= MIN_DICE_ACCURACY else -1.0)
	if not sharp.is_empty() and int(sharp["dice"]) >= MIN_DICE_ACCURACY and int(sharp["hits"]) > 0:
		out.append(_award(record, "sharp", Lang.t("Sharpest shooting"), sharp, Lang.t("%d hits from %d dice (%d%%)") % [
				int(sharp["hits"]), int(sharp["dice"]), roundi(100.0 * float(sharp["hits"]) / float(sharp["dice"]))]))
	var tough: Dictionary = _top(units, func(r: Dictionary) -> float:
		return float(r["hits_taken"]) if not bool(r.get("destroyed", false)) else -1.0)
	if not tough.is_empty() and int(tough["hits_taken"]) > 0 and not bool(tough.get("destroyed", false)):
		out.append(_award(record, "tough", Lang.t("Toughest unit"), tough, Lang.t("took %d hits and is still fighting") % int(tough["hits_taken"])))
	var weapon: String = ""
	var weapon_kills: int = 0
	var weapon_unit: Dictionary = {}
	for r: Dictionary in units:
		var w: Dictionary = r.get("weapons", {})
		for name: String in w:
			if int(w[name]) > weapon_kills:
				weapon_kills = int(w[name])
				weapon = name
				weapon_unit = r
	if weapon_kills > 0:
		out.append(_award(record, "weapon", Lang.t("Weapon of the battle"), weapon_unit, Lang.t("%s: %d models destroyed") % [weapon, weapon_kills]))
	return out


static func _top(units: Array, key: Callable) -> Dictionary:
	var best: Dictionary = {}
	var best_v: float = -INF
	for r: Dictionary in units:
		var v: float = key.call(r)
		if v > best_v:
			best_v = v
			best = r
	return best


static func _award(record: Dictionary, kind: String, title: String, r: Dictionary, value: String) -> Dictionary:
	var players: Array = record.get("players", [])
	var p: int = int(r.get("player", 0))
	return {"kind": kind, "title": title, "label": str(r.get("label", "")), "card": str(r.get("card", "")), "player": p,
			"player_name": str(players[p]["name"]) if p < players.size() else "", "value": value}


static func _num(v: float) -> String:
	return str(roundi(v)) if absf(v - roundf(v)) < 0.05 else "%.1f" % v


static func _pct(hits: int, dice: int) -> String:
	return "%d%%" % roundi(100.0 * float(hits) / float(dice)) if dice > 0 else "-"


# ------------------------------------------------------------------ reports (BBCode)

static func _player_tag(record: Dictionary, p: int) -> String:
	var players: Array = record.get("players", [])
	if p < 0 or p >= players.size():
		return "?"
	return "[color=%s][b]%s[/b][/color]" % [str(players[p]["color"]), TYRules.esc(str(players[p]["name"]))]


static func _cell(text: String, bold: bool = false) -> String:
	return "[cell padding=8,2,8,2]%s[/cell]" % (("[b]%s[/b]" % text) if bold else text)


## The result line of a record: "Victory: NATO (last side standing)" / "Draw".
static func result_text(record: Dictionary) -> String:
	var res: Dictionary = record.get("result", {})
	var how: String = str(res.get("how", ""))
	if int(res.get("winner", -1)) < 0:
		if how == "points":
			return Lang.t("Draw (every side lost the same share of its points)")
		if how == "last":
			return Lang.t("Draw (no side is left)")
		return Lang.t("Draw")
	var why: String = {"last": Lang.t("the only side left on the table"), "chosen": Lang.t("decided by the players"),
			"points": Lang.t("the smallest share of its points lost")}.get(how, "")
	return str(res.get("text", "")) + ((" (%s)" % why) if why != "" else "")


## The page shown at the end of a battle and for a past battle: result, every side's losses and shooting, the awards,
## every unit, and the units lost in order.
static func report_bbcode(record: Dictionary) -> String:
	var t: String = ""
	var res: Dictionary = record.get("result", {})
	var winner: int = int(res.get("winner", -1))
	t += "[font_size=26][b][color=%s]%s[/color][/b][/font_size]\n" % [WIN_COLOR if winner >= 0 else "#6b5a20", TYRules.esc(result_text(record))]
	t += "[color=#555555]%s[/color]\n\n" % (Lang.t("Played %s - %s  -  %d round(s), about %d minute(s)%s") % [
			str(record.get("started", "")), str(record.get("ended", "")).substr(11), int(record.get("rounds", 0)),
			int(record.get("minutes", 0)), Lang.t("  -  alternating activations") if bool(record.get("activations", false)) else ""])

	# ---- sides
	t += "[font_size=18][b]%s[/b][/font_size]\n" % Lang.t("Sides")
	t += "[table=9]"
	for h: String in [Lang.t("Player"), Lang.t("Side"), Lang.t("Units lost"), Lang.t("Models lost"), Lang.t("Points lost"), Lang.t("Enemy models destroyed"), Lang.t("Enemy units destroyed"), Lang.t("Dice / hits"), Lang.t("Hit rate")]:
		t += _cell(h, true)
	var players: Array = record.get("players", [])
	for p in players.size():
		var pr: Dictionary = players[p]
		var team: int = int(pr["team"])
		var side: String = ""
		for tm: Dictionary in record.get("teams", []):
			if int(tm["team"]) == team:
				side = str(tm["label"])
		var mark: String = ""
		if winner >= 0:
			mark = (" [color=%s]%s[/color]" % [WIN_COLOR, Lang.t("(won)")]) if team == winner else (" [color=%s]%s[/color]" % [LOSS_COLOR, Lang.t("(lost)")])
		t += _cell(_player_tag(record, p) + ("  [color=#555555]%s[/color]" % TYRules.esc(str(pr["nation"])) if str(pr["nation"]) != "" else ""))
		t += _cell(TYRules.esc(side) + mark)
		t += _cell("%d / %d" % [int(pr["units_lost"]), int(pr["units"])])
		t += _cell("%d / %d" % [int(pr["models_lost"]), int(pr["models"])])
		t += _cell("%d / %d" % [int(pr["points_lost"]), int(pr["points"])])
		t += _cell(str(int(pr["kills"])) + (Lang.t(" (+%d bailed out)") % int(pr["bails"]) if int(pr["bails"]) > 0 else ""))
		t += _cell(str(int(pr["units_destroyed"])))
		t += _cell("%d / %d" % [int(pr["dice"]), int(pr["hits"])])
		t += _cell(_pct(int(pr["hits"]), int(pr["dice"])))
	t += "[/table]\n\n"

	# ---- awards
	t += "[font_size=18][b]%s[/b][/font_size]\n" % Lang.t("Awards")
	var aw: Array = awards(record)
	if aw.is_empty():
		t += "[color=#555555]%s[/color]\n" % Lang.t("Nobody destroyed anything.")
	else:
		t += "[table=3]"
		for a: Dictionary in aw:
			t += _cell("[color=#8a5a00]%s[/color]" % TYRules.esc(str(a["title"])), true)
			t += _cell("[color=%s][b]%s[/b][/color]" % [_color_of(record, int(a["player"])), TYRules.esc(str(a["label"]))])
			t += _cell(TYRules.esc(str(a["value"])))
		t += "[/table]\n"
	t += "\n"

	# ---- units
	t += "[font_size=18][b]%s[/b][/font_size]\n" % Lang.t("Every unit")
	t += "[table=8]"
	for h: String in [Lang.t("Unit"), Lang.t("Models left"), Lang.t("Destroyed"), Lang.t("Bailed out"), Lang.t("Units finished"), Lang.t("Dice / hits"), Lang.t("Hits taken"), Lang.t("Best-unit score")]:
		t += _cell(h, true)
	var units: Array = (record.get("units", []) as Array).duplicate()
	units.sort_custom(func(a: Dictionary, b: Dictionary) -> bool:
		if int(a["player"]) != int(b["player"]):
			return int(a["player"]) < int(b["player"])
		return score(a) > score(b))
	for r: Dictionary in units:
		var left: int = int(r["models"]) - int(r.get("models_lost", 0))
		var name: String = "[color=%s]%s[/color]" % [_color_of(record, int(r["player"])), TYRules.esc(str(r["label"]))]
		if bool(r.get("destroyed", false)):
			name = "[s]%s[/s]" % name
		t += _cell(name)
		t += _cell(("[color=%s]%s[/color]" % [LOSS_COLOR, Lang.t("destroyed")]) if bool(r.get("destroyed", false)) else "%d / %d" % [left, int(r["models"])])
		t += _cell(str(int(r["kills"])))
		t += _cell(str(int(r["bails"])))
		t += _cell(str(int(r["units_destroyed"])))
		t += _cell("%d / %d" % [int(r["dice"]), int(r["hits"])])
		t += _cell(str(int(r["hits_taken"])))
		t += _cell(_num(score(r)))
	t += "[/table]\n\n"

	# ---- units lost, in order
	var events: Array = record.get("events", [])
	t += "[font_size=18][b]%s[/b][/font_size]\n" % Lang.t("Units destroyed, in order")
	if events.is_empty():
		t += "[color=#555555]%s[/color]\n" % Lang.t("No unit was destroyed by shooting, bombardments or assaults.")
	for e: Dictionary in events:
		t += Lang.t("Round %d: %s") % [int(e["round"]), "[color=%s]%s[/color]" % [_color_of(record, int(e.get("player", 0))), TYRules.esc(str(e["text"]))]] + "\n"
	return t


static func _color_of(record: Dictionary, p: int) -> String:
	var players: Array = record.get("players", [])
	return str(players[p]["color"]) if p >= 0 and p < players.size() else "#111111"


## One line for the list of past battles: "2026-11-22 15:30  Anna vs Ben  -  Anna wins".
static func summary_line(record: Dictionary) -> String:
	var sides: PackedStringArray = []
	for tm: Dictionary in record.get("teams", []):
		sides.append(str(tm["label"]))
	return "%s   %s   -   %s" % [str(record.get("started", "")), Lang.t(" vs ").join(sides), result_text(record).get_slice(" (", 0)]


## The statistics of every saved battle: battles, rounds, results per player and nation, the cards that destroyed
## most and won Best unit most often, dice and hit rate.
static func global_bbcode(records: Array) -> String:
	if records.is_empty():
		return "[color=#555555]%s[/color]" % Lang.t("No battle has been saved yet. Battles are saved when they end (the 'End battle' button, or when only one side is left).")
	var t: String = ""
	var rounds: int = 0
	var draws: int = 0
	var minutes: int = 0
	var dice: int = 0
	var hits: int = 0
	var kills: int = 0
	var by_player: Dictionary = {}       # name -> {battles, wins, losses, draws, kills, lost, points_destroyed, points_lost, dice, hits}
	var by_nation: Dictionary = {}       # nation -> {battles, wins, losses, draws}
	var by_card: Dictionary = {}         # card name -> {kills, best, battles, units_destroyed}
	for rec: Dictionary in records:
		rounds += int(rec.get("rounds", 0))
		minutes += int(rec.get("minutes", 0))
		var winner: int = int((rec.get("result", {}) as Dictionary).get("winner", -1))
		if winner < 0:
			draws += 1
		for pr: Dictionary in rec.get("players", []):
			var key: String = str(pr["name"])
			var e: Dictionary = by_player.get(key, {"battles": 0, "wins": 0, "losses": 0, "draws": 0, "kills": 0, "lost": 0,
					"points_destroyed": 0.0, "points_lost": 0, "dice": 0, "hits": 0})
			e["battles"] = int(e["battles"]) + 1
			var outcome: String = "draws" if winner < 0 else ("wins" if int(pr["team"]) == winner else "losses")
			e[outcome] = int(e[outcome]) + 1
			e["kills"] = int(e["kills"]) + int(pr["kills"])
			e["lost"] = int(e["lost"]) + int(pr["models_lost"])
			e["points_destroyed"] = float(e["points_destroyed"]) + float(pr["points_destroyed"])
			e["points_lost"] = int(e["points_lost"]) + int(pr["points_lost"])
			e["dice"] = int(e["dice"]) + int(pr["dice"])
			e["hits"] = int(e["hits"]) + int(pr["hits"])
			by_player[key] = e
			dice += int(pr["dice"])
			hits += int(pr["hits"])
			kills += int(pr["kills"])
			var nation: String = str(pr["nation"]) if str(pr["nation"]) != "" else Lang.t("(no nation)")
			var n: Dictionary = by_nation.get(nation, {"battles": 0, "wins": 0, "losses": 0, "draws": 0})
			n["battles"] = int(n["battles"]) + 1
			n[outcome] = int(n[outcome]) + 1
			by_nation[nation] = n
		var best: Array = awards(rec)
		var best_label: String = str(best[0]["card"]) if not best.is_empty() and str(best[0]["kind"]) == "best" else ""
		var seen: Dictionary = {}
		for r: Dictionary in rec.get("units", []):
			var c: String = str(r["card"])
			var ce: Dictionary = by_card.get(c, {"kills": 0, "best": 0, "battles": 0, "units_destroyed": 0, "nation": str(r.get("nation", ""))})
			ce["kills"] = int(ce["kills"]) + int(r["kills"])
			ce["units_destroyed"] = int(ce["units_destroyed"]) + int(r["units_destroyed"])
			if not seen.has(c):
				seen[c] = true
				ce["battles"] = int(ce["battles"]) + 1
				if c == best_label:
					ce["best"] = int(ce["best"]) + 1
			by_card[c] = ce

	t += "[font_size=26][b]%s[/b][/font_size]\n" % Lang.t("Every saved battle")
	t += Lang.t("%d battle(s), %d draw(s), %d round(s) in all (%s a battle), about %d hour(s) of play.") % [
			records.size(), draws, rounds, _num(float(rounds) / float(records.size())), roundi(minutes / 60.0)] + "\n"
	t += Lang.t("%d enemy models destroyed; %d to-hit dice rolled, %d hits (%s).") % [kills, dice, hits, _pct(hits, dice)] + "\n\n"

	t += "[font_size=18][b]%s[/b][/font_size]\n[table=8]" % Lang.t("Players")
	for h: String in [Lang.t("Player"), Lang.t("Battles"), Lang.t("Won"), Lang.t("Lost"), Lang.t("Drawn"), Lang.t("Models destroyed / lost"), Lang.t("Points destroyed / lost"), Lang.t("Hit rate")]:
		t += _cell(h, true)
	var names: Array = by_player.keys()
	names.sort_custom(func(a: String, b: String) -> bool:
		var ea: Dictionary = by_player[a]
		var eb: Dictionary = by_player[b]
		if int(ea["wins"]) != int(eb["wins"]):
			return int(ea["wins"]) > int(eb["wins"])
		return int(ea["battles"]) > int(eb["battles"]))
	for name: String in names:
		var e: Dictionary = by_player[name]
		t += _cell(TYRules.esc(name), true)
		t += _cell(str(e["battles"])) + _cell(str(e["wins"])) + _cell(str(e["losses"])) + _cell(str(e["draws"]))
		t += _cell("%d / %d" % [int(e["kills"]), int(e["lost"])])
		t += _cell("%s / %d" % [_num(float(e["points_destroyed"])), int(e["points_lost"])])
		t += _cell(_pct(int(e["hits"]), int(e["dice"])))
	t += "[/table]\n\n"

	t += "[font_size=18][b]%s[/b][/font_size]\n[table=5]" % Lang.t("Nations")
	for h: String in [Lang.t("Nation"), Lang.t("Times played"), Lang.t("Won"), Lang.t("Lost"), Lang.t("Win rate")]:
		t += _cell(h, true)
	var nations: Array = by_nation.keys()
	nations.sort_custom(func(a: String, b: String) -> bool: return int(by_nation[a]["wins"]) > int(by_nation[b]["wins"]))
	for nation: String in nations:
		var n: Dictionary = by_nation[nation]
		t += _cell(TYRules.esc(nation), true) + _cell(str(n["battles"])) + _cell(str(n["wins"])) + _cell(str(n["losses"]))
		t += _cell(_pct(int(n["wins"]), int(n["battles"])))
	t += "[/table]\n\n"

	t += "[font_size=18][b]%s[/b][/font_size]\n[table=5]" % Lang.t("Deadliest cards")
	for h: String in [Lang.t("Card"), Lang.t("Battles"), Lang.t("Models destroyed"), Lang.t("Units finished"), Lang.t("Best unit")]:
		t += _cell(h, true)
	var cards: Array = by_card.keys()
	cards.sort_custom(func(a: String, b: String) -> bool:
		if int(by_card[a]["kills"]) != int(by_card[b]["kills"]):
			return int(by_card[a]["kills"]) > int(by_card[b]["kills"])
		return int(by_card[a]["best"]) > int(by_card[b]["best"]))
	var shown: int = 0
	for c: String in cards:
		var ce: Dictionary = by_card[c]
		if int(ce["kills"]) <= 0 and int(ce["best"]) <= 0:
			continue
		shown += 1
		if shown > 15:
			break
		t += _cell(TYRules.esc(c) + ("  [color=#555555]%s[/color]" % TYRules.esc(str(ce["nation"])) if str(ce["nation"]) != "" else ""))
		t += _cell(str(ce["battles"])) + _cell(str(ce["kills"])) + _cell(str(ce["units_destroyed"]))
		t += _cell(Lang.t("%d time(s)") % int(ce["best"]) if int(ce["best"]) > 0 else "-")
	t += "[/table]\n"
	if shown == 0:
		t += "[color=#555555]%s[/color]\n" % Lang.t("No card has destroyed anything yet.")
	return t


# ------------------------------------------------------------------ files

## Where the battles are saved: user://battle_stats (also from the editor: they are the user's, not project data).
static func folder() -> String:
	return dir_override if dir_override != "" else "user://battle_stats"


static func folder_global() -> String:
	return ProjectSettings.globalize_path(folder())


## Writes `record` as battle_<id>.json (the same battle ended again replaces its file). -> the path, "" on failure.
static func save_record(record: Dictionary) -> String:
	DirAccess.make_dir_recursive_absolute(folder())
	var path: String = folder().path_join("battle_%s.json" % str(record.get("id", "unknown")))
	var f: FileAccess = FileAccess.open(path, FileAccess.WRITE)
	if f == null:
		push_warning("BattleStats: cannot write %s" % path)
		return ""
	f.store_string(JSON.stringify(record, "\t"))
	f.close()
	return path


## Every saved battle, newest first; each record gets "_path" (its file).
static func list() -> Array:
	var out: Array = []
	var dir: DirAccess = DirAccess.open(folder())
	if dir == null:
		return out
	for name in dir.get_files():
		if not name.begins_with("battle_") or not name.ends_with(".json"):
			continue
		var path: String = folder().path_join(name)
		var data: Variant = JSON.parse_string(FileAccess.get_file_as_string(path))
		if data is Dictionary and str((data as Dictionary).get("format", "")) == FORMAT:
			var rec: Dictionary = data
			rec["_path"] = path
			out.append(rec)
	out.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return str(a.get("id", "")) > str(b.get("id", "")))
	return out


static func delete(path: String) -> bool:
	return DirAccess.remove_absolute(path) == OK
