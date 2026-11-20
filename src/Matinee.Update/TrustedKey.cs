namespace Matinee.Update;

/// <summary>The only key releases are trusted under: <c>build/release-signing.pub.pem</c>, embedded at build time.</summary>
public static class TrustedKey
{
    private const string ResourceName = "release-signing.pub.pem";

    public static string Pem { get; } = Load();

    private static string Load()
    {
        using var stream = typeof(TrustedKey).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"{ResourceName} is not embedded in Matinee.Update");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
