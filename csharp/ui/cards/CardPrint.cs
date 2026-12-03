using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using GArray = Godot.Collections.Array;
using GDict = Godot.Collections.Dictionary;
using TYHelper;

/// <summary>
/// Prints cards (of an army or a whole nation) to an A4 PDF (CardPrintDialog). Every card is CARD_MM (110 x 80 mm)
/// and has a front and a back (CardFace), drawn in a SubViewport and stored as JPEG pictures (PdfDocument).
/// Pages are A4 landscape with 2 x 2 card places:
///   double-sided: 4 cards a page; every page of fronts is followed by a page of their backs at the mirrored place,
///                 so printed double-sided each back lands behind its front. A printer turning a landscape page over
///                 its short edge swaps left and right (the default here); over its long edge it swaps top and bottom.
///   single-sided: 2 cards a page, front and back side by side (cut out and fold or glue)
/// Every card face has a thin grey outline to cut along. Drawing needs a window: it does not work headless.
/// PAGE_MM / BLEED_MM for GDScript: CardDefs. export_pdf / render_faces return a RollJob for GDScript (wait with
/// TYRules.job_result); C# awaits export_pdf_async / render_faces_async.
/// </summary>
[GlobalClass]
public partial class CardPrint : RefCounted
{
	public static readonly Vector2 CARD_MM = new(110, 80);
	public const double GAP_MM = 5.0;                     // between the cut lines of neighbouring cards
	/// <summary>The flag of every face reaches this far past its cut line (CardFace.BLEED): half the gap.</summary>
	public const double BLEED_MM = GAP_MM / 2.0;
	public static readonly Vector2 A4_MM = new(210, 297);
	public static readonly Vector2 PAGE_MM = new(297, 210);       // A4 landscape
	private const float JPEG_QUALITY = 0.9f;

	private static string Key(int card, bool back) => $"{card}|{(back ? "true" : "false")}";

	/// <summary>GDScript's Vector2.round(): halves away from zero.</summary>
	private static Vector2 Round(Vector2 v) =>
			new((float)Math.Round(v.X, MidpointRounding.AwayFromZero), (float)Math.Round(v.Y, MidpointRounding.AwayFromZero));

	/// <summary>All cards of a nation (also transports), sorted like the card grid.</summary>
	public static GArray cards_of_nation(string nation)
	{
		var units = new List<UnitData>(UnitDatabase.Instance.query(nation, -1, true));
		GdSort.SortCustom(units, (a, b) =>
		{
			if (a.is_attachment != b.is_attachment)
				return b.is_attachment;
			if (a.category != b.category)
				return a.category < b.category;
			return GdMath.NaturalNoCaseCompare(a.display_name, b.display_name) < 0;
		});
		var outA = new GArray();
		foreach (UnitData u in units)
			outA.Add(new GDict { { "unit", u } });
		return outA;
	}

	/// <summary>The cards to print for an army: [{"unit": UnitData}], in army order, with the cards of transports that
	/// have their own card (once each). `every_unit` = one card per unit, else one per card.</summary>
	public static GArray cards_of(Army army, bool every_unit)
	{
		var outA = new GArray();
		var seen = new HashSet<string>();
		foreach (ArmyEntry e in army.entries)
		{
			UnitData u = e.get_unit();
			if (u == null)
				continue;
			if (every_unit || !seen.Contains(u.id.ToString()))
			{
				seen.Add(u.id.ToString());
				outA.Add(new GDict { { "unit", u } });
			}
			UnitOption o = e.get_option();
			if (o == null)
				continue;
			foreach (Variant cv in o.composition)
			{
				GDict c = cv.AsGodotDictionary();
				string tid = c.TryGetValue("unit_id", out Variant tv) ? tv.AsString() : "";
				UnitData t = tid != "" ? UnitDatabase.Instance.get_unit(new StringName(tid)) : null;
				if (t != null && !seen.Contains(t.id.ToString()))
				{
					seen.Add(t.id.ToString());
					outA.Add(new GDict { { "unit", t } });
				}
			}
		}
		return outA;
	}

	/// <summary>The 4 card places of a page (mm from the top-left): top-left, top-right, bottom-left, bottom-right.</summary>
	public static GArray places()
	{
		double left = (PAGE_MM.X - 2 * (double)CARD_MM.X - GAP_MM) / 2.0;
		double top = (PAGE_MM.Y - 2 * (double)CARD_MM.Y - GAP_MM) / 2.0;
		var outA = new GArray();
		for (int row = 0; row < 2; row++)
			for (int col = 0; col < 2; col++)
				outA.Add(new Rect2((float)(left + col * (CARD_MM.X + GAP_MM)), (float)(top + row * (CARD_MM.Y + GAP_MM)), CARD_MM.X, CARD_MM.Y));
		return outA;
	}

	/// <summary>Where every card face goes. Returns pages: [{"size": Vector2 mm, "faces": [{"card": index, "back": bool,
	/// "rect": Rect2 mm from the top-left}]}]. (GDScript defaults were flip_long_edge false, back_offset ZERO.)</summary>
	public static GArray layout(int count, bool duplex, bool flip_long_edge, Vector2 back_offset)
	{
		var pages = new GArray();
		GArray spots = places();
		if (duplex)
		{
			for (int first = 0; first < count; first += 4)
			{
				var fronts = new GArray();
				var backs = new GArray();
				for (int i = first; i < Math.Min(first + 4, count); i++)
				{
					Rect2 r = spots[i - first].AsRect2();
					fronts.Add(new GDict { { "card", i }, { "back", false }, { "rect", r } });
					Rect2 b = r;
					if (flip_long_edge)
						b.Position = new Vector2(b.Position.X, (float)(PAGE_MM.Y - (double)r.End.Y));
					else
						b.Position = new Vector2((float)(PAGE_MM.X - (double)r.End.X), b.Position.Y);
					b.Position += back_offset;
					backs.Add(new GDict { { "card", i }, { "back", true }, { "rect", b } });
				}
				pages.Add(new GDict { { "size", PAGE_MM }, { "faces", fronts } });
				pages.Add(new GDict { { "size", PAGE_MM }, { "faces", backs } });
			}
		}
		else
		{
			for (int first = 0; first < count; first += 2)
			{
				var faces = new GArray();
				for (int i = first; i < Math.Min(first + 2, count); i++)
				{
					int row = i - first;
					faces.Add(new GDict { { "card", i }, { "back", false }, { "rect", spots[row * 2] } });
					faces.Add(new GDict { { "card", i }, { "back", true }, { "rect", spots[row * 2 + 1] } });
				}
				pages.Add(new GDict { { "size", PAGE_MM }, { "faces", faces } });
			}
		}
		return pages;
	}

	/// <summary>The back-page offset (mm, for `layout`) that moves the backs by `seen` as seen through the sheet from the
	/// front (AppSettings.print_back_offset).</summary>
	public static Vector2 back_shift(Vector2 seen, bool flip_long_edge) =>
			flip_long_edge ? new Vector2(seen.X, -seen.Y) : new Vector2(-seen.X, seen.Y);

	/// <summary>A back page as seen through the sheet from the front: mirrored like the sheet is turned over.</summary>
	public static Image seen_from_front(Image back_page, bool flip_long_edge)
	{
		var img = (Image)back_page.Duplicate();
		if (flip_long_edge)
			img.FlipY();
		else
			img.FlipX();
		return img;
	}

	/// <summary>"" when card faces can be drawn here, else why not.</summary>
	public static string render_problem()
	{
		if (DisplayServer.GetName() == "headless")
			return Lang.T("Cards can only be drawn with a window (not in a headless run).");
		return "";
	}

	/// <summary>export_pdf_async for GDScript: a RollJob whose result is "" or the error text.</summary>
	public static RollJob export_pdf(Node host, GArray cards, bool duplex, string path, Callable progress,
			bool png_pages, bool flip_long_edge, Vector2 back_offset) =>
			RollJob.Start(async () => (Variant)await export_pdf_async(host, cards, duplex, path, progress, png_pages, flip_long_edge, back_offset));

	/// <summary>render_faces_async for GDScript: a RollJob whose result is the dictionary.</summary>
	public static RollJob render_faces(Node host, GArray cards, Callable progress) =>
			RollJob.Start(async () => (Variant)await render_faces_async(host, cards, progress));

	/// <summary>Draws the cards and writes the PDF. `host` = a node in the tree (holds the drawing viewport); `progress` is
	/// called with (done, total) after every face. `png_pages` also saves every page as an A4 PNG picture next to the PDF
	/// ("&lt;name&gt; page 1.png" ..., 10 pixels per mm). Returns "" or the error text.</summary>
	public static async Task<string> export_pdf_async(Node host, GArray cards, bool duplex, string path, Callable progress,
			bool png_pages, bool flip_long_edge, Vector2 back_offset)
	{
		GDict drawn = await render_faces_async(host, cards, progress);
		if (drawn["error"].AsString() != "")
			return drawn["error"].AsString();
		GDict faces = drawn["faces"].AsGodotDictionary();
		var pdf = new PdfDocument();
		var images = new Dictionary<string, int>();      // "card index|back" -> pdf image index
		foreach (Variant key in faces.Keys)
		{
			var img = faces[key].As<Image>();
			images[key.AsString()] = pdf.add_jpeg(img.SaveJpgToBuffer(JPEG_QUALITY), img.GetWidth(), img.GetHeight());
		}
		GArray pages = layout(cards.Count, duplex, flip_long_edge, back_offset);
		foreach (Variant pv in pages)
		{
			GDict page = pv.AsGodotDictionary();
			Vector2 size = page["size"].AsVector2();
			int p = pdf.add_page(size.X * PdfDocument.MM, size.Y * PdfDocument.MM);
			foreach (Variant fv in page["faces"].AsGodotArray())     // the faces with their flag bleed first ...
			{
				GDict f = fv.AsGodotDictionary();
				Rect2 full = f["rect"].AsRect2().Grow((float)BLEED_MM);
				pdf.draw_image(p, images[Key(f["card"].AsInt32(), f["back"].AsBool())], full.Position.X * PdfDocument.MM,
						(size.Y - (double)full.End.Y) * PdfDocument.MM, full.Size.X * PdfDocument.MM, full.Size.Y * PdfDocument.MM);
			}
			foreach (Variant fv in page["faces"].AsGodotArray())     // ... then every cut line on top
			{
				Rect2 r = fv.AsGodotDictionary()["rect"].AsRect2();
				pdf.stroke_rect(p, r.Position.X * PdfDocument.MM, (size.Y - (double)r.End.Y) * PdfDocument.MM,
						r.Size.X * PdfDocument.MM, r.Size.Y * PdfDocument.MM, 0.6, 0.3);
			}
		}
		string err = pdf.save(path);
		if (err != "" || !png_pages)
			return err;
		for (int pi = 0; pi < pages.Count; pi++)
		{
			Image page_img = page_image(pages[pi].AsGodotDictionary(), faces);
			string png = png_page_path(path, pi + 1);
			Error e = page_img.SavePng(png);
			if (e != Error.Ok)
				return Lang.Fill(Lang.T("Could not write %s (error %d)"), png, (int)e);
		}
		return "";
	}

	private static SignalAwaiter FramePostDraw() =>
			RenderingServer.Singleton.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

	/// <summary>Draws the front and back of every card in a SubViewport inside `host` (a node in the tree). Returns
	/// {"faces": {"card index|back" -> Image (RGB8, CardFace.SIZE plus the flag bleed all round)}, "error": "" or why not}.</summary>
	public static async Task<GDict> render_faces_async(Node host, GArray cards, Callable progress)
	{
		string problem = render_problem();
		if (problem != "")
			return new GDict { { "faces", new GDict() }, { "error", problem } };
		if (!host.IsInsideTree())
			return new GDict { { "faces", new GDict() }, { "error", Lang.T("The cards can only be drawn from a window that is open.") } };
		var vp = new SubViewport();
		Vector2 vs = CardFace.SIZE + Vector2.One * (float)(2.0 * CardFace.BLEED);
		vp.Size = new Vector2I((int)vs.X, (int)vs.Y);
		vp.Disable3D = true;
		vp.TransparentBg = false;
		vp.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
		host.AddChild(vp);
		var faces = new GDict();
		int total = cards.Count * 2;
		int done = 0;
		bool callable_ok = progress.Target != null || progress.Delegate != null;
		for (int i = 0; i < cards.Count; i++)
		{
			foreach (bool side in new[] { false, true })
			{
				var u = cards[i].AsGodotDictionary()["unit"].As<UnitData>();
				CardFace face = new CardFace().setup(u, side);
				face.Position = Vector2.One * (float)CardFace.BLEED;
				vp.AddChild(face);
				await FramePostDraw();
				await FramePostDraw();
				if (!GodotObject.IsInstanceValid(vp))
					return new GDict { { "faces", new GDict() }, { "error", Lang.T("The cards can only be drawn from a window that is open.") } };
				Image img = vp.GetTexture().GetImage();
				vp.RemoveChild(face);
				face.Free();
				if (img == null || img.IsEmpty())
				{
					vp.QueueFree();
					return new GDict { { "faces", new GDict() }, { "error", Lang.Fill(Lang.T("Could not draw the card %s."), u.display_name) } };
				}
				img.Convert(Image.Format.Rgb8);
				faces[Key(i, side)] = img;
				done += 1;
				if (callable_ok)
					progress.Call(done, total);
			}
		}
		vp.QueueFree();
		return new GDict { { "faces", faces }, { "error", "" } };
	}

	/// <summary>"&lt;pdf name without .pdf&gt; page N.png" next to the PDF.</summary>
	public static string png_page_path(string pdf_path, int number) => GdPath.Base(pdf_path) + $" page {number}.png";

	/// <summary>One page as a picture, 10 pixels per mm (the card faces' own scale), white, with a grey cut line round each
	/// card. `faces` = "card index|back" -> Image of CardFace.SIZE.</summary>
	public static Image page_image(GDict page, GDict faces)
	{
		Vector2 ps = page["size"].AsVector2() * 10.0f;
		var px = new Vector2I((int)ps.X, (int)ps.Y);
		Image img = Image.CreateEmpty(px.X, px.Y, false, Image.Format.Rgb8);
		img.Fill(Colors.White);
		var grey = new Color(0.6f, 0.6f, 0.6f);
		foreach (Variant fv in page["faces"].AsGodotArray())         // the faces with their flag bleed first ...
		{
			GDict f = fv.AsGodotDictionary();
			Image face = faces.TryGetValue(Key(f["card"].AsInt32(), f["back"].AsBool()), out Variant iv) ? iv.As<Image>() : null;
			if (face != null)
			{
				Vector2 c = Round((f["rect"].AsRect2().Position - Vector2.One * (float)BLEED_MM) * 10.0f);
				img.BlitRect(face, new Rect2I(Vector2I.Zero, face.GetSize()), new Vector2I((int)c.X, (int)c.Y));
			}
		}
		foreach (Variant fv in page["faces"].AsGodotArray())         // ... then every cut line on top
		{
			Rect2 r = fv.AsGodotDictionary()["rect"].AsRect2();
			Vector2 a = Round(r.Position * 10.0f);
			Vector2 sz = Round(r.Size * 10.0f);
			var at = new Vector2I((int)a.X, (int)a.Y);
			var s = new Vector2I((int)sz.X, (int)sz.Y);
			img.FillRect(new Rect2I(at.X - 1, at.Y - 1, s.X + 2, 1), grey);
			img.FillRect(new Rect2I(at.X - 1, at.Y + s.Y, s.X + 2, 1), grey);
			img.FillRect(new Rect2I(at.X - 1, at.Y - 1, 1, s.Y + 2), grey);
			img.FillRect(new Rect2I(at.X + s.X, at.Y - 1, 1, s.Y + 2), grey);
		}
		return img;
	}
}
