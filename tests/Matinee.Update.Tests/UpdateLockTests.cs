using Matinee.Update;

namespace Matinee.Update.Tests;

public sealed class UpdateLockTests
{
    private readonly string _install = Path.Combine(Path.GetTempPath(), "matinee-ul-" + Guid.NewGuid().ToString("N"), "Matinee");

    [Fact]
    public void NameIs16HexOfTheLowerCasedFullPath()
    {
        var name = UpdateLock.NameFor(_install);

        Assert.Matches(@"^Local\\Matinee\.Update\.[0-9a-f]{16}$", name);
        Assert.Equal(name, UpdateLock.NameFor(_install.ToUpperInvariant() + Path.DirectorySeparatorChar));
        Assert.NotEqual(name, UpdateLock.NameFor(Path.Combine(Path.GetDirectoryName(_install)!, "Other")));
    }

    [Fact]
    public void NobodyHoldsItUntilItIsOpened()
    {
        Assert.False(UpdateLock.IsHeld(_install));
    }

    [Fact]
    public void ItIsHeldWhileTheNameIsOpenAndNoLonger()
    {
        using (new Mutex(false, UpdateLock.NameFor(_install)))
        {
            Assert.True(UpdateLock.IsHeld(_install));
            Assert.False(UpdateLock.IsHeld(_install + "-other"));
        }

        Assert.False(UpdateLock.IsHeld(_install));
    }
}
