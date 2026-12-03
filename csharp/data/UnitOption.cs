using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>One purchasable size of a unit, e.g. "3x M1A1 Abrams" for 29 points.</summary>
[GlobalClass]
public partial class UnitOption : Resource
{
	public string label { get; set; } = "";
	public int models { get; set; } = 1;              // fighting models (transports are counted separately)
	public int transport_models { get; set; }
	public int points { get; set; }
	public int points_dynamic { get; set; }           // equals points if the source gave none
	/// <summary>[{"count": 4, "name": "BMP-2", "unit_id": "TS107"}, ...] ("unit_id" only on transports).</summary>
	public GArray composition { get; set; } = new();

	public int cost() => points;

	public int cost(bool dynamic) => dynamic ? points_dynamic : points;

	public static UnitOption from_dict(GDict d)
	{
		var o = new UnitOption
		{
			label = d.ContainsKey("label") ? d["label"].AsString() : "",
			models = d.ContainsKey("models") ? d["models"].AsInt32() : 1,
			transport_models = d.ContainsKey("transport_models") ? d["transport_models"].AsInt32() : 0,
			points = d.ContainsKey("points") ? d["points"].AsInt32() : 0,
		};
		o.points_dynamic = d.ContainsKey("points_dynamic") ? d["points_dynamic"].AsInt32() : o.points;
		if (d.ContainsKey("composition"))
			o.composition = d["composition"].AsGodotArray();
		return o;
	}
}
