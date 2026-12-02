using System;
using System.Linq;
using System.Reflection;
using DSTA.VRNet.Recording;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public class DemoTrainingSafetyTests
{
    [Test]
    public void RecordedTimesOutsideTimeSpanRangeRemainDisplayable()
    {
        var replay=Type.GetType("DemoReplay, Assembly-CSharp");
        Assert.DoesNotThrow(()=>replay.GetMethod("FormatTime").Invoke(null,new object[]{double.MaxValue}));
        var session=Type.GetType("DemoTrainingSession, Assembly-CSharp");
        Assert.DoesNotThrow(()=>session.GetMethod("FormatOperation").Invoke(null,new object[]{new RecordedOperation{Time=double.MaxValue}}));
    }

    [Test]
    public void SetupRefusesDirtyScenesBeforeMutatingSampleAssets()
    {
        var original=EditorSceneManager.GetSceneManagerSetup();
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var unsaved=new GameObject("Designer unsaved work");EditorSceneManager.MarkSceneDirty(scene);
        try
        {
            var setup=Type.GetType("InstructorSampleSetup, Assembly-CSharp-Editor");
            var error=Assert.Throws<TargetInvocationException>(()=>setup.GetMethod("Setup").Invoke(null,null));
            Assert.That(error.InnerException,Is.TypeOf<InvalidOperationException>());
            Assert.That(unsaved!=null&&scene.isLoaded,Is.True,"The designer's original scene must remain open and intact.");
        }
        finally
        {
            if(original.Length>0&&original.All(x=>!string.IsNullOrEmpty(x.path)))EditorSceneManager.RestoreSceneManagerSetup(original);
            else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        }
    }
}
