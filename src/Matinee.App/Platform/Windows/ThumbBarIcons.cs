using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using SkiaSharp;

namespace Matinee.App.Platform.Windows;

/// <summary>
/// The taskbar thumbnail buttons' icons: Segoe Fluent Icons glyphs (Segoe MDL2 Assets on Windows 10) drawn with
/// SkiaSharp at the small-icon size, white for a dark taskbar and black for a light one. A glyph whose font is missing
/// gives no icon (the button keeps its tooltip).
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class ThumbBarIcons : IDisposable
{
    public const string PlayGlyph = "", PauseGlyph = "", NextGlyph = "";
    private static readonly string[] Fonts = ["Segoe Fluent Icons", "Segoe MDL2 Assets"];

    public nint Play { get; private set; }
    public nint Pause { get; private set; }
    public nint Next { get; private set; }

    private ThumbBarIcons() { }

    public static ThumbBarIcons Create(int size, bool lightTaskbar)
    {
        var color = lightTaskbar ? SKColors.Black : SKColors.White;
        using var typeface = Typeface();
        return new ThumbBarIcons
        {
            Play = Icon(typeface, PlayGlyph, size, color),
            Pause = Icon(typeface, PauseGlyph, size, color),
            Next = Icon(typeface, NextGlyph, size, color),
        };
    }

    private static SKTypeface? Typeface()
    {
        foreach (var name in Fonts)
        {
            var typeface = SKTypeface.FromFamilyName(name);
            if (typeface is not null && string.Equals(typeface.FamilyName, name, StringComparison.OrdinalIgnoreCase))
                return typeface;
            typeface?.Dispose();
        }
        return null;
    }

    private static nint Icon(SKTypeface? typeface, string glyph, int size, SKColor color) =>
        typeface is null ? 0 : ToIcon(Render(typeface, glyph, size, color), size);

    /// <summary>The glyph centred in a <paramref name="size"/>² square: BGRA rows top to bottom, straight alpha (the
    /// form a 32-bit icon's colour bitmap takes).</summary>
    internal static byte[] Render(SKTypeface typeface, string glyph, int size, SKColor color)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        using (var font = new SKFont(typeface, size))
        using (var paint = new SKPaint { Color = color, IsAntialias = true })
        {
            canvas.Clear(SKColors.Transparent);
            font.MeasureText(glyph, out var bounds);
            var x = (size - bounds.Width) / 2 - bounds.Left;
            var y = (size - bounds.Height) / 2 - bounds.Top;
            canvas.DrawText(glyph, x, y, SKTextAlign.Left, font, paint);
        }
        var pixels = bitmap.Bytes;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var a = pixels[i + 3];
            if (a is 0 or 255) continue;
            for (var c = 0; c < 3; c++) pixels[i + c] = (byte)Math.Min(255, pixels[i + c] * 255 / a);
        }
        return pixels;
    }

    /// <summary>An HICON from a 32-bit BGRA image (destroyed by <see cref="Dispose"/>).</summary>
    internal static nint ToIcon(byte[] bgra, int size)
    {
        var header = new BitmapInfoHeader
        {
            Size = (uint)sizeof(BitmapInfoHeader), Width = size, Height = -size, Planes = 1, BitCount = 32,
        };
        var color = CreateDIBSection(0, &header, 0, out var bits, 0, 0);
        if (color == 0) return 0;
        var maskStride = (size + 15) / 16 * 2; // 1 bpp rows, WORD-aligned; all zero: the colour's alpha decides
        var mask = new byte[maskStride * size];
        nint maskBitmap;
        fixed (byte* m = mask) maskBitmap = CreateBitmap(size, size, 1, 1, m);
        try
        {
            Marshal.Copy(bgra, 0, bits, size * size * 4);
            var info = new IconInfo { IsIcon = 1, Mask = maskBitmap, Color = color };
            return CreateIconIndirect(&info);
        }
        finally
        {
            DeleteObject(color);
            DeleteObject(maskBitmap);
        }
    }

    public void Dispose()
    {
        foreach (var icon in new[] { Play, Pause, Next })
            if (icon != 0) DestroyIcon(icon);
        Play = Pause = Next = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ClrUsed, ClrImportant;
        public uint Colors; // bmiColors[1] of BITMAPINFO, unused for 32 bpp BI_RGB
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        public int IsIcon;
        public uint HotspotX, HotspotY;
        public nint Mask, Color;
    }

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateDIBSection(nint dc, BitmapInfoHeader* info, uint usage, out nint bits, nint section, uint offset);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateBitmap(int width, int height, uint planes, uint bitCount, byte* bits);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint obj);

    [LibraryImport("user32.dll")]
    private static partial nint CreateIconIndirect(IconInfo* info);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);
}
