using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

// Reads a profile that a Development player recorded itself (Profiler.logFile + enableBinaryLog, see
// VitaBootLog.AutoStart) and writes, per thread, where the time went: self and total ms per frame, calls per frame.
// Menu: Tools > PS Vita > Dump a profile...   Batch: -executeMethod VitaProfileDump.Batch -vitaprofile <file.raw>
// [-vitaprofileout <file.txt>]
public static class VitaProfileDump
{
	private class Stat
	{
		public double self, total;

		public long calls;
	}

	[MenuItem("Tools/PS Vita/Dump a profile...", false, 30)]
	private static void Menu()
	{
		string file = EditorUtility.OpenFilePanel("Profile recorded by the player", "Builds", "raw");
		if (!string.IsNullOrEmpty(file))
		{
			string result = Dump(file, file + ".txt");
			Debug.Log("[VitaDevKit] " + result);
			EditorUtility.RevealInFinder(file + ".txt");
		}
	}

	public static void Batch()
	{
		string[] args = Environment.GetCommandLineArgs();
		int at = Array.IndexOf(args, "-vitaprofile");
		if (at < 0 || at + 1 >= args.Length)
		{
			Debug.LogError("[VitaDevKit] -vitaprofile <file> missing");
			EditorApplication.Exit(2);
			return;
		}
		int o = Array.IndexOf(args, "-vitaprofileout");
		string outFile = o >= 0 && o + 1 < args.Length ? args[o + 1] : args[at + 1] + ".txt";
		try
		{
			string result = Dump(args[at + 1], outFile);
			Debug.Log("[VitaDevKit] " + result);
			EditorApplication.Exit(result.StartsWith("no ") ? 3 : 0);
		}
		catch (Exception e)
		{
			Debug.LogError("[VitaDevKit] profile dump failed: " + e);
			EditorApplication.Exit(1);
		}
	}

	private static void NoteWait(Dictionary<string, Stat> waits, List<string> names, int e, double duration, double children, int thread)
	{
		if (thread != 0 || names[e] != "WaitForJobGroupID")
		{
			return;
		}
		string key = (e >= 2 ? names[e - 2] + " > " : string.Empty) + (e >= 1 ? names[e - 1] : "(top)");
		Stat w;
		if (!waits.TryGetValue(key, out w))
		{
			waits[key] = w = new Stat();
		}
		w.self += duration - children;
		w.total += duration;
		w.calls++;
	}

	public static string Dump(string file, string outFile)
	{
		UnityEditorInternal.ProfilerDriver.ClearAllFrames();
		UnityEditorInternal.ProfilerDriver.LoadProfile(file, false);
		int first = UnityEditorInternal.ProfilerDriver.firstFrameIndex;
		int last = UnityEditorInternal.ProfilerDriver.lastFrameIndex;
		if (first < 0 || last < first)
		{
			return "no frames in " + file + " (first " + first + ", last " + last + ")";
		}
		StringBuilder text = new StringBuilder();
		UnityEditorInternal.ProfilerFrameDataIterator it = new UnityEditorInternal.ProfilerFrameDataIterator();
		Dictionary<string, Dictionary<string, Stat>> threads = new Dictionary<string, Dictionary<string, Stat>>();
		Dictionary<string, Stat> callers = new Dictionary<string, Stat>();
		Dictionary<string, Stat> waits = new Dictionary<string, Stat>();
		Dictionary<string, Stat> waitWork = new Dictionary<string, Stat>();
		StringBuilder timeline = new StringBuilder();
		int timelineFrame = (first + last) / 2;
		List<string> threadOrder = new List<string>();
		int frames = 0;
		double frameSum = 0;
		for (int f = first; f <= last; f++)
		{
			int count = it.GetThreadCount(f);
			if (count <= 0)
			{
				continue;
			}
			frames++;
			for (int t = 0; t < count; t++)
			{
				it.SetRoot(f, t);
				string thread = (string.IsNullOrEmpty(it.GetGroupName()) ? string.Empty : it.GetGroupName() + ".") + it.GetThreadName();
				if (t == 0)
				{
					frameSum += it.frameTimeMS;
				}
				Dictionary<string, Stat> stats;
				if (!threads.TryGetValue(thread, out stats))
				{
					threads[thread] = stats = new Dictionary<string, Stat>();
					threadOrder.Add(thread);
				}
				List<int> depths = new List<int>();
				List<Stat> open = new List<Stat>();
				List<double> duration = new List<double>();
				List<double> children = new List<double>();
				List<string> names = new List<string>();
				while (it.Next(true))
				{
					int depth = it.depth;
					while (open.Count > 0 && depths[depths.Count - 1] >= depth)
					{
						int e = open.Count - 1;
						open[e].self += duration[e] - children[e];
						NoteWait(waits, names, e, duration[e], children[e], t);
						open.RemoveAt(e); depths.RemoveAt(e); duration.RemoveAt(e); children.RemoveAt(e); names.RemoveAt(e);
					}
					string name = it.name;
					if (t == 0 && (name.StartsWith("Physics.") || name.StartsWith("NavMesh") || name == "GC.Alloc" || name.StartsWith("Animation.Sample") || name.StartsWith("Material.") || name.StartsWith("Renderer.")))
					{
						string who = "(engine)";
						for (int k = names.Count - 1; k >= 0; k--)
						{
							if (names[k].Contains("()"))
							{
								who = names[k];
								break;
							}
						}
						if (who != "(engine)")
						{
							Stat c;
							string key = name + "  <-  " + who;
							if (!callers.TryGetValue(key, out c))
							{
								callers[key] = c = new Stat();
							}
							c.total += it.durationMS;
							c.calls++;
						}
					}
					Stat stat;
					if (!stats.TryGetValue(name, out stat))
					{
						stats[name] = stat = new Stat();
					}
					stat.total += it.durationMS;
					stat.calls++;
					if (children.Count > 0)
					{
						children[children.Count - 1] += it.durationMS;
					}
					if (t == 0 && names.Count > 0 && names[names.Count - 1] == "WaitForJobGroupID")
					{
						Stat w;
						if (!waitWork.TryGetValue(name, out w))
						{
							waitWork[name] = w = new Stat();
						}
						w.total += it.durationMS;
						w.calls++;
					}
					if (f == timelineFrame && it.durationMS >= 0.1f && name != "Idle")
					{
						timeline.AppendLine(string.Format("{0,-14} {1,8:F2} +{2,6:F2}  {3}{4}", thread.Length > 14 ? thread.Substring(thread.Length - 14) : thread, it.startTimeMS, it.durationMS, new string(' ', Math.Min(depth, 12)), name));
					}
					open.Add(stat); depths.Add(depth); duration.Add(it.durationMS); children.Add(0.0); names.Add(name);
				}
				for (int e = open.Count - 1; e >= 0; e--)
				{
					open[e].self += duration[e] - children[e];
					NoteWait(waits, names, e, duration[e], children[e], t);
				}
			}
		}
		text.AppendLine(file + ": " + frames + " frames, average frame " + (frameSum / Math.Max(1, frames)).ToString("F2") + " ms (with the profiler recording), " + threadOrder.Count + " threads");
		foreach (string thread in threadOrder)
		{
			Dictionary<string, Stat> stats = threads[thread];
			double selfSum = stats.Values.Sum(s => s.self);
			text.AppendLine();
			text.AppendLine("== thread " + thread + ": " + (selfSum / frames).ToString("F2") + " ms per frame in all; self ms/frame, total ms/frame, calls/frame ==");
			foreach (KeyValuePair<string, Stat> pair in stats.OrderByDescending(k => k.Value.self).Take(thread == threadOrder[0] ? 260 : 40))
			{
				if (pair.Value.self / frames < 0.005)
				{
					break;
				}
				text.AppendLine(string.Format("{0,9:F3} self {1,9:F3} total {2,8:F2} calls  {3}", pair.Value.self / frames, pair.Value.total / frames, (double)pair.Value.calls / frames, pair.Key));
			}
		}
		text.AppendLine();
		text.AppendLine("== main thread: engine calls made from scripts (total ms/frame, calls/frame) ==");
		foreach (KeyValuePair<string, Stat> pair in callers.OrderByDescending(k => k.Value.total).Take(120))
		{
			text.AppendLine(string.Format("{0,9:F3} total {1,8:F2} calls  {2}", pair.Value.total / frames, (double)pair.Value.calls / frames, pair.Key));
		}
		text.AppendLine();
		text.AppendLine("== main thread: WaitForJobGroupID by where it is called (waiting ms/frame, total ms/frame, calls/frame) ==");
		foreach (KeyValuePair<string, Stat> pair in waits.OrderByDescending(k => k.Value.self).Take(40))
		{
			text.AppendLine(string.Format("{0,9:F3} wait {1,9:F3} total {2,8:F2} calls  {3}", pair.Value.self / frames, pair.Value.total / frames, (double)pair.Value.calls / frames, pair.Key));
		}
		text.AppendLine();
		text.AppendLine("== main thread: work it did itself inside WaitForJobGroupID (total ms/frame, calls/frame) ==");
		foreach (KeyValuePair<string, Stat> pair in waitWork.OrderByDescending(k => k.Value.total).Take(30))
		{
			text.AppendLine(string.Format("{0,9:F3} total {1,8:F2} calls  {2}", pair.Value.total / frames, (double)pair.Value.calls / frames, pair.Key));
		}
		text.AppendLine();
		text.AppendLine("== frame " + timelineFrame + ": every sample of 0.1 ms or more (thread, start ms, +duration, name) ==");
		text.Append(timeline.ToString());
		File.WriteAllText(outFile, text.ToString());
		return frames + " frames, " + threadOrder.Count + " threads -> " + outFile;
	}
}
