using System;
using Godot;

/// <summary>Infantry, gun teams, command teams, other unarmoured dismounts.</summary>
[GlobalClass]
public partial class GroundUnitData : UnitData
{
	/// <summary>The vehicle unit this company rides in.</summary>
	public string transport_name { get; set; } = "";
	public StringName transport_id { get; set; } = new("");
	/// <summary>Every vehicle it can ride in (some formations offer several).</summary>
	public string[] transport_ids { get; set; } = Array.Empty<string>();

	public GroundUnitData() => category = 1;
}
