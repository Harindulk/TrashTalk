using System.IO;
using UnityEditor;
using UnityEngine;

// Web builds into ../Builds. Size/compression settings live in Project Settings.
// itch: Default template -> Builds/WebGL. Playgama: TrashTalk-Playgama template (Bridge) -> Builds/Playgama + Builds/TrashTalk-playgama.zip.
public static class BuildWebGL
{
    static string[] Scenes => System.Array.ConvertAll(EditorBuildSettings.scenes, s => s.path);

    [MenuItem("Trash Talk/Build WebGL (itch)")]
    public static void Build() => Web("../Builds/WebGL", "APPLICATION:Default");

    [MenuItem("Trash Talk/Build Playgama")]
    public static void BuildPlaygama()
    {
        if (!Web("../Builds/Playgama", "PROJECT:TrashTalk-Playgama")) return;
        string zip = Path.GetFullPath("../Builds/TrashTalk-playgama.zip");
        File.Delete(zip);
        System.IO.Compression.ZipFile.CreateFromDirectory(Path.GetFullPath("../Builds/Playgama"), zip); // index.html at the root
        Debug.Log("Playgama zip: " + zip + " " + new FileInfo(zip).Length / 1024 + " KB");
    }

    // Headless player sim (PlayerSim.cs): run the app with -batchmode -nographics -sim <players> <seed>.
    [MenuItem("Trash Talk/Build Sim (macOS)")]
    public static void BuildSimMac() => BuildPipeline.BuildPlayer(Scenes, "../Builds/SimMac/TrashTalk.app", BuildTarget.StandaloneOSX, BuildOptions.None);

    static bool Web(string path, string template)
    {
        string old = PlayerSettings.WebGL.template;
        PlayerSettings.WebGL.template = template;
        PlayerSettings.WebGL.nameFilesAsHashes = true; // new file names per build, so browsers and Unity's cache never serve an old version
        UnityEditor.WebGL.UserBuildSettings.codeOptimization = UnityEditor.WebGL.WasmCodeOptimization.DiskSizeLTO; // per-machine setting (Library/), so set it on every build
        var report = BuildPipeline.BuildPlayer(Scenes, path, BuildTarget.WebGL, BuildOptions.None);
        PlayerSettings.WebGL.template = old;
        AssetDatabase.SaveAssets(); // or the Playgama template stays on disk and the itch build picks it up
        Debug.Log("WebGL build " + path + ": " + report.summary.result + " " + report.summary.totalSize / (1024 * 1024) + " MB");
        return report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded;
    }
}
