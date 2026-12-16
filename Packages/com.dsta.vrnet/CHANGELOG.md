# Changelog

## 0.3.1 - 2026-12-16

- Added the instructor tablet workspace to the playground and the optional sample, including Live, Replay and private Feedback tabs, participant focus, a collapsible drawer and the complete room camera viewport.
- Added time sections, transport controls, bookmark and review markers, a practice control display, a recording library and local archive settings in the same style.
- Included the icon atlas with its license, example screenshots and a lobby-to-feedback integration test. This update changes the sample only. The VRNet runtime API and wire format are unchanged.

## 0.3.0 - 2026-12-16

- Added an optional server-owned lobby with name and role validation, readiness, exercise selection, disconnect cleanup and late joining.
- Extended the instructor sample with explicit training start, roster events, time and storage limits, bookmarks, participant filtering, feedback and offline review.
- Added optional local PC archiving with verified resumable transfers, independent copies, evidence extraction and local Ollama suggestions cached on the instructor.
- Added companion tests, multiplayer and recording regression tests, an opt-in Unity-to-PC round trip and setup instructions. Reimport the sample on both peers to use the new network prefab.

## 0.2.0 - 2026-12-02

- Added opt-in server-owned shared button, toggle and dial controls with grab leases, validation, late-join state and accepted operation events.
- Added generic 10 Hz snapshot recording, immediate operation snapshots, local JSON storage, interrupted-record recovery and indexed progressive replay reading.
- Added a passive playback clock and stable touch-orbit filter.
- Added the optional Instructor Training sample: tablet UI, local recording library, replay ghosts, speed/seek controls and operation timestamp jumps.
- Existing Core/Avatar/Discovery APIs and their network behavior are unchanged. Existing projects gain no automatic recording or scene changes.

## 0.1.3 - 2026-11-24

- Unity Package Manager now lists VRNet Training Network under `blacktheon`. The install instructions point to the package on the personal repository's `develop` branch.

## 0.1.2 - 2026-10-22

- Added `DSTA.VRNet.Editor.BuildSettingsFiles.Restore` for atomic restoration of files changed by build callbacks. This avoids Windows error 1224 when an editor or external reader keeps the previous file memory-mapped.
- Updated the tablet demo build scope to use the shared restoration helper, with mapped-file regression coverage.

## 0.1.1 - 2026-10-22

- Raise `VRNetSession.OnClientStartFailed` when a direct connection cannot start,
  including transport startup failures that never produce an NGO disconnect event.
- Keep reconnect backoff running through failed direct-start attempts, and let
  initial-connect adapters handle the same failure without transport-specific code.
- Document the upstream `master` Git URL and the explicit refresh required for
  Unity's commit-locked Git dependencies.
