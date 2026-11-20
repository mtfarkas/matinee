namespace Matinee.Updater.Tests;

public sealed class ProgramTests
{
    private readonly FakeHost _fake = new();

    // Nothing here gets far enough to touch the folders; they don't exist.
    private static readonly string Nowhere = Path.Combine(Path.GetTempPath(), "matinee-pt-" + Guid.NewGuid().ToString("N"));

    private UpdaterHost Host => _fake.Host(Nowhere, Nowhere, "not a key");

    [Fact]
    public void BadArgumentsShowAnErrorInsteadOfEscaping()
    {
        var code = Program.Run(["update", "--install"], Host);

        Assert.Equal(1, code);
        Assert.Contains("has no value", Assert.Single(_fake.Errors).Text);
    }

    [Fact]
    public void AnExceptionInAModeShowsAnError()
    {
        _fake.WaitThrows = new IOException("disk on fire");

        var code = Program.Run(["update", "--install", "a", "--package", "b", "--manifest", "c", "--signature", "d",
            "--pid", "1"], Host);

        Assert.Equal(1, code);
        Assert.Contains("disk on fire", Assert.Single(_fake.Errors).Text);
    }
}
