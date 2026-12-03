using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using TYHelper;

/// <summary>
/// A minimal PDF writer: pages of any size with JPEG pictures and thin rectangles (printed cards, CardPrint).
/// Units are PDF points (1/72 inch) from the bottom-left. GDScript calls it too (the smoke test).
///
/// Use: var pdf = new PdfDocument(); int im = pdf.add_jpeg(img.SaveJpgToBuffer(0.92f), w, h);
///      int p = pdf.add_page(595.28, 841.89); pdf.draw_image(p, im, x, y, w, h); pdf.save("file.pdf")
/// </summary>
[GlobalClass]
public partial class PdfDocument : RefCounted
{
	/// <summary>Points per millimetre.</summary>
	public const double MM = 72.0 / 25.4;

	private sealed record Picture(byte[] Jpeg, int Width, int Height);

	private sealed class Page
	{
		public double Width, Height;
		public readonly List<string> Ops = new();
		public readonly List<int> Images = new();
	}

	private readonly List<Picture> _images = new();
	private readonly List<Page> _pages = new();

	/// <summary>Adds a JPEG picture (its pixel size `width` x `height`). Returns its index for draw_image.</summary>
	public int add_jpeg(byte[] jpeg, int width, int height)
	{
		_images.Add(new Picture(jpeg, width, height));
		return _images.Count - 1;
	}

	/// <summary>Adds an empty page (size in points). Returns its index.</summary>
	public int add_page(double width, double height)
	{
		_pages.Add(new Page { Width = width, Height = height });
		return _pages.Count - 1;
	}

	public int page_count() => _pages.Count;

	/// <summary>Draws picture `image` stretched over the rectangle (points, from the bottom-left).</summary>
	public void draw_image(int page, int image, double x, double y, double w, double h)
	{
		Page p = _pages[page];
		if (!p.Images.Contains(image))
			p.Images.Add(image);
		p.Ops.Add($"q {Number(w)} 0 0 {Number(h)} {Number(x)} {Number(y)} cm /Im{image} Do Q");
	}

	/// <summary>A thin grey outline (gray 0 = black, 1 = white). (GDScript defaults were gray 0.6, width 0.3.)</summary>
	public void stroke_rect(int page, double x, double y, double w, double h, double gray, double width) =>
			_pages[page].Ops.Add($"q {Number(gray)} G {Number(width)} w {Number(x)} {Number(y)} {Number(w)} {Number(h)} re S Q");

	/// <summary>The whole file. Objects: 1 catalog, 2 page tree, the pictures, then a content stream and a page per page.</summary>
	public byte[] to_bytes()
	{
		var output = new MemoryStream();
		var offsets = new List<long>();
		Write(output, "%PDF-1.4\n");
		output.Write(new byte[] { 0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A });
		const int firstImage = 3;
		int firstPage = firstImage + _images.Count;
		string kids = string.Join(" ", _pages.Select((_, i) => $"{firstPage + 2 * i + 1} 0 R"));
		Obj(output, offsets, "<< /Type /Catalog /Pages 2 0 R >>");
		Obj(output, offsets, $"<< /Type /Pages /Kids [{kids}] /Count {_pages.Count} >>");
		foreach (Picture im in _images)
			Stream(output, offsets, $"/Type /XObject /Subtype /Image /Width {im.Width} /Height {im.Height} "
					+ "/ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode", im.Jpeg);
		for (int i = 0; i < _pages.Count; i++)
		{
			Page p = _pages[i];
			Stream(output, offsets, "", Encoding.ASCII.GetBytes(string.Join("\n", p.Ops)));
			string xobjects = string.Join(" ", p.Images.Select(n => $"/Im{n} {firstImage + n} 0 R"));
			Obj(output, offsets, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {Number(p.Width)} {Number(p.Height)}] "
					+ $"/Contents {firstPage + 2 * i} 0 R /Resources << /XObject << {xobjects} >> >> >>");
		}
		long xrefAt = output.Length;
		var xref = new StringBuilder($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
		foreach (long offset in offsets)
			xref.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
		xref.Append($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefAt}\n%%EOF\n");
		Write(output, xref.ToString());
		return output.ToArray();
	}

	/// <summary>Writes the file. Returns "" or the error text.</summary>
	public string save(string path)
	{
		using Godot.FileAccess f = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write);
		if (f == null)
			return Lang.Fill(Lang.T("Could not write %s (error %d)"), path, (int)Godot.FileAccess.GetOpenError());
		f.StoreBuffer(to_bytes());
		f.Close();
		return "";
	}

	/// <summary>A number for the PDF: at most 3 decimals, a dot, no exponent.</summary>
	public static string _n(double v) => Number(v);

	private static string Number(double v)
	{
		string s = GdMath.Fixed(v, 3).TrimEnd('0').TrimEnd('.');
		return s is "" or "-" or "-0" ? "0" : s;
	}

	private static void Write(Stream output, string text) => output.Write(Encoding.ASCII.GetBytes(text));

	private static void Obj(Stream output, List<long> offsets, string body)
	{
		offsets.Add(output.Length);
		Write(output, $"{offsets.Count} 0 obj\n{body}\nendobj\n");
	}

	private static void Stream(Stream output, List<long> offsets, string dictionary, byte[] data)
	{
		offsets.Add(output.Length);
		Write(output, $"{offsets.Count} 0 obj\n<< {dictionary} /Length {data.Length} >>\nstream\n");
		output.Write(data);
		Write(output, "\nendstream\nendobj\n");
	}
}
