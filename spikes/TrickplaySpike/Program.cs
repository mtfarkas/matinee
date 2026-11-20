// Throwaway measurement tool behind the trickplay numbers in docs/superpowers/specs/2026-11-20-qol-pass-design.md
// (time and bytes per preview frame from a hidden libmpv, against the real server). Never referenced from src/.
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Matinee.Core;
using Matinee.Core.Account;
using Matinee.Jellyfin;
using TrickplaySpike;

// Usage:
//   dotnet run --project spikes/TrickplaySpike -- "<search text>" [--pick N] [--hwdec no|auto-copy] [--width 320] [--coarse 30]
//   dotnet run --project spikes/TrickplaySpike -- --file <path or URL> [...]
// Uses the account Matinee is signed in with. Output goes to artifacts/trickplay-spike/<time>/.

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string? search = null, file = null, hwdec = "no";
int pick = 0, width = 320, coarse = 30;
bool direct = false, count = false, lavf = true; // tuned defaults from round 2
var extra = new List<(string, string)>();
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--file": file = args[++i]; break;
        case "--curl": lavf = false; break; // mpv's curl reader instead of FFmpeg's (round 1 behaviour)
        case "--direct": direct = true; break; // mpv talks to the server itself: real latency, no byte count
        case "--count": count = true; break;   // with --file: serve the file over local HTTP so reads are counted
        case "--mpv": var kv = args[++i].Split('=', 2); extra.Add((kv[0], kv[1])); break;
        case "--tonemap":
            extra.Add(("vf", "lavfi=[zscale=transfer=linear:npl=100,format=gbrpf32le,zscale=primaries=bt709," +
                             "tonemap=tonemap=hable:desat=0,zscale=transfer=bt709:matrix=bt709:range=tv,format=yuv420p]"));
            break;
        case "--pick": pick = int.Parse(args[++i]); break;
        case "--hwdec": hwdec = args[++i]; break;
        case "--width": width = int.Parse(args[++i]); break;
        case "--coarse": coarse = int.Parse(args[++i]); break;
        default: search = args[i]; break;
    }
}
if (search is null && file is null)
{
    Console.WriteLine("Give a search text (a movie or episode on your server) or --file <path>.");
    return 1;
}

var report = new StringBuilder();
void Say(string line) { Console.WriteLine(line); report.AppendLine(line); }

string mpvUrl;
CountingProxy? proxy = null;
IReadOnlyDictionary<string, string>? directHeaders = null;
string title;
if (file is not null)
{
    title = Path.GetFileName(file);
    if (count)
    {
        proxy = new CountingProxy(new Uri(Path.GetFullPath(file)), new Dictionary<string, string>());
        mpvUrl = proxy.Url;
    }
    else mpvUrl = file;
}
else
{
    var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Matinee");
    var accounts = new AccountStore(data);
    var account = accounts.Load() ?? throw new InvalidOperationException("Matinee isn't signed in on this PC.");
    var token = Encoding.UTF8.GetString(ProtectedData.Unprotect(
        File.ReadAllBytes(Path.Combine(data, "token.bin")), Encoding.UTF8.GetBytes("Matinee.v1"), DataProtectionScope.CurrentUser));
    var server = new JellyfinServer(new HttpClient(),
        new JellyfinSession(account.ServerUri, account.UserId, token, account.UserName),
        new JellyfinClientInfo(Environment.MachineName, accounts.DeviceId, "0.0.0-trickplay-spike"));

    var hits = (await server.SearchAsync(search!, 10, CancellationToken.None))
        .Where(h => h.Kind is MediaItemKind.Movie or MediaItemKind.Episode).ToList();
    if (hits.Count == 0) { Console.WriteLine("Nothing playable matched."); return 1; }
    for (var i = 0; i < hits.Count; i++)
        Console.WriteLine($"  [{i}] {hits[i].Kind}: {(hits[i].SeriesName is { } s ? s + " - " : "")}{hits[i].Name}");
    var item = hits[Math.Clamp(pick, 0, hits.Count - 1)];
    title = (item.SeriesName is { } sn ? sn + " - " : "") + item.Name;
    var source = await server.GetPlaybackSourceAsync(item.Id, CancellationToken.None);
    if (direct)
    {
        mpvUrl = source.StreamUri.AbsoluteUri;
        directHeaders = source.RequestHeaders;
    }
    else
    {
        proxy = new CountingProxy(source.StreamUri, source.RequestHeaders);
        mpvUrl = proxy.Url;
    }
    Say($"Bitrate (server): {(source.Bitrate is { } b ? $"{b / 1e6:0.0} Mbit/s" : "?")}");
}

var outDir = Path.Combine(RepoRoot(), "artifacts", "trickplay-spike", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
Directory.CreateDirectory(outDir);
Say($"Item: {title}");
Say($"hwdec={hwdec}, thumbnail width {width}px, {(direct ? "direct (no byte count)" : proxy is null ? "local file" : "via counting proxy")}");
foreach (var (k, v) in extra) Say($"mpv option: {k}={v}");

if (lavf && mpvUrl.StartsWith("http")) { mpvUrl = "lavf://" + mpvUrl; Say("reader: FFmpeg http (lavf://)"); }
var grab = new Grabber(hwdec, extra);
foreach (var (k, v) in directHeaders ?? new Dictionary<string, string>()) grab.AddHeader($"{k}: {v}");
var sw = Stopwatch.StartNew();
grab.Open(mpvUrl);
var duration = grab.Duration ?? throw new InvalidOperationException("No duration.");
grab.SeekToFrame(0, TimeSpan.FromSeconds(30));
var openMs = sw.ElapsedMilliseconds;
var (dw, dh) = grab.DisplaySize ?? (16, 9);
var height = (int)Math.Round(width * (double)dh / dw / 2) * 2;
Say($"Video: {grab.Get("video-codec")} {dw}x{dh}, gamma {grab.Get("video-params/gamma")}, " +
    $"primaries {grab.Get("video-params/primaries")}, hwdec in use: {grab.Get("hwdec-current") ?? "no"}");
Say($"Duration: {TimeSpan.FromSeconds(duration):h\\:mm\\:ss}");
Say($"Open + first frame: {openMs} ms, {Mb(proxy?.Bytes)} read");
Say("");

var rows = new List<(string Phase, double At, long Ms, long? Bytes, string File)>();
void Phase(string name, IEnumerable<double> positions)
{
    Say($"== {name}");
    var phaseWatch = Stopwatch.StartNew();
    var phaseBytes = proxy?.Bytes;
    foreach (var at in positions)
    {
        var before = proxy?.Bytes;
        var t = Stopwatch.StartNew();
        try
        {
            grab.SeekToFrame(at, TimeSpan.FromSeconds(20));
            var pixels = grab.Render(width, height, out var stride);
            var ms = t.ElapsedMilliseconds;
            var fileName = $"{name}-{at:00000}.bmp";
            Bmp.Write(Path.Combine(outDir, fileName), pixels, width, height, stride);
            var bytes = proxy is null ? (long?)null : proxy.Bytes - before;
            rows.Add((name, at, ms, bytes, fileName));
            Say($"  {TimeSpan.FromSeconds(at):h\\:mm\\:ss}  {ms,5} ms  {Mb(bytes),9}");
        }
        catch (Exception e)
        {
            Say($"  {TimeSpan.FromSeconds(at):h\\:mm\\:ss}  failed: {e.Message}");
        }
    }
    var count = rows.Count(r => r.Phase == name);
    var times = rows.Where(r => r.Phase == name).Select(r => r.Ms).Order().ToList();
    if (times.Count > 0)
        Say($"  -> {count} frames in {phaseWatch.Elapsed.TotalSeconds:0.0} s; median {times[times.Count / 2]} ms, " +
            $"worst {times[^1]} ms; {Mb(proxy is null ? null : proxy.Bytes - phaseBytes)} read" +
            (count > 0 && proxy is not null ? $" ({Mb((proxy.Bytes - phaseBytes) / count)} per frame)" : ""));
    Say("");
}

// Hovering around: far-apart spots in a jumbled order.
Phase("hover", new[] { 0.5, 0.1, 0.9, 0.3, 0.7, 0.2, 0.8, 0.4, 0.6, 0.05 }.Select(f => Math.Floor(f * duration)));
// Moving slowly: neighbours 10 s apart.
Phase("neighbours", Enumerable.Range(0, 6).Select(i => Math.Floor(duration / 3) + i * 10));
// The background pass: evenly spread through the whole file, in order.
Phase("coarse", Enumerable.Range(0, coarse).Select(i => Math.Floor((i + 0.5) * duration / coarse)));

if (proxy is not null) Say($"Total: {Mb(proxy.Bytes)} read in {proxy.Requests} HTTP requests");
File.WriteAllText(Path.Combine(outDir, "report.txt"), report.ToString());
File.WriteAllText(Path.Combine(outDir, "index.html"), Html(title, report.ToString(), rows));
Console.WriteLine($"\nWrote {outDir}\\index.html");
grab.Dispose(); // before the proxy, so mpv never reads from a closed proxy
proxy?.Dispose();
return 0;

static string Mb(long? bytes) => bytes is { } b ? $"{b / 1048576.0:0.00} MB" : "n/a";

static string RepoRoot()
{
    for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        if (File.Exists(Path.Combine(d.FullName, "Matinee.slnx"))) return d.FullName;
    return Directory.GetCurrentDirectory();
}

static string Html(string title, string report, List<(string Phase, double At, long Ms, long? Bytes, string File)> rows)
{
    var sb = new StringBuilder();
    sb.Append("<!doctype html><meta charset=utf-8><title>Trickplay spike</title><style>body{font:14px system-ui;background:#111;color:#ddd;margin:24px}" +
              "figure{display:inline-block;margin:6px}figcaption{font-size:12px;color:#aaa}pre{background:#1b1b1b;padding:12px}</style>");
    sb.Append($"<h1>{System.Net.WebUtility.HtmlEncode(title)}</h1><pre>{System.Net.WebUtility.HtmlEncode(report)}</pre>");
    foreach (var group in rows.GroupBy(r => r.Phase))
    {
        sb.Append($"<h2>{group.Key}</h2>");
        foreach (var r in group)
            sb.Append($"<figure><img src=\"{r.File}\"><figcaption>{TimeSpan.FromSeconds(r.At):h\\:mm\\:ss} · {r.Ms} ms" +
                      (r.Bytes is { } b ? $" · {b / 1048576.0:0.00} MB" : "") + "</figcaption></figure>");
    }
    return sb.ToString();
}
