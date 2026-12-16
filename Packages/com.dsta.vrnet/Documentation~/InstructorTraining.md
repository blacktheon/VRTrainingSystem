# Instructor Training

Choose the pieces your project needs. Installing VRNet alone does not add a lobby,
start recording, provision a server or upload data. The optional sample shows a
complete instructor and client pair. Standalone projects can call the same APIs
without importing either scene.

## Run the sample

1. Install `https://github.com/blacktheon/VRTrainingSystem.git?path=/Packages/com.dsta.vrnet#develop` in Unity 6. In Package Manager select **VRNet Training Network → Samples → Instructor Training → Import**. Use the Input System and UGUI. The supplied materials use URP.
2. Run the imported **Scenes/ServerDemoScene** in the Editor or a tablet player with headset XR startup disabled. Choose **Create lobby** and enter a title and team ID. Recording stays off while waiting.
3. Run the imported **Scenes/ClientDemoScene** in another instance with the same team ID. Connect by LAN discovery or IP, enter a name, choose a role and confirm readiness. Another client cannot occupy that role. Try disconnecting and joining again.
4. On the instructor, tap the exercise to change it. Press **Start training**. Confirm that recording begins now. Use one finger to orbit and two to zoom. Try the practice button, toggle and dial. Place a **Bookmark** during training.
5. Choose **Stop session → Stop and save**, wait for saving, then **Replay → Play**. Try the timeline, speed menu (0.25× to 4×) and event timestamps. Recorded heads and hands use the participant colors. Stop networking before playback.
6. Under **Saved**, tap a bookmark and edit its note. Open **Feedback**, choose a participant and save an assessment. Hide feedback, return to Live and reopen the recording to check persistence. These tools work without a PC.
7. For automated review, follow the [optional PC setup](../Backend~/README.md). Pair through **Replay → PC archive**.

The playground uses `Assets/Scenes/PortableInstructorDemo.unity` and
`DesktopClientDemo.unity` for this portable pair. Its `ServerDemoScene` and
`ClientDemoScene` demonstrate the existing tablet and Meta rig instead. Use
**VRNet → Build Tablet Server APK** in the playground for the tablet build.
The exported sample has its own namespace, GUIDs and filtered network prefab list.
Use the same network prefabs on both peers. Updating the package does not
refresh files already imported under Assets/Samples. Before reimporting,
back up any customizations and move the previous sample outside Assets.
Keep only one imported copy to avoid duplicate assembly names and asset GUIDs.

The portable client does not require the Meta SDK. Register your XR root, head and
hands with `VRNetSession.SetLocalRig` once per client. In the example XR lobby,
move the right stick to select a letter, press A to add or B to remove it, X to
cycle roles, and click the right stick to confirm or edit. Replace this adapter
with your own keyboard or XR input as needed.

## Reuse the tablet design

The instructor uses a navy header, a room camera, a collapsible drawer and a
bottom action bar. The portable sample renders these with Unity UI and its
bundled icon sheet. All tablet views belong to the sample. Importing or updating
the networking library alone leaves existing project interfaces in place.

| View | Use it for |
| --- | --- |
| **Live** | Open the lobby, select the exercise and wait for each participant to be ready. Tap a name to follow them, or **Overview** to return. Orbit with one finger and pinch or use **+** and **−** to zoom. |
| **Controls** | Inspect the example button, switch and dial. During replay the values come from the recorded state. |
| **Activity** and **Saved** | Inspect recent actions and place a bookmark without stopping training. Tap the pencil to edit its note. |
| **Replay** | After stopping, open a recording and select **Full session** or a time section. Tap a timestamp in **Flags**, **Events** or **Saved**. Filter by participant and choose important or all events. Use the scrubber, ten-second jumps and speed menu. **Live** exits replay. |
| **Feedback** | Pause the replay and select a participant to review evidence, rate the full session and save a private note. **Hide feedback** returns to the replay. |

### Where to customize

1. Select **Instructor training sample** in the imported server scene. Change **Brand** on `DemoInstructorDashboard`. Set roles and exercises on `DemoTrainingSession`. Keep the same protocol and network prefab on both peers.
2. Use `DemoTabletUI` for colors, icons and buttons. `DemoTabletSurface` draws the rounded edges, gradients and shadows. The Lucide attribution accompanies the atlas under `Settings`.
3. Customize the instructor's tools in `DemoInstructorDashboard.Drawer.cs`. `BuildControls` and `RefreshControls` are the example for replacing the control display. Leave input and simulation in the consuming project.
4. The sample splits a recording into up to four equal time sections. Replace the boundary calculation in `DemoInstructorDashboard.Review.cs` with exercise-specific intervals if your recordings contain them. Keep the timeline, events, flags and saved moments on the same boundaries.
5. `DemoInstructorDashboard.Feedback.cs` owns the private assessment page. `DemoInstructorDashboard.Dialogs.cs` owns the local recording library, archive pairing, notes and confirmation dialogs. The portable server's optional `DemoPracticeFloor` adds the visual grid.

### Example screens

These Unity renders use simulated participants and a sample recording. The sample does not install these records on your device.

![Live instructor workspace](Tablet/Live.png)

![Replay with time sections and saved moments](Tablet/Replay.png)

![Individual instructor feedback](Tablet/Feedback.png)

## Add a lobby to an existing project

Add `DSTA.VRNet.Training.TrainingLobby` to the shared, server-spawned
`NetworkObject` prefab on every peer. Keep network component order identical.
Set **Roles**, **Scenarios** and **Minimum Ready** on the sample's
`DemoTrainingSession` or supply your own lists at runtime.

- After the server spawns the object, call `lobby.Open(roles, scenarios, minimumReady)`. Each catalog accepts 1–64 distinct, nonempty labels up to 60 UTF-8 bytes each. Check the Boolean return before showing the waiting screen.
- On a client call `lobby.Submit(displayName, roleIndex, ready)`. Render the replicated roster with `MemberAt`, `RoleAt` and `TryGet`. Check `LastRejection` on the submitting client. The server validates requests against the sender and releases the slot on disconnect.
- On the instructor use `SelectScenario(index)`. `CanStart` requires the configured minimum and readiness from every connected member. Call `StartTraining()` and start recording on the server when `PhaseChanged` reaches `LobbyPhase.Running`. Use `Scenario` as the selected label. The consuming project decides what to load for that selection.
- For your own server RPCs, check `CanParticipate(senderId)` and your project's role policy. The sample shared controls check participation when a lobby is present. Clients connecting mid-session can claim a vacant role before participating. Stop the network session to close the room.

See `DemoTrainingSession`, `DemoLobbyPanel` and `DemoInstructorDashboard` in the sample for a working integration. Existing projects without a lobby retain direct session startup.

## Shared controls

`TrainingControlNetwork` goes on a registered NetworkObject prefab. Configure the
same `TrainingControlDefinition[]` before spawn on every peer, or serialize it in
the prefab. Stable IDs identify controls; values are normalized to 0–1.

- Momentary button: `Begin(id)`, periodic `Renew(id)`, `End(id)`.
- Toggle: `Activate(id)`.
- Dial: `Begin(id)`, `SetValue(id, normalizedValue)`, `Renew(id)` while idle-held, `End(id)`.
- Server instructor: use the corresponding `Instructor*` methods.
- Read `TryGetState`/`CaptureState` or subscribe to `StateChanged` for presentation.
- Subscribe to server-only `OperationAccepted` for accepted actions. State is already updated when the event fires.

Client method success means a request was queued; the server validates it. Two users
cannot author the same held control. Holds expire after two seconds without renewal
and release on disconnect. Interaction tokens reject stale releases/updates. The
sample renews every 0.4 seconds, coalesces dial traffic and flushes the final value.
The project owns role-specific permissions for individual controls.

## Recording another project's state

Implement `IRecordingSource.CaptureFrame()` on a project adapter. Return actors with
stable IDs, names, connection status and absolute world-space root/head/hand poses.
Return `RecordedState` entries with stable IDs and serialized absolute project state.

Call `VRNetRecorder.Begin(header, source)` when the training session starts and
`Finish(reason)` before teardown. `RecordOperation(operation)` writes the accepted
event and an immediate absolute snapshot; a brief press/release is preserved even
between ordinary 10 Hz samples. Do not call it on every held/render frame.
The recorder gives successive snapshots distinct timestamps even when a device
clock returns the same tick. Direct users of `RecordingStore` should also use
distinct timestamps for state transitions that need separate operation jumps.

Only registered state is recorded. This is not video/audio or a complete Unity
physics save. Replaying state must update passive presentation rather than invoking
live button callbacks, RPCs or simulation. Your replay presenter owns reconstructing
your project's state channels and checking project/content versions.

## Local storage and reliability

Default location: `Application.persistentDataPath/VRNetRecordings`. For the reference
tablet app this is normally:

`/storage/emulated/0/Android/data/com.immrsiv.vrnet.server/files/VRNetRecordings`

Completed recordings are ordinary versioned JSON documents containing `Header`,
`Records` and `Summary`. Each record occupies one line for incremental indexing.
Small metadata files let the library list records without reading the timeline.
Partial files are recovered to their complete ordered prefix and marked interrupted.
Capture-source failures also preserve an interrupted prefix without calling the
failed source again. Empty or unrecoverable files remain available for inspection
and deletion, but are not advertised as playable sessions.
Active/saving/replaying files are protected from deletion. IO errors are surfaced to
the instructor; they do not stop networking or cap the rendering frame rate.

The reader indexes in a worker for up to ten seconds initially, then the sample
continues in bounded background slices while the ready portion plays. Seeking is
limited to the indexed portion. A verified on-disk index accelerates later opens.
Frame offsets remain on disk and only neighboring frames are loaded for presentation.
The index fingerprint detects ordinary file changes; it is not an authenticity
signature. Keep the generated JSON line structure when copying recordings:
reformatting the whole document prevents incremental reading.
The first playable frame and scene presentation can take additional time; this is
not a guarantee that every recording opens in exactly ten seconds.

The sample defaults to a one-hour training limit. Set **Maximum Session Seconds**
to zero to disable it. **Storage Limit GB** defaults to zero, disabling automatic
deletion. When enabled the sample applies `RecordingStore.TrimToBudget` after a
session ends. It accounts for completed recording JSON bytes, keeps the newest
recording, skips protected readers and preserves unacknowledged files when the
archive is configured. Indexes and sidecars occupy additional space. Protected
files can keep usage above the requested budget.

## Bookmarks, assessment and PC feedback

Call `recorder.Store.Review(sessionId)` for the local review. Use `Bookmark`,
`EditBookmark`, `RemoveBookmark`, `Assess` and `Dismiss`. Keep actor IDs stable
between snapshots and events to support filtering. A local `.notes.json` sidecar
keeps annotations independent of the immutable timeline. Copy the matching
project assets and presenter when moving recordings between installations.

For an optional archive add `DSTA.VRNet.Archive.VRNetArchive` on the instructor's
recorder object. Use `Configure(setupJson, address, enabled, review, out error)`
after pairing. Both switches default off. Enabling uploads queues all eligible
completed recordings in the store, including historical ones. Call
`StatusFor(info)` for transfer status, `Report(id)` for a cached debrief and
`ReviewRevision` to refresh a view. Use the recording ID and timestamp on each
flag to open the corresponding replay. Instructor decisions stay local.

The PC companion reads VRNet versioned recordings. Existing applications with
custom session formats, exercise logic, archive services or scene bindings keep
those integrations unless they explicitly adapt them. See the
[PC guide](../Backend~/README.md) for the evidence rules, model and test procedure.
