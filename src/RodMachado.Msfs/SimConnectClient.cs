using System.Runtime.InteropServices;
using System.Text;
using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary>A SimConnect exception reported asynchronously by the simulator.</summary>
/// <param name="Exception">SIMCONNECT_EXCEPTION value.</param>
/// <param name="SendId">Packet id of the call that caused it (see <see cref="SimConnectClient.Call"/>).</param>
/// <param name="Index">Index of the offending parameter, when known.</param>
public sealed record SimConnectExceptionInfo(uint Exception, uint SendId, uint Index)
{
    public const uint IncorrectActionParams = 41;

    // SIMCONNECT_EXCEPTION enum order from SimConnect.h (MSFS 2024 SDK 1.8.2).
    private static readonly string[] Names =
    [
        "NONE",
        "ERROR",
        "SIZE_MISMATCH",
        "UNRECOGNIZED_ID",
        "UNOPENED",
        "VERSION_MISMATCH",
        "TOO_MANY_GROUPS",
        "NAME_UNRECOGNIZED",
        "TOO_MANY_EVENT_NAMES",
        "EVENT_ID_DUPLICATE",
        "TOO_MANY_MAPS",
        "TOO_MANY_OBJECTS",
        "TOO_MANY_REQUESTS",
        "WEATHER_INVALID_PORT",
        "WEATHER_INVALID_METAR",
        "WEATHER_UNABLE_TO_GET_OBSERVATION",
        "WEATHER_UNABLE_TO_CREATE_STATION",
        "WEATHER_UNABLE_TO_REMOVE_STATION",
        "INVALID_DATA_TYPE",
        "INVALID_DATA_SIZE",
        "DATA_ERROR",
        "INVALID_ARRAY",
        "CREATE_OBJECT_FAILED",
        "LOAD_FLIGHTPLAN_FAILED",
        "OPERATION_INVALID_FOR_OBJECT_TYPE",
        "ILLEGAL_OPERATION",
        "ALREADY_SUBSCRIBED",
        "INVALID_ENUM",
        "DEFINITION_ERROR",
        "DUPLICATE_ID",
        "DATUM_ID",
        "OUT_OF_BOUNDS",
        "ALREADY_CREATED",
        "OBJECT_OUTSIDE_REALITY_BUBBLE",
        "OBJECT_CONTAINER",
        "OBJECT_AI",
        "OBJECT_ATC",
        "OBJECT_SCHEDULE",
        "JETWAY_DATA",
        "ACTION_NOT_FOUND",
        "NOT_AN_ACTION",
        "INCORRECT_ACTION_PARAMS",
        "GET_INPUT_EVENT_FAILED",
        "SET_INPUT_EVENT_FAILED",
        "EVENT_NAME_RESERVED",
        "INTERNAL",
        "CAMERA_API",
    ];

    public string Name => Exception < Names.Length ? Names[Exception] : $"#{Exception}";

    public override string ToString() =>
        Index == uint.MaxValue ? $"{Name} (packet {SendId})" : $"{Name} (packet {SendId}, parameter index {Index})";
}

/// <summary>
/// Thin, thread-safe SimConnect client. Polls the dispatch queue on a background
/// thread (no window handle needed) and raises events for the messages we use.
/// </summary>
public sealed class SimConnectClient : IDisposable
{
    private readonly object _gate = new();
    private nint _handle;
    private CancellationTokenSource? _pump;

    public event Action<string, Version>? Opened;
    public event Action? Quit;
    public event Action<SimConnectExceptionInfo>? ExceptionReceived;
    public event Action<string, uint>? ActionCompleted;
    /// <summary>Raised with (requestId, pointer to the first datum). The pointer is valid only during the callback.</summary>
    public event Action<uint, nint>? DataReceived;
    public event Action<uint, uint>? EventReceived;
    /// <summary>Every received message (id, pointer, size), raised before the typed events. The pointer is valid only during the callback.</summary>
    public event Action<uint, nint, uint>? MessageReceived;

    public bool IsConnected => _handle != 0;

    /// <summary>Opens the connection. Returns false if MSFS is not running.</summary>
    public bool TryOpen(string appName)
    {
        lock (_gate)
        {
            if (_handle != 0) return true;
            if (SimConnectNative.SimConnect_Open(out var handle, appName, 0, 0, 0, 0) < 0 || handle == 0)
                return false;
            _handle = handle;
        }

        _pump = new CancellationTokenSource();
        var token = _pump.Token;
        new Thread(() => PumpLoop(token)) { IsBackground = true, Name = "SimConnect pump" }.Start();
        return true;
    }

    /// <summary>Runs a SimConnect call under the client lock and returns the packet id it was sent with.</summary>
    public uint Call(Func<nint, int> call, string what)
    {
        lock (_gate)
        {
            if (_handle == 0) throw new InvalidOperationException("SimConnect is not connected.");
            var hr = call(_handle);
            if (hr < 0) throw new InvalidOperationException($"{what} failed (HRESULT 0x{hr:X8}).");
            SimConnectNative.SimConnect_GetLastSentPacketID(_handle, out var packetId);
            return packetId;
        }
    }

    public uint ExecuteAction(uint requestId, string actionId, byte[] parameters) =>
        Call(h => SimConnectNative.SimConnect_ExecuteAction(h, requestId, actionId, (uint)parameters.Length, parameters),
             $"ExecuteAction({actionId})");

    private void PumpLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            bool gotMessage;
            do
            {
                gotMessage = false;
                lock (_gate)
                {
                    if (_handle == 0) return;
                    if (SimConnectNative.SimConnect_GetNextDispatch(_handle, out var data, out var size) >= 0 && data != 0)
                    {
                        gotMessage = true;
                        MessageReceived?.Invoke((uint)Marshal.ReadInt32(data, 8), data, size);
                        Dispatch(data);
                    }
                }
            } while (gotMessage);

            Thread.Sleep(10);
        }
    }

    // Offsets follow the packed structures in SimConnect.h: every SIMCONNECT_RECV starts with
    // dwSize (0), dwVersion (4), dwID (8).
    private void Dispatch(nint data)
    {
        var id = (SimConnectRecvId)(uint)Marshal.ReadInt32(data, 8);
        switch (id)
        {
            case SimConnectRecvId.Open:
                var name = Marshal.PtrToStringAnsi(data + 12) ?? "";
                var version = new Version(Marshal.ReadInt32(data, 268), Marshal.ReadInt32(data, 272),
                                          Marshal.ReadInt32(data, 276), Marshal.ReadInt32(data, 280));
                Opened?.Invoke(name, version);
                break;
            case SimConnectRecvId.Quit:
                Quit?.Invoke();
                break;
            case SimConnectRecvId.Exception:
                ExceptionReceived?.Invoke(new SimConnectExceptionInfo(
                    (uint)Marshal.ReadInt32(data, 12), (uint)Marshal.ReadInt32(data, 16), (uint)Marshal.ReadInt32(data, 20)));
                break;
            case SimConnectRecvId.Event:
                EventReceived?.Invoke((uint)Marshal.ReadInt32(data, 16), (uint)Marshal.ReadInt32(data, 20));
                break;
            case SimConnectRecvId.SimObjectData:
                DataReceived?.Invoke((uint)Marshal.ReadInt32(data, 12), data + 40);
                break;
            case SimConnectRecvId.ActionCallback:
                var actionId = ReadAnsi(data + 12, 260);
                ActionCompleted?.Invoke(actionId, (uint)Marshal.ReadInt32(data, 12 + 260));
                break;
        }
    }

    private static string ReadAnsi(nint ptr, int maxLength)
    {
        var bytes = new byte[maxLength];
        Marshal.Copy(ptr, bytes, 0, maxLength);
        var end = Array.IndexOf(bytes, (byte)0);
        return Encoding.ASCII.GetString(bytes, 0, end < 0 ? maxLength : end);
    }

    public void Dispose()
    {
        _pump?.Cancel();
        lock (_gate)
        {
            if (_handle != 0) SimConnectNative.SimConnect_Close(_handle);
            _handle = 0;
        }
    }
}
