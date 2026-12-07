using System.Runtime.InteropServices;
using RodMachado.Lessons;
using RodMachado.Msfs.Native;

namespace RodMachado.Msfs;

/// <summary><see cref="ISimulator"/> implemented over SimConnect for MSFS 2024.</summary>
public sealed class MsfsSimulator : ISimulator, IDisposable
{
    private const uint StateDefinition = 1;
    private const uint ThrottleDefinition = 2;
    private const uint TrimDefinition = 3;
    private const uint TrimSetDefinition = 4;
    private const uint StateRequest = 1;
    private const uint TrimRequest = 2;
    private const uint EventElevatorAxis = 3;
    private const uint EventAileronAxis = 4;
    private const uint EventRudderAxis = 5;
    private const uint EventFreezeAltitude = 6;
    private const uint EventFreezeAttitude = 7;
    private const uint EventAutopilotOn = 1;
    private const uint EventAutopilotOff = 2;

    // Order must match the fields read in OnData.
    private static readonly (string Name, string Unit)[] StateVariables =
    [
        ("AIRSPEED INDICATED", "knots"),
        ("PRESSURE ALTITUDE", "feet"),
        ("PLANE ALT ABOVE GROUND", "feet"),
        ("VERTICAL SPEED", "feet per minute"),
        ("PLANE PITCH DEGREES", "degrees"),
        ("PLANE BANK DEGREES", "degrees"),
        ("PLANE HEADING DEGREES MAGNETIC", "degrees"),
        ("GENERAL ENG RPM:1", "rpm"),
        ("GENERAL ENG THROTTLE LEVER POSITION:1", "percent"),
        ("SIM ON GROUND", "bool"),
        ("STALL WARNING", "bool"),
    ];

    private readonly SimConnectClient _client;
    private readonly Timer _throttleTimer;
    private volatile SimState? _state;
    private double? _heldThrottlePercent;
    private volatile ElevatorState? _elevator;
    private readonly Dictionary<string, uint> _lvarDefinitions = new(StringComparer.OrdinalIgnoreCase);
    private uint _nextRequestId = 100;

    public MsfsSimulator(SimConnectClient client, DialogLayout? dialogLayout = null)
    {
        _client = client;
        DialogLayout = dialogLayout ?? DialogLayout.Get("dialog-min");
        _client.DataReceived += OnData;
        _throttleTimer = new Timer(_ => ReapplyThrottle(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Layout used by <see cref="Say"/>; chosen after probing (see the Instructor "say" command).</summary>
    public DialogLayout DialogLayout { get; set; }

    /// <summary>Package that holds the voice clips (used as DialogAction PackageName).</summary>
    public string? SoundPackageName { get; set; }

    /// <summary>Registers data definitions and starts streaming the aircraft state. Call after the connection opens.</summary>
    public void Initialize()
    {
        foreach (var (name, unit) in StateVariables)
            _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(
                h, StateDefinition, name, unit, SimConnectDataType.Float64, 0, SimConnectNative.Unused), $"AddToDataDefinition({name})");

        _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(
            h, ThrottleDefinition, "GENERAL ENG THROTTLE LEVER POSITION:1", "percent", SimConnectDataType.Float64, 0, SimConnectNative.Unused), "AddToDataDefinition(throttle)");

        _client.Call(h => SimConnectNative.SimConnect_MapClientEventToSimEvent(h, EventAutopilotOn, "AUTOPILOT_ON"), "Map AUTOPILOT_ON");
        _client.Call(h => SimConnectNative.SimConnect_MapClientEventToSimEvent(h, EventAutopilotOff, "AUTOPILOT_OFF"), "Map AUTOPILOT_OFF");

        _client.Call(h => SimConnectNative.SimConnect_RequestDataOnSimObject(
            h, StateRequest, StateDefinition, SimConnectNative.UserAircraft, SimConnectPeriod.SimFrame, 0, 0, 0, 0), "RequestDataOnSimObject(state)");

        // Elevator trim and elevator deflection (used by the Instructor "autotrim" command)
        _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(
            h, TrimDefinition, "ELEVATOR TRIM POSITION", "degrees", SimConnectDataType.Float64, 0, SimConnectNative.Unused), "AddToDataDefinition(trim)");
        _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(
            h, TrimDefinition, "ELEVATOR POSITION", "position", SimConnectDataType.Float64, 0, SimConnectNative.Unused), "AddToDataDefinition(elevator)");
        _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(
            h, TrimDefinition, "AUTOPILOT MASTER", "bool", SimConnectDataType.Float64, 0, SimConnectNative.Unused), "AddToDataDefinition(ap master)");
        _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(
            h, TrimDefinition, "AUTOPILOT AVAILABLE", "bool", SimConnectDataType.Float64, 0, SimConnectNative.Unused), "AddToDataDefinition(ap available)");
        _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(
            h, TrimDefinition, "IS ALTITUDE FREEZE ON", "bool", SimConnectDataType.Float64, 0, SimConnectNative.Unused), "AddToDataDefinition(alt freeze)");
        _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(
            h, TrimDefinition, "IS ATTITUDE FREEZE ON", "bool", SimConnectDataType.Float64, 0, SimConnectNative.Unused), "AddToDataDefinition(att freeze)");
        _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(
            h, TrimSetDefinition, "ELEVATOR TRIM POSITION", "degrees", SimConnectDataType.Float64, 0, SimConnectNative.Unused), "AddToDataDefinition(trim set)");
        _client.Call(h => SimConnectNative.SimConnect_MapClientEventToSimEvent(h, EventFreezeAltitude, "FREEZE_ALTITUDE_SET"), "Map FREEZE_ALTITUDE_SET");
        _client.Call(h => SimConnectNative.SimConnect_MapClientEventToSimEvent(h, EventFreezeAttitude, "FREEZE_ATTITUDE_SET"), "Map FREEZE_ATTITUDE_SET");
        _client.Call(h => SimConnectNative.SimConnect_MapClientEventToSimEvent(h, EventElevatorAxis, "AXIS_ELEVATOR_SET"), "Map AXIS_ELEVATOR_SET");
        _client.Call(h => SimConnectNative.SimConnect_MapClientEventToSimEvent(h, EventAileronAxis, "AXIS_AILERONS_SET"), "Map AXIS_AILERONS_SET");
        _client.Call(h => SimConnectNative.SimConnect_MapClientEventToSimEvent(h, EventRudderAxis, "AXIS_RUDDER_SET"), "Map AXIS_RUDDER_SET");
        _client.Call(h => SimConnectNative.SimConnect_RequestDataOnSimObject(
            h, TrimRequest, TrimDefinition, SimConnectNative.UserAircraft, SimConnectPeriod.SimFrame, 0, 0, 0, 0), "RequestDataOnSimObject(trim)");
    }

    public SimState ReadState() => _state ?? throw new InvalidOperationException("No aircraft state received yet.");

    /// <summary>True once the first state packet has arrived.</summary>
    public bool HasState => _state is not null;

    /// <summary>
    /// Rod speaks through the mission bridge: L:RML_SAY = clip index (DialogAction with his FSX recording).
    /// The on-screen text is not handled here yet.
    /// </summary>
    public void Say(string text, string? soundFile)
    {
        if (soundFile is not null && !TrySayClip(soundFile))
            Console.Error.WriteLine($"[say] clip '{soundFile}' is not in the bridge");
    }

    public bool TrySayClip(string clip)
    {
        if (BridgeClips.Find(clip) is not { } index) return false;
        PulseLVar("RML_SAY", index);
        return true;
    }

    /// <summary>
    /// Stops the clip Rod is saying: the bridge stops the action queues of the RML_SAY triggers (L:RML_STOPQ 1,
    /// StopObjectActionQueueAction). MSFS has no action that stops a dialog; tested 22/11: the clip stops at once and the
    /// next one plays normally. The next clip must wait for the L:var to go back to 0 (about a second).
    /// </summary>
    public void StopRod() => PulseLVar("RML_STOPQ", 1);

    /// <summary>Writes the value, then 0 after a second, so the same bridge trigger can fire again.</summary>
    public void PulseLVar(string name, double value)
    {
        SetLVar(name, value);
        _ = Task.Delay(1000).ContinueWith(_ => SetLVar(name, 0));
    }

    /// <summary>Sends an instructor dialog with an explicit layout. Returns the packet id (to match exceptions).</summary>
    public uint SayWith(DialogLayout layout, string text, string? soundFile, string? packageName) =>
        _client.ExecuteAction(_nextRequestId++, layout.ActionId, layout.Build(text, soundFile, packageName));

    /// <summary>
    /// Highlights an instrument through the mission bridge: L:RML_FOCUS = n starts it, -n stops it
    /// (see <see cref="BridgeInstruments"/>). Each value goes back to 0 after a second so the same
    /// trigger can fire again. <paramref name="instrumentId"/> is the FSX gauge name or the bridge index.
    /// </summary>
    public void HighlightInstrument(string instrumentId, TimeSpan duration)
    {
        if (!TryHighlight(instrumentId, duration))
            Console.Error.WriteLine($"[highlight] no bridge instrument for '{instrumentId}'");
    }

    public bool TryHighlight(string instrumentId, TimeSpan duration, string? profileId = null)
    {
        var instrument = BridgeInstruments.Find(instrumentId, profileId);
        if (instrument is null) return false;
        _ = Task.Run(async () =>
        {
            SetLVar("RML_FOCUS", instrument.Index);
            await Task.Delay(1000);
            SetLVar("RML_FOCUS", 0);
            await Task.Delay(duration > TimeSpan.FromSeconds(1) ? duration - TimeSpan.FromSeconds(1) : TimeSpan.Zero);
            SetLVar("RML_FOCUS", -instrument.Index);
            await Task.Delay(1000);
            SetLVar("RML_FOCUS", 0);
        });
        return true;
    }

    /// <summary>Starts (or stops) highlighting an instrument until told otherwise (FSX GaugeDisplay "Hilight"/"Normal").</summary>
    /// <param name="profileId">The lesson aircraft (AircraftProfile.Id): the gauge names of the FSX scripts are looked up in its map.</param>
    public bool SetHighlight(string instrumentId, bool on, string? profileId = null)
    {
        var instrument = BridgeInstruments.Find(instrumentId, profileId);
        if (instrument is null) return false;
        _ = Task.Run(async () =>
        {
            // one value at a time: the bridge reacts to each value, then L:RML_FOCUS goes back to 0
            await _focusGate.WaitAsync();
            try
            {
                SetLVar("RML_FOCUS", on ? instrument.Index : -instrument.Index);
                await Task.Delay(1000);
                SetLVar("RML_FOCUS", 0);
                await Task.Delay(200);
            }
            finally { _focusGate.Release(); }
        });
        return true;
    }

    private readonly SemaphoreSlim _focusGate = new(1, 1);

    /// <summary>FocusInstrumentAction with the parameter order of the SDK example. Returns the packet id.</summary>
    public uint HighlightWith(string instrumentPartId, TimeSpan duration, string htmlId = "") =>
        _client.ExecuteAction(_nextRequestId++, "FocusInstrumentAction", new ActionParams()
            .Bool(true).Float((float)duration.TotalSeconds).Bool(false).String(instrumentPartId).String(htmlId).ToArray());

    /// <summary>Latest elevator trim (degrees, nose-up positive) and elevator deflection (-1..1).</summary>
    public ElevatorState? Elevator => _elevator;

    public void SetElevatorTrim(double degrees)
    {
        var bytes = BitConverter.GetBytes(degrees);
        _client.Call(h => SimConnectNative.SimConnect_SetDataOnSimObject(
            h, TrimSetDefinition, SimConnectNative.UserAircraft, 0, 0, (uint)bytes.Length, bytes), "Set elevator trim");
    }

    /// <summary>Sends the elevator axis at its centre, as a joystick left in its neutral position would.</summary>
    public void CenterElevator() => SendAxis(EventElevatorAxis, 0, "elevator");

    /// <summary>Aileron axis -16383..+16383; positive values roll the C172 to the LEFT (measured with autotrim).</summary>
    public void SetAileronAxis(int value) => SendAxis(EventAileronAxis, value, "ailerons");

    public void CenterRudder() => SendAxis(EventRudderAxis, 0, "rudder");

    /// <summary>Writes a local variable (L:name, number): this is how the app drives the mission bridge triggers.</summary>
    public void SetLVar(string name, double value)
    {
        uint definition;
        lock (_lvarDefinitions)
        {
            if (!_lvarDefinitions.TryGetValue(name, out definition))
            {
                definition = 100 + (uint)_lvarDefinitions.Count;
                var id = definition;
                _client.Call(h => SimConnectNative.SimConnect_AddToDataDefinition(
                    h, id, $"L:{name}", "number", SimConnectDataType.Float64, 0, SimConnectNative.Unused), $"AddToDataDefinition(L:{name})");
                _lvarDefinitions[name] = definition;
            }
        }
        var bytes = BitConverter.GetBytes(value);
        _client.Call(h => SimConnectNative.SimConnect_SetDataOnSimObject(
            h, definition, SimConnectNative.UserAircraft, 0, 0, (uint)bytes.Length, bytes), $"Set L:{name}");
    }

    /// <summary>Freezes (or releases) altitude and attitude: the aircraft keeps moving forward but cannot pitch, roll or sink.</summary>
    public void SetFreeze(bool frozen)
    {
        SendAxis(EventFreezeAltitude, frozen ? 1 : 0, "freeze altitude");
        SendAxis(EventFreezeAttitude, frozen ? 1 : 0, "freeze attitude");
    }

    private void SendAxis(uint eventId, int value, string what) =>
        _client.Call(h => SimConnectNative.SimConnect_TransmitClientEvent(
            h, SimConnectNative.UserAircraft, eventId, unchecked((uint)Math.Clamp(value, -16383, 16383)),
            SimConnectNative.GroupPriorityHighest, SimConnectNative.EventFlagGroupIdIsPriority), $"Transmit {what} axis");

    public void SetAutopilotMaster(bool engaged) =>
        _client.Call(h => SimConnectNative.SimConnect_TransmitClientEvent(
            h, SimConnectNative.UserAircraft, engaged ? EventAutopilotOn : EventAutopilotOff, 0,
            SimConnectNative.GroupPriorityHighest, SimConnectNative.EventFlagGroupIdIsPriority), "Transmit autopilot");

    public void HoldThrottle(double? leverPosition)
    {
        _heldThrottlePercent = leverPosition * 100;
        if (_heldThrottlePercent is null)
            _throttleTimer.Change(Timeout.Infinite, Timeout.Infinite);
        else
            _throttleTimer.Change(0, 100); // re-apply 10 times per second, like FSX fnThrottle_Manage
    }

    private void ReapplyThrottle()
    {
        if (_heldThrottlePercent is not { } percent || !_client.IsConnected) return;
        var bytes = BitConverter.GetBytes(percent);
        _client.Call(h => SimConnectNative.SimConnect_SetDataOnSimObject(
            h, ThrottleDefinition, SimConnectNative.UserAircraft, 0, 0, (uint)bytes.Length, bytes), "Set throttle");
    }

    private void OnData(uint requestId, nint data)
    {
        if (requestId == TrimRequest)
        {
            var extra = new double[6];
            Marshal.Copy(data, extra, 0, extra.Length);
            _elevator = new ElevatorState(extra[0], extra[1], extra[2] != 0, extra[3] != 0, extra[4] != 0 || extra[5] != 0);
            return;
        }
        if (requestId != StateRequest) return;
        var values = new double[StateVariables.Length];
        Marshal.Copy(data, values, 0, values.Length);
        _state = new SimState(
            IndicatedAirspeedKnots: values[0],
            PressureAltitudeFeet: values[1],
            AltitudeAglFeet: values[2],
            VerticalSpeedFpm: values[3],
            PitchDegrees: -values[4],   // MSFS reports nose-down as positive; lessons use nose-up positive
            BankDegrees: -values[5],    // MSFS reports left bank as positive (verified in flight); FSX lessons use left = negative
            HeadingMagneticDegrees: values[6],
            EngineRpm: values[7],
            ThrottlePercent: values[8],
            OnGround: values[9] != 0,
            StallWarning: values[10] != 0);
    }

    public sealed record ElevatorState(double TrimDegrees, double Position, bool AutopilotMaster, bool AutopilotAvailable, bool Frozen);

    public void Dispose()
    {
        _throttleTimer.Dispose();
        _client.DataReceived -= OnData;
    }
}
