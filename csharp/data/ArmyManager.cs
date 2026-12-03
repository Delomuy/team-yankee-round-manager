using System.Collections.Generic;
using Godot;
using TYHelper;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;

/// <summary>
/// Autoload as "ArmyManager". Holds each player's Army and the live UnitInstances built from it.
/// No [GlobalClass]: the autoload's name is the global name GDScript uses. C# code uses ArmyManager.Instance.
/// </summary>
public partial class ArmyManager : Node
{
	[Signal]
	public delegate void army_registeredEventHandler(int owner_id, Army army);

	[Signal]
	public delegate void units_spawnedEventHandler(int owner_id, GArray instances);

	/// <summary>Armies were added to or taken out of the roster from outside the Armies screen (Settings > Use formations).</summary>
	[Signal]
	public delegate void roster_changedEventHandler();

	public const int MaxPlayers = 8;
	public int MAX_PLAYERS => MaxPlayers;
	private static readonly string[] DefaultNations = { "American", "Soviet" };
	/// <summary>Main army of the first players when the roster is created: player 1 American, player 2 Soviet.</summary>
	public string[] DEFAULT_NATIONS => (string[])DefaultNations.Clone();

	/// <summary>The autoload, for C# code.</summary>
	public static ArmyManager Instance { get; private set; }

	/// <summary>true = price units with their "dynamic points" figure instead of the standard one.</summary>
	public bool use_dynamic_points { get; set; }
	/// <summary>Battle slot (0 .. 3) -> Army that is fighting.</summary>
	public GDict armies { get; set; } = new();
	/// <summary>Team id (0-3) of each battle slot; players with the same id fight together. Empty = everyone on their own.</summary>
	public GArray battle_teams { get; set; } = new();
	/// <summary>Every player's army as set up on the Armies screen (2 to MAX_PLAYERS). A battle uses 2 to 4 of them.</summary>
	public Godot.Collections.Array<Army> roster { get; set; } = new();
	/// <summary>owner_id -> Array of UnitInstance (the smoke test erases entries).</summary>
	public GDict _instances { get; set; } = new();

	public ArmyManager() => Instance = this;

	/// <summary>Makes the roster exactly `count` armies long (new ones are empty, extra ones are dropped). The first two
	/// new armies get DEFAULT_NATIONS as their main army. With Settings > Use formations on, a new army gets the first
	/// formation of its nation.</summary>
	public void set_player_count(int count)
	{
		count = Mathf.Clamp(count, 2, MaxPlayers);
		while (roster.Count < count)
		{
			var a = new Army { army_name = $"Player {roster.Count + 1}" };
			Godot.Collections.Array<string> nations = UnitDatabase.Instance.get_nations();
			if (roster.Count < DefaultNations.Length && nations.Contains(DefaultNations[roster.Count]))
				a.nation = DefaultNations[roster.Count];
			else if (nations.Count > 0)
				a.nation = nations[roster.Count % nations.Count];
			a.require_formation();
			roster.Add(a);
		}
		while (roster.Count > count)
			roster.RemoveAt(roster.Count - 1);
	}

	/// <summary>The armies that stand in the way of Settings > Use formations: armies without a formation that have
	/// units which are not saved. Turning the setting on is refused while there are any.</summary>
	public GArray armies_blocking_formations()
	{
		var result = new GArray();
		foreach (Army a in roster)
			if (!a.has_formation() && a.entries.Count > 0 && !a.is_saved())
				result.Add(a);
		return result;
	}

	/// <summary>Turns Settings > Use formations on: closes every army without a formation (they are saved or empty, see
	/// armies_blocking_formations), refills the roster to two players and gives every army a formation.
	/// Returns the names of the closed armies.</summary>
	public string[] apply_use_formations()
	{
		var closed = new List<string>();
		for (int i = roster.Count - 1; i >= 0; i--)
		{
			Army a = roster[i];
			if (!a.has_formation())
			{
				closed.Insert(0, a.army_name);
				roster.RemoveAt(i);
			}
		}
		set_player_count(Mathf.Max(roster.Count, 2));
		foreach (Army a in roster)
			a.require_formation();
		EmitSignal(SignalName.roster_changed);
		return closed.ToArray();
	}

	public void register_army(int owner_id, Army army)
	{
		army.owner_id = owner_id;
		armies[owner_id] = army;
		EmitSignal(SignalName.army_registered, owner_id, army);
	}

	/// <summary>Turns the army list into runtime unit instances (one per entry). Units bought more than once are
	/// numbered ("M1A1 Abrams Platoon #2") so they can be told apart.</summary>
	public GArray spawn_units(int owner_id)
	{
		var list = new GArray();
		Army army = armies.TryGetValue(owner_id, out Variant av) ? av.As<Army>() : null;
		if (army != null)
		{
			var totals = new Dictionary<string, int>();
			foreach (ArmyEntry e in army.entries)
				totals[e.unit_id.ToString()] = totals.GetValueOrDefault(e.unit_id.ToString()) + 1;
			var seen = new Dictionary<string, int>();
			foreach (ArmyEntry e in army.entries)
			{
				UnitData data = e.get_unit();
				UnitOption opt = e.get_option();
				if (data == null || opt == null)
					continue;
				string uid = e.unit_id.ToString();
				UnitInstance inst = UnitInstance.create(data, opt, owner_id);
				inst.upgrade_points = e.upgrade_points();
				inst.upgrade_lines = e.upgrade_lines();
				inst.formation = e.formation;
				inst.formation_slot = e.slot;
				if (totals[uid] > 1)
				{
					seen[uid] = seen.GetValueOrDefault(uid) + 1;
					inst.label = $"{data.display_name} #{seen[uid]}";
				}
				var bought = new GArray();                  // "Replace M1 Abrams with IPM1 Abrams": name + armour change
				foreach (var (k, qty) in e.upgrades)
				{
					long i = k.AsInt64();
					if (i >= 0 && i < data.upgrades.Count && qty.AsInt64() > 0)
					{
						GDict up = data.upgrades[(int)i].AsGodotDictionary();
						bought.Add(new GDict { ["text"] = up.TryGetValue("text", out Variant t) ? t.AsString() : "", ["qty"] = qty.AsInt64() });
					}
				}
				inst.apply_replacements(bought);
				list.Add(inst);
				foreach (Variant itemV in opt.composition)        // transports with their own card become a unit of their own
				{
					GDict item = itemV.AsGodotDictionary();
					string tid = item.TryGetValue("unit_id", out Variant tv) ? tv.AsString() : "";
					UnitData tdata = tid != "" ? UnitDatabase.Instance.get_unit(new StringName(tid)) : null;
					if (tdata == null)
						continue;
					UnitInstance carrier = UnitInstance.create_sized(tdata, null, owner_id,
							item.TryGetValue("count", out Variant cv) ? (int)cv.AsInt64() : 1);
					carrier.transport_of = inst;
					carrier.label = Lang.Fill(Lang.T("%s (transport of %s)"), tdata.display_name, inst.label);
					carrier.apply_replacements(bought);
					list.Add(carrier);
				}
			}
		}
		_instances[owner_id] = list;
		EmitSignal(SignalName.units_spawned, owner_id, list);
		return list;
	}

	/// <summary>category = -1 returns every unit; otherwise pass UnitDefs.Category.ARMORED / GROUND / AIR.</summary>
	public Godot.Collections.Array<UnitInstance> get_units(int owner_id, int category)
	{
		var result = new Godot.Collections.Array<UnitInstance>();
		if (_instances.TryGetValue(owner_id, out Variant lv))
			foreach (Variant iv in lv.AsGodotArray())
			{
				UnitInstance inst = iv.As<UnitInstance>();
				if (category == -1 || inst.data.category == category)
					result.Add(inst);
			}
		return result;
	}

	public void clear()
	{
		armies.Clear();
		_instances.Clear();
	}
}
