using System.Runtime.InteropServices;

namespace RodMachado.Instructor;

/// <summary>
/// The instructor started by MSFS 2024 (exe.xml, step 2): no console window, its lines in a log file, one instance only.
/// </summary>
internal static class InstructorConsole
{
    /// <summary>
    /// The console lines also go, timestamped and without private data, to logs\instructor-*.log (LogFiles, kept 30 days);
    /// started by MSFS (hidden), the console window is released. Errors nobody caught are written with their stack.
    /// </summary>
    public static void Start(bool hidden)
    {
        try
        {
            var removed = RodMachado.Lessons.LogFiles.Cleanup(DateTime.Now);
            var file = RodMachado.Lessons.LogFiles.Create("instructor");
            var screen = hidden ? TextWriter.Null : Console.Out;
            var tee = TextWriter.Synchronized(new RodMachado.Lessons.LogFiles.Tee(screen, file));
            Console.SetOut(tee);
            Console.SetError(tee);
            Console.WriteLine($"started: {(hidden ? "by MSFS 2024 (hidden)" : "with its window")}, {string.Join(' ', Environment.GetCommandLineArgs().Skip(1))}"
                + (removed > 0 ? $"; {removed} logs older than {RodMachado.Lessons.LogFiles.KeepDays} days removed" : ""));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Console.WriteLine($"[error] not handled: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => { Console.WriteLine($"[error] task: {e.Exception}"); e.SetObserved(); };
        if (hidden && OperatingSystem.IsWindows()) FreeConsole();
    }

    /// <summary>A second instructor (MSFS started one, the user another) leaves at once: null when one is already running.</summary>
    public static Mutex? SingleInstance()
    {
        var mutex = new Mutex(true, @"Local\FsxLearningCenterInstructor", out var created);
        if (created) return mutex;
        mutex.Dispose();
        return null;
    }

    [DllImport("kernel32.dll")]
    private static extern bool FreeConsole();
}
