namespace Matinee.Build.Tests;

/// <summary>Matinee is GPL-3.0-or-later (owner's decision, 2026-11-21): LICENSE is the GPL text and the only licence
/// file at the root.</summary>
public class LicenseTests
{
    [Fact]
    public void LicenseIsGpl3()
    {
        var lines = File.ReadLines(Repo.PathOf("LICENSE")).Select(l => l.Trim()).Where(l => l.Length > 0).Take(2).ToList();
        Assert.Equal(["GNU GENERAL PUBLIC LICENSE", "Version 3, 29 June 2007"], lines);
    }

    [Fact]
    public void NoSeparateGplCopy() => Assert.False(File.Exists(Repo.PathOf("COPYING.GPL.txt")));
}
