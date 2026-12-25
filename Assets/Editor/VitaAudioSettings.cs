using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// PS Vita sound import settings. The clips carry Unity 4 import settings with no PS Vita override, so a Vita build
// packed every one of them as Vorbis, which the Vita player cannot decode ("Cannot create FMOD::Sound instance ...
// Unsupported file or audio format", seen on the console, and no sound). This gives every clip a PS Vita override:
//   music (an .mp3 source, or "music" in the name): MP3, streamed from the memory card, 22050 Hz;
//   everything else: HEVAG (the PS Vita's own ADPCM) kept compressed in memory, at the clip's own sample rate,
//   or 22050 Hz if it is higher.
// Other platforms are unchanged. Writes Logs/audio_vita.txt.
// Menu: Tools > PS Vita > Sound import settings. Batch: -executeMethod VitaAudioSettings.Run
public static class VitaAudioSettings
{
	private const string Platform = "PSP2";

	private const int MaxSampleRate = 22050;

	[MenuItem("Tools/PS Vita/Sound import settings")]
	public static void Run()
	{
		string[] paths = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(p => p, System.StringComparer.Ordinal).ToArray();
		int music = 0, effects = 0, changed = 0, resampled = 0, failed = 0;
		List<string> lines = new List<string>();
		AssetDatabase.StartAssetEditing();
		try
		{
			foreach (string path in paths)
			{
				AudioImporter importer = AssetImporter.GetAtPath(path) as AudioImporter;
				AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
				if (importer == null || clip == null)
				{
					failed++;
					lines.Add("  NOT SET (no importer or clip): " + path);
					continue;
				}
				string name = Path.GetFileName(path).ToLowerInvariant();
				bool isMusic = name.EndsWith(".mp3") || name.Contains("music");
				AudioImporterSampleSettings wanted = importer.GetOverrideSampleSettings(Platform);
				if (isMusic)
				{
					wanted.loadType = AudioClipLoadType.Streaming;
					wanted.compressionFormat = AudioCompressionFormat.MP3;
					wanted.quality = 0.5f;
					wanted.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
					wanted.sampleRateOverride = MaxSampleRate;
					music++;
					lines.Add(string.Format("  music  {0,6:0.0} s  {1,5} Hz  {2}", clip.length, clip.frequency, path));
				}
				else
				{
					wanted.loadType = AudioClipLoadType.CompressedInMemory;
					wanted.compressionFormat = AudioCompressionFormat.HEVAG;
					wanted.quality = 1f;
					if (clip.frequency > MaxSampleRate)
					{
						wanted.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
						wanted.sampleRateOverride = MaxSampleRate;
						resampled++;
					}
					else
					{
						wanted.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
					}
					effects++;
				}
				AudioImporterSampleSettings now = importer.GetOverrideSampleSettings(Platform);
				if (importer.ContainsSampleSettingsOverride(Platform) && now.loadType == wanted.loadType && now.compressionFormat == wanted.compressionFormat &&
					now.sampleRateSetting == wanted.sampleRateSetting && now.sampleRateOverride == wanted.sampleRateOverride && Mathf.Approximately(now.quality, wanted.quality))
				{
					continue;
				}
				if (!importer.SetOverrideSampleSettings(Platform, wanted))
				{
					failed++;
					lines.Add("  NOT SET (override refused): " + path);
					continue;
				}
				importer.SaveAndReimport();
				changed++;
			}
		}
		finally
		{
			AssetDatabase.StopAssetEditing();
		}
		lines.Insert(0, paths.Length + " clips on " + Platform + ": " + music + " music (MP3, streamed, " + MaxSampleRate + " Hz), " + effects + " others (HEVAG in memory, " +
			resampled + " of them brought down to " + MaxSampleRate + " Hz), " + changed + " changed now, " + failed + " not set");
		Directory.CreateDirectory("Logs");
		File.WriteAllLines("Logs/audio_vita.txt", lines.ToArray());
		Debug.Log("[VitaAudio] " + lines[0]);
	}
}
