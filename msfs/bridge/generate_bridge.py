#!/usr/bin/env python3
"""Generates PackageSources/Bridge/RML_Bridge.xml (developer tool, run before fspackagetool).

Inputs (no FSX or Microsoft content):
  clips.txt   one FSX lesson voice clip file name per line; line number = value of L:RML_SAY
  INSTRUMENTS below: highlight parts of the C172 Classic, Baron G58 and 737 MAX 8; index = value of L:RML_FOCUS (keep in sync with
              src/RodMachado.Msfs/BridgeInstruments.cs, a test checks it)
Instance GUIDs are derived from the object ids so regenerating gives a stable file.
"""
import pathlib, uuid

HERE = pathlib.Path(__file__).parent
NS = uuid.UUID("5b1e2f0e-4c1a-4e8e-9a51-6d1d7a0b2c11")
INSTRUMENTS = [
    # C172 Classic (verified 16/11)
    (1, "Airspeed", ["INSTRUMENT_AIRSPEEDINDICATOR_HIGHLIGHT"]),
    (2, "Altimeter", ["INSTRUMENT_ALTIMETER_HIGHLIGHT"]),
    (3, "Attitude", ["INSTRUMENT_ATTITUDEINDICATOR_HIGHLIGHT"]),
    (4, "Vertical_Speed", ["INSTRUMENT_VERTICALSPEED_HIGHLIGHT"]),
    (5, "Heading_Indicator", ["INSTRUMENT_HEADING_HIGHLIGHT"]),
    (6, "Turn_Indicator", ["INSTRUMENT_TURNCOORDINATOR_HIGHLIGHT"]),
    (7, "Tachometer", ["INSTRUMENT_ENGINE_RPM_HIGHLIGHT"]),
    (8, "Flaps", ["HANDLING_LEVER_FLAPS"]),
    (9, "Pitch_Trim", ["HANDLING_WHEEL_ELEVATORTRIM"]),
    (10, "VOR1", ["INSTRUMENT_CDI_KNOB_COURSE"]),
    (11, "DME", ["AS530_FRAME_HIGHLIGHT"]),
    (12, "Clock", ["INSTRUMENT_CLOCK_HIGHLIGHT"]),
    (13, "Fuel", ["INSTRUMENT_FUEL_QUANTITY_HIGHLIGHT"]),
    # Baron G58 (ids of the MSFS behavior templates, verified in flight 4/12): a missing id does nothing
    (21, "G58_Flaps", ["HANDLING_Switch_Flaps", "HANDLING_Switch_Flaps_1", "HANDLING_Lever_Flaps", "HANDLING_Indicator_Flaps"]),
    (22, "G58_Gear_Lights", ["LANDING_GEAR_Light", "LANDING_GEAR_Light_1", "LANDING_GEAR_Light_2", "LANDING_GEAR_Light_3", "LANDING_GEAR_Light_Test"]),
    (23, "G58_Gear_Lever", ["LANDING_GEAR_Lever_Gear"]),
    # Boeing 737 MAX 8: the thrust levers with the template ids (verified 4/12), the rest read in Developer Mode (4/12)
    (31, "B737_Flaps", ["HANDLING_LEVER_FLAPS_1"]),
    (32, "B737_Autobrake", ["PDSTL_CONTROL_KNOB_ANTI_SKID_1"]),
    (33, "B737_Landing_Lights", ["LIGHTING_SWITCH_LANDING_LIGHT_FIXED_L", "LIGHTING_SWITCH_LANDING_LIGHT_FIXED_L_2",
                                 "LIGHTING_SWITCH_LANDING_LIGHT_FIXED_R", "LIGHTING_SWITCH_LANDING_LIGHT_FIXED_R_2"]),
    (34, "B737_Throttles", ["ENGINE_Lever_Throttle", "ENGINE_Lever_Throttle_1", "ENGINE_Lever_Throttle_2"]),
    (35, "B737_Gear_Lever", ["FRNT_LEVER_LANDING_GEAR_1"]),
    (36, "B737_VS_Wheel", ["GLSHD_MCP_KNOB_VERTICAL_SPEED_1"]),
]
def guid(object_id):
    return "{" + str(uuid.uuid5(NS, object_id)).upper() + "}"

def trigger(var, value, action_id):
    tid = f"RML_{var}_{str(value).replace('-', 'M')}"
    refs = "\n".join(f'                <ObjectReference id="{a}" InstanceId="{guid(a)}" />'
                     for a in (action_id if isinstance(action_id, list) else [action_id]))
    return f"""        <SimMission.PropertyTrigger InstanceId="{guid(tid)}" id="{tid}">
            <Descr>L:{var} == {value}</Descr>
            <Activated>True</Activated>
            <OneShot>False</OneShot>
            <ReversePolishCondition>(L:{var}, Number) {value} ==</ReversePolishCondition>
            <Actions>
{refs}
            </Actions>
        </SimMission.PropertyTrigger>"""

def voice_key(clip):
    """locPak key of a voice clip: a1-1.wav -> RML.CLIP.A1_1"""
    return "RML.CLIP." + clip.rsplit(".", 1)[0].upper().replace("-", "_")

def dialog(action_id, descr, text, sound=None, stoppable=False, speaker="NARRATOR", extra=""):
    # Rod's clips: suspendable and skippable. The stop of their trigger queues (L:RML_STOPQ) works only so: tested
    # 22/11 18:49 with True/True (Rod stops at once), 21:51 with CanBeSuspended False and no Skippable (he goes on).
    snd = f"\n            <SoundFileName>{sound}</SoundFileName>" if sound else ""
    skp = "\n            <Skippable>True</Skippable>" if stoppable else ""
    return f"""        <SimMission.DialogAction InstanceId="{guid(action_id)}" id="{action_id}">
            <Descr>{descr}</Descr>
            <Text>{text}</Text>{snd}{skp}
            <Speaker>{speaker}</Speaker>{extra}
            <Priority>NORMAL</Priority>
            <CanBeSuspended>{stoppable}</CanBeSuspended>
        </SimMission.DialogAction>"""


def focus(action_id, descr, part, on):
    return f"""        <SimMission.FocusInstrumentAction InstanceId="{guid(action_id)}" id="{action_id}">
            <Descr>{descr}</Descr>
            <SetHighlight>{on}</SetHighlight>
            <FocusDuration>{"120.000" if on else "0.000"}</FocusDuration>
            <SetCamera>False</SetCamera>
            <InstrumentPartId>{part}</InstrumentPartId>
            <InstrumentHtmlId></InstrumentHtmlId>
        </SimMission.FocusInstrumentAction>"""

clips = [line.strip() for line in (HERE / "clips.txt").read_text().splitlines() if line.strip()]
parts = []
for index, clip in enumerate(clips, start=1):
    aid = "RML_Say_" + clip.rsplit(".", 1)[0].replace("-", "_")
    # MSFS binds the voice of a dialog through localization, as in every Asobo tutorial: the <Text> is a
    # locPak key, the package-root StringsSpeakers.spk gives the key a Speaker and a WaveFolder, and the
    # sound is <WaveFolder>\<language>\<key with '.' -> '_'>.wav. The installer writes the key, the .spk
    # and the converted clip (keep voice_key in sync with ActivityPackageBuilder.VoiceKey).
    key = voice_key(clip)
    parts.append(dialog(aid, f"Rod: {clip}", f"TT:{key}", key.replace(".", "_") + ".wav", stoppable=True))
    parts.append(trigger("RML_SAY", index, aid))
# Rod's name on screen (tested 23/11 23:50, kept as it is): the speaker label is "Narrator" (SPEAKER.NARRATOR) and the
# subtitle "Rod Machado". SpeakerFullName (plain text, TT key, bare key) and CharacterName change nothing; Speaker
# INSTRUCTOR shows "Instructor" but puts a radio filter on the voice; an unknown Speaker plays nothing.

# Stopping Rod (tests of 22/11 in MSFS): a DialogAction cannot be stopped by a dialog over it (an URGENT one suspends
# him and MSFS plays him again from the start), but StopObjectActionQueueAction on the triggers that fired him does:
# the clip stops and the next one plays normally. (SkipAction on the clip works too; the queue stop needs no clip
# number.) The action queue belongs to the trigger, not to the dialog: the stop on the dialog actions did nothing.
#    L:RML_STOPQ 1 = stop the action queues of all the RML_SAY triggers
def stop_queues(action_id, descr, targets):
    refs = "\n".join(f"""                <ObjectReference id="{t}" InstanceId="{guid(t)}" />""" for t in targets)
    return f"""        <SimMission.StopObjectActionQueueAction InstanceId="{guid(action_id)}" id="{action_id}">
            <Descr>{descr}</Descr>
            <ObjectReferenceList>
{refs}
            </ObjectReferenceList>
        </SimMission.StopObjectActionQueueAction>"""

say_triggers = [f"RML_RML_SAY_{index}" for index in range(1, len(clips) + 1)]
parts.append(stop_queues("RML_StopQueues_1", "Stop Rod: the action queues of the RML_SAY triggers", say_triggers))
parts.append(trigger("RML_STOPQ", 1, "RML_StopQueues_1"))

# ---- tests of 22/11 evening, actions from the FSDeveloper wiki "MSFS Mission Script - Actions" and the
# MSFS 2024 propmission.xml / propassistancepresets.xml

# The MSFS assistances are no longer touched by the mod (7/12, step 10bis): the instructions tell the pilot
# which ones to switch off for Rod's lessons.

# The pilot's hardware ignored while Rod holds the throttle (FilterInputKeyAction: DisableInput / EnableInput with an
# InputKey attribute). The names are the ActionName of the MSFS input profiles (Content\Packages\asobo-input-profiles-pc):
# tested 22/11 21:51, the KEY_ throttle axes block the joystick lever while Rod's THROTTLE1_SET (SimConnect) still moves it;
# the event names without KEY_ do nothing; KEY_AXIS_ELEVATOR_SET did not block the yoke (to be understood).
# L:RML_FILTER 1 = throttle (axes and keys) disabled, 3 = elevator test, 9 = everything enabled again.
THROTTLE_INPUTS = ["KEY_" + k for k in ["THROTTLE_AXIS_SET_EX1", "THROTTLE1_AXIS_SET_EX1", "THROTTLE2_AXIS_SET_EX1",
                                        "AXIS_THROTTLE_SET", "AXIS_THROTTLE1_SET", "AXIS_THROTTLE2_SET"]] + \
                  ["KEY_" + k for n in ["", "1", "2"] for k in [f"THROTTLE{n}_CUT", f"THROTTLE{n}_FULL", f"THROTTLE{n}_INCR",
                   f"THROTTLE{n}_DECR", f"THROTTLE{n}_INCR_SMALL", f"THROTTLE{n}_DECR_SMALL", f"THROTTLE{n}_IDLE"]]
FILTER_TESTS = [
    (1, "throttle axes and keys", THROTTLE_INPUTS),
    (3, "elevator axis", ["KEY_AXIS_ELEVATOR_SET", "AXIS_ELEVATOR_SET", "KEY_ELEVATOR_SET", "ELEVATOR_SET"]),
]

def filter_input(action_id, descr, disable=(), enable=()):
    keys = [f"""            <DisableInput InputKey="{k}" />""" for k in disable] + \
           [f"""            <EnableInput InputKey="{k}" />""" for k in enable]
    body = "\n".join(keys)
    return f"""        <SimMission.FilterInputKeyAction InstanceId="{guid(action_id)}" id="{action_id}">
            <Descr>{descr}</Descr>
{body}
        </SimMission.FilterInputKeyAction>"""

for n, descr, keys in FILTER_TESTS:
    parts.append(filter_input(f"RML_Filter_{n}", f"Input filter test {n}: {descr} disabled", disable=keys))
    parts.append(trigger("RML_FILTER", n, f"RML_Filter_{n}"))
parts.append(filter_input("RML_Filter_9", "Input filter: everything enabled again",
                          enable=[k for _, _, keys in FILTER_TESTS for k in keys]))
parts.append(trigger("RML_FILTER", 9, "RML_Filter_9"))

# Fade to black and back around the Restart (FadeToColorAction: ColorRed/Green/Blue/Alpha, FadeToColor, FadeDuration).
# L:RML_FADE 1 = to black, 2 = back.
def fade(action_id, descr, to_color, seconds):
    return f"""        <SimMission.FadeToColorAction InstanceId="{guid(action_id)}" id="{action_id}">
            <Descr>{descr}</Descr>
            <ColorRed>0</ColorRed>
            <ColorGreen>0</ColorGreen>
            <ColorBlue>0</ColorBlue>
            <ColorAlpha>1</ColorAlpha>
            <FadeToColor>{to_color}</FadeToColor>
            <FadeDuration>{seconds}</FadeDuration>
        </SimMission.FadeToColorAction>"""

parts.append(fade("RML_Fade_1", "Restart: fade to black", "True", "0.5"))
parts.append(trigger("RML_FADE", 1, "RML_Fade_1"))
parts.append(fade("RML_Fade_2", "Restart: fade back", "False", "0.8"))
parts.append(trigger("RML_FADE", 2, "RML_Fade_2"))

# ---- toolbar panel (22/11, tested 23:51): the FlowEventAction PANEL_<id>_SHOW / _HIDE opens and closes our panel
# (msfs/panel, PANEL_RODMACHADO_LESSONS). The instructor opens it at the ready-to-fly click, with the simulator
# paused, on Rod's briefing. FlowEventAction has no id attribute: references by InstanceId only. Results of the probe
# that is gone: PAUSE_SIM / UNPAUSE_SIM = "dynamic" pause with no sign on screen (the instructor uses PAUSE_ON);
# PANEL_VFR_MAP_SHOW does nothing; the counters (ExecuteRPNAction on loading triggers, flow events and landing
# triggers) never moved; a Tutorial mission object with an objective did nothing (the FreeFlight mission of Asobo,
# first in [ObjectFile], owns the activity).
def ref(target):
    return f"""<ObjectReference id="{target}" InstanceId="{guid(target)}" />"""

def flow_action(action_id, descr, events):
    evs = "\n".join(f"""                <FlowEvent id="{e}"></FlowEvent>""" for e in events)
    return f"""        <SimMission.FlowEventAction InstanceId="{guid(action_id)}">
            <Descr>{descr}</Descr>
            <SimMission.FlowEvents>
{evs}
            </SimMission.FlowEvents>
        </SimMission.FlowEventAction>"""

# Rod flies with the MSFS AI (AITakeControlsAction): dropped (23/11 23:11). Four rounds (22-23/11): the AI
# takes the yoke and rudder but nothing gives them back from a mission trigger: AIControl False, Default (also written
# exactly as the Asobo missions do, Default alone), SimActionsLimited, assistance DELEGATE_CONTROL off/on;
# AIRestrictions locks everything as well. Asobo takes and releases inside flow states only. Rod flies with the
# autopilot as before. The MSFS toolbar panels forced off (PANEL_*_FORCE_DISABLED) did nothing from a FlowEventAction.

# L:RML_PANEL 1 = open our toolbar panel, 3 = close it
for n, events in [(1, ["PANEL_RODMACHADO_LESSONS_SHOW"]), (3, ["PANEL_RODMACHADO_LESSONS_HIDE"])]:
    parts.append(flow_action(f"RML_Panel_{n}", "Toolbar panel: " + ", ".join(events), events))
    # the FlowEventAction has no id: reference it by InstanceId only
    parts.append(trigger("RML_PANEL", n, f"RML_Panel_{n}").replace(f'<ObjectReference id="RML_Panel_{n}" ', "<ObjectReference "))
# ---- flow probe, round 2 (23/11): loading triggers and flow events, each counted in L:RML_EV_n,
# logged by the instructor's "flowwatch". Round 1 (22/11 23:51) never moved: ExecuteRPNAction NEEDS an
# ObjectReferenceList, the objects the RPN runs on; the player's GUID gives it A:, E:, L:, V:, I:, Z: (Asobo, MSFS
# DevSupport "Bushtrip ExecuteRPNAction", 2023).
PLAYER = "{1CCF6D89-BA36-445f-B5C8-47571ABC0773}"   # the user's aircraft in mission scripts

def rpn(action_id, descr, code):
    code = code.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")
    return f"""        <SimMission.ExecuteRPNAction InstanceId="{guid(action_id)}" id="{action_id}">
            <Descr>{descr}</Descr>
            <RPNCode>{code}</RPNCode>
            <ObjectReferenceList>
                <ObjectReference id="Player" InstanceId="{PLAYER}" />
            </ObjectReferenceList>
        </SimMission.ExecuteRPNAction>"""

def ref(target):
    return f"""<ObjectReference id="{target}" InstanceId="{guid(target)}" />"""

def flow_trigger(trigger_id, descr, event, action):
    return f"""        <SimMission.FlowEventTrigger InstanceId="{guid(trigger_id)}">
            <Descr>{descr}</Descr>
            <Activated>True</Activated>
            <OneShot>False</OneShot>
            <SimMission.FlowEvents>
                <FlowEvent id="{event}"></FlowEvent>
            </SimMission.FlowEvents>
            <Actions>
                {ref(action)}
            </Actions>
        </SimMission.FlowEventTrigger>"""

def flow_action(action_id, descr, events):
    evs = "\n".join(f"""                <FlowEvent id="{e}"></FlowEvent>""" for e in events)
    return f"""        <SimMission.FlowEventAction InstanceId="{guid(action_id)}">
            <Descr>{descr}</Descr>
            <SimMission.FlowEvents>
{evs}
            </SimMission.FlowEvents>
        </SimMission.FlowEventAction>"""

WATCHED_FLOW_EVENTS = ["SHOW_MISSION_STARTUP", "HIDE_MISSION_STARTUP", "END_BRIEFING", "SHOW_LOADING", "HIDE_LOADING",
                       "PAUSE_SIM", "UNPAUSE_SIM", "SHOW_PAUSEMENU", "HIDE_PAUSEMENU", "RESUMEFROMPAUSE", "SHOW_HUD", "HIDE_HUD"]
# L:RML_EV_1 OnSpawnTrigger, 2 OnEndLoadingTrigger full loading, 3 its RestartActions, 4 its FlightFileObjectActions,
# 5 OnLaunchTrigger, 6.. the flow events above (keep in sync with FlowWatch.Names)
def counter(n):
    return rpn(f"RML_Ev_{n}", f"Probe: count event {n}", f"(L:RML_EV_{n}, Number) 1 + (>L:RML_EV_{n}, Number)")

for n in range(1, 6 + len(WATCHED_FLOW_EVENTS)):
    parts.append(counter(n))
parts.append(f"""        <SimMission.OnSpawnTrigger InstanceId="{guid('RML_OnSpawn')}" id="RML_OnSpawn">
            <Descr>Probe: the aircraft spawns (loading)</Descr>
            <Activated>True</Activated>
            <Actions>
                {ref("RML_Ev_1")}
            </Actions>
        </SimMission.OnSpawnTrigger>""")
parts.append(f"""        <SimMission.OnEndLoadingTrigger InstanceId="{guid('RML_OnEndLoading')}" id="RML_OnEndLoading">
            <Descr>Probe: end of the loading (full, restart, flight file)</Descr>
            <Activated>True</Activated>
            <FullLoadingActions>
                {ref("RML_Ev_2")}
            </FullLoadingActions>
            <RestartActions>
                {ref("RML_Ev_3")}
            </RestartActions>
            <FlightFileObjectActions>
                {ref("RML_Ev_4")}
            </FlightFileObjectActions>
        </SimMission.OnEndLoadingTrigger>""")
parts.append(f"""        <SimMission.OnLaunchTrigger InstanceId="{guid('RML_OnLaunch')}" id="RML_OnLaunch">
            <Descr>Probe: launch</Descr>
            <Activated>True</Activated>
            <Actions>
                {ref("RML_Ev_5")}
            </Actions>
        </SimMission.OnLaunchTrigger>""")
for i, event in enumerate(WATCHED_FLOW_EVENTS):
    parts.append(flow_trigger(f"RML_Flow_{event}", f"Probe: flow event {event}", event, f"RML_Ev_{6 + i}"))

# The MSFS landing probes (Area/AirportLandingTrigger, counters L:RML_EV_18..22, 22-23/11) were removed on 3/12: the
# landing evaluation is out of the project (23/11).


# The ready-to-fly click (23/11 02:45, flowwatch C1 on Private 1): at the click MSFS fires END_BRIEFING and UNPAUSE_SIM
# in the same instant (the screen itself is SHOW_MISSION_STARTUP + PAUSE_SIM). The bridge opens our panel there and
# counts the click in L:RML_READY: the instructor pauses the simulator (PAUSE_ON) and shows Rod's briefing.
# (Our own flow state RML_LESSON, tried on Student 1 the same night, broke the start: no ready-to-fly screen, fixed
# external camera; removed.)
parts.append(rpn("RML_Ready_Count", "Ready-to-fly click: counted for the instructor", "(L:RML_READY, Number) 1 + (>L:RML_READY, Number)"))
parts.append(flow_action("RML_Ready_Panel", "Ready-to-fly click: open the Rod Machado panel", ["PANEL_RODMACHADO_LESSONS_SHOW"]))
parts.append(f"""        <SimMission.FlowEventTrigger InstanceId="{guid('RML_ReadyToFly')}">
            <Descr>Ready-to-fly click (END_BRIEFING): the lesson starts paused on Rod's briefing</Descr>
            <Activated>True</Activated>
            <OneShot>False</OneShot>
            <SimMission.FlowEvents>
                <FlowEvent id="END_BRIEFING"></FlowEvent>
            </SimMission.FlowEvents>
            <Actions>
                {ref("RML_Ready_Count")}
                <ObjectReference InstanceId="{guid('RML_Ready_Panel')}" />
            </Actions>
        </SimMission.FlowEventTrigger>""")


# The on-screen text tests (L:RML_TEXT 1..3, 16/11: a locPak key in <Text> shows on screen) and the ExecuteRPNAction
# test (L:RML_RPN, 23/11: works with the player in ObjectReferenceList) were removed on 3/12, their results known.
# Mission result tests (compatibility probe): L:RML_RESULT 1 = goal completed, 2 = goal failed, 3 = end mission
parts.append(f"""        <SimMission.Goal InstanceId="{guid('RML_Goal_Lesson')}" id="RML_Goal_Lesson">
            <Descr>Lesson goal</Descr>
            <Text>Rod Machado lesson</Text>
        </SimMission.Goal>""")
for n, resolution in ((1, "completed"), (2, "failed")):
    aid = f"RML_Result_{resolution}"
    parts.append(f"""        <SimMission.GoalResolutionAction InstanceId="{guid(aid)}" id="{aid}">
            <Descr>Resolve the lesson goal: {resolution}</Descr>
            <GoalResolution>{resolution}</GoalResolution>
            <Goals>
                <ObjectReference id="RML_Goal_Lesson" InstanceId="{guid('RML_Goal_Lesson')}" />
            </Goals>
        </SimMission.GoalResolutionAction>""")
    parts.append(trigger("RML_RESULT", n, aid))
parts.append(f"""        <SimMission.EndMissionAction InstanceId="{guid('RML_Result_End')}" id="RML_Result_End">
            <Descr>End the activity</Descr>
        </SimMission.EndMissionAction>""")
parts.append(trigger("RML_RESULT", 3, "RML_Result_End"))
for n, name, ids in INSTRUMENTS:
    # one action per PartId (the first keeps the C172 action ids of the verified bridge), all fired by the same value
    suffixes = ["" if k == 0 else f"_{k + 1}" for k in range(len(ids))]
    on = [f"RML_Focus_{name}{s}" for s in suffixes]
    off = [f"RML_Unfocus_{name}{s}" for s in suffixes]
    parts.extend(focus(a, f"Highlight {name} ({part})", part, True) for a, part in zip(on, ids))
    parts.append(trigger("RML_FOCUS", n, on if len(on) > 1 else on[0]))
    parts.extend(focus(a, f"Stop highlighting {name} ({part})", part, False) for a, part in zip(off, ids))
    parts.append(trigger("RML_FOCUS", -n, off if len(off) > 1 else off[0]))

table = "\n".join(f"      {n:>2} {name:<19} {', '.join(ids)}" for n, name, ids in INSTRUMENTS)
xml = f"""<?xml version="1.0" encoding="UTF-8"?>
<!--
  GENERATED by generate_bridge.py - do not edit by hand.
  Rod Machado Lessons - mission "bridge", loaded by the lesson activities through [ObjectFile].
  The instructor app (SimConnect) writes L:vars, the PropertyTriggers fire the mission actions that
  SimConnect_ExecuteAction cannot reach. Each value goes back to 0 after a second.
    L:RML_SAY    n = DialogAction with voice clip n of clips.txt ({len(clips)} clips, Rod's FSX recordings)
    L:RML_FOCUS  n = highlight instrument n (up to 120 s), -n = stop highlighting it
    L:RML_RESULT 1 = lesson goal completed, 2 = failed, 3 = EndMissionAction (compatibility probe)
    L:RML_STOPQ  1 = stop Rod (StopObjectActionQueueAction on the RML_SAY triggers)
    L:RML_FILTER 1 = pilot's throttle axes and keys disabled (Rod holds the throttle), 3 = elevator test, 9 = enabled again
    L:RML_FADE   1 = fade to black, 2 = fade back (Restart)
    L:RML_PANEL  1 = open the Rod Machado toolbar panel, 3 = close it
    L:RML_EV_n   probe counters (round 2): loading triggers, flow events (see WATCHED_FLOW_EVENTS)
    L:RML_READY  written by the bridge: +1 at every ready-to-fly click (END_BRIEFING), read by the instructor
{table}
  Contains no FSX or Microsoft content: only file names and ids. The installer copies the clips
  (and writes the texts) from the user's own FSX.
-->
<SimBase.Document Type="MissionFile" version="1,0" id="RML_Bridge">
    <Title>RML_Bridge</Title>
    <Filename>RML_Bridge.xml</Filename>
    <WorldBase.Flight InstanceId="{guid('RML_Bridge')}">
{chr(10).join(parts)}
    </WorldBase.Flight>
</SimBase.Document>
"""
(HERE / "PackageSources" / "Bridge" / "RML_Bridge.xml").write_text(xml, encoding="utf-8")
print(f"RML_Bridge.xml: {len(clips)} clips, {len(INSTRUMENTS)} instruments")
