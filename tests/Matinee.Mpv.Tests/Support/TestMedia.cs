using System.Text;

namespace Matinee.Mpv.Tests.Support;

/// <summary>Small media files generated in memory, so the mpv tests need no fixtures.</summary>
public static class TestMedia
{
    /// <summary>A silent 16-bit mono 8 kHz WAV.</summary>
    public static byte[] Wav(double seconds)
    {
        const int rate = 8000;
        var samples = (int)(rate * seconds);
        var dataBytes = samples * 2;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8);
        w.Write(36 + dataBytes);
        w.Write("WAVE"u8);
        w.Write("fmt "u8);
        w.Write(16);
        w.Write((short)1);   // PCM
        w.Write((short)1);   // mono
        w.Write(rate);
        w.Write(rate * 2);   // byte rate
        w.Write((short)2);   // block align
        w.Write((short)16);  // bits per sample
        w.Write("data"u8);
        w.Write(dataBytes);
        w.Write(new byte[dataBytes]);
        w.Flush();
        return ms.ToArray();
    }

    public static byte[] Srt() => Encoding.UTF8.GetBytes("1\n00:00:00,500 --> 00:00:02,000\nHello\n\n2\n00:00:02,500 --> 00:00:04,000\nWorld\n");
}
