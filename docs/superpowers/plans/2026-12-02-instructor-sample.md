# Instructor sample implementation plan

> **For agentic workers:** Use the writing-plans and dispatching-parallel-agents workflow. Tasks with separate file ownership can run concurrently; Unity executions and asset mutations are coordinated by the root agent.

**Goal:** Deliver the five approved instructor/sample features in VRTrainingSystem without editing STBC.

**Architecture:** Add opt-in Training and Recording namespaces to com.dsta.vrnet, with a small sample adapter and passive replay view. Preserve Core/Avatar/Discovery APIs. Keep SDK-specific integration in the playground.

**Tech stack:** Unity 6000.3.19f1, NGO 2.4-compatible APIs, UGUI/Input System sample, Unity JsonUtility and managed file IO.

**Spec:** ../specs/2026-12-02-instructor-sample-design.md

## Constraints and review focus

- All mutations in C:/Work/Unity/VRTrainningSystem. Work on the requested existing develop checkout. Do not refresh STBC.
- No new mandatory headset SDK; no startup behavior in existing consumers.
- Preserve existing session APIs/network behavior and legacy demo day/night.
- Capture short actions between 10 Hz frames; never turn repeated held/slider updates into operation spam.
- Cross-user ownership, disconnects, stale requests and invalid values must not alter another user's held control.
- Record finalization must precede replay/deletion. Disk errors must not terminate training.
- Seek backwards restores absolute state without sending RPCs; rapid seeks cannot apply stale async results.
- Replay supports long files without holding every frame in RAM. Damaged/untrusted files and metadata must fail safely.

## Task 1 — shared controls and operations

Files: Packages/com.dsta.vrnet/Runtime/Training/*.cs and Tests/Editor/Training*.cs.

- [x] Define a pure control authority and NGO wrapper with server-owned values, stable IDs, leases and accepted operation events.
- [x] Cover duplicate begin/end, rejected non-owner writes, finite/range validation, disconnect/expiry release and toggle semantics.
- [x] Run focused tests, then use the wrapper in a real two-client loopback.

## Task 2 — recording and indexed replay storage

Files: Packages/com.dsta.vrnet/Runtime/Recording/*.cs and Tests/Editor/Recording*.cs.

Interfaces in DSTA.VRNet.Recording:
- RecordingHeader: SchemaVersion, SessionId, Title, StartedUtc, ProjectId, ContentVersion, SampleRate.
- RecordedPose: Available, Position, Rotation; RecordedActor: Id, Name, Connected, Root, Head, LeftHand, RightHand.
- RecordedState: Id, Json; RecordingFrame: Actors[], States[].
- RecordedOperation: ActorId, ActorName, TargetId, Label, Phase, Detail, Important.
- RecordingInfo exposes header, duration, size, status and protected state.
- RecordingStore(string directory): Begin(header), AppendFrame(time, frame), AppendOperation(time, operation), Finish(time, reason), List(), Delete(id, out error), PathFor(id), WaitForIdle(milliseconds), IsRecording, IsSaving, Error, Dispose().
- RecordingReader.OpenProgressive(path, budgetSeconds, token, progress); Header, Duration, AvailableDuration, Complete, Operations; IndexMore(budgetSeconds, token); Read(time) returns RecordingSample with Before/After frames and their times; Dispose(). Cached indexes must be invalidated against file identity/version.
- VRNetRecorder accepts an IRecordingSource.CaptureFrame() via Begin(header, source), captures 10 Hz, exposes Store/Elapsed/IsRecording/Error, and RecordOperation(operation) captures immediate state too. Finish(reason) and lifecycle handling finalize safely.

- [x] Pin roundtrip, sampling gaps, short actions, partial recovery, deletion protection and corrupt file handling in tests.
- [x] Implement bounded background writing and portable versioned JSON with library metadata.
- [x] Implement indexed/progressive reading, seeking and cache validation with bounded memory.
- [x] Verify focused tests and a representative long recording.

## Task 3 — sample integration, UI, touch and playback

Files: Assets/Scripts/Demo/Training/*.cs, DemoServerUI.cs, DemoSpectatorCamera.cs, DemoLightingController.cs; demo scene/prefab setup tool and tests.

- [x] Add touch noise regression before moving the proven accumulating deadband filter into generic training utilities.
- [x] Bind sample state, capture generic rig poses/control values/day-night; show unified operations with bounded history.
- [x] Build an instructor UI with session title/create/stop, roster, overview/follow, recent operations, records list/delete confirmation.
- [x] Add passive offline replay ghosts, timeline/speed, important-operation list and timestamp jumps; restore live presentation on exit.
- [x] Provide button/toggle/dial physical sample and SDK-neutral methods/EventSystem adapters; ensure lease renewal while held.
- [x] Update real demo assets through an idempotent Editor setup; maintain existing Meta rig and old test coverage.
- [x] Run scene checks, recording/replay integration and two-client networking checks.

## Task 4 — packaging, documentation and delivery

Files: package.json, README/CHANGELOG, Samples~/InstructorTraining, sample build/setup code.

- [x] Export an optional importable sample with remapped GUIDs and no playground/Meta references; generic source remains in package Runtime.
- [x] Document setup, extension hooks, recording limitations, smoke tests and storage paths.
- [x] Run full package/demo tests and review. Build tablet APK when toolchain permits.
- [x] Verify no STBC changes, review diffs, commit meaningful changes and push develop without force.

## Execution notes

- User approved direct implementation of the five-feature recommendation; no additional design approval is needed.
- STBC remains pinned per the latest explicit request; the standing package-refresh workflow is intentionally not applied in this task.

## Verification evidence

- Baseline: `Logs/instructor-baseline.xml`, 43/43 passing before implementation.
- Initial control/recording and UI utility tests were run against stubs and observed failing before implementation.
- Final review regressions: `Logs/instructor-review-red.xml`, 3 existing cases passed and 6 new cases failed as expected (coarse-clock timestamps, capture failure finalization, dual local hands, unsafe duration formatting, dirty scene setup).
- Integrated suite after fixes: `Logs/instructor-final.xml`, **111/111 passed**. Includes actual server/two-client NGO transport, late join, competing controls, disconnect release, recorded head/hand poses, offline replay, malformed recording/presentation cleanup and restarting networking during replay.
- Library validation includes interrupted/invalid files, aliases, protected deletion, progressive indexing, backward seeking and persisted cache reuse. The cache detects ordinary changes; it is not cryptographic authentication.
- Tests and sample setup run in a separate batch Editor on VRTrainingSystem. The open STBC Editor is not modified.
- Export/import checks: `Logs/instructor-import-export.log` and `Logs/instructor-visual-final.log`. Both SDK-neutral imported scenes compile in `VRNet.InstructorSample` and resolve all scripts/avatar bindings; dependency/GUID validation passes.
- Live/replay graphical probe finished with exit code 0. Captures at 1280x800, 1920x1080 and 1024x768 are under `Logs/instructor-*.png`. The probe uses a full camera viewport for its render target; the actual spectator reserves the sidebar viewport. It does not substitute for device touch testing.
- A real short session is available at `Logs/instructor-example-record.json`; it includes the connected trainee, root/head/hand poses, operation snapshots and final summary.
- The temporary imported sample was preserved under `Library/InstructorVerifiedImport-20261202` after verification. Unity's temporary additions to the playground's default network prefab list were restored before building.
- Tablet build: `Logs/instructor-tablet-build.log`, build succeeded and Editor exited 0. `Builds/VRNet-TabletServer.apk` is 222,463,726 bytes; SHA-256 `2F059838F4406D400A231B55F1AB5B3ADE7AF2AA3B27106E616EBED101EF0C09`. Manifest inspection confirms `com.immrsiv.vrnet.server`, ARM64, minimum API 26, GameActivity, and no required headset feature.
- Device touch feel, Quest controller tracking and sustained Android replay performance remain hardware smoke tests; the APK was not installed over the user's STBC application.
- STBC remained clean. Its manifest SHA-256 is `DE26E9A5A27932BA685C63C70B60E67F66BDA76D1D7C52F505D4A12E32D18FBB`; its package lock SHA-256 is `D234DEDA2A8C57922D8FF569F1CCC9D053E2BAD0E37B7ACD9A8F68A5280E743E`. Existing VRNet Core/Avatar/Discovery files are unchanged from the starting revision.
