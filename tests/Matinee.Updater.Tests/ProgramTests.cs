namespace Matinee.Updater.Tests;

public sealed class ProgramTests : IDisposable
{
    private readonly FakeHost _fake = new();

    // Nothing here gets far enough to touch the folders; they don't exist.
    private static readonly string Nowhere = Path.Combine(Path.GetTempPath(), "matinee-pt-" + Guid.NewGuid().ToString("N"));

    private readonly string _install = Path.Combine(Nowhere, "Matinee");

    private UpdaterHost Host => _fake.Host(Nowhere, Nowhere, "not a key");

    public void Dispose()
    {
        try { Directory.Delete(Nowhere, true); } catch (IOException) { }
    }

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

    [Fact]
    public void AnExceptionInUpdateModeStartsMatineeAgain()
    {
        TestRelease.MakeInstall(_install, "0.6.1");
        _fake.WaitThrows = new IOException("disk on fire");

        var code = Program.Run(["update", "--install", _install, "--package", "b", "--manifest", "c", "--signature", "d",
            "--pid", "1"], Host);

        Assert.Equal(1, code);
        Assert.Single(_fake.Errors);
        Assert.Equal([Path.Combine(_install, "Matinee.exe")], _fake.Started);
    }

    [Fact]
    public void AnExceptionInAnElevatedStepStartsNothing()
    {
        TestRelease.MakeInstall(_install, "0.6.1");
        _fake.IsElevated = true;
        _fake.ProgressThrows = new IOException("disk on fire");

        var code = Program.Run(["swap", "--install", _install, "--package", "b", "--manifest", "c", "--signature", "d",
            "--result", Path.Combine(Nowhere, "result.txt")], Host);

        // Starting Matinee again is the outer updater's job, never the elevated helper's.
        Assert.Equal(1, code);
        Assert.Contains("disk on fire", Assert.Single(_fake.Errors).Text);
        Assert.Empty(_fake.Started);
    }
}
