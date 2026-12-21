using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

// Unity's Development PS Vita player on a retail (HENkaku) console. The player calls devkit-only libraries (Razor HUD
// and capture, Razor CPU markers, Deci4p); on a retail console those imports point at address 0 and the player dies in
// GfxDeviceGXM::InitializeGXM right after launch. Each of those calls in the built player becomes "movs r0, #value"
// (the result the player then sees), from the tables in DevPlayerTables beside this script (VitaDevKit/Tools/
// make_tables.py explains them). For Unity 2018.2.19f1's Development players (Mono and IL2CPP).
public static class VitaDevPlayerPatch
{
	// the folder holding PSP2PlayerDevelopment_*.txt, wherever the kit was put under Assets
	public static string TableFolder
	{
		get
		{
			foreach (string guid in UnityEditor.AssetDatabase.FindAssets("PSP2PlayerDevelopment_"))
			{
				string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
				if (path.EndsWith(".txt"))
				{
					return Path.GetDirectoryName(path);
				}
			}
			return "Assets/VitaDevKit/Editor/DevPlayerTables";
		}
	}

	class Table
	{
		public string Player;
		public string Original;
		public string Patched;
		public readonly List<KeyValuePair<long, byte[]>> Sites = new List<KeyValuePair<long, byte[]>>();
	}

	// Patches the player (.self) at the root of a Development build folder. False, with the reason logged, when it is
	// neither a Unity Development player in Tools/devplayer nor one already patched.
	public static bool Patch(string buildFolder)
	{
		string[] players = Directory.GetFiles(buildFolder, "*.self", SearchOption.TopDirectoryOnly);
		if (players.Length == 0 && Directory.GetFiles(buildFolder, "*.vpk", SearchOption.TopDirectoryOnly).Length > 0)
		{
			UnityEngine.Debug.LogError("[VitaDevKit] dev player: " + buildFolder + " holds a .vpk: the PS Vita build type must make a folder (<name>.self + Media), which is patched and then packed");
			return false;
		}
		if (players.Length != 1)
		{
			UnityEngine.Debug.LogError(string.Format("[VitaDevKit] dev player: {0} players (.self) in {1}, expected 1", players.Length, buildFolder));
			return false;
		}
		string path = players[0];
		string hash = Sha256(path);
		foreach (Table table in LoadTables())
		{
			if (hash == table.Patched)
			{
				UnityEngine.Debug.Log("[VitaDevKit] dev player: " + path + " (" + table.Player + ") is already patched for retail consoles");
				return true;
			}
			if (hash != table.Original)
			{
				continue;
			}
			using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Write))
			{
				foreach (KeyValuePair<long, byte[]> site in table.Sites)
				{
					stream.Position = site.Key;
					stream.Write(site.Value, 0, site.Value.Length);
				}
			}
			if (Sha256(path) != table.Patched)
			{
				UnityEngine.Debug.LogError("[VitaDevKit] dev player: " + path + " does not match the patched " + table.Player + " after patching");
				return false;
			}
			UnityEngine.Debug.Log(string.Format("[VitaDevKit] dev player: {0} ({1}) patched for retail consoles, {2} devkit calls",
				path, table.Player, table.Sites.Count));
			return true;
		}
		UnityEngine.Debug.LogError("[VitaDevKit] dev player: " + path + " is not a Unity Development player listed in " + TableFolder + ", not patched");
		return false;
	}

	static List<Table> LoadTables()
	{
		List<Table> tables = new List<Table>();
		foreach (string file in Directory.GetFiles(TableFolder, "*.txt"))
		{
			Table table = new Table();
			foreach (string line in File.ReadAllLines(file))
			{
				if (line.Length == 0 || line[0] == '#')
				{
					continue;
				}
				string[] fields = line.Split(' ');
				switch (fields[0])
				{
					case "player": table.Player = fields[1]; break;
					case "size": break;
					case "original": table.Original = fields[1]; break;
					case "patched": table.Patched = fields[1]; break;
					default:
						// file offset, original bytes, patched bytes, import, caller
						table.Sites.Add(new KeyValuePair<long, byte[]>(Convert.ToInt64(fields[0], 16), Hex(fields[2])));
						break;
				}
			}
			tables.Add(table);
		}
		return tables;
	}

	static byte[] Hex(string text)
	{
		byte[] bytes = new byte[text.Length / 2];
		for (int i = 0; i < bytes.Length; i++)
		{
			bytes[i] = Convert.ToByte(text.Substring(i * 2, 2), 16);
		}
		return bytes;
	}

	static string Sha256(string path)
	{
		using (SHA256 sha = SHA256.Create())
		using (FileStream stream = File.OpenRead(path))
		{
			return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
		}
	}
}
