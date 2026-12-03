using Godot;

/// <summary>
/// The parchment picture (assets/parchment.jpg) used behind the card sheet, the card pictures and the card grid.
/// If the file is missing everything falls back to a plain paper colour.
/// </summary>
[GlobalClass]
public partial class Paper : RefCounted
{
	public const string PATH = "res://assets/parchment.jpg";
	public static readonly Color FALLBACK = new(0.95f, 0.93f, 0.88f);

	private static Texture2D _tex;
	private static bool _looked;

	public static Texture2D texture()
	{
		if (!_looked)
		{
			_looked = true;
			if (ResourceLoader.Exists(PATH))
				_tex = GD.Load(PATH) as Texture2D;
		}
		return _tex;
	}

	/// <summary>A panel background with the parchment stretched over it. `tint` darkens it (white = as is).
	/// (GDScript defaults were Color.WHITE, 0, 0.)</summary>
	public static StyleBox style(Color tint, int margin_h, int margin_v)
	{
		Texture2D t = texture();
		if (t == null)
		{
			return new StyleBoxFlat
			{
				BgColor = FALLBACK * tint,
				ContentMarginLeft = margin_h, ContentMarginRight = margin_h,
				ContentMarginTop = margin_v, ContentMarginBottom = margin_v,
			};
		}
		return new StyleBoxTexture
		{
			Texture = t,
			ModulateColor = tint,
			ContentMarginLeft = margin_h, ContentMarginRight = margin_h,
			ContentMarginTop = margin_v, ContentMarginBottom = margin_v,
		};
	}
}
