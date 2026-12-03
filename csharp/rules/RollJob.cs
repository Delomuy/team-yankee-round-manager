using System;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// A roll that may have to wait for the player (Settings > "Type in every dice result myself": the DiceInput window).
/// The C# rolling functions (DiceRolls, CombatRolls) are async; GDScript cannot await a C# Task, so their GDScript
/// faces (TYRules, Combat) get one of these and wait with TYRules.job_result(job): when the roll is already over
/// (dice rolled by the program) `finished` is true at once, otherwise `done` is emitted when it is.
///
/// Plain awaits only, never ConfigureAwait(false): on Godot's main thread .NET then runs the rest of a roll inline as
/// soon as the die is typed in (same frame, as the GDScript coroutines did); with ConfigureAwait(false) it moved the
/// rest to a worker thread, which may not touch the scene.
/// </summary>
[GlobalClass]
public partial class RollJob : RefCounted
{
	[Signal] public delegate void doneEventHandler();

	/// <summary>The roll is over and `result` holds what it returned.</summary>
	public bool finished;
	public Variant result;

	public static RollJob Start(Func<Task<Variant>> work)
	{
		var job = new RollJob();
		job.Run(work);
		return job;
	}

	private async void Run(Func<Task<Variant>> work)
	{
		try
		{
			result = await work();
		}
		catch (Exception e)
		{
			GD.PushError($"RollJob: {e}");
		}
		finished = true;
		EmitSignal(SignalName.done);
	}
}
