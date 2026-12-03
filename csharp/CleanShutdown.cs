using System;
using Godot;

/// <summary>
/// Autoload, first in the list, so it leaves the tree last: makes .NET finish releasing the discarded Godot objects,
/// arrays and dictionaries while the engine is still whole. Without it the finalizer thread could still be releasing
/// them while Godot shut down, and the program sometimes crashed on closing (access violation / illegal instruction
/// in GodotObject.Finalize, Array.Finalize or DisposablesTracker; 8 of 30 runs of a stress scene).
/// </summary>
public partial class CleanShutdown : Node
{
	public override void _ExitTree()
	{
		// background threads must be done before the engine shuts down (it hung or crashed with them running)
		CardImages.finish_jobs();
		CardModels.finish_jobs();
		Flush();
	}

	private static void Flush()
	{
		// twice: finalizers can release the last reference to more objects
		for (int pass = 0; pass < 2; pass++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}
	}
}
