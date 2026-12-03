using System;
using System.Collections.Generic;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using Environment = Godot.Environment;

/// <summary>
/// Live 3D view of a card's model (CardModels), in the card window (UnitSheet) and in ModelViewerDialog.
/// Looks like the card picture (blender_render.py): the card's camera angle and turret turn (index.json pose), its
/// three softbox lights turning with the camera (key / fill / top, strength = the pose's "key"), white ambient light,
/// "Standard" colours (linear tonemap), an 85 mm lens, the card sky and moss ground.
/// Mouse: drag = turn around the model, right / middle drag = move it, wheel = zoom, double-click = centre again.
/// The settings are shared by every view and kept in user://model_viewer.cfg (setting / set_setting).
/// Model axes: Y up, the vehicle's front = +X, its left = -Z (Blender X, Y, Z = Godot X, -Z, Y).
/// </summary>
[GlobalClass]
public partial class ModelView : SubViewportContainer
{
	[Signal] public delegate void model_loadedEventHandler(bool ok);
	[Signal] public delegate void settings_appliedEventHandler();       // a setting changed (by any view or ModelViewerDialog)

	public const string FILE = "user://model_viewer.cfg";
	public const string SECTION = "view2";

	/// <summary>Every setting and its start value (a new copy each call).</summary>
	public static GDict defaults() => new()
	{
		["yaw"] = -48.0,             // camera direction, degrees: 0 = in front of the vehicle, negative = its right side
		["pitch"] = 0.0,             // camera height, degrees
		["zoom"] = 1.0,              // 1 = the model fills the view; bigger = further away
		["fov"] = 14.0,              // lens, degrees (the card pictures: 85 mm)
		["card_angle"] = true,       // open every card at its picture's camera angle
		["card_turret"] = true,      // turret turned as on the card picture
		["turret_yaw"] = 0.0,        // turret turned further, degrees (positive = to the left), from the card's / straight
		["gun_elevation"] = 0.0,     // main gun raised (positive) / lowered, degrees, about its trunnion
		["light_yaw"] = 0.0,         // the lights turned away from the card set-up, degrees
		["light_energy"] = 1.0,      // x the card's light strength
		["ambient"] = 0.13,          // white ambient light (the render's world light, measured against the card pictures)
		["exposure"] = 1.0,
		["shadows"] = true,
		["ground"] = true,
		["card_sky"] = true,         // the card picture's own sky (else the two sky colours)
		["card_grass"] = true,       // the card pictures' moss (else a plain ground colour)
		["grass_cards"] = true,      // the ground as overlapping grass cards (the bases' blade images) instead of moss shells
		["sky_top"] = Color.Color8(88, 146, 210),
		["sky_horizon"] = Color.Color8(186, 212, 236),
		["ground_color"] = new Color(0.10f, 0.14f, 0.04f),   // moss (lit by the softboxes it shows like the card's)
		["auto_rotate"] = false,
		["spin_speed"] = 20.0,       // degrees per second
		["wireframe"] = false,
	};
	private static readonly GDict DEFAULTS = defaults();

	/// <summary>blender_render.py softboxes: direction from the vehicle (cam_side, forward, up) and power (key 60, fill 18,
	/// top 25 in the render; here key x 1.15 and fill x 0.75, measured: a directional light has no softbox wrap)</summary>
	private static readonly double[][] SOFTBOXES = { new[] { 0.7, 0.4, 1.1, 69.0 }, new[] { -0.9, 0.2, 0.5, 13.5 }, new[] { 0.0, -0.3, 1.0, 25.0 } };
	/// <summary>Blender area light of power P at distance d with energy P*d^2 -> irradiance P/pi; Lambert -> albedo*P/pi^2.
	/// x 0.8: measured against the card pictures (the render's dark wash in the recesses and the large softboxes' falloff
	/// are not reproduced). With little ambient light this matches the vehicles' mean brightness and most of their
	/// contrast (2026-11-28: 7 vehicle cards, model pixels only).</summary>
	private const double LIGHT_SCALE = 0.8 / (Math.PI * Math.PI);
	/// <summary>Every softbox casts a soft shadow, like the render's: the light's angular size (degrees; PCSS penumbra).
	/// Matched against the card pictures: the model's lighting correlates 0.84 -> 0.92 with them (key shadow only,
	/// hard -> all three, soft).</summary>
	private const double SOFTBOX_ANGLE = 25.0;

	private static GDict _settings = new();
	private static bool _loaded;
	private static readonly List<WeakRef> _views = new();   // every view: they follow setting changes
	private static bool _save_pending;
	private static readonly GDict _team_of = new();         // card id -> the infantry team option shown (every view of the card)

	public string card_id = "";
	public GDict overrides = new();                          // this view's own settings (render_picture), over the shared ones
	public GDict card = new();                               // the card's index.json entry (pose ...)
	private SubViewport _viewport;
	private Camera3D _camera;
	private readonly List<DirectionalLight3D> _lights = new();   // key, fill, top
	private Environment _env;
	private ShaderMaterial _sky_mat;
	private MeshInstance3D _ground;
	private Node3D _moss;
	private MultiMeshInstance3D _field;                       // the grass-card ground ("grass_cards")
	private Node3D _holder;
	private Node3D _model;
	private Label _status;
	private Aabb _aabb = new(new Vector3(-2, 0, -1), new Vector3(4, 2, 2));
	private Vector3 _pan = Vector3.Zero;
	private Vector3 _frame_offset = Vector3.Zero;   // the card picture's framing: point looked at - the box's middle
	private double _spin;
	private int _dragging;
	private bool _dirty;
	private Vector2 _press_at = Vector2.Zero;      // where the left button went down (a click = released close by)
	private Node3D _picked;                        // the highlighted infantryman (InfantryRig): click him again for the menu
	private PopupPanel _menu;
	private Callable _render_done;

	/// <summary>A view inside a plain Control that fills its place. Use this inside containers: a stretched
	/// SubViewportContainer never gets smaller than its viewport, so straight in a container it keeps growing past the window.</summary>
	public static Control framed(ModelView view)
	{
		var c = new Control();
		c.SizeFlagsHorizontal = SizeFlags.ExpandFill;
		c.SizeFlagsVertical = SizeFlags.ExpandFill;
		c.CustomMinimumSize = new Vector2(200, 150);
		view.SetAnchorsPreset(LayoutPreset.FullRect);
		c.AddChild(view);
		return c;
	}

	/// <summary>True when 3D views can be shown (not in a headless run such as the smoke test).</summary>
	public static bool available() => DisplayServer.GetName() != "headless";

	private static void _ensure()
	{
		if (_loaded)
			return;
		_loaded = true;
		_settings = DEFAULTS.Duplicate();
		var cfg = new ConfigFile();
		if (cfg.Load(FILE) == Error.Ok)
		{
			foreach (var kv in DEFAULTS)
			{
				Variant v = cfg.GetValue(SECTION, kv.Key.AsString(), kv.Value);
				if (v.VariantType == kv.Value.VariantType
						|| (kv.Value.VariantType == Variant.Type.Float && v.VariantType == Variant.Type.Int))
					_settings[kv.Key] = v;
			}
		}
	}

	public static Variant setting(string key)
	{
		_ensure();
		return _settings.TryGetValue(key, out Variant v) ? v : (DEFAULTS.TryGetValue(key, out Variant d) ? d : default);
	}

	/// <summary>A setting for this view: its own override (a picture being rendered), else the shared one.</summary>
	private Variant _opt(string key) => overrides.TryGetValue(key, out Variant v) ? v : setting(key);

	/// <summary>Changes one setting, saves the file (unless `store` is false) and updates every open view.</summary>
	public static void set_setting(string key, Variant value, bool store)
	{
		_ensure();
		_settings[key] = value;
		if (store)
			save();
		_refresh_all();
	}

	public static void save()
	{
		_ensure();
		var cfg = new ConfigFile();
		cfg.Load(FILE);
		foreach (var kv in _settings)
			cfg.SetValue(SECTION, kv.Key.AsString(), kv.Value);
		cfg.Save(FILE);
	}

	/// <summary>Every setting back to the start.</summary>
	public static void reset_all()
	{
		_settings = DEFAULTS.Duplicate();
		_loaded = true;
		save();
		_refresh_all();
	}

	private static ModelView _view_of(WeakRef w) => w.GetRef().AsGodotObject() as ModelView;

	private static void _refresh_all()
	{
		var live = new List<WeakRef>();
		foreach (WeakRef w in _views)
		{
			ModelView v = _view_of(w);
			if (v != null)
			{
				live.Add(w);
				v.apply_settings();
				v.EmitSignal(SignalName.settings_applied);
			}
		}
		_views.Clear();
		_views.AddRange(live);
	}

	/// <summary>When the program quits (CardModels.release): the shared shaders go while the renderer is still there.</summary>
	public static void release()
	{
		CardScenery.release();
		_views.Clear();
	}

	/// <summary>The infantry team option shown for a card (CardModels.teams index; the card picture's team until changed).</summary>
	public static int team_of(string id) =>
			_team_of.TryGetValue(id, out Variant v) ? v.AsInt32() : (int)CardModels.F(CardModels.info(id), "team", 0);

	/// <summary>Shows another team option of an infantry card in every view of that card.</summary>
	public static void set_team(string id, int index)
	{
		_team_of[id] = index;
		foreach (WeakRef w in _views.ToArray())
		{
			ModelView v = _view_of(w);
			if (v != null && v.card_id == id && v.IsInsideTree())
			{
				v.reload();
				v.EmitSignal(SignalName.settings_applied);
			}
		}
	}

	/// <summary>A drop-down of the card's team options (null when it has fewer than two): "M249 SAW team ... x4", the card
	/// picture's one marked. Follows the view (`view.settings_applied`) and switches every view of the card.</summary>
	public static OptionButton team_picker(ModelView view)
	{
		GArray opts = CardModels.teams(view.card_id);
		if (opts.Count < 2)
			return null;
		var ob = new OptionButton();
		ob.FocusMode = FocusModeEnum.None;
		ob.TooltipText = "Which team of the card stands on the base";
		foreach (Variant tv in opts)
		{
			GDict t = tv.AsGodotDictionary();
			string text = (t.TryGetValue("name", out Variant nm) ? nm.AsString() : "") + "  x"
					+ (t.TryGetValue("count", out Variant cn) ? cn.AsInt64() : 1L);
			if (t.TryGetValue("main", out Variant mn) && mn.AsBool())
				text += "  " + Lang.T("(card picture)");
			ob.AddItem(text);
		}
		UIUtil.narrow(ob, 230.0);
		ob.Select(team_of(view.card_id));
		string id = view.card_id;
		ob.ItemSelected += i => ModelView.set_team(id, (int)i);
		view.settings_applied += () =>
		{
			if (IsInstanceValid(ob))
				ob.Select(ModelView.team_of(id));
		};
		return ob;
	}

	/// <summary>Every open view puts its HQ commander where his fix now says (CardModels.set_commander_fix), live.</summary>
	public static void refit_commanders()
	{
		foreach (WeakRef w in _views.ToArray())
		{
			ModelView v = _view_of(w);
			if (v != null && v._model != null)
			{
				CardModels.place_commander(v._model);
				v.apply_settings();                      // turns the turret again: the figure goes with it
			}
		}
	}

	/// <summary>Every open view loads its model again (after "card_turret" changed).</summary>
	public static void reload_all()
	{
		foreach (WeakRef w in _views.ToArray())
		{
			ModelView v = _view_of(w);
			if (v != null && v.IsInsideTree())
				v.reload();
		}
	}

	private static void _timed_save()
	{
		_save_pending = false;
		save();
	}

	public ModelView setup(string id)
	{
		card_id = id;
		card = CardModels.info(id);
		Stretch = true;
		MouseFilter = MouseFilterEnum.Stop;
		FocusMode = FocusModeEnum.None;
		MouseDefaultCursorShape = CursorShape.Move;
		TooltipText = "Drag to turn the model, right-drag to move it, mouse wheel to zoom, double-click to centre it."
				+ " Click a soldier to select him, click him again to change his model or pose.";
		_viewport = new SubViewport();
		_viewport.OwnWorld3D = true;
		_viewport.Msaa3D = Viewport.Msaa.Msaa4X;
		_viewport.HandleInputLocally = false;
		_viewport.PositionalShadowAtlasSize = 0;
		AddChild(_viewport);
		var world = new Node3D();
		_viewport.AddChild(world);
		_sky_mat = new ShaderMaterial();
		_sky_mat.Shader = CardScenery.shader("sky");
		var sky = new Sky();
		sky.SkyMaterial = _sky_mat;
		_env = new Environment();
		_env.BackgroundMode = Environment.BGMode.Sky;
		_env.Sky = sky;
		_env.AmbientLightSource = Environment.AmbientSource.Color;
		_env.AmbientLightColor = new Color(0.95f, 0.94f, 0.92f).LinearToSrgb();     // the render's world colour (linear)
		_env.ReflectedLightSource = Environment.ReflectionSource.Disabled;
		_env.TonemapMode = Environment.ToneMapper.Linear;                         // Blender "Standard" view
		var we = new WorldEnvironment();
		we.Environment = _env;
		world.AddChild(we);
		for (int i = 0; i < SOFTBOXES.Length; i++)
		{
			var l = new DirectionalLight3D();
			l.ShadowBlur = 3.0f;                         // big softboxes: soft shadows
			l.LightAngularDistance = (float)SOFTBOX_ANGLE;
			l.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
			l.LightSpecular = 0.6f;
			world.AddChild(l);
			_lights.Add(l);
		}
		_camera = new Camera3D();
		_camera.Current = true;
		world.AddChild(_camera);
		_moss = CardScenery.make_moss();
		world.AddChild(_moss);
		_field = CardScenery.make_grass_field();
		world.AddChild(_field);
		_ground = new MeshInstance3D();
		var plane = new PlaneMesh();
		plane.Size = new Vector2(1, 1);
		_ground.Mesh = plane;
		var gm = new ShaderMaterial();
		gm.Shader = CardScenery.shader("ground");
		_ground.MaterialOverride = gm;
		_ground.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		world.AddChild(_ground);
		_holder = new Node3D();
		world.AddChild(_holder);
		_status = new Label();
		_status.Text = "Loading the 3D model...";
		_status.HorizontalAlignment = HorizontalAlignment.Center;
		_status.VerticalAlignment = VerticalAlignment.Center;
		_status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_status.SetAnchorsPreset(LayoutPreset.FullRect);
		_status.MouseFilter = MouseFilterEnum.Ignore;
		_status.AddThemeColorOverride("font_color", new Color(0.15f, 0.15f, 0.15f));
		AddChild(_status);
		_views.Add(WeakRef(this));
		Resized += apply_settings;                     // the fit depends on the view's shape
		apply_settings();
		return this;
	}

	public override void _Ready()
	{
		if (card_id != "" && _model == null)
			_load();
	}

	private void _load()
	{
		CardModels.load_model(card_id, Callable.From<Node3D, GDict, string>(_on_loaded), _opt("card_turret").AsBool(),
				team_of(card_id));
	}

	/// <summary>Loads the model again (the turret setting changed).</summary>
	public void reload()
	{
		if (_model != null)
		{
			_holder.RemoveChild(_model);               // out now: a model in memory is added back this frame
			_model.QueueFree();
			_model = null;
		}
		_load();
	}

	private void _on_loaded(Node3D node, GDict info, string error)
	{
		if (!IsInstanceValid(this) || !IsInsideTree())
		{
			node?.QueueFree();
			return;
		}
		if (node == null)
		{
			_status.Text = error;
			_status.Visible = true;
			EmitSignal(SignalName.model_loaded, false);
			return;
		}
		card = info;
		_model = node;
		_picked = null;
		_holder.AddChild(node);
		_aabb = CardModels.bounds(_holder);
		_status.Visible = false;
		if (overrides.Count > 0)                       // a picture being rendered: the card's angle, the shared views kept
			overrides.Merge(card_pose(), true);
		else if (_opt("card_angle").AsBool() && _dragging == 0)
			use_card_angle(false);
		apply_settings();
		EmitSignal(SignalName.model_loaded, true);
	}

	private static GDict _pose_of(GDict c) => c.TryGetValue("pose", out Variant p) ? p.AsGodotDictionary() : new GDict();

	/// <summary>The card picture's camera: its angle and height (from the card's pose), the lens, zoom 1.</summary>
	public GDict card_pose()
	{
		GDict pose = _pose_of(card);
		return new GDict
		{
			["yaw"] = CardModels.F(pose, "azimuth", DEFAULTS["yaw"].AsDouble()),
			["pitch"] = CardModels.F(pose, "elevation", DEFAULTS["pitch"].AsDouble()),
			["zoom"] = 1.0, ["fov"] = DEFAULTS["fov"],
		};
	}

	public void use_card_angle(bool store)
	{
		_ensure();
		GDict p = card_pose();
		foreach (var kv in p)
			_settings[kv.Key] = kv.Value;
		_pan = Vector3.Zero;
		_spin = 0.0;
		if (store)
			save();
		_refresh_all();
	}

	/// <summary>The shown model's main gun limits ({} = none or not loaded yet; CardModels.gun_limits).</summary>
	public GDict gun_limits() => _model != null ? CardModels.gun_limits(_model) : new GDict();

	public bool has_model() => _model != null;

	public SubViewport viewport() => _viewport;

	/// <summary>Puts the camera, lights, ground and sky where the settings say.</summary>
	public void apply_settings()
	{
		if (_camera == null)
			return;
		if (_model != null)                            // turret: the card picture's turn (or straight) + the setting
		{
			GDict rig = CardModels.turret_rig(_model);
			if (rig.Count > 0)
			{
				double card_yaw = _opt("card_turret").AsBool() ? rig["card_yaw"].AsDouble() : 0.0;
				CardModels.turn_turret(_model, card_yaw + _opt("turret_yaw").AsDouble(), _opt("gun_elevation").AsDouble());
			}
		}
		double radius = Math.Max((double)_aabb.Size.Length() * 0.5, 0.1);
		double fov = GdGeom.Clamp(_opt("fov").AsDouble(), 5.0, 100.0);
		double dist = _card_distance(fov) * GdGeom.Clamp(_opt("zoom").AsDouble(), 0.1, 10.0);   // sets _frame_offset
		Vector3 target = _aabb.GetCenter() + _frame_offset + _pan;
		double yaw = _opt("yaw").AsDouble() + _spin;
		double pitch = GdGeom.Clamp(_opt("pitch").AsDouble(), -80.0, 89.0);
		double length = Math.Max(_aabb.Size.X, _aabb.Size.Z);
		_camera.Fov = (float)fov;
		_camera.Near = (float)Math.Max(dist * 0.01, 0.01);
		_camera.Far = (float)(dist + length * CardScenery.FAR_PER_LENGTH * 1.5);
		Vector3 eye = target + _dir(yaw, pitch) * (float)dist;
		double floor_y = _aabb.Position.Y + radius * 0.03;
		if (_opt("ground").AsBool() && !CardModels.GV(card, "air", false).AsBool() && eye.Y < floor_y)
			eye.Y = (float)floor_y;                    // never under the ground (it would hide the model)
		_camera.LookAtFromPosition(eye, target, Vector3.Up);
		// the card's softboxes, turning with the camera like blender_render.py (az = the camera's azimuth)
		Vector3 side = _dir(yaw + _opt("light_yaw").AsDouble(), 0.0);
		Vector3 fwd = Vector3.Right;
		double k = CardModels.F(_pose_of(card), "key", 0.8) * _opt("light_energy").AsDouble() * LIGHT_SCALE;
		for (int i = 0; i < _lights.Count; i++)
		{
			double[] b = SOFTBOXES[i];
			Vector3 to_light = (side * (float)b[0] + fwd * (float)b[1] + Vector3.Up * (float)b[2]).Normalized();
			DirectionalLight3D l = _lights[i];
			Vector3 up = Math.Abs(to_light.Y) < 0.99 ? Vector3.Up : Vector3.Right;
			l.LookAtFromPosition(target + to_light * (float)radius * 4.0f, target, up);
			l.LightEnergy = (float)(b[3] * k);
			l.ShadowEnabled = _opt("shadows").AsBool();
			l.DirectionalShadowMaxDistance = (float)(dist + radius * 3.0);
		}
		// sky: the card picture's own (or the two colours), behind everything and wherever the ground fades out
		Texture2D sky_tex = _opt("card_sky").AsBool() ? CardModels.card_texture(card_id, "sky") : null;
		double aspect = Size.Y > 1.0 ? (double)Size.X / Size.Y : 1.9;
		Color top = _opt("sky_top").AsColor();
		Color horizon = _opt("sky_horizon").AsColor();
		CardScenery.set_sky(_sky_mat, sky_tex, top, horizon, aspect);
		_env.AmbientLightEnergy = (float)_opt("ambient").AsDouble();
		_env.TonemapExposure = (float)_opt("exposure").AsDouble();
		bool ground = _opt("ground").AsBool() && !CardModels.GV(card, "air", false).AsBool();   // aircraft: sky only, like the cards
		bool grass = ground && _opt("card_grass").AsBool();
		_moss.Visible = grass;
		bool cards = grass && _opt("grass_cards").AsBool() && CardScenery.grass_atlas() != null;
		_field.Visible = cards;
		if (grass)
		{
			CardScenery.place_moss(_moss, _aabb);
			for (int i = 0; i < _moss.GetChildCount(); i++)
			{
				var mi = _moss.GetChild<MeshInstance3D>(i);
				mi.Visible = i == 0 || !cards;              // grass cards: only the moss ground layer under them
				CardScenery.set_sky((ShaderMaterial)mi.MaterialOverride, sky_tex, top, horizon, aspect);
			}
		}
		if (cards)
		{
			CardScenery.place_grass_field(_field, _aabb, dist / GdGeom.Clamp(_opt("zoom").AsDouble(), 0.1, 10.0));
			CardScenery.set_sky((ShaderMaterial)_field.MaterialOverride, sky_tex, top, horizon, aspect);
		}
		_ground.Visible = ground && !grass;
		_ground.Scale = new Vector3((float)(radius * 200.0), 1.0f, (float)(radius * 200.0));
		_ground.Position = new Vector3(_aabb.GetCenter().X, (float)(_aabb.Position.Y - 0.005), _aabb.GetCenter().Z);
		var gm = (ShaderMaterial)_ground.MaterialOverride;
		gm.SetShaderParameter("ground_color", _opt("ground_color"));
		CardScenery.set_sky(gm, sky_tex, top, horizon, aspect);
		gm.SetShaderParameter("centre", new Vector2(_aabb.GetCenter().X, _aabb.GetCenter().Z));
		gm.SetShaderParameter("inner", radius * 2.0);
		gm.SetShaderParameter("outer", radius * 25.0);
		_viewport.DebugDraw = _opt("wireframe").AsBool() ? Viewport.DebugDrawEnum.Wireframe : Viewport.DebugDrawEnum.Disabled;
		SetProcess(_opt("auto_rotate").AsBool());
	}

	/// <summary>Camera distance that frames the model like its card picture (blender_render.py: the box's corners fill 90 %
	/// of the width / 80 % of the height, x the pose's zoom), worked out from the card's angle - so it stays the same while
	/// the model is turned. Like the render it also moves the point looked at (_frame_offset) until the box's projected
	/// middle sits at the middle of the width and at frame_y of the height. Depends on the view's shape and the lens.</summary>
	private double _card_distance(double fov)
	{
		GDict pose = _pose_of(card);
		double zoom = CardModels.F(pose, "zoom", 1.0);
		GArray f = pose.TryGetValue("fill", out Variant fv) ? fv.AsGodotArray() : new GArray { 0.9, 0.8 };   // infantry: 0.92 / 0.82
		Vector2 fill = new Vector2((float)f[0].AsDouble(), (float)f[1].AsDouble()) * (float)zoom;
		double aspect = Size.Y > 1.0 ? (double)Size.X / Size.Y : 1.9;
		aspect = Math.Min(aspect, 912.0 / 476.0);              // a wider view than the card picture: frame by its height
		double tan_v = Math.Tan(Mathf.DegToRad(fov) * 0.5);
		double tan_h = tan_v * aspect;
		Vector3 d = _dir(CardModels.F(pose, "azimuth", DEFAULTS["yaw"].AsDouble()), CardModels.F(pose, "elevation", DEFAULTS["pitch"].AsDouble()));
		Vector3 centre = _aabb.GetCenter();
		Vector3 target = centre;
		double frame_y = CardModels.F(pose, "frame_y", 0.5);
		double dist = Math.Max((double)_aabb.Size.Length(), 0.2) * 4.0;
		for (int it = 0; it < 6; it++)
		{
			Vector3 eye = target + d * (float)dist;
			Basis basis = Basis.LookingAt(target - eye, Vector3.Up);
			var lo = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
			var hi = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
			for (int c = 0; c < 8; c++)
			{
				Vector3 q = basis.Inverse() * (_aabb.GetEndpoint(c) - eye);
				Vector2 s = new Vector2(q.X, q.Y) / (float)Math.Max(-(double)q.Z, 0.001);
				lo = new Vector2((float)Math.Min((double)lo.X, s.X), (float)Math.Min((double)lo.Y, s.Y));
				hi = new Vector2((float)Math.Max((double)hi.X, s.X), (float)Math.Max((double)hi.Y, s.Y));
			}
			double k = Math.Max(((double)hi.X - lo.X) / (2.0 * tan_h) / fill.X, ((double)hi.Y - lo.Y) / (2.0 * tan_v) / fill.Y);
			// blender_render.py: target moved by (box middle - frame point) x the visible size at this distance
			Vector2 mid = (lo + hi) * 0.5f;
			target += basis.X * (float)(mid.X * dist) + basis.Y * (float)((mid.Y - (frame_y - 0.5) * 2.0 * tan_v) * dist);
			dist *= k;
		}
		_frame_offset = target - centre;
		return dist;
	}

	/// <summary>Direction from the target towards the camera / light: yaw 0 = in front (+X), positive = towards the left (-Z).</summary>
	private static Vector3 _dir(double yaw_deg, double pitch_deg)
	{
		double y = Mathf.DegToRad(yaw_deg);
		double p = Mathf.DegToRad(pitch_deg);
		return new Vector3((float)Math.Cos(y), 0.0f, (float)(-Math.Sin(y))) * (float)Math.Cos(p) + Vector3.Up * (float)Math.Sin(p);
	}

	public override void _Process(double delta)
	{
		if (_dragging == 0)
		{
			_spin = (_spin + _opt("spin_speed").AsDouble() * delta) % 360.0;
			apply_settings();
		}
	}

	/// <summary>Centres the model again (the move made with the right mouse button is undone).</summary>
	public void recentre()
	{
		_pan = Vector3.Zero;
		apply_settings();
	}

	public override void _GuiInput(InputEvent @event)
	{
		if (@event is InputEventMouseButton mb)
		{
			if (mb.Pressed && mb.DoubleClick && mb.ButtonIndex == MouseButton.Left)
			{
				_press_at = mb.Position;
				if (_man_at(mb.Position) == null)        // on a soldier the clicks pick him (below), no re-centring
					recentre();
				AcceptEvent();
				return;
			}
			if (mb.ButtonIndex == MouseButton.Left && mb.Pressed)
				_press_at = mb.Position;
			else if (mb.ButtonIndex == MouseButton.Left && !mb.Pressed && mb.Position.DistanceTo(_press_at) < 5.0)
				_on_click(mb.Position);
			if (mb.ButtonIndex == MouseButton.WheelUp || mb.ButtonIndex == MouseButton.WheelDown)
			{
				if (mb.Pressed)
				{
					double k = mb.ButtonIndex == MouseButton.WheelUp ? 0.9 : 1.0 / 0.9;
					_settings["zoom"] = GdGeom.Clamp(_opt("zoom").AsDouble() * k, 0.2, 6.0);
					_refresh_all();
					if (!_save_pending)
					{
						_save_pending = true;
						GetTree().CreateTimer(0.8).Timeout += _timed_save;
					}
				}
				AcceptEvent();
				return;
			}
			if (mb.ButtonIndex == MouseButton.Left || mb.ButtonIndex == MouseButton.Right || mb.ButtonIndex == MouseButton.Middle)
			{
				if (mb.Pressed)
					_dragging = (int)mb.ButtonIndex;
				else if ((int)mb.ButtonIndex == _dragging)
				{
					_dragging = 0;
					if (_dirty)
					{
						_dirty = false;
						save();
					}
				}
				AcceptEvent();
			}
			return;
		}
		if (@event is not InputEventMouseMotion mm || _dragging == 0)
			return;
		if (_dragging == (int)MouseButton.Left)
		{
			_settings["yaw"] = Mathf.Wrap(_opt("yaw").AsDouble() - mm.Relative.X * 0.4, -180.0, 180.0);
			_settings["pitch"] = GdGeom.Clamp(_opt("pitch").AsDouble() + mm.Relative.Y * 0.3, -80.0, 89.0);
			_dirty = true;
			_refresh_all();
		}
		else
		{
			double radius = Math.Max((double)_aabb.Size.Length() * 0.5, 0.1);
			double k = radius * 2.2 * _opt("zoom").AsDouble() / Math.Max((double)Size.Y, 1.0);
			Basis b = _camera.GlobalTransform.Basis;
			_pan += (-b.X * mm.Relative.X + b.Y * mm.Relative.Y) * (float)k;
			apply_settings();
		}
		AcceptEvent();
	}

	/// <summary>The view as a picture (what the camera sees now).</summary>
	public Image snapshot() => _viewport.GetTexture().GetImage();

	/// <summary>The card pictures' size (card_render.RES; CardFace's picture box x 2).</summary>
	public static readonly Vector2I PICTURE_SIZE = new(912, 476);

	/// <summary>Renders the card's picture the way the card pictures are made: the card's own camera angle, sky and ground
	/// and the default look, at PICTURE_SIZE, in a view of its own off screen (the open views and their settings are not
	/// touched). The model is as set now: turret direction, gun elevation, the infantry team option and its soldiers.
	/// Calls `done(image or null)` a few frames later. `host`: any node in the tree (the view is put under it).</summary>
	public static void render_picture(string id, Node host, Callable done)
	{
		var v = new ModelView();
		v.overrides = DEFAULTS.Duplicate();
		foreach (string k in new[] { "card_turret", "turret_yaw", "gun_elevation" })
			v.overrides[k] = setting(k);
		v.setup(id);
		v.MouseFilter = MouseFilterEnum.Ignore;
		v.Stretch = false;
		v.Size = new Vector2(PICTURE_SIZE.X, PICTURE_SIZE.Y);
		v.viewport().Size = PICTURE_SIZE;
		v.viewport().RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		v.Position = new Vector2(-PICTURE_SIZE.X - 100, -PICTURE_SIZE.Y - 100);   // off screen
		v._render_done = done;
		v.model_loaded += v._picture_loaded;
		host.GetTree().Root.AddChild(v);                // not in the host's layout: containers would move / size it
	}

	private async void _picture_loaded(bool ok)
	{
		Image img = null;
		if (ok)
		{
			apply_settings();
			for (int i = 0; i < 3; i++)
				await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
			img = snapshot();
			img?.Convert(Image.Format.Rgb8);
		}
		Callable cb = _render_done;
		QueueFree();
		if (CardModels.CallableValid(cb))
			cb.Call(img);
	}

	// ------------------------------------------------------------------------------------------------ infantrymen
	/// <summary>The infantryman under a point of the view (the nearest one the ray meets), or null.</summary>
	private Node3D _man_at(Vector2 pos)
	{
		if (_model == null || _camera == null)
			return null;
		Vector3 from = _camera.ProjectRayOrigin(pos);
		Vector3 dir = _camera.ProjectRayNormal(pos);
		Node3D best = null;
		double best_d = double.PositiveInfinity;
		foreach (Variant nv in InfantryRig.men_of(_model))
		{
			var n = nv.As<Node3D>();
			Vector3? hit = GdGeom.IntersectsRay(InfantryRig.man_box(n, _holder), from, dir);
			if (hit != null && from.DistanceTo(hit.Value) < best_d)
			{
				best_d = from.DistanceTo(hit.Value);
				best = n;
			}
		}
		return best;
	}

	/// <summary>A click (no drag): the first one on a soldier highlights him, the next one on him opens his menu; a click
	/// beside the soldiers lets go of him.</summary>
	private void _on_click(Vector2 pos)
	{
		Node3D man = _man_at(pos);
		if (man == null)
			_pick(null);
		else if (man == _picked)
			_open_menu(man, pos);
		else
			_pick(man);
	}

	private void _pick(Node3D man)
	{
		if (_picked != null && IsInstanceValid(_picked))
			InfantryRig.highlight(_picked, false);
		_picked = man;
		if (man != null)
			InfantryRig.highlight(man, true);
	}

	/// <summary>"Units__US__Infanterie__GI__GI_NCO" -> "GI NCO", "crouch2" -> "Crouch 2", "aim_mg" -> "Aim mg"</summary>
	private static string _nice(string s)
	{
		string[] parts = s.Split("__");
		string last = parts[^1];
		return !last.Contains(' ') ? last.Replace("_", " ").Capitalize() : last;
	}

	/// <summary>The soldier's menu: his model (the soldiers of his nation's set) and pose (the ones for his weapon).</summary>
	private void _open_menu(Node3D man, Vector2 pos)
	{
		if (_menu != null && IsInstanceValid(_menu))
			_menu.QueueFree();
		GDict m = man.GetMeta("man").AsGodotDictionary();
		GDict data = m["data"].AsGodotDictionary();
		GDict cur = InfantryRig.current(man);
		_menu = new PopupPanel();
		// opaque light card with a dark frame and shadow: readable over any picture (grass, sky, vehicles)
		var panel = new StyleBoxFlat();
		panel.BgColor = new Color(0.97f, 0.95f, 0.89f);
		panel.BorderColor = AppTheme.INK;
		panel.SetBorderWidthAll(2);
		panel.SetCornerRadiusAll(6);
		panel.SetContentMarginAll(10);
		panel.ShadowColor = new Color(0, 0, 0, 0.45f);
		panel.ShadowSize = 8;
		_menu.AddThemeStyleboxOverride("panel", panel);
		_menu.TransparentBg = true;                        // the rounded corners / shadow show the picture, not grey
		VBoxContainer box = UIUtil.vbox(6);
		_menu.AddChild(box);
		string role = CardModels.GV(data, "role", "").AsString().Capitalize();
		box.AddChild(UIUtil.bold_label(role != "" ? role : "Soldier", 14, AppTheme.INK, HorizontalAlignment.Left));
		var pickers = new List<OptionButton>();
		foreach (string k in new[] { "bodies", "poses" })
		{
			HBoxContainer row = UIUtil.hbox(6);
			Label l = UIUtil.label(k == "bodies" ? "Model" : "Pose", AppTheme.INK);
			l.CustomMinimumSize = new Vector2(52, 0);
			row.AddChild(l);
			var ob = new OptionButton();
			ob.FocusMode = FocusModeEnum.None;
			GArray items = k == "bodies" ? CardModels.A(data, k) : InfantryRig.poses_for(data);   // not the user's unused
			string now = CardModels.GV(cur, k == "bodies" ? "body" : "pose", "").AsString();
			foreach (Variant it in items)
			{
				ob.AddItem(_nice(it.AsString()));
				if (it.AsString() == now)
					ob.Select(ob.ItemCount - 1);
			}
			UIUtil.narrow(ob, 200.0);
			row.AddChild(ob);
			box.AddChild(row);
			pickers.Add(ob);
		}
		Action<long> apply = _ =>
		{
			string body = data["bodies"].AsGodotArray()[pickers[0].Selected].AsString();
			string pose = InfantryRig.poses_for(data)[pickers[1].Selected].AsString();
			InfantryRig.set_man(man, body, pose);
			InfantryRig.highlight(man, true);            // new materials: keep him highlighted
		};
		pickers[0].ItemSelected += i => apply(i);
		pickers[1].ItemSelected += i => apply(i);
		box.AddChild(CardActions.button("Back to the card's", () =>
		{
			InfantryRig.set_man(man, data["body"].AsString(), InfantryRig.default_pose(data));
			InfantryRig.highlight(man, true);
			_menu.Hide();
		}));
		AddChild(_menu);
		Vector2 at = GetGlobalTransformWithCanvas() * pos + new Vector2(12, 12);
		if (!GetViewport().GuiEmbedSubwindows)            // own OS windows: screen coordinates
			at += (Vector2)GetWindow().Position;
		_menu.Popup(new Rect2I(new Vector2I((int)at.X, (int)at.Y), Vector2I.Zero));
	}
}
