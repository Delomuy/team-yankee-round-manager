using System;
using System.Collections.Generic;
using Godot;
using GArray = Godot.Collections.Array;

/// <summary>
/// Starting Step: Remount bailed-out tanks, Rally pinned down units, roll for Strike Aircraft. One row per unit
/// (scenes/starting_row.tscn). The rolls wait for the dice window when the dice are typed in.
/// </summary>
[GlobalClass]
public partial class StartingPanel : StepPanel
{
	private static readonly PackedScene ROW = GD.Load<PackedScene>("res://scenes/starting_row.tscn");

	public override void build()
	{
		AddChild(step_top("Starting Step", Lang.T("Rules order: Formation Morale, Victory Conditions, Ambushes, Strike Aircraft, Reserves, Rally Pinned Down units, "
				+ "free Bogged Down tanks, Remount Bailed Out tanks, remove your Smoke. Here: roll for Strike Aircraft, Rally and Remount. "
				+ "Bogged Down models were freed automatically. Remove the Smoke you fired last turn. Morale, Ambushes and Reserves are not "
				+ "automated: roll them by hand if needed."), Array.Empty<Button>()));
		bool any = false;
		foreach (UnitInstance u in Units(state.friendly_living()))
		{
			int bailed = u.count_status(BAILED_OUT);
			bool strike = u.is_strike_aircraft();
			if (bailed == 0 && !u.pinned && !strike)
				continue;
			any = true;
			var row = ROW.Instantiate<HBoxContainer>();               // scenes/starting_row.tscn
			var nameBtn = row.GetNode<Button>("%Name");
			nameBtn.Text = unit_text(u);
			nameBtn.Pressed += () => show_card(u);
			row.GetNode<Button>("%Card").Pressed += () => CardPopup(u.data, this);
			var result = row.GetNode<Label>("%Result");
			if (bailed > 0)
			{
				int need = u.data.remount > 0 ? u.data.remount : u.data.courage;
				ShowButton(row.GetNode<Button>("%Remount"), Lang.Fill(Lang.T("Remount %d bailed-out team(s) (%s)"), bailed, Needed(need)),
						() => OnRemount(u, result));
			}
			if (u.pinned)
			{
				int needR = u.data.rally > 0 ? u.data.rally : u.data.courage;
				ShowButton(row.GetNode<Button>("%Rally"), Lang.Fill(Lang.T("Rally (%s)"), Needed(needR)), () => OnRally(u, result));
			}
			if (strike)
			{
				int arrive = ShootingRules.unit_has(u.data, "Jump Jet") ? 3 : 4;
				ShowButton(row.GetNode<Button>("%Arrival"), Lang.Fill(Lang.T("Roll for arrival (%s)"), Needed(arrive)), () => OnArrival(u, arrive, result));
			}
			AddChild(row);
		}
		if (!any)
			AddChild(UIUtil.note("Nothing to remount, rally or roll for in this step."));
	}

	private static void ShowButton(Button b, string text, Action action)
	{
		b.Text = text;
		b.Visible = true;
		b.Pressed += action;
	}

	private async void OnRemount(UnitInstance u, Label result)
	{
		int need = u.data.remount > 0 ? u.data.remount : u.data.courage;
		var lines = new List<string>();
		var bailed = new List<TeamState>();
		var codes = new List<string>();
		foreach (TeamState t in u.teams)
		{
			if (t.status == BAILED_OUT)
			{
				bailed.Add(t);
				codes.Add(t.code);
			}
		}
		GArray rolls = await DiceRolls.Dice(bailed.Count, Lang.Fill(Lang.T("Remount for %s, one die per bailed-out model in this order: %s"),
				u.label, string.Join(", ", codes)), need);
		if (!IsInstanceValid(this))
			return;                                  // the step was closed while the dice were typed in
		for (int i = 0; i < bailed.Count; i++)
		{
			TeamState t = bailed[i];
			int r = rolls[i].AsInt32();
			bool ok = need > 0 && r >= need;
			if (ok)
				t.status = OK;
			lines.Add($"{r} {(ok ? "remounted" : "stays bailed out")}");
			state.log_line(Lang.Fill(Lang.T("%s Remount (%s): %s rolled %d -> %s"), state.tag(u), Needed(need), Esc(t.team_name),
					r, ok ? "[color=#1f7a2a]remounted[/color]" : "[color=#b02222]stays bailed out[/color]"));
		}
		result.Text = string.Join(", ", lines);
		state.touch();
	}

	private async void OnRally(UnitInstance u, Label result)
	{
		int need = u.data.rally > 0 ? u.data.rally : u.data.courage;
		int r = await DiceRolls.D6(Lang.Fill(Lang.T("Rally test for %s (Pinned Down)"), u.label), need);
		if (!IsInstanceValid(this))
			return;
		bool ok = need > 0 && r >= need;
		if (ok)
			u.pinned = false;
		result.Text = Lang.Fill(Lang.T("rolled %d: %s"), r, ok ? "Rallied" : "still Pinned Down");
		state.log_line(Lang.Fill(Lang.T("%s Rally (%s): rolled %d -> %s"), state.tag(u), Needed(need), r,
				ok ? "[color=#1f7a2a]rallied[/color]" : "[color=#b02222]still Pinned Down[/color]"));
		state.touch();
	}

	private async void OnArrival(UnitInstance u, int needed, Label result)
	{
		int r = await DiceRolls.D6(Lang.Fill(Lang.T("Strike Aircraft arrival for %s"), u.label), needed);
		if (!IsInstanceValid(this))
			return;
		bool ok = r >= needed;
		u.air_arrived = ok;
		result.Text = Lang.Fill(Lang.T("rolled %d: %s"), r, ok ? "ARRIVES this turn" : "does not arrive");
		state.log_line(Lang.Fill(Lang.T("%s Strike Aircraft (%s): rolled %d -> %s"), state.tag(u), Needed(needed), r,
				ok ? "[color=#1f7a2a]arrives (shoots this turn, leaves after the Shooting Step)[/color]" : "[color=#b02222]does not arrive[/color]"));
		state.touch();
	}
}
