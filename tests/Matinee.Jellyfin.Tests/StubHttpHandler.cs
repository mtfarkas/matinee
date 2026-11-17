using System.Net;
using System.Text;

namespace Matinee.Jellyfin.Tests;

/// <summary>Records every request (with its body read as a string) and replies with queued responses.</summary>
public sealed class StubHttpHandler : HttpMessageHandler
{
    private readonly Queue<(HttpStatusCode Status, string Json)> _responses = new();

    public List<RecordedRequest> Requests { get; } = [];

    public StubHttpHandler Enqueue(HttpStatusCode status, string json = "")
    {
        _responses.Enqueue((status, json));
        return this;
    }

    public StubHttpHandler EnqueueOk(string json) => Enqueue(HttpStatusCode.OK, json);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        Requests.Add(new RecordedRequest(request, body));
        if (_responses.Count == 0) throw new InvalidOperationException($"No queued response for {request.Method} {request.RequestUri}");
        var (status, json) = _responses.Dequeue();
        return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}

public sealed record RecordedRequest(HttpRequestMessage Message, string? Body)
{
    public string Path => Message.RequestUri!.AbsolutePath;
    public string Query => Message.RequestUri!.Query;
    public string? Authorization =>
        Message.Headers.TryGetValues("Authorization", out var values) ? string.Join(",", values) : null;
}
