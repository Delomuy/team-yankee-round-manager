using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// One model on the table: a vehicle, aircraft, gun or infantry team. Its code ("IA3") is the type of its unit
/// (I infantry, T tanks, A artillery, C carriers, H helicopters, P planes), which unit of that type, and the model.
/// </summary>
[GlobalClass]
public partial class TeamState : RefCounted
{
	private const int Ok = 0, BailedOut = 1, Destroyed = 2;    // UnitDefs.Status

	public string team_name { get; set; } = "";       // code + kind, used in the log
	public string code { get; set; } = "";
	public string kind { get; set; } = "";            // what the model is: "BMP-1" ...
	/// <summary>The version of the model when a "Replace ... with ..." upgrade changed it ("" = its kind).</summary>
	public string variant { get; set; } = "";
	/// <summary>{"name", "front", "side", "top", "rules"} when it differs from its card's armour.</summary>
	public GDict armour { get; set; } = new();
	public int status { get; set; } = Ok;
	public GArray weapons { get; set; } = new();      // indexes into the unit's weapons this model can fire
	public bool is_vehicle { get; set; }              // can carry infantry
	public bool is_aircraft { get; set; }
	public int capacity { get; set; }                 // infantry models that fit inside
	public TeamState carrier { get; set; }            // the vehicle this infantry model is in / on
	public bool on_top { get; set; }
	public GDict fired { get; set; } = new();         // weapon index -> true: fired this turn
	public bool mounted_this_turn { get; set; }
	public bool dismounted_this_turn { get; set; }
	public bool rides_on_top_ok { get; set; }         // up to three Infantry Teams can ride on top of it
	public bool in_building { get; set; }
	// how this model moved in its own last Movement step (UnitInstance.MoveMode)
	public int move_mode { get; set; }
	public int move_distance { get; set; }
	public bool cross_failed { get; set; }            // Bogged Down

	/// <summary>A model of this kind (GDScript cannot pass arguments to a C# constructor).</summary>
	public static TeamState create(string name) => new() { team_name = name, kind = name };

	/// <summary>What the model is called on the table.</summary>
	public string shown_kind() => variant != "" ? variant : kind;

	/// <summary>An OK model can move, shoot and assault.</summary>
	public bool is_active() => status == Ok;

	public bool is_alive() => status != Destroyed;

	public bool bogged() => cross_failed && is_alive();

	/// <summary>Carried by a vehicle that is still alive.</summary>
	public bool mounted() => carrier != null && carrier.is_alive() && is_alive();

	public void dismount()
	{
		carrier = null;
		on_top = false;
	}

	public string place_text()
	{
		if (!mounted())
			return in_building ? Lang.T("in a building") : "";
		return (on_top ? "on top of " : "inside ") + carrier.code;
	}

	public string status_text() => status switch
	{
		BailedOut => Lang.T("Bailed out"),
		Destroyed => "Destroyed",
		_ => "OK",
	};
}
