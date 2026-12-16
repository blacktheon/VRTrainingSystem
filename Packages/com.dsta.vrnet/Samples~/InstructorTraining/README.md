# Instructor Training

Use Unity 6, UGUI and Input System with input enabled. The example materials use URP.

1. Run **Scenes/ServerDemoScene** on the instructor tablet or in the Editor, then press **Create lobby**. Use a flat Android build with XR startup disabled for the instructor.
2. Run **Scenes/ClientDemoScene** in a second player or Editor. Use the same team ID and connect by discovery or IP. Enter a name, choose a free role and confirm. No headset is required for this client.
3. On the instructor, choose the exercise and press **Start training**. The recorder starts now. Try the button, toggle and dial, then add a bookmark.
4. Choose **Stop session → Stop and save**, then **Replay → Play**. Select a time section, scrub, change speed or tap a timestamp. Use **Flags**, **Events** and **Saved** to filter by participant.
5. Open **Feedback** to review evidence and save a private assessment. **Hide feedback** returns to the recording. **Live** exits replay.
6. Optional **PC archive** in the recording library enables upload and local automated review. The companion runs separately. Both settings default off.

On the server's **Instructor training sample** object, set **Brand** on DemoInstructorDashboard.
Use DemoTabletUI for palette and icons. The dashboard partials separate the live
drawer, replay, feedback page and dialogs. The **Controls** view is an example for
displaying your own project's state. The Lucide license is under Settings.

Set roles, exercises, minimum attendance, recording time limit and optional storage
budget on the instructor's DemoTrainingSession component. Both players must use
matching network prefabs. Importing the sample leaves your existing scenes alone.

See [the integration guide](https://github.com/blacktheon/VRTrainingSystem/blob/develop/Packages/com.dsta.vrnet/Documentation~/InstructorTraining.md)
and [PC setup](https://github.com/blacktheon/VRTrainingSystem/blob/develop/Packages/com.dsta.vrnet/Backend~/README.md).
