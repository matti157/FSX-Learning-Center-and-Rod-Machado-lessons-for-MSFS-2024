using System.Runtime.InteropServices;
using System.Text;
using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>
/// Reports the flight file MSFS loads (system state / event "FlightLoaded"): for our activities it is
/// the .FLT inside Missions\matti157\RodMachadoLessons\&lt;lesson id&gt;\.
/// </summary>
public sealed class FlightWatcher : IDisposable
{
    private const uint FlightLoadedEvent = 60;
    private const uint StateRequest = 60;
    private readonly SimConnectClient _client;

    public FlightWatcher(SimConnectClient client)
    {
        _client = client;
        _client.MessageReceived += OnMessage;
        _client.Call(h => SimConnectNative.SimConnect_SubscribeToSystemEvent(h, FlightLoadedEvent, "FlightLoaded"), "Subscribe FlightLoaded");
        _client.Call(h => SimConnectNative.SimConnect_RequestSystemState(h, StateRequest, "FlightLoaded"), "RequestSystemState FlightLoaded");
    }

    /// <summary>Raised on the SimConnect thread with the .FLT path, only for flights loaded from now on.</summary>
    public event Action<string>? FlightLoaded;

    public string? Current { get; private set; }

    private void OnMessage(uint id, nint data, uint size)
    {
        if (id == (uint)SimConnectRecvId.SystemState && (uint)Marshal.ReadInt32(data, 12) == StateRequest)
        {
            // The last flight loaded, even when the user is back in the menu: reported, never started
            // (17/11: back in the menu, "auto" kept starting the previous lesson)
            var last = ReadAnsi(data + 24, 260);
            if (!string.IsNullOrEmpty(last)) Current = last;
            return;
        }
        if (id != (uint)SimConnectRecvId.EventFilename || (uint)Marshal.ReadInt32(data, 16) != FlightLoadedEvent) return;
        var path = ReadAnsi(data + 24, 260);
        if (string.IsNullOrEmpty(path)) return;
        Current = path;
        Interlocked.Increment(ref _loads);
        FlightLoaded?.Invoke(path);
    }

    private int _loads;

    /// <summary>Number of flights loaded since the watcher started: a lesson restarted from the MSFS menu reloads
    /// the same .FLT, and must start the lesson again too.</summary>
    public int LoadCount => Volatile.Read(ref _loads);

    /// <summary>
    /// Loads the current flight again (command center "Restart", FSX Ctrl+;). MSFS reports the activity flight relative
    /// to its package ("missions\matti157\...\Student_Lesson07.FLT"), and SimConnect_FlightLoad wants a file it can
    /// open: <paramref name="resolve"/> turns it into a full path (Community folder). Returns the path loaded, or null.
    /// </summary>
    public string? Reload(Func<string, string?>? resolve = null)
    {
        if (Current is not { } flight) return null;
        var path = (Path.IsPathRooted(flight) ? flight : resolve?.Invoke(flight)) ?? flight;
        _client.Call(h => SimConnectNative.SimConnect_FlightLoad(h, path), "FlightLoad");
        return path;
    }

    /// <summary>The lesson id (e.g. "Private_Lesson01") when the path is one of our activities.</summary>
    public static string? LessonId(string fltPath)
    {
        var parts = fltPath.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
        var i = Array.FindIndex(parts, p => p.Equals("RodMachadoLessons", StringComparison.OrdinalIgnoreCase));
        if (i >= 0 && i + 1 < parts.Length && !parts[i + 1].Equals("Bridge", StringComparison.OrdinalIgnoreCase))
            return Path.GetFileNameWithoutExtension(parts[i + 1]);
        // fallback: a file named like one of our lessons anywhere
        var name = parts.Length > 0 ? Path.GetFileNameWithoutExtension(parts[^1]) : "";
        return name.Contains("_Lesson", StringComparison.OrdinalIgnoreCase) || name.EndsWith("_Checkride", StringComparison.OrdinalIgnoreCase)
               || name.StartsWith("Solo_", StringComparison.OrdinalIgnoreCase)
            ? name : null;
    }

    private static string ReadAnsi(nint ptr, int maxLength)
    {
        var bytes = new byte[maxLength];
        Marshal.Copy(ptr, bytes, 0, maxLength);
        var end = Array.IndexOf(bytes, (byte)0);
        return Encoding.Default.GetString(bytes, 0, end < 0 ? maxLength : end);
    }

    public void Dispose() => _client.MessageReceived -= OnMessage;
}
