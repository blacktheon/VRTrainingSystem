# Reusable instructor sample

The user approved implementation of five features on 2026-12-02: tablet instructor UI, stable touch orbit/zoom, session creation and local recording/replay, unified operation history, and a small synchronized-control sample. Work stays in this repository. STBC code, scenes, packages and lockfile must not change.

## Approach

Extend the existing demo and add opt-in generic package components. Retain the existing VRNet connection/avatar API and wire format. Copying STBC wholesale would pull tank/BMS/combat dependencies into the package; changing the existing networking facade would unnecessarily affect consumers. Neither is needed.

Use this requested checkout on develop, with meaningful commits. Do not create another worktree or migrate STBC to the new components. New sample behaviours only run when explicitly installed in the demo scenes. Publish compatible package additions upstream after verification; STBC remains pinned to its existing revision for this task.

## Shared components

- Training controls: validated button, toggle, dial definitions; server-owned values and exclusive grab leases; release on disconnect/timeout; late-join synchronization. No tank roles or fixed project control IDs. Log accepted start/end/activation transitions once; continuous dial values remain state, not notification spam.
- Recording: versioned JSON with header, timestamped frames and operations, final summary and small library metadata. Default 10 Hz poses, independent of render FPS. Capture avatar root/head/hands and registered project state. A bounded background writer, finalization, interrupted-file recovery and protected deletion keep file work off the render loop.
- Replay: offline only, after network shutdown and record finalization. Indexed seeking, persisted index, up to ten seconds of initial background indexing then bounded work while the ready portion plays. Speed 0.25x through 4x, pause, seek, important-operation jumps. Replay applies presentation state; it never sends control requests or reenacts live physics.
- Generic state extension: stable string IDs and JSON state channels supplied by the consuming application. No automatic promise to record arbitrary scene objects or audio/video.

## Sample

Upgrade ServerDemoScene and ClientDemoScene. Preserve Meta rig integration in the playground. Provide an importable, SDK-neutral package sample with a desktop test rig and rig-binding documentation; no Meta package dependency in VRNet.

The instructor can name/create a session, see roster/status, overview/follow players, drag/pinch outside UI, see current operations and control highlights, stop/save, list/delete recordings, and replay with ghost head/hands, speed/timeline and a collapsible operation list. A small panel exposes a momentary button, toggle and dial using SDK-neutral public interaction methods plus EventSystem adapters for the sample. Existing day/night remains available and recorded.

Build tools keep client and tablet settings isolated. Do not add backend uploads, role management, content loading, encounter authoring, map assets or combat in this pass.

## Acceptance

Existing VRNet and demo tests pass. New checks cover rejected/duplicate interactions, disconnect release, simultaneous users and late joins; recording round-trip, interrupted/finalized files, safe deletion, indexing/seek; stable touch input and UI blocking; offline-only replay and restoration to a fresh live session. Validate the real demo scenes and two-client loopback. Build the tablet sample if the Android toolchain is available. Report hardware checks separately from Editor checks.
