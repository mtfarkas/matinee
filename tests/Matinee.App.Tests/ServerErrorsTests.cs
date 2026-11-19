using Matinee.App.Features.Shell;
using Matinee.Jellyfin;

namespace Matinee.App.Tests;

public class ServerErrorsTests
{
    public static TheoryData<Exception, bool, bool> Cases => new()
    {
        { new HttpRequestException("down"), true, false },
        { new TaskCanceledException("timeout"), true, false },
        { new TimeoutException(), true, false },
        { new System.Text.Json.JsonException("html"), false, true },
        { new InvalidDataException("missing"), false, true },
        { new InvalidOperationException(), false, false },
        { new AuthExpiredException(), false, false },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Classifies(Exception error, bool unreachable, bool unexpectedReply)
    {
        Assert.Equal(unreachable, ServerErrors.IsUnreachable(error));
        Assert.Equal(unexpectedReply, ServerErrors.IsUnexpectedReply(error));
    }
}
