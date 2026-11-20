namespace Matinee.Update.Tests;

public class UpdaterArgsTests
{
    [Fact]
    public void ArgsRoundTripWithSpacesAndNonAscii()
    {
        var args = new UpdaterArgs(UpdaterMode.Update,
            Install: @"C:\Users\Zoë Smith\Apps\My Matinee",
            Package: @"C:\Users\Zoë Smith\AppData\Local\Matinee\updates\1.2.3\pkg 1.zip",
            Manifest: @"C:\m anifest\release.json",
            Signature: @"C:\m anifest\release.json.sig",
            Pid: 4242);

        var list = args.ToArgs();

        Assert.Equal("update", list[0]);
        Assert.Contains(@"C:\Users\Zoë Smith\Apps\My Matinee", list);
        Assert.Equal(args, UpdaterArgs.Parse(list));
    }

    [Fact]
    public void EveryModeRoundTrips()
    {
        UpdaterArgs[] all =
        [
            new(UpdaterMode.Swap, Install: "a b", Package: "p", Manifest: "m", Signature: "s", ResultFile: "r"),
            new(UpdaterMode.Rollback, Install: "a b", OldFolder: "o", ResultFile: "r"),
            new(UpdaterMode.RemoveFiles, Install: "a b"),
            new(UpdaterMode.Uninstall, Install: "a b"),
        ];
        foreach (var args in all) Assert.Equal(args, UpdaterArgs.Parse(args.ToArgs()));
    }

    [Fact]
    public void EmptyArgsMeanSetup()
    {
        Assert.Equal(UpdaterMode.Setup, UpdaterArgs.Parse([]).Mode);
        Assert.Empty(new UpdaterArgs(UpdaterMode.Setup).ToArgs());
    }

    [Fact]
    public void UpdateWithoutPidIsRejected()
    {
        Assert.Throws<ArgumentException>(() => UpdaterArgs.Parse(
            ["update", "--install", "i", "--package", "p", "--manifest", "m", "--signature", "s"]));
    }

    [Fact]
    public void UnknownOptionIsRejected()
    {
        Assert.Throws<ArgumentException>(() => UpdaterArgs.Parse(["uninstall", "--install", "i", "--bogus", "x"]));
    }

    [Fact]
    public void UnknownVerbIsRejected()
    {
        Assert.Throws<ArgumentException>(() => UpdaterArgs.Parse(["explode", "--install", "i"]));
    }

    [Fact]
    public void DuplicateOptionIsRejected()
    {
        Assert.Throws<ArgumentException>(() => UpdaterArgs.Parse(["uninstall", "--install", "i", "--install", "j"]));
    }

    [Fact]
    public void MissingValueIsRejected()
    {
        Assert.Throws<ArgumentException>(() => UpdaterArgs.Parse(["uninstall", "--install"]));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("")]
    public void BadPidIsRejected(string pid)
    {
        Assert.Throws<ArgumentException>(() => UpdaterArgs.Parse(
            ["update", "--install", "i", "--package", "p", "--manifest", "m", "--signature", "s", "--pid", pid]));
    }
}
