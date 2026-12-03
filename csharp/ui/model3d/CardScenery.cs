using System;
using Godot;
using TYHelper;

/// <summary>
/// The card pictures' background and grass for ModelView, made the way the card renderer makes them:
///   - the sky: the card picture's own sky (card_render.sky, exported per card as card_models/sky/&lt;id&gt;.webp),
///     drawn behind the model in screen space like the 2D composite (cover-fitted to the view's shape),
///   - the moss (blender_render.py moss_material): an opaque ground layer plus MOSS_SHELLS cut-out layers up to
///     MOSS_HEIGHT, each cut where Blender's clump noise (+ fine grain) is above a threshold that rises with the
///     height, coloured by the same colour ramp / dry patches / roughness / specular / bump, fading into the sky far
///     away. Blender's Perlin noise is ported exactly (Jenkins lookup3 hash, improved-Perlin gradients, fBm
///     normalised like the Noise Texture node), in the same object coordinates as the render's moss plane (centred
///     under the vehicle's box), so the tufts are the ones of the card picture.
/// Octaves finer than a pixel are left out (their average), and layer pixels that cannot pass the cut stop early.
/// The shader texts are the GDScript original's, character for character (the noise only exists in the shaders).
/// </summary>
[GlobalClass]
public partial class CardScenery : RefCounted
{
	public const int MOSS_SHELLS = 12;
	public const double MOSS_HEIGHT = 0.12;              // m at full size (~1.2 mm of flock at 1:100)
	public const double FAR_PER_LENGTH = 22.0;           // moss plane half size = vehicle length x this (blender_render.py)

	/// <summary>Screen-space background: the card sky picture (cover-fitted), or a gradient of two colours.</summary>
	/// <summary>A shader text with LF line ends: the raw string literals take the .cs file's own line ends (CRLF when the
	/// file is saved so), which would change the shader text (and its cache key) against the GDScript original.</summary>
	public static string lf(string code) => code.Replace("\r\n", "\n");

	public const string SKY_FUNC = "\n" + """
uniform sampler2D sky_tex : source_color, filter_linear, repeat_disable;
uniform bool use_sky_tex = false;
uniform vec3 top_color : source_color;
uniform vec3 horizon_color : source_color;
uniform float screen_aspect = 1.5;
uniform float tex_aspect = 1.916;
vec3 sky_at(vec2 suv) {
	if (!use_sky_tex) { return mix(top_color, horizon_color, clamp(suv.y, 0.0, 1.0)); }
	vec2 uv = suv;
	if (screen_aspect > tex_aspect) { uv.y = 0.5 + (suv.y - 0.5) * tex_aspect / screen_aspect; }
	else { uv.x = 0.5 + (suv.x - 0.5) * screen_aspect / tex_aspect; }
	return texture(sky_tex, uv).rgb;
}
""" + "\n";

	/// <summary>Blender's Noise Texture in 3D (lookup3 hash, improved-Perlin gradients, fBm normalised to 0..1, octaves
	/// finer than `fw` skipped): the infantry bases' earth (CardModels.PAINT_SHADER, blender_render.base_material).</summary>
	public const string NOISE3_FUNC = "\n" + """
uint n3_rotl(uint x, uint k) { return (x << k) | (x >> (32u - k)); }
uint n3_hash(uint kx, uint ky, uint kz) {
	uint a = 3735928584u;
	uint b = a;
	uint c = a;
	c += kz; b += ky; a += kx;
	c ^= b; c -= n3_rotl(b, 14u);
	a ^= c; a -= n3_rotl(c, 11u);
	b ^= a; b -= n3_rotl(a, 25u);
	c ^= b; c -= n3_rotl(b, 16u);
	a ^= c; a -= n3_rotl(c, 4u);
	b ^= a; b -= n3_rotl(a, 14u);
	c ^= b; c -= n3_rotl(b, 24u);
	return c;
}
float n3_grad(uint h, float x, float y, float z) {
	h &= 15u;
	float u = h < 8u ? x : y;
	float vt = (h == 12u || h == 14u) ? x : z;
	float v = h < 4u ? y : vt;
	return ((h & 1u) != 0u ? -u : u) + ((h & 2u) != 0u ? -v : v);
}
float n3_fade(float x) { return x * x * x * (x * (x * 6.0 - 15.0) + 10.0); }
float n3_perlin(vec3 p) {
	vec3 i = floor(p);
	vec3 f = p - i;
	uint X = uint(int(i.x));
	uint Y = uint(int(i.y));
	uint Z = uint(int(i.z));
	vec3 w = vec3(n3_fade(f.x), n3_fade(f.y), n3_fade(f.z));
	float a = mix(n3_grad(n3_hash(X, Y, Z), f.x, f.y, f.z), n3_grad(n3_hash(X + 1u, Y, Z), f.x - 1.0, f.y, f.z), w.x);
	float b = mix(n3_grad(n3_hash(X, Y + 1u, Z), f.x, f.y - 1.0, f.z), n3_grad(n3_hash(X + 1u, Y + 1u, Z), f.x - 1.0, f.y - 1.0, f.z), w.x);
	float c = mix(n3_grad(n3_hash(X, Y, Z + 1u), f.x, f.y, f.z - 1.0), n3_grad(n3_hash(X + 1u, Y, Z + 1u), f.x - 1.0, f.y, f.z - 1.0), w.x);
	float d = mix(n3_grad(n3_hash(X, Y + 1u, Z + 1u), f.x, f.y - 1.0, f.z - 1.0), n3_grad(n3_hash(X + 1u, Y + 1u, Z + 1u), f.x - 1.0, f.y - 1.0, f.z - 1.0), w.x);
	return 0.982 * mix(mix(a, b, w.y), mix(c, d, w.y), w.z);
}
float n3_fbm(vec3 p, int detail, float n3_rough, float fw) {
	float fscale = 1.0;
	float amp = 1.0;
	float maxamp = 0.0;
	float sum = 0.0;
	for (int k = 0; k <= detail; k++) {
		if (fscale * fw < 0.7) { sum += n3_perlin(p * fscale) * amp; }
		maxamp += amp;
		amp *= n3_rough;
		fscale *= 2.0;
	}
	return 0.5 * sum / maxamp + 0.5;
}
""" + "\n";

	public const string SKY_SHADER = "shader_type sky;\n" + SKY_FUNC + "\n" + """
void sky() { COLOR = sky_at(SCREEN_UV); }
""" + "\n";

	/// <summary>Plain ground (when the card grass is off): lit colour near the model, the sky far away.</summary>
	public const string GROUND_SHADER = "shader_type spatial;\nrender_mode cull_disabled;\n" + SKY_FUNC + "\n" + """
uniform vec3 ground_color : source_color;
uniform vec2 centre;
uniform float inner = 10.0;
uniform float outer = 40.0;
varying vec3 wpos;
void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }
void fragment() {
	float f = smoothstep(inner, outer, distance(wpos.xz, centre));
	ALBEDO = ground_color * (1.0 - f);
	EMISSION = sky_at(SCREEN_UV) * f;
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
}
""" + "\n";

	/// <summary>blender_render.moss_material(t, far, base) with Blender's Noise Texture.</summary>
	public const string MOSS_SHADER = "shader_type spatial;\nrender_mode cull_disabled, alpha_to_coverage;\n" + SKY_FUNC + "\n" + """
uniform float t = 0.0;                 // 0 = the ground layer ... 1 = the top shell
uniform bool is_base = true;
uniform vec3 centre;                   // the render's moss plane origin (vehicle box centre), Godot axes
uniform float far = 200.0;
// Matched by region statistics (5 vehicle cards, 2026-11-28; measured, not physical): the foreground to the card
// pictures, the background (behind the model) to the foreground - flat shells seen at a grazing angle come out
// darker than the same moss seen from above, so far_gain lifts them back to the foreground's colour
uniform float shade_low = 0.45;        // colour x this at the ground layer ... shade_top at the top shell
uniform float shade_top = 0.63;
uniform float far_gain = 1.3;          // colour x this beyond the model (1.3: the same brightness as in front)
uniform float moss_sat = 0.88;         // saturation of the moss colour
uniform float grain = 0.8;             // octaves fade out from grain / 2 to 1.5 x grain pixels (lower = smoother)
uniform int keep_octaves = 2;          // the largest octaves never fade: tufts all the way to the horizon
varying vec3 wpos;

uint rotl(uint x, uint k) { return (x << k) | (x >> (32u - k)); }
// Bob Jenkins' lookup3 final mix, as Blender's hash_uint3
uint hash3(uint kx, uint ky, uint kz) {
	uint a = 3735928584u;              // 0xdeadbeef + (3 << 2) + 13
	uint b = a;
	uint c = a;
	c += kz; b += ky; a += kx;
	c ^= b; c -= rotl(b, 14u);
	a ^= c; a -= rotl(c, 11u);
	b ^= a; b -= rotl(a, 25u);
	c ^= b; c -= rotl(b, 16u);
	a ^= c; a -= rotl(c, 4u);
	b ^= a; b -= rotl(a, 14u);
	c ^= b; c -= rotl(b, 24u);
	return c;
}
float grad(uint h, float x, float y, float z) {
	h &= 15u;
	float u = h < 8u ? x : y;
	float vt = (h == 12u || h == 14u) ? x : z;
	float v = h < 4u ? y : vt;
	return ((h & 1u) != 0u ? -u : u) + ((h & 2u) != 0u ? -v : v);
}
float fade(float x) { return x * x * x * (x * (x * 6.0 - 15.0) + 10.0); }
// Blender's 3D Perlin noise at z = 0 (the moss plane's object coordinates), signed, x 0.982 (noise_scale3)
float perlin(vec2 p) {
	vec2 i = floor(p);
	vec2 f = p - i;
	uint X = uint(int(i.x));
	uint Y = uint(int(i.y));
	float u = fade(f.x);
	float v = fade(f.y);
	float n00 = grad(hash3(X, Y, 0u), f.x, f.y, 0.0);
	float n10 = grad(hash3(X + 1u, Y, 0u), f.x - 1.0, f.y, 0.0);
	float n01 = grad(hash3(X, Y + 1u, 0u), f.x, f.y - 1.0, 0.0);
	float n11 = grad(hash3(X + 1u, Y + 1u, 0u), f.x - 1.0, f.y - 1.0, 0.0);
	return 0.982 * mix(mix(n00, n10, u), mix(n01, n11, u), v);
}
// Noise Texture "Fac": fBm of detail + 1 octaves, lacunarity 2, normalised to 0..1; octaves near the pixel size
// (fw = pixel size in noise units) fade to their average (0) between grain / 2 and 1.5 x grain - gradually, so
// there is no line where the tufts stop, and late, so the tufts are seen far away (view distance)
float fbm(vec2 p, int detail, float rough, float fw, int keep) {
	float fscale = 1.0;
	float amp = 1.0;
	float maxamp = 0.0;
	float sum = 0.0;
	for (int k = 0; k <= detail; k++) {
		// the `keep` largest octaves (the clumps that make the tufts) stay much further (moss on the whole plane), and
		// only fade where a clump is smaller than about a pixel (no speckle at the horizon)
		float w = k < keep ? clamp((6.0 * grain - fscale * fw) / (3.0 * grain), 0.0, 1.0)
				: clamp((1.5 * grain - fscale * fw) / grain, 0.0, 1.0);
		if (w > 0.0) { sum += perlin(p * fscale) * amp * w; }
		maxamp += amp;
		amp *= rough;
		fscale *= 2.0;
	}
	return 0.5 * sum / maxamp + 0.5;
}

void vertex() { wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
	// Blender object coordinates of the moss plane: x, y = offset from the vehicle box centre (Blender y = -Godot z)
	vec2 p = vec2(wpos.x - centre.x, -(wpos.z - centre.z));
	// pixel size in metres: the geometric mean (seen at a grazing angle the larger one dropped every tuft)
	float fw = sqrt(fwidth(p.x) * fwidth(p.y));
	float n1 = fbm(p * 5.0, 6, 0.6, fw * 5.0, keep_octaves);   // clumps (scale 5, detail 6, roughness 0.6)
	float h = n1 * 0.04;                               // bump height (distance 0.04): derivatives before any discard
	float dhx = dFdx(h);
	float dhy = dFdy(h);
	float cover = 1.0;
	if (!is_base) {
		float thr = 0.46 + 0.22 * t;
		float edge = max(fwidth(n1), 1e-4);            // the cut-out's edge: about one pixel wide
		if (n1 + 0.09 + edge <= thr) { discard; }      // the grain can add at most 0.09
		float g = fbm(p * 60.0, 2, 0.5, fw * 60.0, 0) * 0.18 - 0.09;
		// soft tuft edges: alpha ramps over a pixel, the MSAA samples (alpha to coverage) smooth the outline
		cover = smoothstep(thr - edge, thr + edge, n1 + g);
	}
	float n2 = fbm(p * 0.35, 3, 0.5, fw * 0.35, 0);   // slow variation: dry patches
	float lift = 0.35 + 0.65 * t;
	vec3 c0 = vec3(0.02, 0.04, 0.01) * lift;
	vec3 cm = vec3(0.08, 0.14, 0.027) * lift;
	vec3 c1 = vec3(0.24, 0.30, 0.06) * lift;
	vec3 col = n1 <= 0.30 ? c0 : (n1 <= 0.52 ? mix(c0, cm, (n1 - 0.30) / 0.22) : (n1 <= 0.75 ? mix(cm, c1, (n1 - 0.52) / 0.23) : c1));
	float dry = clamp((n2 - 0.55) / 0.17, 0.0, 1.0) * 0.5;
	col = mix(col, vec3(0.12, 0.09, 0.035) * lift, dry);
	// In Cycles every layer shades the ones under it (the tufts' self-shadowing); a shadow map cannot resolve 2 cm
	// tufts, so deeper layers are darkened instead (MOSS_SHADE, set by eye against the card pictures)
	col *= mix(shade_low, shade_top, t);
	// beyond the model (seen from the camera): depth / the model's depth, 1 ... 1.6
	float behind = length(wpos - CAMERA_POSITION_WORLD) / max(length(centre - CAMERA_POSITION_WORLD), 0.01);
	col *= mix(1.0, far_gain, smoothstep(1.0, 1.6, behind));
	col = mix(vec3(dot(col, vec3(0.2126, 0.7152, 0.0722))), col, moss_sat);
	float fadev = clamp(1.0 - (length(p) - far * 0.35) / (far * 0.6), 0.0, 1.0);
	ALBEDO = col * fadev;
	EMISSION = sky_at(SCREEN_UV) * (1.0 - fadev);
	ALPHA = cover;                                 // alpha scissor (opaque pass), MSAA alpha to coverage at the edge
	ALPHA_SCISSOR_THRESHOLD = 0.5;
	ALPHA_ANTIALIASING_EDGE = 0.45;
	ROUGHNESS = mix(0.95, 0.6, clamp((n1 - 0.4) / 0.4, 0.0, 1.0));
	SPECULAR = mix(0.03, 0.35 * t + 0.05, clamp((n1 - 0.45) / 0.35, 0.0, 1.0));
	// Bump node (strength 0.6), in view space
	vec3 dpdx = dFdx(VERTEX);
	vec3 dpdy = dFdy(VERTEX);
	vec3 r1 = cross(dpdy, NORMAL);
	vec3 r2 = cross(NORMAL, dpdx);
	float det = dot(dpdx, r1);
	vec3 nb = normalize(abs(det) * NORMAL - sign(det) * (dhx * r1 + dhy * r2));
	NORMAL = normalize(mix(NORMAL, nb, 0.6));
}
""" + "\n";

	/// <summary>Grass cards on the ground (option "grass_cards", instead of the moss shells): overlapping upright cards
	/// with the infantry bases' blade atlas (grass_cards.py), one MultiMesh. INSTANCE_CUSTOM: r = atlas tile / 4,
	/// g = mirror, b = brightness. The atlas gives each blade's shape and shading (dark root, light tip); the colour is
	/// the moss shells' (MOSS_SHADER: its colour ramp, layer shading, dry patches, saturation), so both grounds share
	/// one palette. Far away they fade into the sky like the moss.</summary>
	public const string FIELD_SHADER = "shader_type spatial;\nrender_mode cull_disabled, alpha_to_coverage;\n" + SKY_FUNC + "\n" + """
uniform sampler2D atlas : source_color, filter_linear_mipmap, repeat_disable;
uniform vec3 centre;
uniform float far = 200.0;
// overall brightness / saturation, matched to the Blender card pictures' near ground (6 cards, 2026-11-28)
uniform float gain = 1.25;
uniform float shade_low = 0.45;        // as MOSS_SHADER: colour x this at the roots ... shade_top at the tips
uniform float shade_top = 0.63;
uniform float moss_sat = 1.0;
varying vec3 wpos;
varying float bright;

void vertex() {
	float u = INSTANCE_CUSTOM.g > 0.5 ? 1.0 - UV.x : UV.x;
	UV = vec2((floor(INSTANCE_CUSTOM.r * 4.0 + 0.5) + u * 0.996 + 0.002) / 4.0, UV.y);
	bright = INSTANCE_CUSTOM.b;
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float vhash(vec2 i) { return fract(sin(dot(i, vec2(127.1, 311.7))) * 43758.5453); }
float vnoise(vec2 x) {                 // smooth value noise 0..1 (the moss's slow "dry patches" variation)
	vec2 i = floor(x);
	vec2 f = x - i;
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(vhash(i), vhash(i + vec2(1, 0)), f.x), mix(vhash(i + vec2(0, 1)), vhash(i + vec2(1, 1)), f.x), f.y);
}

void fragment() {
	vec4 t = texture(atlas, UV);
	vec2 p = wpos.xz - centre.xz;
	float fadev = clamp(1.0 - (length(p) - far * 0.35) / (far * 0.6), 0.0, 1.0);
	// the blade's own light (root dark ... tip light, midrib) -> a place on the moss's colour ramp
	float l = clamp(dot(t.rgb, vec3(0.2126, 0.7152, 0.0722)) * 1.8, 0.0, 1.0);
	float n1 = 0.30 + 0.5 * l;
	float h = 1.0 - UV.y;                          // 0 = root ... 1 = tip (the moss's layer height t)
	float lift = 0.35 + 0.65 * h;
	vec3 c0 = vec3(0.02, 0.04, 0.01) * lift;
	vec3 cm = vec3(0.08, 0.14, 0.027) * lift;
	vec3 c1 = vec3(0.24, 0.30, 0.06) * lift;
	vec3 col = n1 <= 0.52 ? mix(c0, cm, (n1 - 0.30) / 0.22) : mix(cm, c1, clamp((n1 - 0.52) / 0.23, 0.0, 1.0));
	float dry = clamp((vnoise(p * 0.35) * 0.5 + vnoise(p * 0.7) * 0.5 - 0.55) / 0.17, 0.0, 1.0) * 0.5;
	col = mix(col, vec3(0.12, 0.09, 0.035) * lift, dry);
	col *= mix(shade_low, shade_top, h);
	col = mix(vec3(dot(col, vec3(0.2126, 0.7152, 0.0722))), col, moss_sat);
	ALBEDO = col * gain * bright * fadev;
	EMISSION = sky_at(SCREEN_UV) * (1.0 - fadev);
	ROUGHNESS = 0.9;                               // matt blades: no pale sky reflections on the tips
	SPECULAR = 0.08;
	NORMAL = normalize(NORMAL + (VIEW_MATRIX * vec4(0.0, 1.5, 0.0, 0.0)).xyz);   // lit like fibres
	ALPHA = t.a;
	ALPHA_SCISSOR_THRESHOLD = 0.5;
	ALPHA_ANTIALIASING_EDGE = 0.45;
}
""" + "\n";

	public const double FIELD_CARD_H = 0.22;             // m: a card's height next to the camera's focus (bigger than the bases' 0.07-0.15)
	public const double FIELD_DENSITY = 18.0;            // cards per m2 near the model (fewer further away, where they are bigger)
	public const double FIELD_TALL = 1.6;                // a card's height / width: taller, slimmer blades than the atlas's square tiles
	public const double FIELD_RADIUS = 8.0;              // vehicle lengths covered by cards (the moss ground layer beyond)

	private static Shader _sky;
	private static Shader _ground;
	private static Shader _moss;
	private static Shader _field;
	private static Texture2D _atlas;

	public static Shader shader(string which)
	{
		if (_moss == null)
		{
			_sky = new Shader();
			_sky.Code = lf(SKY_SHADER);
			_ground = new Shader();
			_ground.Code = lf(GROUND_SHADER);
			_moss = new Shader();
			_moss.Code = lf(MOSS_SHADER);
			_field = new Shader();
			_field.Code = lf(FIELD_SHADER);
		}
		return which switch
		{
			"sky" => _sky,
			"ground" => _ground,
			"moss" => _moss,
			"field" => _field,
			_ => null,
		};
	}

	/// <summary>When the program quits (CardModels.release).</summary>
	public static void release()
	{
		_sky = null;
		_ground = null;
		_moss = null;
		_field = null;
		_atlas = null;
	}

	/// <summary>The blade atlas (card_models/textures/grass_&lt;md5&gt;.webp, written by export_models.grass_file),
	/// null without one.</summary>
	public static Texture2D grass_atlas()
	{
		if (_atlas != null)
			return _atlas;
		foreach (string dir in CardModels.folders())
		{
			string td = dir.PathJoin("textures");
			if (!DirAccess.DirExistsAbsolute(td))
				continue;
			foreach (string f in DirAccess.GetFilesAt(td))
			{
				if (f.StartsWith("grass_", System.StringComparison.Ordinal) && f.EndsWith(".webp", System.StringComparison.Ordinal))
				{
					Image img = Image.LoadFromFile(td.PathJoin(f));
					if (img != null && !img.IsEmpty())
					{
						img.GenerateMipmaps();
						_atlas = ImageTexture.CreateFromImage(img);
						return _atlas;
					}
				}
			}
		}
		return null;
	}

	/// <summary>The grass-card ground (empty until place_grass_field).</summary>
	public static MultiMeshInstance3D make_grass_field()
	{
		var mmi = new MultiMeshInstance3D();
		var m = new ShaderMaterial();
		m.Shader = shader("field");
		Texture2D atlas = grass_atlas();
		if (atlas != null)
			m.SetShaderParameter("atlas", atlas);
		mmi.MaterialOverride = m;
		mmi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		return mmi;
	}

	/// <summary>A crossed pair of upright quads, 1 high and 1 wide, roots at y = 0 (uv v: 1 at the roots, 0 at the tips).</summary>
	private static ArrayMesh _card_mesh()
	{
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		for (int q = 0; q < 2; q++)
		{
			Vector3 d = q == 0 ? new Vector3(0.5f, 0, 0) : new Vector3(0, 0, 0.5f);
			Vector3 n = q == 0 ? new Vector3(0, 0, 1) : new Vector3(1, 0, 0);
			Vector3[] v = { -d, d, d + Vector3.Up, -d + Vector3.Up };
			Vector2[] uv = { new(0, 1), new(1, 1), new(1, 0), new(0, 0) };
			foreach (int i in new[] { 0, 2, 1, 0, 3, 2 })
			{
				st.SetNormal(n);
				st.SetUV(uv[i]);
				st.AddVertex(v[i]);
			}
		}
		return st.Commit();
	}

	/// <summary>Covers the ground around a model with box `box` with grass cards (once per box: the same box keeps its
	/// cards). `view` = the camera's distance at the card's angle: a card's size grows with its distance from the camera
	/// so it looks the same size on screen, and the density falls the same way - a few tens of thousands of cards in all.</summary>
	public static void place_grass_field(MultiMeshInstance3D mmi, Aabb box, double view)
	{
		// the key as GDScript's "%s|%.2f" % [box, view] (str(AABB) is Godot's own text)
		string key = Variant.From(box).AsString() + "|" + GdMath.Fixed(view, 2);
		if (mmi.GetMeta("key", "").AsString() == key)
			return;
		mmi.SetMeta("key", key);
		double length = Math.Max(box.Size.X, box.Size.Z);
		Vector3 c = box.GetCenter();
		double R = length * FIELD_RADIUS;
		double d = Math.Max(view, length);
		var rnd = new RandomNumberGenerator();
		rnd.Seed = 7;
		var xf = new System.Collections.Generic.List<Transform3D>();
		var custom = new System.Collections.Generic.List<Color>();
		double r = 0.0;
		while (r < R)
		{
			double s = FIELD_CARD_H * (d + r) / d;           // card size here
			double dr = s * 0.8;
			double dens = FIELD_DENSITY * Math.Pow(d / (d + r), 2.0);
			int n = (int)Math.Ceiling(Math.Tau * (r + dr * 0.5) * dr * dens);
			for (int k = 0; k < n; k++)
			{
				double a = rnd.Randf() * Math.Tau;
				double rr = r + rnd.Randf() * dr;
				double h = s * rnd.RandfRange(0.7f, 1.3f);
				Basis basis = GdGeom.AxisAngle(Vector3.Up, (float)(rnd.Randf() * Math.PI))
						* Basis.FromScale(new Vector3((float)h, (float)(h * FIELD_TALL), (float)h));
				basis = GdGeom.AxisAngle(GdGeom.Rotated(new Vector3(1, 0, 0), Vector3.Up, (float)(rnd.Randf() * Math.Tau)),
						(float)rnd.RandfRange(-0.2f, 0.2f)) * basis;
				xf.Add(new Transform3D(basis, new Vector3((float)(c.X + Math.Cos(a) * rr),
						(float)(box.Position.Y - 0.004 * h / FIELD_CARD_H), (float)(c.Z + Math.Sin(a) * rr))));
				custom.Add(new Color((float)((rnd.Randi() % 4) / 4.0), rnd.Randf() < 0.5 ? 1f : 0f,
						(float)rnd.RandfRange(0.8f, 1.15f), 1.0f));
			}
			r += dr;
		}
		var mm = new MultiMesh();
		mm.TransformFormat = MultiMesh.TransformFormatEnum.Transform3D;
		mm.UseCustomData = true;
		mm.Mesh = _card_mesh();
		mm.InstanceCount = xf.Count;
		for (int i = 0; i < xf.Count; i++)
		{
			mm.SetInstanceTransform(i, xf[i]);
			mm.SetInstanceCustomData(i, custom[i]);
		}
		mmi.Multimesh = mm;
		var m = (ShaderMaterial)mmi.MaterialOverride;
		m.SetShaderParameter("centre", c);
		m.SetShaderParameter("far", length * FAR_PER_LENGTH);
		mmi.SetMeta("cards", xf.Count);
	}

	/// <summary>The moss: the ground layer and MOSS_SHELLS layers above it (positioned by place_moss).</summary>
	public static Node3D make_moss()
	{
		var root = new Node3D();
		var plane = new PlaneMesh();
		plane.Size = new Vector2(1, 1);
		for (int i = 0; i < MOSS_SHELLS + 1; i++)
		{
			var mi = new MeshInstance3D();
			mi.Mesh = plane;
			var m = new ShaderMaterial();
			m.Shader = shader("moss");
			m.SetShaderParameter("t", (double)i / MOSS_SHELLS);
			m.SetShaderParameter("is_base", i == 0);
			mi.MaterialOverride = m;
			mi.CastShadow = i == 0 ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
			root.AddChild(mi);
		}
		return root;
	}

	/// <summary>Puts the moss under a model with box `box` (Godot axes), like blender_render.py.</summary>
	public static void place_moss(Node3D moss, Aabb box)
	{
		double length = Math.Max(box.Size.X, box.Size.Z);
		double far = length * FAR_PER_LENGTH;
		Vector3 c = box.GetCenter();
		for (int i = 0; i < moss.GetChildCount(); i++)
		{
			var mi = moss.GetChild<MeshInstance3D>(i);
			mi.Position = new Vector3(c.X, (float)(box.Position.Y + 0.005 + MOSS_HEIGHT * (double)i / MOSS_SHELLS), c.Z);
			mi.Scale = new Vector3((float)(2.0 * far), 1.0f, (float)(2.0 * far));
			var m = (ShaderMaterial)mi.MaterialOverride;
			m.SetShaderParameter("centre", c);
			m.SetShaderParameter("far", far);
		}
	}

	/// <summary>Sky parameters for a material using SKY_FUNC.</summary>
	public static void set_sky(ShaderMaterial m, Texture2D sky, Color top, Color horizon, double screen_aspect)
	{
		m.SetShaderParameter("use_sky_tex", sky != null);
		if (sky != null)
		{
			m.SetShaderParameter("sky_tex", sky);
			m.SetShaderParameter("tex_aspect", (double)sky.GetWidth() / Math.Max((double)sky.GetHeight(), 1.0));
		}
		m.SetShaderParameter("top_color", top);
		m.SetShaderParameter("horizon_color", horizon);
		m.SetShaderParameter("screen_aspect", screen_aspect);
	}
}
