# Instructor Training

Use Unity 6, UGUI and Input System with input enabled. The example materials use URP.

1. Run **Scenes/ServerDemoScene** on the instructor tablet or in the Editor, then press **Create lobby**. Use a flat Android build with XR startup disabled for the instructor.
2. Run **Scenes/ClientDemoScene** in a second player or Editor. Use the same team ID and connect by discovery or IP. Enter a name, choose a free role and confirm. No headset is required for this client.
3. On the instructor, choose the exercise and press **Start training**. The recorder starts now. Try the button, toggle and dial, then add a bookmark.
4. Choose **Stop & save → Replay / Recordings → Play**. Scrub, change speed or tap an operation. In **Review**, choose a participant to see their bookmarks, flags and feedback.
5. Optional **PC archive** in the recording library enables upload and local automated review. The companion runs separately. Both settings default off.

Set roles, exercises, minimum attendance, recording time limit and optional storage
budget on the instructor's DemoTrainingSession component. Both players must use
matching network prefabs. Importing the sample leaves your existing scenes alone.

See [the integration guide](https://github.com/blacktheon/VRTrainingSystem/blob/develop/Packages/com.dsta.vrnet/Documentation~/InstructorTraining.md)
and [PC setup](https://github.com/blacktheon/VRTrainingSystem/blob/develop/Packages/com.dsta.vrnet/Backend~/README.md).
