using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using RodMachado.FsxAssets;

namespace RodMachado.Setup;

/// <summary>
/// The graphical setup: a window with WebView2 showing wwwroot/index.html. The page asks (JSON messages, see setup.js), the
/// window answers: what is on this PC (the installer with --list-sources), the file and folder dialogs, the theme (saved in
/// settings.json for the Mission Center too) and the installation itself, i.e. the installer's code run here with its console
/// sent to the page and its questions (the Acceleration disc) answered from the page.
/// </summary>
internal static class Program
{
    /// <summary>
    /// The setup users download is one exe (tools/publish.ps1) that .NET extracts at its first start into
    /// %TEMP%\.net\FsxLearningCenter.Setup\&lt;hash&gt;, about 300 MB: a new version gets a new folder. The folders of the
    /// other versions are removed here; the one in use (AppContext.BaseDirectory) stays. Nothing happens in a normal build.
    /// </summary>
    private static void RemoveOldExtractions()
    {
        try
        {
            var current = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
            var parent = current.Parent;
            if (parent is null || parent.Parent is null
                || !string.Equals(parent.Name, "FsxLearningCenter.Setup", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(parent.Parent.Name, ".net", StringComparison.OrdinalIgnoreCase)) return;
            foreach (var old in parent.EnumerateDirectories())
            {
                if (string.Equals(old.FullName, current.FullName, StringComparison.OrdinalIgnoreCase)) continue;
                try { old.Delete(recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        RemoveOldExtractions();
        var window = new SetupWindow();
        // the splash of the theme's simulator, as the simulator showed it at start (6/12: FSX dlgsplash.bmp), while
        // WebView2 starts and loads the page in the hidden window
        var splash = SplashWindow.ForTheme(UserSettings.Load().Theme);
        if (splash is null)
        {
            Application.Run(window);
            return;
        }
        var context = new ApplicationContext(splash);
        splash.Shown += async (_, _) =>
        {
            var shown = DateTime.UtcNow;
            await window.PrepareAsync();
            var rest = TimeSpan.FromSeconds(1.8) - (DateTime.UtcNow - shown);
            if (rest > TimeSpan.Zero) await Task.Delay(rest);
            if (!window.IsDisposed && !window.Failed)
            {
                context.MainForm = window;
                window.Show();
                window.Activate();
            }
            splash.Close();
        };
        Application.Run(context);
    }
}

/// <summary>
/// A borderless window with the start picture of the theme's simulator (wwwroot/img/splash_&lt;theme&gt;.png) and the name of
/// the mod written in its lower part; none when the theme has no picture.
/// </summary>
/// <summary>
/// The icon of the mod (the exe's own, ApplicationIcon) for the title bar and the taskbar: a Form shows the Windows
/// default otherwise (8/12: "the setup has no icon").
/// </summary>
internal static class AppIcon
{
    public static Icon? Get()
    {
        try { return Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath); }
        catch (Exception) { return null; }
    }
}

internal sealed class SplashWindow : Form
{
    private readonly Image _picture;
    private readonly Caption _caption;

    /// <summary>Where the name of the mod goes on each picture (fractions of the picture): under the line of the FSX logo,
    /// dark and right aligned; on the sky of FS2004 and the mountains of FS2002, white with a shadow, left aligned.</summary>
    private sealed record Caption(bool Right, float Top, Color Ink, Color Soft, bool Shadow);

    private static readonly Dictionary<string, Caption> Captions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["fsx"] = new(true, 0.79f, Color.FromArgb(16, 32, 74), Color.FromArgb(60, 74, 120), false),
        ["fs2004"] = new(false, 0.83f, Color.White, Color.White, true),
        ["fs2002"] = new(false, 0.865f, Color.White, Color.White, true),
    };

    public static SplashWindow? ForTheme(string? theme)
    {
        var name = (theme ?? "FSX").ToLowerInvariant();
        var file = Path.Combine(AppContext.BaseDirectory, "wwwroot", "img", $"splash_{name}.png");
        return File.Exists(file) && Captions.TryGetValue(name, out var caption) ? new SplashWindow(file, caption) : null;
    }

    private SplashWindow(string file, Caption caption)
    {
        _picture = Image.FromFile(file);
        _caption = caption;
        Text = "FSX Learning Center and Rod Machado lessons for MSFS 2024 by matti157 - Setup";
        Icon = AppIcon.Get();
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        // 800 x 600 at 100 %, scaled with the screen (40 % of its height at least)
        var screen = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1600, 900);
        var height = Math.Max(_picture.Height * DeviceDpi / 96, screen.Height * 4 / 10);
        Size = new Size(height * _picture.Width / _picture.Height, height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.DrawImage(_picture, ClientRectangle);
        float w = ClientSize.Width, h = ClientSize.Height, unit = h / 600;
        using var name = new Font("Arial", 26 * unit, FontStyle.Bold | FontStyle.Italic, GraphicsUnit.Pixel);
        using var by = new Font("Tahoma", 15 * unit, GraphicsUnit.Pixel);
        using var format = new StringFormat { Alignment = _caption.Right ? StringAlignment.Far : StringAlignment.Near };
        var box = _caption.Right ? new RectangleF(0, h * _caption.Top, w * 0.95f, 40 * unit) : new RectangleF(w * 0.04f, h * _caption.Top, w * 0.92f, 40 * unit);
        Write(g, "Learning Center", name, _caption.Ink, box, format, unit);
        box.Offset(0, 34 * unit);
        Write(g, "and Rod Machado lessons for MSFS 2024 by matti157 \u00b7 Setup", by, _caption.Soft, box, format, unit);
    }

    private void Write(Graphics g, string text, Font font, Color color, RectangleF box, StringFormat format, float unit)
    {
        if (_caption.Shadow)
        {
            using var shadow = new SolidBrush(Color.FromArgb(200, 0, 0, 0));
            var under = box;
            under.Offset(2 * unit, 2 * unit);
            g.DrawString(text, font, shadow, under, format);
        }
        using var ink = new SolidBrush(color);
        g.DrawString(text, font, ink, box, format);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _picture.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class SetupWindow : Form
{
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private StreamWriter? _answers;
    private bool _installing;

    public SetupWindow()
    {
        Text = "FSX Learning Center and Rod Machado lessons for MSFS 2024 by matti157 - Setup";
        Icon = AppIcon.Get();
        StartPosition = FormStartPosition.CenterScreen;
        // 70 % of the screen (sharp at any size: the page is in rem), never smaller than 1100 x 700
        var screen = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1600, 900);
        Size = new Size(Math.Max(1100, screen.Width * 7 / 10), Math.Max(700, screen.Height * 7 / 10));
        MinimumSize = new Size(1000, 640);
        Controls.Add(_web);
        Load += async (_, _) => await PrepareAsync();
        FormClosing += (_, e) =>
        {
            if (_installing && MessageBox.Show(this, "The installation is not finished. Close anyway?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) e.Cancel = true;
        };
    }

    private Task? _prepared;

    /// <summary>WebView2 could not start (the setup closes).</summary>
    public bool Failed { get; private set; }

    /// <summary>WebView2 started and the page loaded; called before the window is shown when there is a splash.</summary>
    public Task PrepareAsync()
    {
        _ = Handle;
        return _prepared ??= Start();
    }

    private async Task Start()
    {
        try
        {
            var data = Path.Combine(UserSettings.DefaultFolder, "webview2");
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: data);
            await _web.EnsureCoreWebView2Async(environment);
        }
        catch (Exception e) when (e is WebView2RuntimeNotFoundException or InvalidOperationException)
        {
            Failed = true;
            MessageBox.Show(Visible ? this : null, "The setup needs Microsoft Edge WebView2 Runtime (it is part of Windows 11).\n\n" + e.Message, Text,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
            return;
        }
        var core = _web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = System.Diagnostics.Debugger.IsAttached;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.SetVirtualHostNameToFolderMapping("setup.rml", Path.Combine(AppContext.BaseDirectory, "wwwroot"), CoreWebView2HostResourceAccessKind.Allow);
        // handled after the event returns: a modal dialog (the file dialog) opened inside a WebView2 event handler runs a
        // nested message loop that WebView2 does not allow (5/12: the setup ended with 0x80000003 while browsing a network
        // drive in the file dialog)
        core.WebMessageReceived += (_, e) =>
        {
            var json = e.WebMessageAsJson;
            BeginInvoke(() => OnMessage(json));
        };
        var loaded = new TaskCompletionSource();
        core.NavigationCompleted += (_, _) => loaded.TrySetResult();
        core.Navigate("https://setup.rml/index.html");
        await Task.WhenAny(loaded.Task, Task.Delay(TimeSpan.FromSeconds(10)));
    }

    private void Send(object message) => BeginInvoke(() => _web.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(message)));

    private void OnMessage(string json)
    {
        using var document = JsonDocument.Parse(json);
        var m = document.RootElement;
        switch (m.GetProperty("cmd").GetString())
        {
            case "sources": _ = Task.Run(() => ListSources(false)); break;
            case "drives": _ = Task.Run(() => ListSources(true)); break;
            case "browse": Browse(m.GetProperty("kind").GetString(), m.GetProperty("target").GetString() ?? ""); break;
            case "theme": SaveTheme(m.GetProperty("name").GetString() ?? "fsx"); break;
            case "install": Install(m.GetProperty("args").EnumerateArray().Select(a => a.GetString() ?? "").ToArray()); break;
            case "answer": _answers?.WriteLine(m.GetProperty("text").GetString() ?? ""); break;
            case "close": Close(); break;
        }
    }

    /// <summary>A disc put in or taken out of a drive (WM_DEVICECHANGE, DBT_DEVICEARRIVAL / DBT_DEVICEREMOVECOMPLETE): the
    /// drives are read again, once the drive has settled (6/12: the FSX DVD put in after the start was not seen).</summary>
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != 0x0219 || (m.WParam != 0x8000 && m.WParam != 0x8004) || _installing) return;
        _drivesChanged?.Dispose();
        _drivesChanged = new System.Threading.Timer(_ => ListSources(true), null, 1500, Timeout.Infinite);
    }

    private System.Threading.Timer? _drivesChanged;

    /// <summary>What is on this PC: the installer's --list-sources, one JSON line; refresh: only the drives changed.</summary>
    private void ListSources(bool refresh)
    {
        var output = new StringWriter();
        lock (ConsoleLock)
        {
            var previous = Console.Out;
            Console.SetOut(output);
            try { InstallerProgram.Main(["--list-sources"]); }
            finally { Console.SetOut(previous); }
        }
        var line = output.ToString().Split('\n').FirstOrDefault(l => l.StartsWith("@@SOURCES "));
        if (line is null) return;
        using var data = JsonDocument.Parse(line["@@SOURCES ".Length..]);
        Send(new { type = "sources", refresh, data = data.RootElement.Clone() });
    }

    private void Browse(string? kind, string target)
    {
        // only disc images: FSX DVD 1, Acceleration, FS2002 CD 1 (5/12: for FS2002 only the image)
        string? path = null;
        using var dialog = new OpenFileDialog
        {
            Title = target == "fs2002" ? "Image of FS2002 CD 1" : target == "iso2" ? "Image of the FSX Acceleration disc" : "Image of FSX DVD 1",
            Filter = "Disc images (*.iso)|*.iso|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) path = dialog.FileName;
        _ = kind;
        Send(new { type = "browsed", target, path });
    }

    private static void SaveTheme(string name)
    {
        var settings = UserSettings.Load();
        settings.Theme = name switch { "fs2002" => "FS2002", "fs2004" => "FS2004", _ => "FSX" };
        try { settings.Save(); } catch (IOException) { }
    }

    private static readonly object ConsoleLock = new();

    /// <summary>The installer's code, here: its console lines go to the page, its questions are answered from the page.</summary>
    private void Install(string[] args)
    {
        if (_installing) return;
        _installing = true;
        var pipe = new AnonymousPipeServerStream(PipeDirection.Out);
        var input = new StreamReader(new AnonymousPipeClientStream(PipeDirection.In, pipe.ClientSafePipeHandle));
        _answers = new StreamWriter(pipe) { AutoFlush = true };
        Task.Run(() =>
        {
            var code = 1;
            lock (ConsoleLock)
            {
                var (output, error, reader) = (Console.Out, Console.Error, Console.In);
                var lines = new LineWriter(Line);
                // the installation also goes to logs\setup-*.log (kept 30 days, without the pilot's name and the user's folder)
                var pilot = Array.IndexOf(args, "--pilot") is var p && p >= 0 && p + 1 < args.Length ? args[p + 1] : null;
                RodMachado.Lessons.LogFiles.AddPrivate(pilot);
                TextWriter screen = lines;
                try
                {
                    RodMachado.Lessons.LogFiles.Cleanup(DateTime.Now);
                    screen = TextWriter.Synchronized(new RodMachado.Lessons.LogFiles.Tee(lines, RodMachado.Lessons.LogFiles.Create("setup")));
                    screen.WriteLine("setup " + string.Join(' ', args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a)));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                Console.SetOut(screen);
                Console.SetError(screen);
                Console.SetIn(input);
                try { code = InstallerProgram.Main([.. args, "--gui"]); }
                catch (Exception e) { Console.WriteLine($"Error: {e.Message}"); if (screen != lines) screen.WriteLine(e.ToString()); }
                finally
                {
                    screen.Flush();
                    if (screen != lines) screen.Dispose();
                    lines.Flush();
                    Console.SetOut(output);
                    Console.SetError(error);
                    Console.SetIn(reader);
                }
            }
            _installing = false;
            Send(new { type = "done", code });
        });
    }

    private void Line(string text)
    {
        // "@@ASK acceleration K:\": the page shows the dialog and answers on the installer's standard input
        if (text.StartsWith("@@ASK acceleration ", StringComparison.Ordinal))
            Send(new { type = "ask", what = "acceleration", drive = text["@@ASK acceleration ".Length..] });
        else
            Send(new { type = "line", text });
    }

    /// <summary>A console writer that hands over every complete line.</summary>
    private sealed class LineWriter(Action<string> line) : TextWriter
    {
        private readonly StringBuilder _current = new();
        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value)
        {
            if (value == '\n') Flush();
            else if (value != '\r') _current.Append(value);
        }

        public override void Flush()
        {
            if (_current.Length == 0) return;
            line(_current.ToString());
            _current.Clear();
        }
    }
}
