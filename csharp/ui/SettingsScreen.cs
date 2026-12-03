using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// The Settings section (scenes/settings.tscn), in four boxes: Game options, Program settings (language, window mode,
/// hidden sections, start menu title picture), Battle statistics and Program folders. Every change is saved at once
/// (AppSettings). "Hide HQ units" lives in the Cards section.
/// </summary>
[GlobalClass]
public partial class SettingsScreen : MarginContainer
{
	[Signal]
	public delegate void TitleChangedEventHandler();

	/// <summary>"Hide the Battle and Test range sections" was ticked or unticked.</summary>
	[Signal]
	public delegate void SectionsChangedEventHandler();

	// still GDScript: called through the script resources
	private static GDScript Script(string path) => GD.Load<GDScript>(path);
	private static GDScript Statistics => Script("res://scripts/ui/battle_stats_dialog.gd");

	private readonly List<string> _languageCodes = new();
	private OptionButton _language, _windowMode;
	private CheckBox _useFormations;
	private Label _formationsMessage;

	public override void _Ready()
	{
		Tick("%ManualDice", AppSettings.manual_dice(), on => AppSettings.set_manual_dice(on, true));
		Tick("%NoMorale", AppSettings.no_morale(), on => AppSettings.set_no_morale(on, true));
		Tick("%Alternate", AppSettings.alternate_activations(), on => AppSettings.set_alternate_activations(on, true));
		Tick("%LimitUnits", AppSettings.limit_units(), on => AppSettings.set_limit_units(on, true));
		Tick("%HideBattle", AppSettings.hide_battle(), on => AppSettings.set_hide_battle(on, true), () => EmitSignal(SignalName.SectionsChanged));
		_useFormations = GetNode<CheckBox>("%UseFormations");
		_useFormations.SetPressedNoSignal(AppSettings.use_formations());
		_useFormations.Toggled += UseFormationsToggled;
		_formationsMessage = GetNode<Label>("%FormationsMessage");

		_language = GetNode<OptionButton>("%Language");
		foreach (Variant v in Lang.available())
		{
			GDict l = v.AsGodotDictionary();
			_language.AddItem(l["name"].AsString());
			_languageCodes.Add(l["code"].AsString());
		}
		_language.Select(Math.Max(_languageCodes.IndexOf(AppSettings.language()), 0));
		_language.ItemSelected += LanguageSelected;

		_windowMode = GetNode<OptionButton>("%WindowMode");
		List<GArray> modes = DisplayModes();
		foreach (GArray mode in modes)
		{
			_windowMode.AddItem(mode[1].AsString());
			if (mode[0].AsString() == AppSettings.display_mode())
				_windowMode.Select(_windowMode.ItemCount - 1);
		}
		_windowMode.ItemSelected += i => AppSettings.set_display_mode(modes[(int)i][0].AsString(), true);

		GetNode<Label>("%MenuTitleNote").Text = Lang.Fill(
				Tr("The start menu shows the name \"%s\". Choose a picture to show instead (PNG, JPG or WEBP)."), ProgramName());
		var dialog = GetNode<FileDialog>("%PictureDialog");
		dialog.FileSelected += PictureChosen;
		GetNode<Button>("%Choose").Pressed += () => dialog.PopupCenteredRatio(0.7f);
		GetNode<Button>("%Remove").Pressed += () =>
		{
			AppSettings.clear_title_image();
			ShowTitle();
			EmitSignal(SignalName.TitleChanged);
		};
		GetNode<Button>("%PastBattles").Pressed += () => ShowStatistics("TAB_PAST");
		GetNode<Button>("%GlobalStatistics").Pressed += () => ShowStatistics("TAB_GLOBAL");
		GetNode("%Folders").AddChild(ProgramFolders.rows(760, false));
		ShowTitle();
	}

	/// <summary>The language codes of the drop-down, in its order.</summary>
	public string[] LanguageCodes() => _languageCodes.ToArray();

	private static string ProgramName() => AppSettings.ProgramName;

	private static List<GArray> DisplayModes() =>
			AppSettings.display_modes().Select(m => m.AsGodotArray()).ToList();

	/// <summary>A tick box that shows and stores one AppSettings option.</summary>
	private void Tick(string node, bool value, Action<bool> set, Action after = null)
	{
		var box = GetNode<CheckBox>(node);
		box.SetPressedNoSignal(value);
		box.Toggled += on =>
		{
			set(on);
			after?.Invoke();
		};
	}

	private void ShowStatistics(string tab) =>
			Statistics.Call("open", this).AsGodotObject().Call("show_tab", Statistics.GetScriptConstantMap()[tab]);

	private void ShowTitle()
	{
		var texture = AppSettings.title_texture();
		var preview = GetNode<TextureRect>("%TitlePreview");
		preview.Texture = texture;
		preview.Visible = texture != null;
		GetNode<Label>("%TitleState").Text = texture != null
				? Tr("Current title: picture") : Lang.Fill(Tr("Current title: the name \"%s\""), ProgramName());
	}

	private void LanguageSelected(long index)
	{
		if (index < 0 || index >= _languageCodes.Count)
			return;
		AppSettings.set_language(_languageCodes[(int)index], true);
		ShowTitle();
		GetNode<Label>("%LanguageMessage").Text =
				Tr("Most texts change at once; a few change when their screen is opened again or the program restarts.");
	}

	/// <summary>
	/// Ticking is refused while an army without a formation has unsaved units; otherwise the armies without a
	/// formation are closed and every army left gets one (ArmyManager.apply_use_formations).
	/// </summary>
	private void UseFormationsToggled(bool on)
	{
		Node armies = GetNode("/root/ArmyManager");
		_formationsMessage.Visible = false;
		if (!on)
		{
			AppSettings.set_use_formations(false, true);
			armies.EmitSignal("roster_changed");             // the Armies page lets formations be unticked again
			return;
		}
		GArray blocking = armies.Call("armies_blocking_formations").AsGodotArray();
		if (blocking.Count > 0)
		{
			GDScript saved = Script("res://scripts/ui/saved_armies_page.gd");
			IEnumerable<string> names = blocking.Select(a =>
					$"{a.AsGodotObject().Get("army_name").AsString()} ({saved.Call("saved_text", a).AsString().ToLower()})");
			_useFormations.SetPressedNoSignal(false);
			ShowFormationsMessage(Lang.Fill(Lang.T("Not switched on. These armies have no formation and units that are not saved: %s. "),
					string.Join(", ", names)) + Lang.T("Save them (Armies > Saved armies) or give them a formation first."), true);
			return;
		}
		AppSettings.set_use_formations(true, true);
		string[] closed = armies.Call("apply_use_formations").AsStringArray();
		ShowFormationsMessage(Lang.T("Switched on.") + (closed.Length == 0 ? ""
				: Lang.Fill(Lang.T(" Closed the armies without a formation (they stay in their saved files): %s."),
						string.Join(", ", closed))), false);
	}

	private void ShowFormationsMessage(string text, bool bad)
	{
		_formationsMessage.Text = text;
		_formationsMessage.AddThemeColorOverride("font_color",
				bad ? new Color(0.74f, 0.10f, 0.10f) : new Color(0.10f, 0.48f, 0.15f));
		_formationsMessage.Visible = true;
	}

	private void PictureChosen(string path)
	{
		var error = AppSettings.set_title_image(path);
		ShowTitle();
		if (error != Error.Ok)
			GetNode<Label>("%TitleState").Text = Lang.Fill(Lang.T("Could not use that file as a picture (error %d)."), (int)error);
		EmitSignal(SignalName.TitleChanged);
	}
}
