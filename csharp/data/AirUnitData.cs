using Godot;

/// <summary>Helicopters and fixed-wing aircraft.</summary>
[GlobalClass]
public partial class AirUnitData : UnitData
{
	public string aircraft_type { get; set; } = "helicopter";   // "helicopter" or "jet"

	public AirUnitData() => category = 2;
}
