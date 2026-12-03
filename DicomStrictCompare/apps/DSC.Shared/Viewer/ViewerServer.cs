using System.Net;
using System.Security.Cryptography;

namespace DSC.Shared.Viewer;

/// <summary>
/// Serves the viewer page, NiiVue and one folder of maps to this machine only (127.0.0.1, a random port and a random
/// path), so a WebView or the system browser can open them; nothing leaves the computer. Dispose to stop. The page and
/// NiiVue are embedded in this assembly (release to-do PK1), so nothing has to sit beside the program.
/// </summary>
public sealed class ViewerServer : IDisposable
{
    private HttpListener _listener = new();
    private readonly string _token = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
    private volatile string _maps;

    /// <summary>The page's address.</summary>
    public string Url { get; }

    /// <param name="maps">The folder <see cref="DifferenceViewer.Prepare"/> wrote.</param>
    public ViewerServer(string maps)
    {
        _maps = maps;
        if (Embedded(PageResource) is null) throw new FileNotFoundException("The viewer page isn't built into the program", PageResource);
        // A listener that fails to start disposes itself, so each port gets a new one: on Windows about 1 random port in
        // 70 is reserved (2026-12-02, FX15), and the old single listener couldn't try a second.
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

    /// <summary>Points the server at another folder of maps; the page reloads them.</summary>
    public void Show(string maps) => _maps = maps;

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
            byte[]? embedded = rest switch
            {
                "" or "viewer.html" => Embedded(PageResource),
                "niivue.umd.js" => Embedded(NiiVueResource),
                _ => null,
            };
            if (embedded is not null)
            {
                response.ContentType = rest == "niivue.umd.js" ? "text/javascript; charset=utf-8" : "text/html; charset=utf-8";
                response.Headers["Cache-Control"] = "no-store";
                response.ContentLength64 = embedded.Length;
                response.OutputStream.Write(embedded);
                return;
            }
            string? file = rest switch
            {
                _ when rest.StartsWith("maps/", StringComparison.Ordinal) && Path.GetFileName(rest) is var name
                       && name is DifferenceViewer.DoseFile or DifferenceViewer.GammaFile or DifferenceViewer.DtaFile or DifferenceViewer.PercentFile or DifferenceViewer.InfoFile
                    => Path.Combine(_maps, name),
                _ => null,
            };
            if (file is null || !File.Exists(file)) { response.StatusCode = 404; return; }
            response.ContentType = Path.GetExtension(file) switch
            {
                ".html" => "text/html; charset=utf-8",
                ".js" => "text/javascript; charset=utf-8",
                ".json" => "application/json",
                _ => "application/octet-stream",
            };
            response.Headers["Cache-Control"] = "no-store";
            using var input = File.OpenRead(file);
            response.ContentLength64 = input.Length;
            input.CopyTo(response.OutputStream);
        }
        catch (Exception) { response.StatusCode = 500; }
        finally { try { response.Close(); } catch (Exception) { } }
    }

    private const string PageResource = "DSC.Viewer.viewer.html", NiiVueResource = "DSC.Viewer.niivue.umd.js";

    /// <summary>An embedded file's bytes, read once, or null when the assembly lacks it.</summary>
    private static byte[]? Embedded(string name) => Cache.GetOrAdd(name, n =>
    {
        using var stream = typeof(ViewerServer).Assembly.GetManifestResourceStream(n);
        if (stream is null) return null;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]?> Cache = new();

    public void Dispose()
    {
        try { _listener.Stop(); _listener.Close(); } catch (ObjectDisposedException) { }
    }
}
