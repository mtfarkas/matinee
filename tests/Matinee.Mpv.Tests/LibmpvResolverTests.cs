using System.Runtime.InteropServices;

namespace Matinee.Mpv.Tests;

public class LibmpvResolverTests
{
    [Fact]
    public void LinuxCandidates() =>
        Assert.Equal(["libmpv.so.2", "libmpv.so"], LibmpvResolver.Candidates(OSPlatform.Linux));

    [Fact]
    public void WindowsCandidates() =>
        Assert.Equal(["libmpv-2.dll"], LibmpvResolver.Candidates(OSPlatform.Windows));
}
