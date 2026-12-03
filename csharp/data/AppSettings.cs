using Godot;
using GArray = Godot.Collections.Array;

/// <summary>
/// The user's settings, kept in user://settings.cfg. Game options: whether dice results are typed in by the user,
/// hide HQ cards, no morale, limit units, formations. Program settings: the language (Lang), the window mode
/// (display_mode) and the optional picture shown on the start menu instead of the program name.
/// Game options: hide_hq() is applied by the card lists (CardBrowser; its tick box is in the Cards section),
/// limit_units() by the army list (Army). no_morale() is only stored (Morale is not programmed yet).
/// use_formations() forces a formation on every army (Army.require_formation, ArmyManager.apply_use_formations,
/// ArmyFiles.load_file, Army.list_problems).
/// alternate_activations() = new battles use alternating unit activations (BattleState.activation_mode, set by main.gd).
/// hide_battle() = the Battle and Test range sections are left out of the start menu and the navigation bar, and
/// Armies has no Start battle button (main.gd apply_hidden_sections).
/// GDScript sees neither C# constants nor default arguments: the constants are functions (program_name(),
/// display_modes(), default_display()) and every set_* takes `store`.
/// </summary>
[GlobalClass]
public partial class AppSettings : RefCounted
{
	public const string ProgramName = "TY helper";
	private const string File = "user://settings.cfg";
	private const string TitleImage = "user://title_image.png";
	private const int TitleMaxSide = 1600;
	private const int WindowIconSide = 256;      // the title picture is also the window / taskbar icon (apply_window_icon)
	/// <summary>= project.godot window/size/mode=3</summary>
	public const string DefaultDisplay = "borderless";
	/// <summary>The window modes the Settings drop-down offers, in its order: [id, shown text].</summary>
	private static readonly string[,] DisplayModes =
	{
		{ "windowed", "Windowed" }, { "maximized", "Windowed, maximised" },
		{ "borderless", "Fullscreen windowed (borderless)" }, { "fullscreen", "Fullscreen (exclusive)" },
	};

	private static bool _loaded;
	private static bool _manualDice;
	private static bool _hideHq;
	private static bool _noMorale;
	private static bool _useFormations;
	private static bool _limitUnits = true;
	private static bool _alternate;
	private static bool _hideBattle;
	private static string _language = "en";
	private static string _displayMode = DefaultDisplay;
	/// <summary>Double-sided card printing: how far (mm, + = right / down) every back is moved on the back pages to make
	/// up for the printer (CardPrint.layout). Starts at 1 mm right: the user's printer put the backs 1 mm to the left.</summary>
	private static Vector2 _printBackOffset = new(1, 0);

	public static string program_name() => ProgramName;

	public static string default_display() => DefaultDisplay;

	/// <summary>[[id, shown text], ...] (the window modes of the Settings drop-down).</summary>
	public static GArray display_modes()
	{
		var result = new GArray();
		for (int i = 0; i < DisplayModes.GetLength(0); i++)
			result.Add(new GArray { DisplayModes[i, 0], DisplayModes[i, 1] });
		return result;
	}

	private static void Ensure()
	{
		if (_loaded)
			return;
		_loaded = true;
		var cfg = new ConfigFile();
		if (cfg.Load(File) != Error.Ok)
			return;
		_manualDice = cfg.GetValue("dice", "manual", false).AsBool();
		_hideHq = cfg.GetValue("game", "hide_hq", false).AsBool();
		_noMorale = cfg.GetValue("game", "no_morale", false).AsBool();
		_useFormations = cfg.GetValue("game", "use_formations", false).AsBool();
		_limitUnits = cfg.GetValue("game", "limit_units", true).AsBool();
		_alternate = cfg.GetValue("game", "alternate_activations", false).AsBool();
		_hideBattle = cfg.GetValue("program", "hide_battle", false).AsBool();
		_language = cfg.GetValue("program", "language", "en").AsString();
		_displayMode = cfg.GetValue("program", "display_mode", DefaultDisplay).AsString();
		_printBackOffset = cfg.GetValue("print", "back_offset", new Vector2(1, 0)).AsVector2();
	}

	public static void save()
	{
		Ensure();
		var cfg = new ConfigFile();
		cfg.SetValue("dice", "manual", _manualDice);
		cfg.SetValue("game", "hide_hq", _hideHq);
		cfg.SetValue("game", "no_morale", _noMorale);
		cfg.SetValue("game", "use_formations", _useFormations);
		cfg.SetValue("game", "limit_units", _limitUnits);
		cfg.SetValue("game", "alternate_activations", _alternate);
		cfg.SetValue("program", "hide_battle", _hideBattle);
		cfg.SetValue("program", "language", _language);
		cfg.SetValue("program", "display_mode", _displayMode);
		cfg.SetValue("print", "back_offset", _printBackOffset);
		cfg.Save(File);
	}

	private static void Store(bool store)
	{
		if (store)
			save();
	}

	// ------------------------------------------------------------------ printing

	/// <summary>How far every back is moved on the back pages of a double-sided print, in mm (+ x = right, + y = down).</summary>
	public static Vector2 print_back_offset()
	{
		Ensure();
		return _printBackOffset;
	}

	public static void set_print_back_offset(Vector2 mm, bool store)
	{
		Ensure();
		_printBackOffset = mm;
		Store(store);
	}

	// ------------------------------------------------------------------ hidden sections

	/// <summary>true = the Battle and Test range sections are hidden (start menu, navigation bar, Armies' Start battle button).</summary>
	public static bool hide_battle()
	{
		Ensure();
		return _hideBattle;
	}

	public static void set_hide_battle(bool on, bool store)
	{
		Ensure();
		_hideBattle = on;
		Store(store);
	}

	// ------------------------------------------------------------------ game options

	/// <summary>true = HQ (commander) cards are left out of the card lists (Cards and the army editor). Armies keep the
	/// HQ cards they already have.</summary>
	public static bool hide_hq()
	{
		Ensure();
		return _hideHq;
	}

	public static void set_hide_hq(bool on, bool store)
	{
		Ensure();
		_hideHq = on;
		Store(store);
	}

	/// <summary>true = play without Unit and Formation Morale. Stored only: Morale is not programmed yet.</summary>
	public static bool no_morale()
	{
		Ensure();
		return _noMorale;
	}

	public static void set_no_morale(bool on, bool store)
	{
		Ensure();
		_noMorale = on;
		Store(store);
	}

	/// <summary>true = battles started from the Armies tab use alternating unit activations: one unit plays all its
	/// steps, then a unit of the next player (BattleState.activation_mode).</summary>
	public static bool alternate_activations()
	{
		Ensure();
		return _alternate;
	}

	public static void set_alternate_activations(bool on, bool store)
	{
		Ensure();
		_alternate = on;
		Store(store);
	}

	/// <summary>true = each army may take a support unit only UnitData.max_copies times (2 for artillery and AA, 1 for
	/// the rest by default) and never together with a unit it is exclusive with (UnitData.exclusive_with). Formation
	/// units do not count. Used by Army.support_problem / room_for / list_problems.</summary>
	public static bool limit_units()
	{
		Ensure();
		return _limitUnits;
	}

	public static void set_limit_units(bool on, bool store)
	{
		Ensure();
		_limitUnits = on;
		Store(store);
	}

	/// <summary>true = every army must have a formation: new armies get one, armies without one cannot be loaded or
	/// fielded. Switched on in Settings only when no army without a formation has unsaved units (ArmyManager).</summary>
	public static bool use_formations()
	{
		Ensure();
		return _useFormations;
	}

	public static void set_use_formations(bool on, bool store)
	{
		Ensure();
		_useFormations = on;
		Store(store);
	}

	/// <summary>true = every dice roll asks the user for the result (real dice on the table).</summary>
	public static bool manual_dice()
	{
		Ensure();
		return _manualDice;
	}

	/// <summary>Changes the setting. `store` = false changes it for this run only (the smoke test uses that).</summary>
	public static void set_manual_dice(bool on, bool store)
	{
		Ensure();
		_manualDice = on;
		Store(store);
	}

	// ------------------------------------------------------------------ program settings

	/// <summary>The language code of the program ("en", "es" ...; see Lang). main.gd applies it at start.</summary>
	public static string language()
	{
		Ensure();
		return _language;
	}

	/// <summary>Changes the language and switches the program to it (Lang.apply). `store` = false: for this run only.</summary>
	public static void set_language(string code, bool store)
	{
		Ensure();
		_language = code;
		Lang.apply(code);
		Store(store);
	}

	// ------------------------------------------------------------------ display mode

	/// <summary>How the program's window is shown: "windowed", "maximized", "borderless" or "fullscreen".</summary>
	public static string display_mode()
	{
		Ensure();
		return _displayMode;
	}

	/// <summary>Changes the window mode and applies it at once. `store` = false: for this run only.</summary>
	public static void set_display_mode(string mode, bool store)
	{
		Ensure();
		bool ok = false;
		for (int i = 0; i < DisplayModes.GetLength(0); i++)
			ok = ok || DisplayModes[i, 0] == mode;
		_displayMode = ok ? mode : DefaultDisplay;
		apply_display_mode();
		Store(store);
	}

	/// <summary>Puts the window in the stored mode (main.gd at start, and every change). Does nothing without a real
	/// window (headless runs). Windowed mode gets the 1600 x 900 size, centred, when it would not fit or was fullscreen.</summary>
	public static void apply_display_mode()
	{
		Ensure();
		if (DisplayServer.GetName() == "headless")
			return;
		switch (_displayMode)
		{
			case "windowed":
				bool wasFull = DisplayServer.WindowGetMode() != DisplayServer.WindowMode.Windowed;
				DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
				DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, false);
				if (wasFull)
				{
					Rect2I screen = DisplayServer.ScreenGetUsableRect(DisplayServer.WindowGetCurrentScreen());
					var want = new Vector2I(Mathf.Min(1600, screen.Size.X - 40), Mathf.Min(900, screen.Size.Y - 60));
					DisplayServer.WindowSetSize(want);
					DisplayServer.WindowSetPosition(screen.Position + (screen.Size - want) / 2);
				}
				break;
			case "maximized":
				DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
				DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, false);
				DisplayServer.WindowSetMode(DisplayServer.WindowMode.Maximized);
				break;
			case "fullscreen":
				DisplayServer.WindowSetMode(DisplayServer.WindowMode.ExclusiveFullscreen);
				break;
			default:
				DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
				break;
		}
	}

	// ------------------------------------------------------------------ title picture

	public static bool has_title_image() => FileAccess.FileExists(TitleImage);

	public static Texture2D title_texture()
	{
		if (!has_title_image())
			return null;
		Image img = Image.LoadFromFile(TitleImage);
		if (img == null || img.IsEmpty())
			return null;
		return ImageTexture.CreateFromImage(img);
	}

	/// <summary>Copies any image file to be the title picture (re-saved as PNG, shrunk to TitleMaxSide). Returns an Error code.</summary>
	public static Error set_title_image(string source_path)
	{
		Image img = Image.LoadFromFile(source_path);
		if (img == null || img.IsEmpty())
			return Error.FileUnrecognized;
		int longest = Mathf.Max(img.GetWidth(), img.GetHeight());
		if (longest > TitleMaxSide)
		{
			double f = (double)TitleMaxSide / longest;
			img.Resize(Mathf.Max((int)(img.GetWidth() * f), 1), Mathf.Max((int)(img.GetHeight() * f), 1), Image.Interpolation.Lanczos);
		}
		Error err = img.SavePng(TitleImage);
		if (err == Error.Ok)
			apply_window_icon();
		return err;
	}

	public static void clear_title_image()
	{
		if (has_title_image())
			DirAccess.RemoveAbsolute(TitleImage);
		apply_window_icon();
	}

	/// <summary>Sets the program's window / taskbar icon: the title picture (centred on a transparent square), else res://icon.svg.</summary>
	public static void apply_window_icon()
	{
		if (DisplayServer.GetName() == "headless")
			return;
		Image img = null;
		if (has_title_image())
		{
			Image src = Image.LoadFromFile(TitleImage);
			if (src != null && !src.IsEmpty())
				img = SquareIcon(src, WindowIconSide);
		}
		if (img == null && GD.Load("res://icon.svg") is Texture2D tex)
			img = tex.GetImage();
		if (img != null)
			DisplayServer.SetIcon(img);
	}

	private static Image SquareIcon(Image src, int side)
	{
		var pic = (Image)src.Duplicate();
		pic.Convert(Image.Format.Rgba8);
		double f = (double)side / Mathf.Max(pic.GetWidth(), pic.GetHeight());
		int w = Mathf.Max((int)(pic.GetWidth() * f), 1);
		int h = Mathf.Max((int)(pic.GetHeight() * f), 1);
		pic.Resize(w, h, Image.Interpolation.Lanczos);
		Image result = Image.CreateEmpty(side, side, false, Image.Format.Rgba8);
		result.Fill(new Color(0, 0, 0, 0));
		result.BlitRect(pic, new Rect2I(0, 0, w, h), new Vector2I((side - w) / 2, (side - h) / 2));
		return result;
	}
}
