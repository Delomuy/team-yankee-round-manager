using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using TYHelper;

/// <summary>
/// Optional picture for each card. The file is named after the card id (TU102.png, TS114a.jpg ...). Pictures are
/// looked up in user://card_images first, then in res://card_images. While running from the Godot editor new pictures
/// are saved into res://card_images so they live in the project; in an exported game they go to user://card_images.
/// GDScript reads THUMB_WIDTH / EXTENSIONS through thumb_width() / extensions(). request_thumbnail's callback must be
/// a plain method (tile._show_image): C# receives GDScript lambdas and bound callables as null.
/// </summary>
[GlobalClass]
public partial class CardImages : RefCounted
{
	public static readonly string[] EXTENSIONS = { "png", "jpg", "jpeg", "webp" };
	public const string RES_DIR = "res://card_images";
	public const string USER_DIR = "user://card_images";
	public const int MAX_SIDE = 1024;
	public const int THUMB_WIDTH = 440;                // card tiles use a smaller copy so many pictures stay cheap

	private sealed class Job
	{
		public long Task;
		public Image Img;
		public int Generation;
	}

	private static readonly Dictionary<string, Texture2D> Cache = new();   // card id -> Texture2D (or null: looked, nothing found)
	private static readonly Dictionary<string, Texture2D> Thumbs = new();  // card id -> small Texture2D (or null)
	private static readonly Dictionary<string, string> Index = new();      // card id -> picture path, from one scan of both folders
	private static bool _indexed;
	private static volatile bool _closing;             // the program is quitting: queued thumbnails are skipped
	private static readonly Dictionary<string, Job> Jobs = new();          // card id -> thumbnail being made (insertion order kept below)
	private static readonly List<string> JobOrder = new();
	private static readonly Dictionary<string, List<Callable>> Waiting = new();   // card id -> callbacks for the thumbnail
	private static int _generation;                    // goes up on every forget: a thumbnail started before it is not kept
	private static bool _collecting;                   // _collect is connected to process_frame

	public static int thumb_width() => THUMB_WIDTH;

	public static string[] extensions() => EXTENSIONS;

	public static string save_dir() => OS.HasFeature("editor") ? RES_DIR : USER_DIR;

	private static List<string> Candidates(string id)
	{
		var outList = new List<string>();
		foreach (string dir in new[] { USER_DIR, RES_DIR })
			foreach (string ext in EXTENSIONS)
				outList.Add($"{dir}/{id}.{ext}");
		return outList;
	}

	/// <summary>Lists both picture folders once (700 cards x 8 file checks each was slow). user:// wins over res://, and
	/// the extensions keep the order of EXTENSIONS, like Candidates. An exported game lists "TU102.png.import" in res://.</summary>
	private static void Scan()
	{
		Index.Clear();
		_indexed = true;
		foreach (string dir in new[] { RES_DIR, USER_DIR })             // user:// second so it overwrites
		{
			if (!DirAccess.DirExistsAbsolute(dir))
				continue;
			var found = new Dictionary<string, (int Rank, string Path)>();
			var order = new List<string>();
			foreach (string f in DirAccess.GetFilesAt(dir))
			{
				string name = TrimSuffix(TrimSuffix(f, ".import"), ".remap");
				int rank = Array.IndexOf(EXTENSIONS, GdPath.Ext(name).ToLowerInvariant());
				if (rank < 0)
					continue;
				string id = GdPath.Base(name);
				if (!found.TryGetValue(id, out var known))
				{
					order.Add(id);
					found[id] = (rank, $"{dir}/{name}");
				}
				else if (known.Rank > rank)
				{
					found[id] = (rank, $"{dir}/{name}");
				}
			}
			foreach (string id in order)
				Index[id] = found[id].Path;
		}
	}

	private static string TrimSuffix(string s, string suffix) => s.EndsWith(suffix, StringComparison.Ordinal) ? s[..^suffix.Length] : s;

	public static string find_path(string id)
	{
		if (!_indexed)
			Scan();
		return Index.TryGetValue(id, out string p) ? p : "";
	}

	/// <summary>How many cards have a picture file (either folder).</summary>
	public static int picture_count()
	{
		if (!_indexed)
			Scan();
		return Index.Count;
	}

	public static bool has_image(string id) => find_path(id) != "";

	public static Texture2D get_texture(string id)
	{
		if (Cache.TryGetValue(id, out Texture2D known))
			return known;
		Texture2D tex = null;
		string path = find_path(id);
		if (path != "")
			tex = LoadTexture(path);
		Cache[id] = tex;
		return tex;
	}

	/// <summary>Small version of the picture for the card tiles (made at once, on this thread).</summary>
	public static Texture2D get_thumbnail(string id)
	{
		if (Thumbs.TryGetValue(id, out Texture2D known))
			return known;
		string path = find_path(id);
		Texture2D thumb = null;
		if (path != "")
		{
			Image img = _thumb_image(path);
			thumb = img != null ? ImageTexture.CreateFromImage(img) : get_texture(id);
		}
		Thumbs[id] = thumb;
		return thumb;
	}

	/// <summary>Calls `done(texture or null)` with the card's thumbnail: at once when it is known, else when a worker
	/// thread has read and shrunk the file (several cards' pictures are made side by side; the tiles show the placeholder
	/// until then). Returns true when `done` was already called.</summary>
	public static bool request_thumbnail(string id, Callable done)
	{
		if (Thumbs.TryGetValue(id, out Texture2D known))
		{
			done.Call(known);
			return true;
		}
		string path = find_path(id);
		if (path == "" || !FileAccess.FileExists(path))   // no picture, or an exported res:// one: no thread needed
		{
			done.Call(get_thumbnail(id));
			return true;
		}
		if (!Waiting.TryGetValue(id, out List<Callable> list))
			Waiting[id] = list = new List<Callable>();
		list.Add(done);
		if (!Jobs.ContainsKey(id))
		{
			var job = new Job { Generation = _generation };
			job.Task = WorkerThreadPool.AddTask(Callable.From(() => { job.Img = _thumb_image(path); }), false, "card thumbnail");
			Jobs[id] = job;
			JobOrder.Add(id);
			if (!_collecting)
			{
				_collecting = true;
				((SceneTree)Engine.GetMainLoop()).ProcessFrame += _collect;
			}
		}
		return false;
	}

	/// <summary>True when every thumbnail thread has finished (the smoke test waits for it).</summary>
	public static bool jobs_done() => Jobs.Values.All(j => WorkerThreadPool.IsTaskCompleted(j.Task));

	/// <summary>The program is closing (autoload CleanShutdown): waits for the thumbnail threads; the ones not started yet
	/// do nothing. Godot hangs or crashes when it shuts down while they still run.</summary>
	public static void finish_jobs()
	{
		_closing = true;
		foreach (string id in JobOrder)
			WorkerThreadPool.WaitForTaskCompletion(Jobs[id].Task);
		Jobs.Clear();
		JobOrder.Clear();
		Waiting.Clear();
	}

	/// <summary>Each frame: hands the finished thumbnails to whoever asked (main thread: textures are made here).</summary>
	public static void _collect()
	{
		foreach (string id in JobOrder.ToArray())
		{
			Job job = Jobs[id];
			if (!WorkerThreadPool.IsTaskCompleted(job.Task))
				continue;
			WorkerThreadPool.WaitForTaskCompletion(job.Task);
			Jobs.Remove(id);
			JobOrder.Remove(id);
			List<Callable> callbacks = Waiting.TryGetValue(id, out List<Callable> l) ? l : new List<Callable>();
			Waiting.Remove(id);
			if (job.Generation != _generation)             // pictures were reloaded meanwhile: read the file again
			{
				foreach (Callable cb in callbacks)
					if (IsValidCallable(cb))
						request_thumbnail(id, cb);
				continue;
			}
			Texture2D tex = job.Img != null ? ImageTexture.CreateFromImage(job.Img) : null;
			Thumbs[id] = tex;
			foreach (Callable cb in callbacks)
				if (IsValidCallable(cb))
					cb.Call(tex);
		}
		if (Jobs.Count == 0 && _collecting)
		{
			_collecting = false;
			((SceneTree)Engine.GetMainLoop()).ProcessFrame -= _collect;
		}
	}

	/// <summary>GDScript Callable.is_valid(): its object still exists and has the method.</summary>
	private static bool IsValidCallable(Callable cb)
	{
		if (cb.Delegate != null)
			return true;
		return cb.Target != null && IsInstanceValid(cb.Target) && cb.Target.HasMethod(cb.Method);
	}

	/// <summary>Reads a picture file and shrinks it to THUMB_WIDTH (safe on a worker thread). Null if it is not a plain file.</summary>
	public static Image _thumb_image(string path)
	{
		if (_closing || !FileAccess.FileExists(path))
			return null;
		Image img = Image.LoadFromFile(path);
		if (img == null || img.IsEmpty())
			return null;
		if (img.IsCompressed())
			img.Decompress();
		if (img.GetWidth() > THUMB_WIDTH)
		{
			double k = (double)THUMB_WIDTH / img.GetWidth();
			img.Resize(THUMB_WIDTH, Math.Max((int)(img.GetHeight() * k), 1), Image.Interpolation.Bilinear);
		}
		return img;
	}

	private static Texture2D LoadTexture(string path)
	{
		if (FileAccess.FileExists(path))
		{
			Image img = Image.LoadFromFile(path);       // works for imported and not-yet-imported files
			if (img != null && !img.IsEmpty())
				return ImageTexture.CreateFromImage(img);
			return null;
		}
		if (ResourceLoader.Exists(path))                // exported game: only the imported version exists
		{
			if (GD.Load(path) is Texture2D res)
				return res;
		}
		return null;
	}

	/// <summary>Copies any image file onto a card (re-saved as PNG, shrunk to MAX_SIDE). Returns an Error code.</summary>
	public static Error set_image(string id, string source_path)
	{
		Image img = Image.LoadFromFile(source_path);
		if (img == null || img.IsEmpty())
			return Error.FileUnrecognized;
		int longest = Math.Max(img.GetWidth(), img.GetHeight());
		if (longest > MAX_SIDE)
		{
			double f = (double)MAX_SIDE / longest;
			img.Resize(Math.Max((int)(img.GetWidth() * f), 1), Math.Max((int)(img.GetHeight() * f), 1), Image.Interpolation.Lanczos);
		}
		clear_image(id);
		string dir = save_dir();
		DirAccess.MakeDirRecursiveAbsolute(dir);
		Error err = img.SavePng($"{dir}/{id}.png");
		Forget(id);
		return err;
	}

	/// <summary>Makes an image the card's picture (ModelView.render_picture: "Render picture" in the card window), saved
	/// as PNG like set_image. Returns an Error code.</summary>
	public static Error set_image_data(string id, Image img)
	{
		if (img == null || img.IsEmpty())
			return Error.InvalidData;
		clear_image(id);
		string dir = save_dir();
		DirAccess.MakeDirRecursiveAbsolute(dir);
		Error err = img.SavePng($"{dir}/{id}.png");
		Forget(id);
		return err;
	}

	/// <summary>Removes the picture (every extension, in both folders).</summary>
	public static void clear_image(string id)
	{
		foreach (string p in Candidates(id))
		{
			if (FileAccess.FileExists(p))
				DirAccess.RemoveAbsolute(p);
			if (FileAccess.FileExists(p + ".import"))
				DirAccess.RemoveAbsolute(p + ".import");
		}
		Forget(id);
	}

	/// <summary>Forgets every loaded picture and lists the folders again (after importing pictures,
	/// DataTransfer.import_images, and the Cards tab's "Reload pictures": files added, changed or removed outside the
	/// program are picked up).</summary>
	public static void forget_all()
	{
		Cache.Clear();
		Thumbs.Clear();
		_indexed = false;
		_generation++;
	}

	private static void Forget(string id)
	{
		Cache.Remove(id);
		Thumbs.Remove(id);
		_indexed = false;
		_generation++;
	}
}
