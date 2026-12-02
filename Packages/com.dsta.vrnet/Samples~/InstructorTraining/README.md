# Instructor Training sample

This optional sample demonstrates the generic VRNet Training and Recording APIs.

1. Use Unity 6 with UGUI and Input System installed and active. The supplied materials use URP.
2. Open `Scenes/ServerDemoScene` on the instructor device. **Create session** starts the server and recording.
3. Open `Scenes/ClientDemoScene` in another Editor/player instance, enter the instructor IP or use LAN discovery, then connect. Match team IDs in the sample VRNet config.
4. Hold the button, change the toggle or drag the dial. Check the instructor's recent operations and synchronized values.
5. Stop, open **Replay / Recordings**, then Play. Use speed controls, the timeline and Operations timestamp jumps. Delete recordings with the library's confirmation dialog.

The desktop test rig uses WASD/right-drag. For VR, replace it with your XR rig and
call `VRNetSession.SetLocalRig(root, head, left, right)`. The physical control example
uses standard XR controller input; `DemoControlPointer.BeginInteraction`,
`SetNormalizedValue` and `EndInteraction` are also ready to connect to your own
XR interaction framework. Only one rig should register per client.

The imported scripts use `DSTA.VRNet.Samples`; their GUIDs and network-prefab list
are independent of the playground. The sample introduces no Meta SDK dependency,
backend service, tank controls or map assets. Nothing is installed into existing
scenes automatically.

See the package's `Documentation~/InstructorTraining.md` for the API, format,
storage path, reliability behavior and full smoke test. Use your project's flat
Android build configuration for the instructor; headset XR startup should be off
for that build. The standalone VRTrainingSystem playground includes separate
tablet/headset build menus that manage this configuration.
