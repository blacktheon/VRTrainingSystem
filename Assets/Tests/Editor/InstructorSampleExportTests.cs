using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using NUnit.Framework;

public class InstructorSampleExportTests
{
    static object Call(string name, params object[] args)
    {
        var type = Type.GetType("InstructorSampleExport, Assembly-CSharp-Editor");
        Assert.That(type, Is.Not.Null, "The importable instructor sample exporter is missing.");
        var method = type.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null, "Missing export operation: " + name);
        try { return method.Invoke(null, args); }
        catch (TargetInvocationException exception) { throw exception.InnerException ?? exception; }
    }

    [Test]
    public void Remap_ChangesSampleReferencesAndTypeIdentity_LeavesPackageGuidIntact()
    {
        const string source = "11111111111111111111111111111111";
        const string replacement = "22222222222222222222222222222222";
        const string package = "33333333333333333333333333333333";
        var input = "m_Script: {fileID: 11500000, guid: " + source + ", type: 3}\n" +
                    "m_EditorClassIdentifier: Assembly-CSharp::DemoSessionState\n" +
                    "m_TargetAssemblyTypeName: DemoSessionState, Assembly-CSharp\n" +
                    "other: {fileID: 11400000, guid: " + package + ", type: 2}\n";
        var output = (string)Call("RemapSerializedText", input,
            new Dictionary<string, string> { [source] = replacement },
            new HashSet<string> { "DemoSessionState" });
        Assert.That(output, Does.Not.Contain(source));
        Assert.That(output, Does.Contain("guid: " + replacement));
        Assert.That(output, Does.Contain("guid: " + package));
        Assert.That(output, Does.Contain("VRNet.InstructorSample::DSTA.VRNet.Samples.DemoSessionState"));
        Assert.That(output, Does.Contain("DSTA.VRNet.Samples.DemoSessionState, VRNet.InstructorSample"));
    }

    [Test]
    public void NetworkPrefabCopy_ExcludesUnrelatedPlaygroundPrefabs()
    {
        const string avatar = "11111111111111111111111111111111";
        const string unrelated = "22222222222222222222222222222222";
        const string state = "33333333333333333333333333333333";
        var input = "MonoBehaviour:\n  m_Name: DefaultNetworkPrefabs\n  IsDefault: 1\n  List:\n" +
                    Entry(avatar, 10) + Entry(unrelated, 20) + Entry(state, 30);
        var output = (string)Call("FilterNetworkPrefabList", input, new HashSet<string> { avatar, state });
        Assert.That(output, Does.Contain("guid: " + avatar));
        Assert.That(output, Does.Contain("guid: " + state));
        Assert.That(output, Does.Not.Contain(unrelated));
        Assert.That(output, Does.Contain("IsDefault: 0"));
    }

    static string Entry(string guid, int fileId) =>
        "  - Override: 0\n    Prefab: {fileID: " + fileId + ", guid: " + guid + ", type: 3}\n" +
        "    SourcePrefabToOverride: {fileID: 0}\n    SourceHashToOverride: 0\n    OverridingTargetPrefab: {fileID: 0}\n";

    [Test]
    public void ExportIdentity_IsStableAcrossPathSeparators_AndDistinctPerAsset()
    {
        var scene = (string)Call("StableGuid", "Scenes/ServerDemoScene.unity");
        Assert.That(scene, Does.Match("^[a-f0-9]{32}$"));
        Assert.That(Call("StableGuid", "Scenes\\ServerDemoScene.unity"), Is.EqualTo(scene));
        Assert.That(Call("StableGuid", "Scenes/ClientDemoScene.unity"), Is.Not.EqualTo(scene));
    }

    [TestCase("../outside.txt")]
    [TestCase("Scenes/../../outside.txt")]
    [TestCase("C:/outside.txt")]
    [TestCase("/outside.txt")]
    public void ExportPaths_RejectEscapingTheSampleFolder(string path)
    {
        Assert.Throws<InvalidOperationException>(() => Call("ValidateRelativePath", path));
    }

    [Test]
    public void Reexport_RemovesOnlyPreviouslyGeneratedFiles_PreservesDocumentation()
    {
        var folder = Path.Combine(Path.GetTempPath(), "vrnet-export-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "README.md"), "User documentation");
            var first = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["Scripts/Old.cs"] = Encoding.UTF8.GetBytes("old"),
                ["Scripts/Old.cs.meta"] = Encoding.UTF8.GetBytes("old-meta")
            };
            Call("WriteGeneratedFiles", folder, first);
            var second = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["Scripts/New.cs"] = Encoding.UTF8.GetBytes("new")
            };
            Call("WriteGeneratedFiles", folder, second);
            Call("WriteGeneratedFiles", folder, second);
            Assert.That(File.Exists(Path.Combine(folder, "Scripts/Old.cs")), Is.False);
            Assert.That(File.Exists(Path.Combine(folder, "Scripts/Old.cs.meta")), Is.False);
            Assert.That(File.ReadAllText(Path.Combine(folder, "Scripts/New.cs")), Is.EqualTo("new"));
            Assert.That(File.ReadAllText(Path.Combine(folder, "README.md")), Is.EqualTo("User documentation"));
        }
        finally
        {
            // This test created the exact unique temporary directory; never recurse into a caller-supplied path.
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
