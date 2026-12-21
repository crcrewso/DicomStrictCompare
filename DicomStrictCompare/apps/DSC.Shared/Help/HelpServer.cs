using System.Net;
using System.Security.Cryptography;

namespace DSC.Shared.Help;

/// <summary>
/// The user guide inside the program (release to-do RD13: crcrewso, 2026-12-01, "add the documentation … to the exe via
/// an integrated help popout"; 2026-12-02, opened in the system browser). The docs/ site, built to HTML before the
/// program is built (the release script does it), is embedded in this assembly and served from this computer only
/// (127.0.0.1, a random port and path), as the viewer is. A build without it serves one page saying how to add it.
/// </summary>
public sealed class HelpServer : IDisposable
{
    private const string Prefix = "DSC.Docs/";
    private static readonly Lazy<HelpServer> Lazy = new(() => new HelpServer());
    private static readonly Lazy<IReadOnlyDictionary<string, string>> Resources = new(() =>
        typeof(HelpServer).Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal))
            .ToDictionary(n => n[Prefix.Length..].Replace('\\', '/'), n => n, StringComparer.Ordinal));

    private HttpListener _listener = new();
    private readonly string _token = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();

    /// <summary>The one help server, started the first time it's asked for.</summary>
    public static HelpServer Shared => Lazy.Value;

    /// <summary>Whether this build carries the user guide.</summary>
    public static bool HasGuide => Resources.Value.ContainsKey("index.html");

    /// <summary>The guide's address.</summary>
    public string Url { get; }

    private HelpServer()
    {
        // A new listener for each port, as ViewerServer does (FX15): one that fails to start disposes itself.
        for (int attempt = 0; ; attempt++)
        {
            int port = RandomNumberGenerator.GetInt32(20000, 60000);
            var listener = new HttpListener();
            try
            {
                listener.Prefixes.Add($"http://127.0.0.1:{port}/{_token}/");
                listener.Start();
                _listener = listener;
                Url = $"http://127.0.0.1:{port}/{_token}/";
                break;
            }
            catch (HttpListenerException) when (attempt < 10) { listener.Close(); }
        }
        _ = Task.Run(Serve);
    }

    /// <summary>The address of one part of the guide: "getting-started.html#water-tank-scans".</summary>
    public Uri UrlFor(string section) => new(Url + (HasGuide ? section : ""));

    /// <summary>
    /// The guide's section for what the window shows: its top tab, and in Doses vs doses its inner tab ("Doses vs doses",
    /// "3D viewer"). The headings are getting-started.md's and results.md's.
    /// </summary>
    public static string SectionFor(string? tab, string? innerTab = null) => (tab, innerTab) switch
    {
        ("Doses vs doses", "3D viewer") => "getting-started.html#where-two-doses-disagree",
        ("Doses vs doses", "Graphs" or "Plans" or "Unpaired") => "results.html",
        ("Doses vs doses", _) => "getting-started.html#a-first-comparison-of-doses",
        ("Doses vs scans" or "Scans vs scans", _) => "getting-started.html#water-tank-scans",
        ("Settings", _) => "getting-started.html#settings",
        _ => "index.html",
    };

    private async Task Serve()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (Exception) { return; }
            _ = Task.Run(() => Answer(context));
        }
    }

    private void Answer(HttpListenerContext context)
    {
        var response = context.Response;
        try
        {
            string rest = context.Request.Url!.AbsolutePath[(_token.Length + 2)..];
            if (rest.Length == 0) rest = "index.html";
            byte[]? body;
            string type;
            if (!HasGuide)
            {
                body = WithBuildLine(System.Text.Encoding.UTF8.GetBytes(NoGuidePage));
                type = "text/html; charset=utf-8";
            }
            else
            {
                if (!Resources.Value.TryGetValue(Uri.UnescapeDataString(rest), out string? name)) { response.StatusCode = 404; return; }
                using var stream = typeof(HelpServer).Assembly.GetManifestResourceStream(name)!;
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                body = copy.ToArray();
                type = TypeOf(rest);
                if (type.StartsWith("text/html", StringComparison.Ordinal)) body = WithBuildLine(body);
            }
            response.ContentType = type;
            response.ContentLength64 = body.Length;
            response.OutputStream.Write(body);
        }
        catch (Exception) { response.StatusCode = 500; }
        finally { try { response.Close(); } catch (Exception) { } }
    }

    /// <summary>The build, as About shows it, at the foot of every guide page (PK16).</summary>
    public static string BuildFooter =>
        $"<p style=\"font: 13px system-ui, sans-serif; opacity: .7; text-align: center; margin: 2em 0 1em\">{System.Net.WebUtility.HtmlEncode(DSC.Library.BuildInfo.Line())}</p>";

    public static byte[] WithBuildLine(byte[] html)
    {
        string page = System.Text.Encoding.UTF8.GetString(html);
        int end = page.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        return System.Text.Encoding.UTF8.GetBytes(end < 0 ? page + BuildFooter : page.Insert(end, BuildFooter));
    }

    internal static string TypeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".js" => "text/javascript; charset=utf-8",
        ".json" => "application/json",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".svg" => "image/svg+xml",
        ".gif" => "image/gif",
        ".ico" => "image/x-icon",
        ".woff" => "font/woff",
        ".woff2" => "font/woff2",
        ".ttf" => "font/ttf",
        ".txt" => "text/plain; charset=utf-8",
        _ => "application/octet-stream",
    };

    private const string NoGuidePage = """
        <!doctype html><html lang="en"><meta charset="utf-8"><title>DicomStrictCompare help</title>
        <body style="font: 15px/1.5 system-ui, sans-serif; max-width: 42em; margin: 3em auto">
        <h1>The user guide isn't in this build</h1>
        <p>Release files carry it. To add it to your own build, build the guide first, then the program:</p>
        <pre>uv run --with-requirements docs/requirements.txt sphinx-build -W docs docs/_build/html
        dotnet build DicomStrictCompare/DicomStrictCompare.slnx</pre>
        <p>Its pages are also in the repository's <code>docs/</code> folder.</p>
        </body></html>
        """;

    public void Dispose()
    {
        try { _listener.Stop(); _listener.Close(); } catch (ObjectDisposedException) { }
    }
}
