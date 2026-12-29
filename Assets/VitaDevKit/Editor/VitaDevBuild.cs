using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// PS Vita Development (profiling) build that runs on a retail (HENkaku / taiHEN) console, for any Unity 2018.2.19f1
// project. Builds the enabled scenes of Build Settings into Builds/PSVita_dev (a release build elsewhere is never
// replaced), then:
//   * patches the devkit-only calls out of Unity's Development player (VitaDevPlayerPatch), without which it crashes
//     right after launch on a retail console;
//   * makes the player connect to this PC's editor at startup (Media/boot.config player-connection-mode=Connect), so
//     Unity's Profiler window gets it: the editor cannot reach a listening player on a retail Vita. Untick
//     Tools > PS Vita > Profiler connects to this editor to keep it listening. With Connect and no editor listening,
//     the player retries every 4 s and blocks its main thread; with the Profiler window open the whole run is
//     profiled (much slower), so compare frame rates only between runs made the same way.
// Pack Builds/PSVita_dev into a .vpk the way you pack release builds. The PS Vita build type in Build Settings must
// make a folder (<name>.self + Media), not a .vpk: the player is patched before packing.
//
// Batch mode: Unity.exe -batchmode -quit -projectPath <project> -buildTarget PSP2
//             -executeMethod VitaDevBuild.BuildDevelopment -logFile <log> [-vitalisten]
public static class VitaDevBuild
{
	public const string OutputPath = "Builds/PSVita_dev";

	private const string ConnectPref = "VitaDevKit.ConnectToEditor";
	private const string ConnectMenu = "Tools/PS Vita/Profiler connects to this editor";

	[MenuItem("Tools/PS Vita/Build Development (retail, profiling)", false, 1)]
	public static void BuildDevelopment()
	{
		BuildResult result = Build(OutputPath);
		if (Application.isBatchMode)
		{
			EditorApplication.Exit(result == BuildResult.Succeeded ? 0 : 1);
		}
		else if (result == BuildResult.Succeeded)
		{
			EditorUtility.RevealInFinder(Path.Combine(OutputPath, "Media"));
		}
	}

	public const string ReleaseOutputPath = "Builds/PSVita_release";

	// The player people actually play: no profiler, no engine checks. Nothing in it needs patching for retail.
	[MenuItem("Tools/PS Vita/Build Release (retail)", false, 1)]
	public static void BuildRelease()
	{
		BuildResult result = Build(ReleaseOutputPath, false);
		if (Application.isBatchMode)
		{
			EditorApplication.Exit(result == BuildResult.Succeeded ? 0 : 1);
		}
		else if (result == BuildResult.Succeeded)
		{
			EditorUtility.RevealInFinder(Path.Combine(ReleaseOutputPath, "Media"));
		}
	}

	// a Development build made elsewhere (Build Settings window, another script): patch it the same way
	[MenuItem("Tools/PS Vita/Patch a Development build folder for retail...", false, 2)]
	public static void PatchFolder()
	{
		string folder = EditorUtility.OpenFolderPanel("Development build folder (holds <name>.self and Media)", "Builds", "");
		if (string.IsNullOrEmpty(folder))
		{
			return;
		}
		if (VitaDevPlayerPatch.Patch(folder))
		{
			SetConnection(folder, EditorPrefs.GetBool(ConnectPref, true));
			EditorUtility.DisplayDialog("PS Vita", "Patched for retail consoles: " + folder, "OK");
		}
		else
		{
			EditorUtility.DisplayDialog("PS Vita", "Not patched: see the Console.", "OK");
		}
	}

	[MenuItem(ConnectMenu, false, 20)]
	private static void ToggleConnect()
	{
		EditorPrefs.SetBool(ConnectPref, !EditorPrefs.GetBool(ConnectPref, true));
	}

	[MenuItem(ConnectMenu, true)]
	private static bool ToggleConnectValidate()
	{
		Menu.SetChecked(ConnectMenu, EditorPrefs.GetBool(ConnectPref, true));
		return true;
	}

	public static BuildResult Build(string outputPath)
	{
		return Build(outputPath, true);
	}

	public static BuildResult Build(string outputPath, bool development)
	{
		string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
		if (scenes.Length == 0)
		{
			Debug.LogError("[VitaDevKit] no enabled scenes in Build Settings");
			return BuildResult.Failed;
		}
		if (!BuildBundle())
		{
			return BuildResult.Failed;
		}
		BuildPlayerOptions options = new BuildPlayerOptions
		{
			scenes = scenes,
			locationPathName = outputPath,
			target = BuildTarget.PSP2,
			options = development ? BuildOptions.Development : BuildOptions.None
		};
		// A release PS Vita player with "Use Player Log" off passes no Debug.Log message on; on for this build.
		bool previousPlayerLog = PlayerSettings.usePlayerLog;
		PlayerSettings.usePlayerLog = true;
		// On a retail Vita every log stack trace fails ("backtrace failed 0x80020008") and that spam pushes the real
		// messages out of the console buffer kept in crash dumps: no stack traces in this build.
		LogType[] logTypes = (LogType[])Enum.GetValues(typeof(LogType));
		StackTraceLogType[] previousStackTraces = logTypes.Select(t => PlayerSettings.GetStackTraceLogType(t)).ToArray();
		foreach (LogType t in logTypes)
		{
			PlayerSettings.SetStackTraceLogType(t, StackTraceLogType.None);
		}
		// Mono only: the PS Vita Mono runtime does not turn a null dereference in AOT code into a NullReferenceException
		// (the process dies); explicit null checks make it throw as on PC.
		string previousMonoDebug = Environment.GetEnvironmentVariable("MONO_DEBUG");
		if (PlayerSettings.GetScriptingBackend(BuildTargetGroup.PSP2) == ScriptingImplementation.Mono2x)
		{
			Environment.SetEnvironmentVariable("MONO_DEBUG", "explicit-null-checks");
		}
		BuildReport report;
		DateTime started = DateTime.Now;
		try
		{
			report = BuildPipeline.BuildPlayer(options);
		}
		finally
		{
			Environment.SetEnvironmentVariable("MONO_DEBUG", previousMonoDebug);
			PlayerSettings.usePlayerLog = previousPlayerLog;
			for (int i = 0; i < logTypes.Length; i++)
			{
				PlayerSettings.SetStackTraceLogType(logTypes[i], previousStackTraces[i]);
			}
		}
		BuildResult result = report.summary.result;
		// Unity 2018.2's PS Vita build reports Succeeded even when il2cpp.exe or the linker failed; the output folder is
		// then missing. The cause is in the log: search for "IL2CPP error" and "undefined symbol".
		if (result == BuildResult.Succeeded && !Directory.Exists(Path.Combine(outputPath, "Media")))
		{
			Debug.LogError("[VitaDevKit] Unity reported success but wrote no player to " + outputPath + ": the script compile or link failed, see the log (IL2CPP error / undefined symbol)");
			result = BuildResult.Failed;
		}
		// ...or, when an earlier build is still in the folder, it is left as it was (seen 2026-12-25: three undefined
		// symbols at link, "Succeeded", and the previous build's files untouched). The IL2CPP code module is written by
		// every good build, so an old one means this build did not produce a player.
		string codeModule = Path.Combine(outputPath, "Media/Modules/il2CppAssemblies.suprx");
		if (result == BuildResult.Succeeded && PlayerSettings.GetScriptingBackend(BuildTargetGroup.PSP2) == ScriptingImplementation.IL2CPP
			&& (!File.Exists(codeModule) || File.GetLastWriteTime(codeModule) < started))
		{
			Debug.LogError("[VitaDevKit] Unity reported success but the player in " + outputPath + " is from an earlier build: the script compile or link failed, see the log (IL2CPP error / undefined symbol)");
			result = BuildResult.Failed;
		}
		if (result == BuildResult.Succeeded && development)
		{
			if (!VitaDevPlayerPatch.Patch(outputPath))
			{
				result = BuildResult.Failed;
			}
			else
			{
				bool listen = Array.IndexOf(Environment.GetCommandLineArgs(), "-vitalisten") >= 0;
				SetConnection(outputPath, !listen && EditorPrefs.GetBool(ConnectPref, true));
			}
		}
		Debug.Log(string.Format("[VitaDevKit] result={0} errors={1} warnings={2} size={3} time={4} ({5})",
			result, report.summary.totalErrors, report.summary.totalWarnings, report.summary.totalSize, report.summary.totalTime, outputPath));
		return result;
	}

	// Assets that were added after a build was installed go into one asset bundle, not into the player's own asset
	// files: an asset added to Resources (or to a scene) renumbers the references in every level file, and a
	// changed-files update of the installed game then has to send nearly all of it. Everything in Assets/VitaBundle
	// is built into Assets/StreamingAssets/vitabundle, which the player build copies as it is; the game loads it with
	// AssetBundle.LoadFromFile(Application.streamingAssetsPath + "/vitabundle"). No such folder: nothing happens.
	public const string BundleFolder = "Assets/VitaBundle";

	public const string BundleFile = "Assets/StreamingAssets/vitabundle";

	private static bool BuildBundle()
	{
		if (!AssetDatabase.IsValidFolder(BundleFolder))
		{
			return true;
		}
		string[] assets = AssetDatabase.FindAssets(string.Empty, new string[] { BundleFolder }).Select(g => AssetDatabase.GUIDToAssetPath(g))
			.Where(a => !AssetDatabase.IsValidFolder(a)).Distinct().OrderBy(a => a, StringComparer.Ordinal).ToArray();
		if (assets.Length == 0)
		{
			return true;
		}
		string work = "Builds/vitabundle_work";
		Directory.CreateDirectory(work);
		AssetBundleBuild build = new AssetBundleBuild { assetBundleName = "vitabundle", assetNames = assets };
		AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(work, new AssetBundleBuild[] { build },
			BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.PSP2);
		string built = Path.Combine(work, "vitabundle");
		if (manifest == null || !File.Exists(built))
		{
			Debug.LogError("[VitaDevKit] the asset bundle of " + BundleFolder + " was not built");
			return false;
		}
		Directory.CreateDirectory(Path.GetDirectoryName(BundleFile));
		bool same = File.Exists(BundleFile) && File.ReadAllBytes(BundleFile).SequenceEqual(File.ReadAllBytes(built));
		if (!same)
		{
			File.Copy(built, BundleFile, true);
			AssetDatabase.ImportAsset(BundleFile, ImportAssetOptions.ForceUpdate);
		}
		Debug.Log("[VitaDevKit] bundle " + BundleFile + ": " + assets.Length + " asset(s), " + new FileInfo(BundleFile).Length + " bytes, " + (same ? "unchanged" : "written") + " (" + string.Join(", ", assets) + ")");
		return true;
	}

	// Connect: the player reaches this PC's editor at startup (BuildOptions.ConnectWithProfiler does not change the PS
	// Vita's boot.config). Listen: Unity's default, for runs without the editor.
	public static void SetConnection(string buildFolder, bool connect)
	{
		string bootConfig = Path.Combine(buildFolder, "Media/boot.config");
		if (!File.Exists(bootConfig))
		{
			Debug.LogWarning("[VitaDevKit] no " + bootConfig);
			return;
		}
		string text = File.ReadAllText(bootConfig);
		text = connect ? text.Replace("player-connection-mode=Listen", "player-connection-mode=Connect")
			: text.Replace("player-connection-mode=Connect", "player-connection-mode=Listen");
		File.WriteAllText(bootConfig, text);
		Debug.Log("[VitaDevKit] dev player " + (connect ? "connects to the editor's profiler" : "listens (no editor needed)") + " (" + bootConfig + ")");
	}
}
