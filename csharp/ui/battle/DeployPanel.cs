using System;
using System.Collections.Generic;
using Godot;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Round 0: the set-up before the first turn. For every player there are two sets, the infantry and the carriers.
/// Drag an infantry model onto a carrier: on its TOP half to ride on the outside (up to 3, ground vehicles only), on
/// its BOTTOM half to ride inside (as many as "Passengers" on the vehicle's card). Drag it back onto the infantry
/// set to put it on foot again. Nothing else happens in this round.
/// </summary>
[GlobalClass]
public partial class DeployPanel : StepPanel
{
	private Label _status;

	private static readonly PackedScene LAYOUT = GD.Load<PackedScene>("res://scenes/step_deploy.tscn");
	private static readonly PackedScene PLAYER = GD.Load<PackedScene>("res://scenes/deploy_player.tscn");
	private static readonly PackedScene CARRIER = GD.Load<PackedScene>("res://scenes/carrier_box.tscn");

	public override void build()
	{
		var n = unpack(LAYOUT);                 // scenes/step_deploy.tscn
		((Label)n["Note"]).Text = Lang.Fill(Lang.T("Drag an infantry model onto a carrier: drop it on the TOP box to ride on the outside (up to %d, "
				+ "not on aircraft), on the BOTTOM box to ride inside (as many as 'Passengers' on the vehicle's card). "
				+ "Drag it back to the infantry box to leave it on foot. When everybody is placed press 'Start round 1'. "
				+ "Later, models mount and dismount in the Movement step."), RIDERS_ON_TOP);
		_status = (Label)n["Status"];
		for (int p = 0; p < state.player_count(); p++)
			AddChild(PlayerBlock(p));
	}

	private static string Kind(int player) => "model_p" + player;     // drag-and-drop kind, not a text: never translated

	private ModelTile Tile(UnitInstance u, TeamState m, int player, bool draggable)
	{
		ModelTile tile = new ModelTile().setup(u, m, state.player_color(player));
		if (draggable)
			tile.drag_payload = new GDict { { "kind", Kind(player) }, { "code", m.code } };
		return tile;
	}

	/// <summary>Sets up a drop box (scenes/drop_box.tscn, inside the player and carrier scenes) -> the flow its tiles go in.</summary>
	private HFlowContainer Zone(DropZone zone, int player, string title, Action<GDict> handler)
	{
		zone.Visible = true;
		zone.accepts = Kind(player);
		zone.AddThemeStyleboxOverride("panel", AppTheme.box(new Color(0.93f, 0.91f, 0.85f), AppTheme.EDGE, 1, 8, 6, 4));
		zone.dropped += payload => handler(payload);
		zone.GetNode<Label>("%Head").Text = title;
		return zone.GetNode<HFlowContainer>("%Flow");
	}

	private Control PlayerBlock(int player)
	{
		Color color = state.player_color(player);
		var block = PLAYER.Instantiate<PaperPanel>();             // scenes/deploy_player.tscn
		block.FrameColor = color;
		var v = block.GetNode<VBoxContainer>("%Body");
		v.AddChild(UIUtil.title_bar(state.player_names[player].AsString(), TEAM_NAMES[state.team_of(player)], color, 17, ""));
		v.MoveChild(v.GetChild(v.GetChildCount() - 1), 0);
		var infantry = new List<(UnitInstance U, TeamState M)>();       // on foot
		var carriers = new List<(UnitInstance U, TeamState M)>();
		foreach (UnitInstance u in Units(state.living(player)))
		{
			foreach (TeamState m in u.teams)
			{
				if (!m.is_alive())
					continue;
				if (m.is_vehicle)
				{
					if (m.capacity > 0 || (m.rides_on_top_ok && !m.is_aircraft))
						carriers.Add((u, m));
				}
				else if (u.is_ground())
				{
					infantry.Add((u, m));
				}
			}
		}
		if (infantry.Count == 0 || carriers.Count == 0)
		{
			var note = block.GetNode<Label>("%Note");
			note.Text = infantry.Count == 0 ? "No infantry to carry." : "No vehicles that can carry infantry.";
			note.Visible = true;
			block.GetNode<Control>("%Columns").Visible = false;
			return block;
		}

		// ---- set 1: the infantry (on foot)
		HFlowContainer pool = Zone(block.GetNode<DropZone>("%Pool"), player, "INFANTRY ON FOOT  (drag onto a carrier)",
				payload => OnDropped(payload, "", false));
		foreach (var pair in infantry)
			if (!pair.M.mounted())
				pool.AddChild(Tile(pair.U, pair.M, player, true));
		// ---- set 2: the carriers
		var flow = block.GetNode<HFlowContainer>("%Carriers");
		foreach (var pair in carriers)
			flow.AddChild(CarrierBox(pair.U, pair.M, player));
		return block;
	}

	/// <summary>A carrier with its two drop boxes (scenes/carrier_box.tscn): on top (outside) above it, inside below it.</summary>
	private Control CarrierBox(UnitInstance u, TeamState c, int player)
	{
		var v = CARRIER.Instantiate<VBoxContainer>();
		if (c.rides_on_top_ok && !c.is_aircraft)                // only Armoured Tank Teams carry infantry on top
		{
			var riders = state.passengers(c, true);
			HFlowContainer top = Zone(v.GetNode<DropZone>("%OnTop"), player, Lang.Fill(Lang.T("ON TOP  %d / %d"), riders.Count, RIDERS_ON_TOP),
					payload => OnDropped(payload, c.code, true));
			foreach (TeamState m in Models(riders))
				top.AddChild(Tile(state.unit_of(m), m, player, true));
		}
		v.GetNode("%Middle").AddChild(Tile(u, c, player, false));
		if (c.capacity > 0)
		{
			var inside = state.passengers(c, false);
			HFlowContainer bottom = Zone(v.GetNode<DropZone>("%Inside"), player, Lang.Fill(Lang.T("INSIDE  %d / %d"), inside.Count, c.capacity),
					payload => OnDropped(payload, c.code, false));
			foreach (TeamState m in Models(inside))
				bottom.AddChild(Tile(state.unit_of(m), m, player, true));
		}
		else
		{
			v.GetNode<Control>("%NoSeats").Visible = true;
		}
		return v;
	}

	/// <summary>An infantry model was dropped: on a carrier box (`carrier_code`) or back on the infantry set ("").</summary>
	private void OnDropped(GDict payload, string carrier_code, bool on_top)
	{
		TeamState m = state.find_model(payload.TryGetValue("code", out Variant c) ? c.AsString() : "");
		if (m == null)
			return;
		place(m, carrier_code, on_top);
	}

	/// <summary>Puts model `m` in / on the carrier with that code ("" = on foot). Returns false when there is no room.</summary>
	public bool place(TeamState m, string carrier_code, bool on_top)
	{
		bool ok = true;
		if (carrier_code == "")
		{
			if (m.carrier != null)
				state.mount(m, null);
		}
		else
		{
			TeamState c = state.find_model(carrier_code);
			string why = c != null ? state.mount_problem(m, c, on_top) : "No such carrier.";
			ok = c != null && state.mount(m, c, on_top);
			if (!ok)
			{
				CallDeferred(MethodName.rebuild);
				Callable.From(() => SetStatus(why)).CallDeferred();
				return false;
			}
		}
		string message = "";
		CallDeferred(MethodName.rebuild);
		Callable.From(() => SetStatus(message)).CallDeferred();
		return ok;
	}

	private void SetStatus(string text)
	{
		if (IsInstanceValid(_status))
			_status.Text = text;
	}
}
