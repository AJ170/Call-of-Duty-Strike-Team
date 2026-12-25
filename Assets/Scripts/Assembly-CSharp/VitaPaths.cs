using System;
using System.IO;
using UnityEngine;

// PS Vita: where the game keeps the files it writes itself (downloaded asset bundles, the debug log dump). Saves and
// settings do not come through here: they use Unity's PlayerPrefs.
//
// Two things differ on the Unity 2018.2 PS Vita player (measured on a console with an IL2CPP player, 2026-12-21):
//   * Application.persistentDataPath is "/savedata0/persistentdata": the save-data area, which has a 10 MB quota in
//     this project (other ports found it empty). Neither suits bundles or logs, so on the Vita this class uses
//     ux0:data/CODStrikeTeam instead.
//   * File and Directory cannot create a new file or folder in ux0:data ("Win32 IO returned 25" under IL2CPP, no error
//     at all under Mono), while writing over a file that exists works, and so does File.Delete. The cause is the mode
//     IL2CPP creates with: sceIoOpen with mode 0x180 fails (0x80010016), with 0x1B6 or 0x1FF it works, and sceIoMkdir
//     works. PrepareWrite and CreateDirectory make the folder and an empty file with the system's own calls first,
//     so the write that follows only overwrites.
// In the editor and on every other platform this is Application.persistentDataPath and the normal .NET calls.
public static class VitaPaths
{
	public const string VitaFolder = "ux0:data/CODStrikeTeam";

	private static string s_Persistent;

	/// <summary>Application.persistentDataPath, or ux0:data/CODStrikeTeam on the Vita.</summary>
	public static string PersistentDataPath
	{
		get
		{
			if (s_Persistent == null)
			{
#if UNITY_PSP2 && !UNITY_EDITOR
				Debug.Log("[VitaPaths] Application.persistentDataPath is '" + Application.persistentDataPath + "', using " + VitaFolder);
				try
				{
					if (!Directory.Exists(VitaFolder))
					{
						CreateDirectory(VitaFolder);
					}
				}
				catch (Exception e)
				{
					Debug.LogError("[VitaPaths] cannot create " + VitaFolder + ": " + e.Message);
				}
				s_Persistent = VitaFolder;
#else
				s_Persistent = Application.persistentDataPath;
#endif
			}
			return s_Persistent;
		}
	}

#if UNITY_PSP2 && !UNITY_EDITOR
	// SceLibKernel's own file calls, which the player already imports. They take a Vita path as given ("ux0:data/...").
	[System.Runtime.InteropServices.DllImport("__Internal")]
	private static extern int sceIoMkdir(string path, int mode);

	[System.Runtime.InteropServices.DllImport("__Internal")]
	private static extern int sceIoOpen(string path, int flags, int mode);

	[System.Runtime.InteropServices.DllImport("__Internal")]
	private static extern int sceIoClose(int fd);

	private const int SCE_O_WRONLY = 0x0002;

	private const int SCE_O_CREAT = 0x0200;

	// 0666, 0777, 0600
	private static readonly int[] s_CreateModes = new int[3] { 0x1B6, 0x1FF, 0x180 };

	// "/app0/Media/ux0:data/x" (a full path as .NET builds it) -> "ux0:data/x"
	private static string NativePath(string path)
	{
		string native = path.Replace('\\', '/');
		int at = native.IndexOf(':');
		if (at > 0)
		{
			int slash = native.LastIndexOf('/', at);
			if (slash >= 0)
			{
				native = native.Substring(slash + 1);
			}
		}
		return native;
	}
#endif

	/// <summary>
	/// Call before writing a file that may not exist yet. On the Vita it makes the folder and the file, empty, so the
	/// write that follows opens a file that exists. Elsewhere it does nothing. It never throws.
	/// </summary>
	public static void PrepareWrite(string path)
	{
#if UNITY_PSP2 && !UNITY_EDITOR
		try
		{
			if (File.Exists(path))
			{
				return;
			}
			string native = NativePath(path);
			int cut = native.LastIndexOf('/');
			if (cut > 0)
			{
				string folder = native.Substring(0, cut);
				if (!Directory.Exists(folder))
				{
					CreateDirectory(folder);
				}
			}
			string tried = string.Empty;
			for (int i = 0; i < s_CreateModes.Length; i++)
			{
				int fd = sceIoOpen(native, SCE_O_WRONLY | SCE_O_CREAT, s_CreateModes[i]);
				if (fd >= 0)
				{
					sceIoClose(fd);
					return;
				}
				tried = tried + " mode 0x" + s_CreateModes[i].ToString("x") + " -> 0x" + fd.ToString("x8");
			}
			Debug.LogError("[VitaPaths] cannot create " + native + ":" + tried);
		}
		catch (Exception e)
		{
			Debug.LogError("[VitaPaths] cannot create " + path + ": " + e.GetType().Name + " " + e.Message);
		}
#endif
	}

	/// <summary>Directory.CreateDirectory; on the Vita, each folder of the path is made in turn with the system's call.</summary>
	public static void CreateDirectory(string path)
	{
#if UNITY_PSP2 && !UNITY_EDITOR
		string[] parts = NativePath(path).Split('/');
		string current = string.Empty;
		for (int i = 0; i < parts.Length; i++)
		{
			if (parts[i].Length == 0)
			{
				continue;
			}
			current = (current.Length != 0) ? (current + "/" + parts[i]) : parts[i];
			if (current.EndsWith(":", StringComparison.Ordinal))
			{
				continue; // the device ("ux0:")
			}
			sceIoMkdir(current, 0x1FF); // fails for a folder that exists: fine
		}
		if (!Directory.Exists(path))
		{
			throw new IOException("cannot create " + path);
		}
#else
		Directory.CreateDirectory(path);
#endif
	}
}

// The PC controls ask Application.isMobilePlatform to tell touch devices from desktops (separate melee key, context
// button, tap zones, PC text). The PS Vita is a touch device but Unity does not count it as mobile, so those checks
// go through here instead. (Kept in this file so that no new script asset is added.)
public static class TouchPlatform
{
	public static bool IsTouch
	{
		get
		{
#if UNITY_PSP2 && !UNITY_EDITOR
			return true;
#else
			return Application.isMobilePlatform;
#endif
		}
	}
}
