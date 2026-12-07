using System.Runtime.InteropServices;

namespace RodMachado.Msfs.Native;

/// <summary>
/// Minimal P/Invoke bindings for the native SimConnect.dll shipped with the MSFS 2024 SDK
/// (SimConnect SDK\lib\SimConnect.dll, x64). The managed Microsoft.FlightSimulator.SimConnect.dll
/// targets .NET Framework 4.6.1 and lacks SimConnect_ExecuteAction, so it is not used.
/// All SimConnect structures are byte-packed (#pragma pack(1)).
/// </summary>
internal static class SimConnectNative
{
    private const string Dll = "SimConnect.dll";

    public const uint Unused = uint.MaxValue;
    public const uint UserAircraft = 0;

    [DllImport(Dll, CharSet = CharSet.Ansi, ExactSpelling = true)]
    public static extern int SimConnect_Open(out nint phSimConnect, string szName, nint hWnd, uint userEventWin32, nint hEventHandle, uint configIndex);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_Close(nint hSimConnect);

    /// <summary>SIMCONNECT_DATA_INITPOSITION (degrees, feet, knots).</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct InitPosition
    {
        public double Latitude, Longitude, Altitude, Pitch, Bank, Heading;
        public uint OnGround, Airspeed;
    }

    [DllImport(Dll, CharSet = CharSet.Ansi, ExactSpelling = true)]
    public static extern int SimConnect_AICreateSimulatedObject(nint hSimConnect, string szContainerTitle, InitPosition initPos, uint requestId);

    /// <summary>MSFS 2024: container title + livery.</summary>
    [DllImport(Dll, CharSet = CharSet.Ansi, ExactSpelling = true)]
    public static extern int SimConnect_AICreateSimulatedObject_EX1(nint hSimConnect, string szContainerTitle, string szLivery, InitPosition initPos, uint requestId);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_AIRemoveObject(nint hSimConnect, uint objectId, uint requestId);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_GetNextDispatch(nint hSimConnect, out nint ppData, out uint pcbData);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_GetLastSentPacketID(nint hSimConnect, out uint pdwError);

    [DllImport(Dll, CharSet = CharSet.Ansi, ExactSpelling = true)]
    public static extern int SimConnect_AddToDataDefinition(nint hSimConnect, uint defineId, string datumName, string? unitsName, SimConnectDataType datumType, float epsilon, uint datumId);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_RequestDataOnSimObject(nint hSimConnect, uint requestId, uint defineId, uint objectId, SimConnectPeriod period, uint flags, uint origin, uint interval, uint limit);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_SetDataOnSimObject(nint hSimConnect, uint defineId, uint objectId, uint flags, uint arrayCount, uint cbUnitSize, byte[] pDataSet);

    [DllImport(Dll, CharSet = CharSet.Ansi, ExactSpelling = true)]
    public static extern int SimConnect_MapClientEventToSimEvent(nint hSimConnect, uint eventId, string eventName);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_TransmitClientEvent(nint hSimConnect, uint objectId, uint eventId, uint dwData, uint groupId, uint flags);

    [DllImport(Dll, CharSet = CharSet.Ansi, ExactSpelling = true)]
    public static extern int SimConnect_SubscribeToSystemEvent(nint hSimConnect, uint eventId, string systemEventName);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_UnsubscribeFromSystemEvent(nint hSimConnect, uint eventId);

    [DllImport(Dll, CharSet = CharSet.Ansi, ExactSpelling = true)]
    public static extern int SimConnect_RequestSystemState(nint hSimConnect, uint requestId, string state);

    [DllImport(Dll, CharSet = CharSet.Ansi, ExactSpelling = true)]
    public static extern int SimConnect_FlightLoad(nint hSimConnect, string szFileName);

    [DllImport(Dll, CharSet = CharSet.Ansi, ExactSpelling = true)]
    public static extern int SimConnect_ExecuteAction(nint hSimConnect, uint cbRequestId, string szActionId, uint cbUnitSize, byte[] pParamValues);

    // --- Facilities (navdata), input mapping and text: used by the compatibility probe ---

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_RequestAllFacilities(nint hSimConnect, uint type, uint requestId);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_EnumerateInputEvents(nint hSimConnect, uint requestId);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_SetInputEvent(nint hSimConnect, ulong hash, uint cbUnitSize, byte[] value);

    /// <summary>MSFS 2024: asks for the current value of an input event; answered by SIMCONNECT_RECV_GET_INPUT_EVENT (35).</summary>
    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_GetInputEvent(nint hSimConnect, uint requestId, ulong hash);

    /// <summary>MSFS 2024: lists the installed SimObjects of a type (2 = aircraft) with their liveries.</summary>
    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_EnumerateSimObjectsAndLiveries(nint hSimConnect, uint requestId, uint type);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_RequestFacilitiesList_EX1(nint hSimConnect, uint type, uint requestId);

    [DllImport(Dll, CharSet = CharSet.Ansi, ExactSpelling = true)]
    public static extern int SimConnect_AddToFacilityDefinition(nint hSimConnect, uint defineId, string fieldName);

    [DllImport(Dll, CharSet = CharSet.Ansi, ExactSpelling = true)]
    public static extern int SimConnect_RequestFacilityData_EX1(nint hSimConnect, uint defineId, uint requestId, string icao, string region, byte type);

    [DllImport(Dll, CharSet = CharSet.Ansi, ExactSpelling = true)]
    public static extern int SimConnect_MapInputEventToClientEvent_EX1(nint hSimConnect, uint groupId, string inputDefinition, uint downEventId, uint downValue, uint upEventId, uint upValue, int maskable);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_SetInputGroupState(nint hSimConnect, uint groupId, uint state);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_SetInputGroupPriority(nint hSimConnect, uint groupId, uint priority);

    [DllImport(Dll, ExactSpelling = true)]
    public static extern int SimConnect_Text(nint hSimConnect, uint type, float timeSeconds, uint eventId, uint cbUnitSize, byte[] pDataSet);

    /// <summary>SIMCONNECT_GROUP_PRIORITY_HIGHEST, used with TransmitClientEvent.</summary>
    public const uint GroupPriorityHighest = 1;

    /// <summary>SIMCONNECT_EVENT_FLAG_GROUPID_IS_PRIORITY.</summary>
    public const uint EventFlagGroupIdIsPriority = 0x10;
}

internal enum SimConnectDataType
{
    Invalid, Int32, Int64, Float32, Float64, String8, String32, String64, String128, String256, String260, StringV,
    InitPosition, MarkerState, Waypoint, LatLonAlt, Xyz,
}

internal enum SimConnectPeriod
{
    Never, Once, VisualFrame, SimFrame, Second,
}

/// <summary>SIMCONNECT_RECV_ID values used by this project (enum order from SimConnect.h, SDK 1.8.2).</summary>
internal enum SimConnectRecvId : uint
{
    Null = 0,
    Exception = 1,
    Open = 2,
    Quit = 3,
    Event = 4,
    EventFilename = 6,
    SimObjectData = 8,
    SystemState = 15,
    FacilityData = 28,
    FacilityDataEnd = 29,
    FacilityMinimalList = 30,
    ActionCallback = 33,
    EnumerateInputEvents = 34,
    GetInputEvent = 35,
    EnumerateSimObjectAndLiveryList = 38,
}
