# Instructor training tools

These features are opt-in additions to VRNet. Existing projects keep their current
connection/avatar behavior and do not start recording or receive new scene objects.
STBC integration is deliberately unchanged by this release.

## Try the reference project

1. In VRTrainingSystem, use **VRNet → Setup Instructor Training Sample** if regenerating the examples.
2. Open `Assets/Scenes/ServerDemoScene.unity` for the existing environment, or `PortableInstructorDemo.unity` for the simple practice room. Press Play.
3. Select **Create session**, enter a title and the team ID used by clients, then create it. The instructor displays recording time and `10 Hz`.
4. Connect a client from `ClientDemoScene` with the existing Meta rig, or use `DesktopClientDemo` in a second Unity/player instance. Desktop: enter the tablet/server IP; WASD moves and right-drag turns. LAN discovery remains available.
5. Hold/release the practice button, toggle the switch and drag the dial. In VR, hold an index trigger within 25 cm of a control; move a held dial left/right. Other projects can call the interaction adapter's methods from their own XR framework.
6. The instructor sees one start/release per hold, one toggle change, and a brief control highlight. Continuous dial values synchronize without filling the operation history.
7. Stop the session, wait for saving, and choose **Replay / Recordings → Play**. Blue ghosts show recorded heads and hands. Play/pause, choose 0.25x–4x, drag the timeline, or open **Operations** and jump to a timestamp. Replay requires live networking to be stopped.
8. Exit replay and create another session. A new recording and fresh control state are created. Delete an expendable recording through the library confirmation dialog.

Recording frequency is independent of rendering FPS. The tablet build menu remains
**VRNet → Build Tablet Server APK** (`Builds/VRNet-TabletServer.apk`); it uses the
server scene and temporarily disables XR through the existing build scope. Client
builds use the separate client scene/app ID. Hardware touch/Quest tracking still
need device smoke testing after any input or XR changes.

## Import into another project

Install VRNet through Unity Package Manager, then import **Instructor Training**
from Samples. Use Unity 6, UGUI (`com.unity.ugui`) and the Input System
(`com.unity.inputsystem`); enable the Input System in Player Settings. The sample
materials are authored with the reference project's URP. Use your project's
equivalent materials if using another render pipeline.

The imported sample has its own namespace, GUIDs and filtered network prefab list.
It contains a simple environment and desktop rig, with no Meta SDK dependency.
Replace that rig with your own and register root/head/hands through
`VRNetSession.SetLocalRig`. Keep exactly one rig registration active per client.
Use the same sample network prefab/catalog on the server and all clients.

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
Role permissions are intentionally outside this first generic sample.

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

No upload service or backend configuration is included in this release. Keep or
distribute a recording together with the compatible project's assets/presenter.
