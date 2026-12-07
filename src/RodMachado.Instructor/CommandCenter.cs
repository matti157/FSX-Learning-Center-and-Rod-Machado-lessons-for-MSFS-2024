using System.Drawing;
using System.Windows.Forms;
using RodMachado.Lessons;

namespace RodMachado.Instructor;

/// <summary>
/// Desktop command center (phase 2 preview, 18/11): a small always-on-top window with the lesson messages that FSX
/// showed in its text window (normal / warning / error, as the scripts send them), the FSX keys as buttons, pause,
/// restart, end of the lesson and the outcome. It works with MSFS in windowed or borderless mode, or on a second
/// monitor. The same data feeds the toolbar panel through <see cref="PanelServer"/>.
/// </summary>
public static class CommandCenter
{
    private static Form? _form;
    private static RichTextBox? _messages;
    private static Label? _status;
    private static LessonConsole? _console;
    private static readonly ManualResetEventSlim Ready = new();

    /// <summary>Address of the full command center (web page), opened by the "Full view" link.</summary>
    public static string? WebUrl { get; set; }

    /// <summary>Opens the window on its own UI thread (once).</summary>
    public static void Start(LessonConsole console)
    {
        if (_form is not null) return;
        _console = console;
        var thread = new Thread(() =>
        {
            Application.EnableVisualStyles();
            _form = BuildForm();
            _form.Shown += (_, _) => Ready.Set();
            Application.Run(_form);
        }) { IsBackground = true, Name = "CommandCenter" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Ready.Wait(TimeSpan.FromSeconds(5));
        console.MessageAdded += Message;
        console.StatusChanged += StatusChanged;
        console.RunStarted += () =>
        {
            // a new run of the lesson: nothing of the previous one stays on screen (2/12)
            _lastOutcome = null;
            Ui(() => _messages?.Clear());
        };
    }

    private static string? _lastOutcome;

    private static void StatusChanged()
    {
        if (_console is null) return;
        var s = _console.Snapshot();
        var text = s.LessonTitle is null ? "Waiting for a lesson…"
            : $"{s.LessonTitle}{(s.Paused ? "  —  paused" : "")}" +
              $"{(s.AutopilotMode is { Length: > 0 } ap && ap != "off" ? $"  —  AP {ap}" : "")}  —  {s.Difficulty}";
        Ui(() => { if (_status is not null) _status.Text = text; });
        if (s.Outcome is { } o && _lastOutcome != o.Title + o.DurationSeconds)
        {
            _lastOutcome = o.Title + o.DurationSeconds;
            Append($"=== {o.Title} — {o.Detail}", o.Result is "completed" or "passed" or "solo" ? Color.LightGreen : Color.Gold, bold: true);
            foreach (var w in o.Warnings) Append($"   {w.Count} × {w.Text}", Color.Gold, bold: false);
        }
    }

    private static void Message(ConsoleMessage m)
    {
        if (m.Level == LessonConsole.InfoLevel) { Append(m.Text, Color.Silver, bold: false); return; }
        if (m.Level == LessonHints.HintLevel) { Append(m.Text, Color.LightSkyBlue, bold: true); return; }
        var color = m.Level switch { 1 => Color.Gold, >= 2 => Color.OrangeRed, _ => Color.White };
        Append(m.Text, color, bold: m.Level >= 2);
    }

    private static void Append(string text, Color color, bool bold)
    {
        Ui(() =>
        {
            if (_messages is null) return;
            _messages.SelectionStart = _messages.TextLength;
            _messages.SelectionLength = 0;
            _messages.SelectionColor = Color.Gray;
            _messages.SelectionFont = new Font(_messages.Font, FontStyle.Regular);
            _messages.AppendText($"{DateTime.Now:HH:mm:ss}  ");
            _messages.SelectionColor = color;
            _messages.SelectionFont = new Font(_messages.Font, bold ? FontStyle.Bold : FontStyle.Regular);
            _messages.AppendText(text + Environment.NewLine);
            // scrolls to the newest message
            _messages.SelectionStart = _messages.TextLength;
            _messages.ScrollToCaret();
        });
    }

    private static void Ui(Action action)
    {
        var form = _form;
        if (form is null || form.IsDisposed || !form.IsHandleCreated) return;
        try { form.BeginInvoke(action); } catch (InvalidOperationException) { }
    }

    // the icon of the mod in the title bar (the exe's own, ApplicationIcon)
    private static Icon? ExeIcon()
    {
        try { return Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath); }
        catch (Exception) { return null; }
    }

    private static Form BuildForm()
    {
        var back = Color.FromArgb(28, 34, 44);
        var form = new Form
        {
            Text = RodMachado.Lessons.ModInfo.LongName + " - command center",
            Icon = ExeIcon(),
            TopMost = true,
            Width = 660,
            Height = 320,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(40, 40),
            BackColor = back,
            Font = new Font("Segoe UI", 10f),
            ShowInTaskbar = true,
        };
        _status = new Label
        {
            Dock = DockStyle.Top, Height = 26, ForeColor = Color.LightSkyBlue, BackColor = back,
            Text = "Waiting for a lesson…", Padding = new Padding(6, 4, 6, 0),
        };
        _messages = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Color.FromArgb(16, 20, 26),
            ForeColor = Color.White, ScrollBars = RichTextBoxScrollBars.Vertical, DetectUrls = false,
            Font = new Font("Segoe UI", 11f),
        };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, BackColor = back, Padding = new Padding(4) };
        buttons.Controls.Add(CommandButton("Ctrl+[", "key1"));
        buttons.Controls.Add(CommandButton("Ctrl+]", "key2"));
        buttons.Controls.Add(CommandButton("Pause", "pause"));
        buttons.Controls.Add(CommandButton("Resume", "resume"));
        buttons.Controls.Add(CommandButton("Restart", "restart"));
        buttons.Controls.Add(CommandButton("End", "end"));
        var web = new LinkLabel { Text = "Full view", AutoSize = true, LinkColor = Color.LightSkyBlue, Margin = new Padding(10, 8, 0, 0) };
        web.LinkClicked += (_, _) =>
        {
            if (WebUrl is not { } url) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception) { }
        };
        buttons.Controls.Add(web);
        var topMost = new CheckBox { Text = "On top", Checked = true, ForeColor = Color.Silver, AutoSize = true, Margin = new Padding(10, 8, 0, 0) };
        topMost.CheckedChanged += (_, _) => form.TopMost = topMost.Checked;
        buttons.Controls.Add(topMost);
#if DEBUG
        // test aid (26/11), developer builds only, no button: Ctrl+Shift+J jumps to a late point of the lesson, Ctrl+Shift+K
        // and Ctrl+Shift+L to the second and third ones (LessonTestJump)
        form.KeyPreview = true;
        form.KeyDown += (_, e) =>
        {
            if (e.Control && e.Shift && e.KeyCode == Keys.J) { _console?.Enqueue(new ConsoleCommand("jump-test")); e.Handled = true; }
            if (e.Control && e.Shift && e.KeyCode == Keys.K) { _console?.Enqueue(new ConsoleCommand("jump-test-2")); e.Handled = true; }
            if (e.Control && e.Shift && e.KeyCode == Keys.L) { _console?.Enqueue(new ConsoleCommand("jump-test-3")); e.Handled = true; }
        };
#endif
        form.Controls.Add(_messages);
        form.Controls.Add(buttons);
        form.Controls.Add(_status);
        return form;
    }

    private static Button CommandButton(string text, string command)
    {
        var button = new Button
        {
            Text = text, Width = 74, Height = 30, FlatStyle = FlatStyle.Flat, ForeColor = Color.White,
            BackColor = Color.FromArgb(52, 64, 82),
        };
        button.Click += (_, _) => _console?.Enqueue(new ConsoleCommand(command));
        return button;
    }
}
