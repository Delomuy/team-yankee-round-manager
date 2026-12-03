using System.Linq;
using Godot;

namespace TYHelper;

/// <summary>
/// The start menu (scenes/main_menu.tscn): the program name or the title picture chosen in Settings, and one button
/// per section (a child of %Sections, named after the section). A press emits OpenRequested with that name.
/// *Import, export and print* opens ExportDialog instead (a window, not a section).
/// </summary>
public partial class MainMenu : CenterContainer
{
	[Signal]
	public delegate void OpenRequestedEventHandler(string section);

	public override void _Notification(int what)
	{
		if (what == NotificationSceneInstantiated)
		{
			RefreshTitle();
			RefreshSections();
		}
	}

	public override void _Ready()
	{
		foreach (Button button in SectionButtons())
		{
			string section = button.Name;
			button.Pressed += () => Open(section);
		}
		GetNode<Button>("%Export").Pressed += () => ExportDialog.open(this, null);
		GetNode<Button>("%Exit").Pressed += () => GetTree().Quit();
	}

	/// <summary>Asks to open a section (what its button does).</summary>
	public void Open(string section) => EmitSignal(SignalName.OpenRequested, section);

	/// <summary>true = this section is hidden by Settings &gt; Hide the Battle and Test range sections.</summary>
	public bool IsHidden(string section) =>
			section is "Battle" or "Test range" && AppSettings.hide_battle();

	public void RefreshSections()
	{
		foreach (Button button in SectionButtons())
			button.Visible = !IsHidden(button.Name);
	}

	/// <summary>true = the section's button is shown on the menu.</summary>
	public bool ShowsSection(string section) => GetNode<Button>($"%Sections/{section}").Visible;

	/// <summary>Shows the title picture if there is one, else the program name.</summary>
	public void RefreshTitle()
	{
		var texture = AppSettings.title_texture();
		var picture = GetNode<TextureRect>("%TitlePicture");
		var name = GetNode<Label>("%TitleName");
		picture.Texture = texture;
		picture.Visible = texture != null;
		name.Visible = texture == null;
		name.Text = AppSettings.ProgramName;
		if (texture == null)
			return;
		const float width = 460f;
		float height = Mathf.Clamp(width * texture.GetHeight() / Mathf.Max(texture.GetWidth(), 1f), 60f, 300f);
		picture.CustomMinimumSize = new Vector2(width, height);
	}

	private System.Collections.Generic.IEnumerable<Button> SectionButtons() =>
			GetNode("%Sections").GetChildren().OfType<Button>();
}
