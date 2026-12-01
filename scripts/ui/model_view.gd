class_name ModelView
extends SubViewportContainer
## Live 3D view of a card's model (CardModels), in the card window (UnitSheet) and in ModelViewerDialog.
## Looks like the card picture (blender_render.py): the card's camera angle and turret turn (index.json pose), its
## three softbox lights turning with the camera (key / fill / top, strength = the pose's "key"), white ambient
## light, "Standard" colours (linear tonemap), an 85 mm lens, the card sky and moss ground.
## Mouse: drag = turn around the model, right / middle drag = move it, wheel = zoom, double-click = centre again.
## The settings are shared by every view and kept in user://model_viewer.cfg (setting / set_setting).
## Model axes: Y up, the vehicle's front = +X, its left = -Z (Blender X, Y, Z = Godot X, -Z, Y).

signal model_loaded(ok: bool)
signal settings_applied                 # a setting changed (by any view or ModelViewerDialog)

const FILE := "user://model_viewer.cfg"
const SECTION := "view2"
const DEFAULTS := {
	"yaw": -48.0,             # camera direction, degrees: 0 = in front of the vehicle, negative = its right side
	"pitch": 0.0,             # camera height, degrees
	"zoom": 1.0,              # 1 = the model fills the view; bigger = further away
	"fov": 14.0,              # lens, degrees (the card pictures: 85 mm)
	"card_angle": true,       # open every card at its picture's camera angle
	"card_turret": true,      # turret turned as on the card picture
	"turret_yaw": 0.0,        # turret turned further, degrees (positive = to the left), from the card's / straight
	"gun_elevation": 0.0,     # main gun raised (positive) / lowered, degrees, about its trunnion
	"light_yaw": 0.0,         # the lights turned away from the card set-up, degrees
	"light_energy": 1.0,      # x the card's light strength
	"ambient": 0.13,          # white ambient light (the render's world light, measured against the card pictures)
	"exposure": 1.0,
	"shadows": true,
	"ground": true,
	"card_sky": true,         # the card picture's own sky (else the two sky colours)
	"card_grass": true,       # the card pictures' moss (else a plain ground colour)
	"grass_cards": true,      # the ground as overlapping grass cards (the bases' blade images) instead of moss shells
	"sky_top": Color8(88, 146, 210),
	"sky_horizon": Color8(186, 212, 236),
	"ground_color": Color(0.10, 0.14, 0.04),   # moss (lit by the softboxes it shows like the card's)
	"auto_rotate": false,
	"spin_speed": 20.0,       # degrees per second
	"wireframe": false,
}
const CARD_ANGLE := ["yaw", "pitch", "zoom", "fov"]
## blender_render.py softboxes: direction from the vehicle (cam_side, forward, up) and power (key 60, fill 18,
## top 25 in the render; here key x 1.15 and fill x 0.75, measured: a directional light has no softbox wrap)
const SOFTBOXES := [[0.7, 0.4, 1.1, 69.0], [-0.9, 0.2, 0.5, 13.5], [0.0, -0.3, 1.0, 25.0]]
## Blender area light of power P at distance d with energy P*d^2 -> irradiance P/pi; Lambert -> albedo*P/pi^2.
## x 0.8: measured against the card pictures (the render's dark wash in the recesses and the large softboxes'
## falloff are not reproduced). With little ambient light this matches the vehicles' mean brightness and most
## of their contrast (2026-11-28: 7 vehicle cards, model pixels only).
const LIGHT_SCALE := 0.8 / (PI * PI)
## Every softbox casts a soft shadow, like the render's: the light's angular size (degrees; PCSS penumbra).
## Matched against the card pictures: the model's lighting correlates 0.84 -> 0.92 with them (key shadow only,
## hard -> all three, soft).
const SOFTBOX_ANGLE := 25.0

static var _settings: Dictionary = {}
static var _loaded: bool = false
static var _views: Array = []           # WeakRef of every view: they follow setting changes
static var _save_pending: bool = false
static var _team_of: Dictionary = {}    # card id -> the infantry team option shown (every view of the card)

var card_id: String = ""
var overrides: Dictionary = {}          # this view's own settings (render_picture), over the shared ones
var card: Dictionary = {}               # the card's index.json entry (pose ...)
var _viewport: SubViewport
var _camera: Camera3D
var _lights: Array = []                 # DirectionalLight3D: key, fill, top
var _env: Environment
var _sky_mat: ShaderMaterial
var _ground: MeshInstance3D
var _moss: Node3D
var _field: MultiMeshInstance3D            # the grass-card ground ("grass_cards")
var _holder: Node3D
var _model: Node3D
var _status: Label
var _aabb: AABB = AABB(Vector3(-2, 0, -1), Vector3(4, 2, 2))
var _pan: Vector3 = Vector3.ZERO
var _frame_offset: Vector3 = Vector3.ZERO   # the card picture's framing: point looked at - the box's middle
var _spin: float = 0.0
var _dragging: int = 0
var _dirty: bool = false
var _press_at: Vector2 = Vector2.ZERO      # where the left button went down (a click = released close by)
var _picked: Node3D = null                 # the highlighted infantryman (InfantryRig): click him again for the menu
var _menu: PopupPanel = null


## A view inside a plain Control that fills its place. Use this inside containers: a stretched SubViewportContainer
## never gets smaller than its viewport, so straight in a container it keeps growing past the window.
static func framed(view: ModelView) -> Control:
	var c: Control = Control.new()
	c.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	c.size_flags_vertical = Control.SIZE_EXPAND_FILL
	c.custom_minimum_size = Vector2(200, 150)
	view.set_anchors_preset(Control.PRESET_FULL_RECT)
	c.add_child(view)
	return c


## True when 3D views can be shown (not in a headless run such as the smoke test).
static func available() -> bool:
	return DisplayServer.get_name() != "headless"


static func _ensure() -> void:
	if _loaded:
		return
	_loaded = true
	_settings = DEFAULTS.duplicate()
	var cfg: ConfigFile = ConfigFile.new()
	if cfg.load(FILE) == OK:
		for k: String in DEFAULTS:
			var v: Variant = cfg.get_value(SECTION, k, DEFAULTS[k])
			if typeof(v) == typeof(DEFAULTS[k]) or (DEFAULTS[k] is float and v is int):
				_settings[k] = v


static func setting(key: String) -> Variant:
	_ensure()
	return _settings.get(key, DEFAULTS.get(key))


## Changes one setting, saves the file (unless `store` is false) and updates every open view.
## A setting for this view: its own override (a picture being rendered), else the shared one.
func _opt(key: String) -> Variant:
	return overrides[key] if overrides.has(key) else setting(key)


static func set_setting(key: String, value: Variant, store: bool = true) -> void:
	_ensure()
	_settings[key] = value
	if store:
		save()
	_refresh_all()


static func save() -> void:
	_ensure()
	var cfg: ConfigFile = ConfigFile.new()
	cfg.load(FILE)
	for k: String in _settings:
		cfg.set_value(SECTION, k, _settings[k])
	cfg.save(FILE)


## Every setting back to the start.
static func reset_all() -> void:
	_settings = DEFAULTS.duplicate()
	_loaded = true
	save()
	_refresh_all()


static func _refresh_all() -> void:
	var live: Array = []
	for w: WeakRef in _views:
		var v: ModelView = w.get_ref() as ModelView
		if v != null:
			live.append(w)
			v.apply_settings()
			v.settings_applied.emit()
	_views = live


## When the program quits (CardModels.release): the shared shaders go while the renderer is still there.
static func release() -> void:
	CardScenery.release()
	_views.clear()


## The infantry team option shown for a card (CardModels.teams index; the card picture's team until changed).
static func team_of(id: String) -> int:
	return int(_team_of.get(id, int(CardModels.info(id).get("team", 0))))


## Shows another team option of an infantry card in every view of that card.
static func set_team(id: String, index: int) -> void:
	_team_of[id] = index
	for w: WeakRef in _views:
		var v: ModelView = w.get_ref() as ModelView
		if v != null and v.card_id == id and v.is_inside_tree():
			v.reload()
			v.settings_applied.emit()


## A drop-down of the card's team options (null when it has fewer than two): "M249 SAW team ... x4", the card
## picture's one marked. Follows the view (`view.settings_applied`) and switches every view of the card.
static func team_picker(view: ModelView) -> OptionButton:
	var opts: Array = CardModels.teams(view.card_id)
	if opts.size() < 2:
		return null
	var ob: OptionButton = OptionButton.new()
	ob.focus_mode = Control.FOCUS_NONE
	ob.tooltip_text = "Which team of the card stands on the base"
	for t: Dictionary in opts:
		var text: String = "%s  x%d" % [str(t.get("name", "")), int(t.get("count", 1))]
		if bool(t.get("main", false)):
			text += "  " + Lang.t("(card picture)")
		ob.add_item(text)
	UIUtil.narrow(ob, 230.0)
	ob.select(team_of(view.card_id))
	ob.item_selected.connect(func(i: int) -> void: ModelView.set_team(view.card_id, i))
	view.settings_applied.connect(func() -> void:
		if is_instance_valid(ob):
			ob.select(ModelView.team_of(view.card_id)))
	return ob


## Every open view puts its HQ commander where his fix now says (CardModels.set_commander_fix), live.
static func refit_commanders() -> void:
	for w: WeakRef in _views:
		var v: ModelView = w.get_ref() as ModelView
		if v != null and v._model != null:
			CardModels.place_commander(v._model)
			v.apply_settings()                      # turns the turret again: the figure goes with it


## Every open view loads its model again (after "card_turret" changed).
static func reload_all() -> void:
	for w: WeakRef in _views:
		var v: ModelView = w.get_ref() as ModelView
		if v != null and v.is_inside_tree():
			v.reload()


static func _timed_save() -> void:
	_save_pending = false
	save()


func setup(id: String) -> ModelView:
	card_id = id
	card = CardModels.info(id)
	stretch = true
	mouse_filter = Control.MOUSE_FILTER_STOP
	focus_mode = Control.FOCUS_NONE
	mouse_default_cursor_shape = Control.CURSOR_MOVE
	tooltip_text = "Drag to turn the model, right-drag to move it, mouse wheel to zoom, double-click to centre it." \
			+ " Click a soldier to select him, click him again to change his model or pose."
	_viewport = SubViewport.new()
	_viewport.own_world_3d = true
	_viewport.msaa_3d = Viewport.MSAA_4X
	_viewport.handle_input_locally = false
	_viewport.positional_shadow_atlas_size = 0
	add_child(_viewport)
	var world: Node3D = Node3D.new()
	_viewport.add_child(world)
	_sky_mat = ShaderMaterial.new()
	_sky_mat.shader = CardScenery.shader("sky")
	var sky: Sky = Sky.new()
	sky.sky_material = _sky_mat
	_env = Environment.new()
	_env.background_mode = Environment.BG_SKY
	_env.sky = sky
	_env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	_env.ambient_light_color = Color(0.95, 0.94, 0.92).linear_to_srgb()     # the render's world colour (linear)
	_env.reflected_light_source = Environment.REFLECTION_SOURCE_DISABLED
	_env.tonemap_mode = Environment.TONE_MAPPER_LINEAR                       # Blender "Standard" view
	var we: WorldEnvironment = WorldEnvironment.new()
	we.environment = _env
	world.add_child(we)
	for i in SOFTBOXES.size():
		var l: DirectionalLight3D = DirectionalLight3D.new()
		l.shadow_blur = 3.0                         # big softboxes: soft shadows
		l.light_angular_distance = SOFTBOX_ANGLE
		l.directional_shadow_mode = DirectionalLight3D.SHADOW_PARALLEL_2_SPLITS
		l.light_specular = 0.6
		world.add_child(l)
		_lights.append(l)
	_camera = Camera3D.new()
	_camera.current = true
	world.add_child(_camera)
	_moss = CardScenery.make_moss()
	world.add_child(_moss)
	_field = CardScenery.make_grass_field()
	world.add_child(_field)
	_ground = MeshInstance3D.new()
	var plane: PlaneMesh = PlaneMesh.new()
	plane.size = Vector2(1, 1)
	_ground.mesh = plane
	var gm: ShaderMaterial = ShaderMaterial.new()
	gm.shader = CardScenery.shader("ground")
	_ground.material_override = gm
	_ground.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	world.add_child(_ground)
	_holder = Node3D.new()
	world.add_child(_holder)
	_status = Label.new()
	_status.text = "Loading the 3D model..."
	_status.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	_status.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	_status.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	_status.set_anchors_preset(Control.PRESET_FULL_RECT)
	_status.mouse_filter = Control.MOUSE_FILTER_IGNORE
	_status.add_theme_color_override("font_color", Color(0.15, 0.15, 0.15))
	add_child(_status)
	_views.append(weakref(self))
	resized.connect(apply_settings)            # the fit depends on the view's shape
	apply_settings()
	return self


func _ready() -> void:
	if card_id != "" and _model == null:
		_load()


func _load() -> void:
	CardModels.load_model(card_id, _on_loaded, bool(_opt("card_turret")), team_of(card_id))


## Loads the model again (the turret setting changed).
func reload() -> void:
	if _model != null:
		_holder.remove_child(_model)               # out now: a model in memory is added back this frame
		_model.queue_free()
		_model = null
	_load()


func _on_loaded(node: Node3D, info: Dictionary, error: String) -> void:
	if not is_instance_valid(self) or not is_inside_tree():
		if node != null:
			node.queue_free()
		return
	if node == null:
		_status.text = error
		_status.visible = true
		model_loaded.emit(false)
		return
	card = info
	_model = node
	_picked = null
	_holder.add_child(node)
	_aabb = CardModels.bounds(_holder)
	_status.visible = false
	if not overrides.is_empty():                   # a picture being rendered: the card's angle, the shared views kept
		overrides.merge(card_pose(), true)
	elif bool(_opt("card_angle")) and _dragging == 0:
		use_card_angle(false)
	apply_settings()
	model_loaded.emit(true)


## The card picture's camera: its angle and height (from the card's pose), the lens, zoom 1.
func card_pose() -> Dictionary:
	var pose: Dictionary = card.get("pose", {})
	return {"yaw": float(pose.get("azimuth", DEFAULTS["yaw"])), "pitch": float(pose.get("elevation", DEFAULTS["pitch"])),
			"zoom": 1.0, "fov": DEFAULTS["fov"]}


func use_card_angle(store: bool = true) -> void:
	_ensure()
	var p: Dictionary = card_pose()
	for k: String in p:
		_settings[k] = p[k]
	_pan = Vector3.ZERO
	_spin = 0.0
	if store:
		save()
	_refresh_all()


## The shown model's main gun limits ({} = none or not loaded yet; CardModels.gun_limits).
func gun_limits() -> Dictionary:
	return CardModels.gun_limits(_model) if _model != null else {}


func has_model() -> bool:
	return _model != null


func viewport() -> SubViewport:
	return _viewport


## Puts the camera, lights, ground and sky where the settings say.
func apply_settings() -> void:
	if _camera == null:
		return
	if _model != null:                             # turret: the card picture's turn (or straight) + the setting
		var rig: Dictionary = CardModels.turret_rig(_model)
		if not rig.is_empty():
			var card_yaw: float = float(rig["card_yaw"]) if bool(_opt("card_turret")) else 0.0
			CardModels.turn_turret(_model, card_yaw + float(_opt("turret_yaw")), float(_opt("gun_elevation")))
	var radius: float = maxf(_aabb.size.length() * 0.5, 0.1)
	var fov: float = clampf(float(_opt("fov")), 5.0, 100.0)
	var dist: float = _card_distance(fov) * clampf(float(_opt("zoom")), 0.1, 10.0)   # sets _frame_offset
	var target: Vector3 = _aabb.get_center() + _frame_offset + _pan
	var yaw: float = float(_opt("yaw")) + _spin
	var pitch: float = clampf(float(_opt("pitch")), -80.0, 89.0)
	var length: float = maxf(_aabb.size.x, _aabb.size.z)
	_camera.fov = fov
	_camera.near = maxf(dist * 0.01, 0.01)
	_camera.far = dist + length * CardScenery.FAR_PER_LENGTH * 1.5
	var eye: Vector3 = target + _dir(yaw, pitch) * dist
	var floor_y: float = _aabb.position.y + radius * 0.03
	if bool(_opt("ground")) and not bool(card.get("air", false)) and eye.y < floor_y:
		eye.y = floor_y                            # never under the ground (it would hide the model)
	_camera.look_at_from_position(eye, target, Vector3.UP)
	# the card's softboxes, turning with the camera like blender_render.py (az = the camera's azimuth)
	var side: Vector3 = _dir(yaw + float(_opt("light_yaw")), 0.0)
	var fwd: Vector3 = Vector3.RIGHT
	var k: float = float(card.get("pose", {}).get("key", 0.8)) * float(_opt("light_energy")) * LIGHT_SCALE
	for i in _lights.size():
		var b: Array = SOFTBOXES[i]
		var to_light: Vector3 = (side * float(b[0]) + fwd * float(b[1]) + Vector3.UP * float(b[2])).normalized()
		var l: DirectionalLight3D = _lights[i]
		var up: Vector3 = Vector3.UP if absf(to_light.y) < 0.99 else Vector3.RIGHT
		l.look_at_from_position(target + to_light * radius * 4.0, target, up)
		l.light_energy = float(b[3]) * k
		l.shadow_enabled = bool(_opt("shadows"))
		l.directional_shadow_max_distance = dist + radius * 3.0
	# sky: the card picture's own (or the two colours), behind everything and wherever the ground fades out
	var sky_tex: Texture2D = CardModels.card_texture(card_id, "sky") if bool(_opt("card_sky")) else null
	var aspect: float = size.x / size.y if size.y > 1.0 else 1.9
	var top: Color = _opt("sky_top")
	var horizon: Color = _opt("sky_horizon")
	CardScenery.set_sky(_sky_mat, sky_tex, top, horizon, aspect)
	_env.ambient_light_energy = float(_opt("ambient"))
	_env.tonemap_exposure = float(_opt("exposure"))
	var ground: bool = bool(_opt("ground")) and not bool(card.get("air", false))   # aircraft: sky only, like the cards
	var grass: bool = ground and bool(_opt("card_grass"))
	_moss.visible = grass
	var cards: bool = grass and bool(_opt("grass_cards")) and CardScenery.grass_atlas() != null
	_field.visible = cards
	if grass:
		CardScenery.place_moss(_moss, _aabb)
		for i in _moss.get_child_count():
			var mi: MeshInstance3D = _moss.get_child(i)
			mi.visible = i == 0 or not cards              # grass cards: only the moss ground layer under them
			CardScenery.set_sky(mi.material_override as ShaderMaterial, sky_tex, top, horizon, aspect)
	if cards:
		CardScenery.place_grass_field(_field, _aabb, dist / clampf(float(_opt("zoom")), 0.1, 10.0))
		CardScenery.set_sky(_field.material_override as ShaderMaterial, sky_tex, top, horizon, aspect)
	_ground.visible = ground and not grass
	_ground.scale = Vector3(radius * 200.0, 1.0, radius * 200.0)
	_ground.position = Vector3(_aabb.get_center().x, _aabb.position.y - 0.005, _aabb.get_center().z)
	var gm: ShaderMaterial = _ground.material_override as ShaderMaterial
	gm.set_shader_parameter("ground_color", _opt("ground_color"))
	CardScenery.set_sky(gm, sky_tex, top, horizon, aspect)
	gm.set_shader_parameter("centre", Vector2(_aabb.get_center().x, _aabb.get_center().z))
	gm.set_shader_parameter("inner", radius * 2.0)
	gm.set_shader_parameter("outer", radius * 25.0)
	_viewport.debug_draw = Viewport.DEBUG_DRAW_WIREFRAME if bool(_opt("wireframe")) else Viewport.DEBUG_DRAW_DISABLED
	set_process(bool(_opt("auto_rotate")))


## Camera distance that frames the model like its card picture (blender_render.py: the box's corners fill 90 % of
## the width / 80 % of the height, x the pose's zoom), worked out from the card's angle - so it stays the same
## while the model is turned. Like the render it also moves the point looked at (_frame_offset) until the box's
## projected middle sits at the middle of the width and at frame_y of the height. Depends on the view's shape
## and the lens.
func _card_distance(fov: float) -> float:
	var pose: Dictionary = card.get("pose", {})
	var zoom: float = float(pose.get("zoom", 1.0))
	var f: Array = pose.get("fill", [0.9, 0.8])           # infantry cards: 0.92 / 0.82 (build_cards.card_job)
	var fill: Vector2 = Vector2(float(f[0]), float(f[1])) * zoom
	var aspect: float = size.x / size.y if size.y > 1.0 else 1.9
	aspect = minf(aspect, 912.0 / 476.0)                 # a wider view than the card picture: frame by its height
	var tan_v: float = tan(deg_to_rad(fov) * 0.5)
	var tan_h: float = tan_v * aspect
	var d: Vector3 = _dir(float(pose.get("azimuth", DEFAULTS["yaw"])), float(pose.get("elevation", DEFAULTS["pitch"])))
	var centre: Vector3 = _aabb.get_center()
	var target: Vector3 = centre
	var frame_y: float = float(pose.get("frame_y", 0.5))
	var dist: float = maxf(_aabb.size.length(), 0.2) * 4.0
	for _i in 6:
		var eye: Vector3 = target + d * dist
		var basis: Basis = Basis.looking_at(target - eye, Vector3.UP)
		var lo: Vector2 = Vector2(INF, INF)
		var hi: Vector2 = Vector2(-INF, -INF)
		for c in 8:
			var q: Vector3 = basis.inverse() * (_aabb.get_endpoint(c) - eye)
			var s: Vector2 = Vector2(q.x, q.y) / maxf(-q.z, 0.001)
			lo = Vector2(minf(lo.x, s.x), minf(lo.y, s.y))
			hi = Vector2(maxf(hi.x, s.x), maxf(hi.y, s.y))
		var k: float = maxf((hi.x - lo.x) / (2.0 * tan_h) / fill.x, (hi.y - lo.y) / (2.0 * tan_v) / fill.y)
		# blender_render.py: target moved by (box middle - frame point) x the visible size at this distance
		var mid: Vector2 = (lo + hi) * 0.5
		target += basis.x * (mid.x * dist) + basis.y * ((mid.y - (frame_y - 0.5) * 2.0 * tan_v) * dist)
		dist *= k
	_frame_offset = target - centre
	return dist


## Direction from the target towards the camera / light: yaw 0 = in front (+X), positive = towards the left (-Z).
static func _dir(yaw_deg: float, pitch_deg: float) -> Vector3:
	var y: float = deg_to_rad(yaw_deg)
	var p: float = deg_to_rad(pitch_deg)
	return Vector3(cos(y), 0.0, -sin(y)) * cos(p) + Vector3.UP * sin(p)


func _process(delta: float) -> void:
	if _dragging == 0:
		_spin = fmod(_spin + float(_opt("spin_speed")) * delta, 360.0)
		apply_settings()


## Centres the model again (the move made with the right mouse button is undone).
func recentre() -> void:
	_pan = Vector3.ZERO
	apply_settings()


func _gui_input(event: InputEvent) -> void:
	var mb: InputEventMouseButton = event as InputEventMouseButton
	if mb != null:
		if mb.pressed and mb.double_click and mb.button_index == MOUSE_BUTTON_LEFT:
			_press_at = mb.position
			if _man_at(mb.position) == null:        # on a soldier the clicks pick him (below), no re-centring
				recentre()
			accept_event()
			return
		if mb.button_index == MOUSE_BUTTON_LEFT and mb.pressed:
			_press_at = mb.position
		elif mb.button_index == MOUSE_BUTTON_LEFT and not mb.pressed and mb.position.distance_to(_press_at) < 5.0:
			_on_click(mb.position)
		if mb.button_index == MOUSE_BUTTON_WHEEL_UP or mb.button_index == MOUSE_BUTTON_WHEEL_DOWN:
			if mb.pressed:
				var k: float = 0.9 if mb.button_index == MOUSE_BUTTON_WHEEL_UP else 1.0 / 0.9
				_settings["zoom"] = clampf(float(_opt("zoom")) * k, 0.2, 6.0)
				_refresh_all()
				if not _save_pending:
					_save_pending = true
					get_tree().create_timer(0.8).timeout.connect(ModelView._timed_save)
			accept_event()
			return
		if mb.button_index in [MOUSE_BUTTON_LEFT, MOUSE_BUTTON_RIGHT, MOUSE_BUTTON_MIDDLE]:
			if mb.pressed:
				_dragging = mb.button_index
			elif mb.button_index == _dragging:
				_dragging = 0
				if _dirty:
					_dirty = false
					save()
			accept_event()
		return
	var mm: InputEventMouseMotion = event as InputEventMouseMotion
	if mm == null or _dragging == 0:
		return
	if _dragging == MOUSE_BUTTON_LEFT:
		_settings["yaw"] = wrapf(float(_opt("yaw")) - mm.relative.x * 0.4, -180.0, 180.0)
		_settings["pitch"] = clampf(float(_opt("pitch")) + mm.relative.y * 0.3, -80.0, 89.0)
		_dirty = true
		_refresh_all()
	else:
		var radius: float = maxf(_aabb.size.length() * 0.5, 0.1)
		var k: float = radius * 2.2 * float(_opt("zoom")) / maxf(size.y, 1.0)
		var b: Basis = _camera.global_transform.basis
		_pan += (-b.x * mm.relative.x + b.y * mm.relative.y) * k
		apply_settings()
	accept_event()


## The view as a picture (what the camera sees now).
func snapshot() -> Image:
	return _viewport.get_texture().get_image()


const PICTURE_SIZE := Vector2i(912, 476)   # the card pictures (card_render.RES; CardFace's picture box x 2)

## Renders the card's picture the way the card pictures are made: the card's own camera angle, sky and ground and
## the default look, at PICTURE_SIZE, in a view of its own off screen (the open views and their settings are not
## touched). The model is as set now: turret direction, gun elevation, the infantry team option and its soldiers.
## Calls `done(image or null)` a few frames later. `host`: any node in the tree (the view is put under it).
static func render_picture(id: String, host: Node, done: Callable) -> void:
	var v: ModelView = ModelView.new()
	v.overrides = DEFAULTS.duplicate()
	for k: String in ["card_turret", "turret_yaw", "gun_elevation"]:
		v.overrides[k] = setting(k)
	v.setup(id)
	v.mouse_filter = Control.MOUSE_FILTER_IGNORE
	v.stretch = false
	v.size = Vector2(PICTURE_SIZE)
	v.viewport().size = PICTURE_SIZE
	v.viewport().render_target_update_mode = SubViewport.UPDATE_ALWAYS
	v.position = Vector2(-PICTURE_SIZE.x - 100, -PICTURE_SIZE.y - 100)   # off screen
	v._render_done = done
	v.model_loaded.connect(v._picture_loaded)
	host.get_tree().root.add_child(v)                # not in the host's layout: containers would move / size it


var _render_done: Callable


func _picture_loaded(ok: bool) -> void:
	var img: Image = null
	if ok:
		apply_settings()
		for i in 3:
			await RenderingServer.frame_post_draw
		img = snapshot()
		if img != null:
			img.convert(Image.FORMAT_RGB8)
	var cb: Callable = _render_done
	queue_free()
	if cb.is_valid():
		cb.call(img)


# ------------------------------------------------------------------------------------------------ infantrymen
## The infantryman under a point of the view (the nearest one the ray meets), or null.
func _man_at(pos: Vector2) -> Node3D:
	if _model == null or _camera == null:
		return null
	var from: Vector3 = _camera.project_ray_origin(pos)
	var dir: Vector3 = _camera.project_ray_normal(pos)
	var best: Node3D = null
	var best_d: float = INF
	for n: Node3D in InfantryRig.men_of(_model):
		var hit: Variant = InfantryRig.man_box(n, _holder).intersects_ray(from, dir)
		if hit != null and from.distance_to(hit) < best_d:
			best_d = from.distance_to(hit)
			best = n
	return best


## A click (no drag): the first one on a soldier highlights him, the next one on him opens his menu; a click
## beside the soldiers lets go of him.
func _on_click(pos: Vector2) -> void:
	var man: Node3D = _man_at(pos)
	if man == null:
		_pick(null)
	elif man == _picked:
		_open_menu(man, pos)
	else:
		_pick(man)


func _pick(man: Node3D) -> void:
	if _picked != null and is_instance_valid(_picked):
		InfantryRig.highlight(_picked, false)
	_picked = man
	if man != null:
		InfantryRig.highlight(man, true)


## "Units__US__Infanterie__GI__GI_NCO" -> "GI NCO", "crouch2" -> "Crouch 2", "aim_mg" -> "Aim mg"
static func _nice(s: String) -> String:
	var last: String = s.split("__")[-1]
	return last.replace("_", " ").capitalize() if not last.contains(" ") else last


## The soldier's menu: his model (the soldiers of his nation's set) and pose (the ones for his weapon).
func _open_menu(man: Node3D, pos: Vector2) -> void:
	if _menu != null and is_instance_valid(_menu):
		_menu.queue_free()
	var m: Dictionary = man.get_meta("man")
	var data: Dictionary = m["data"]
	var cur: Dictionary = InfantryRig.current(man)
	_menu = PopupPanel.new()
	# opaque light card with a dark frame and shadow: readable over any picture (grass, sky, vehicles)
	var panel: StyleBoxFlat = StyleBoxFlat.new()
	panel.bg_color = Color(0.97, 0.95, 0.89)
	panel.border_color = UIUtil.INK
	panel.set_border_width_all(2)
	panel.set_corner_radius_all(6)
	panel.set_content_margin_all(10)
	panel.shadow_color = Color(0, 0, 0, 0.45)
	panel.shadow_size = 8
	_menu.add_theme_stylebox_override("panel", panel)
	_menu.transparent_bg = true                        # the rounded corners / shadow show the picture, not grey
	var box: VBoxContainer = UIUtil.vbox(6)
	_menu.add_child(box)
	var role: String = str(data.get("role", "")).capitalize()
	box.add_child(UIUtil.bold_label(role if role != "" else "Soldier", 14, UIUtil.INK, HORIZONTAL_ALIGNMENT_LEFT))
	var pickers: Array = []
	for k: String in ["bodies", "poses"]:
		var row: HBoxContainer = UIUtil.hbox(6)
		var l: Label = UIUtil.label("Model" if k == "bodies" else "Pose", UIUtil.INK)
		l.custom_minimum_size = Vector2(52, 0)
		row.add_child(l)
		var ob: OptionButton = OptionButton.new()
		ob.focus_mode = Control.FOCUS_NONE
		var items: Array = data.get(k, []) if k == "bodies" else InfantryRig.poses_for(data)   # not the user's unused
		var now: String = str(cur.get("body" if k == "bodies" else "pose", ""))
		for it: Variant in items:
			ob.add_item(_nice(str(it)))
			if str(it) == now:
				ob.select(ob.item_count - 1)
		UIUtil.narrow(ob, 200.0)
		row.add_child(ob)
		box.add_child(row)
		pickers.append(ob)
	var apply: Callable = func(_i: int) -> void:
		var body: String = str((data["bodies"] as Array)[(pickers[0] as OptionButton).selected])
		var pose: String = str(InfantryRig.poses_for(data)[(pickers[1] as OptionButton).selected])
		InfantryRig.set_man(man, body, pose)
		InfantryRig.highlight(man, true)            # new materials: keep him highlighted
	(pickers[0] as OptionButton).item_selected.connect(apply)
	(pickers[1] as OptionButton).item_selected.connect(apply)
	box.add_child(UIUtil.button("Back to the card's", func() -> void:
		InfantryRig.set_man(man, str(data["body"]), InfantryRig.default_pose(data))
		InfantryRig.highlight(man, true)
		_menu.hide()))
	add_child(_menu)
	var at: Vector2 = get_global_transform_with_canvas() * pos + Vector2(12, 12)
	if not get_viewport().gui_embed_subwindows:            # own OS windows: screen coordinates
		at += Vector2(get_window().position)
	_menu.popup(Rect2i(Vector2i(at), Vector2i.ZERO))
