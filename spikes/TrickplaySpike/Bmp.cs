namespace TrickplaySpike;

public static class Bmp
{
    /// <summary>Writes 32-bit BGRX rows (top row first) as a top-down BMP.</summary>
    public static void Write(string path, byte[] pixels, int width, int height, int stride)
    {
        var rowBytes = width * 4;
        using var f = new BinaryWriter(File.Create(path));
        f.Write((byte)'B'); f.Write((byte)'M');
        f.Write(54 + rowBytes * height); f.Write(0); f.Write(54);
        f.Write(40); f.Write(width); f.Write(-height); f.Write((short)1); f.Write((short)32);
        f.Write(0); f.Write(rowBytes * height); f.Write(2835); f.Write(2835); f.Write(0); f.Write(0);
        for (var y = 0; y < height; y++) f.Write(pixels, y * stride, rowBytes);
    }
}
