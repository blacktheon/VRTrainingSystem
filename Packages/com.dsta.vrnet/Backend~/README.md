# Optional local PC archive and automated review

Use this companion with the VRNet recorder and instructor sample. Both archive
uploads and automated review start off. A tablet can run, record, replay,
bookmark and assess sessions without a PC.

## Start a private archive

Keep the full package directory together. The .NET projects link the Unity
runtime's protocol types. The tilde keeps the PC source out of Unity compilation.
From the package directory, with the .NET 10 SDK installed, run

```powershell
dotnet run --project Backend~/VRNet.Archive -c Release
```

Leave this process running while tablets connect. To start without a model, add
`-- --evidence-only`. For automated suggestions, run Ollama on this PC with
`qwen2.5:7b-instruct` installed, or pass `-- --model <installed-model>` to select a
local model that supports structured output. The worker calls
`http://127.0.0.1:11434/api/generate`. No cloud key or external model URL is needed.

- The browser library is local to the PC at [127.0.0.1:5188](http://127.0.0.1:5188/). Use it to list, download and delete archived recordings.
- The tablet API uses HTTPS on TCP 5543 and discovery uses UDP 5544. Permit these only on the intended private network. The browser port stays on loopback.
- Options include `--root <private directory>`, `--https-port`, `--browser-port`, `--discovery-port` (zero disables the responder), `--loopback` for Editor tests and `--provision-only` to generate pairing material then exit.
- The default root is the current user's local application data folder under `VRNetArchive`. Keep that folder private, outside version control. It contains recordings, credentials and the certificate. Separate projects should use separate roots and ports. Keep the same identity across restarts.

## Pair an instructor

1. On the PC download [vrnet-tablet.json](http://127.0.0.1:5188/admin/tablet-config). Alternatively use `Config/tablet.json` under the archive root and rename the copy to `vrnet-tablet.json`. It contains the server ID, certificate fingerprint and a shared upload credential. Transfer it only to trusted instructor devices.
2. In the instructor sample choose **Replay / Recordings → PC archive**. Copy the file to the exact path displayed there, `Application.persistentDataPath/vrnet-tablet.json`. For example, from PowerShell with one authorized tablet and the actual app ID substituted, use `adb push ./vrnet-tablet.json /sdcard/Android/data/<app-id>/files/vrnet-tablet.json`.
3. Check the address. On a PC with multiple interfaces, enter the reachable address such as `https://192.168.1.20:5543`. Enable uploads and optionally local review. Select **Import and save**. Settings persist locally. Remove the transfer copy when done. Never include it in a scene, APK, StreamingAssets or source control.
4. Save a short sample session with two toggle operations within three seconds. Wait for the recording to show **Uploaded** in the library. Reopen the library to refresh status. In replay choose **Review** and tap a flag time to check the event. With Ollama running, look for **AI review complete** and the model name. Disconnect the PC and reopen the replay to check the cached result.

Uploads cover **all completed, unacknowledged sessions** in the configured store,
including earlier ones. These files include participant names, poses and recorded
project state. Live, saving, invalid and interrupted recordings are excluded.
Transfers use gzip and resumable verified chunks. After server verification a
receipt prevents normal re-upload even if the PC recording is later deleted.
Local deletion removes the tablet recording and local review files independently.
Enable local review only when the PC may analyze the uploaded data. Turning off
uploads also stops requests for further reports.

## What the feedback means

The instructor requests the report using a recording ID and the original SHA-256.
The worker validates the source and reads the operation timeline. The tablet
polls for matching results and caches them separately. Instructor notes, ratings
and dismissals stay on that device. A stale or unrelated report is rejected.

- Use stable `ActorId` and `TargetId` values on accepted operations. Repeated or shared actions on a control within three seconds create discussion markers. Session actions, releases and unimportant control events are skipped.
- A `roster` target with `Disconnected` followed by `Joined` from the same actor after at least two seconds marks a gap.
- Repeated markers for one actor and category are limited to one per 20 seconds. A bounded sample retains timestamps across longer recordings.
- The local model receives generated facts and a fixed choice of questions. Raw poses, names, notes and arbitrary application text do not enter the prompt. Suggestions invite discussion. The instructor sets the final assessment.
- Evidence is saved before inference. If the model is unavailable the tablet can show evidence and retry later. A session with no matching events needs no model call. For domain-specific rules extend `VRNet.Archive/DebriefAnalysis.cs` and add representative test recordings.

## Verify a change

Run `dotnet run --project Backend~/Tests -c Release` for local fixtures. For
the Unity round-trip test use a disposable archive root and `--loopback`, set
`VRNET_TEST_SETUP` to that root's `Config/tablet.json` before starting Unity,
and run `ArchiveRoundTripTests` with the local model available. The test creates
synthetic archive data. Never point it at an operational archive.
