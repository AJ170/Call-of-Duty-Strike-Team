using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditorInternal;

// A saved Unity Profiler capture (.data) as text (VitaDevKit): main thread
// functions by self and total time, every thread's busy time and biggest samples, and the Rendering statistics
// (draw calls, SetPass calls, ...) averaged over the frames. For reading a PS Vita capture away from the Profiler window.
//
//   Unity.exe -batchmode -quit -projectPath <project> -executeMethod VitaProfilerDump.Run -vitaprofile <capture.data>
//       -vitaprofileout <report.txt>
// Or in the editor: Tools > PS Vita > Profiler capture to text... (the report goes beside the capture).
// With a folder for -vitaprofile, every .data in it is written to <its name>.txt in the -vitaprofileout folder.
public static class VitaProfilerDump
{
	private class Stat
	{
		public double self, total;
		public long calls;
		public int frames;
	}

	// samples whose callers are listed (where in the frame they happen): every thread, by the 4 samples around them
	private static readonly string[] Traced =
	{
		"File.Open", "File.Read", "File.Write", "File.Close", "GC.Collect", "Material.SetPassUncached", "Render.Mesh",
		"Shader.Parse", "Shader.CreateGPUProgram", "CreateGPUProgram", "Loading.ReadObject", "Loading.AwakeFromLoad",
		"Mesh.UploadMeshData", "Texture.AwakeFromLoad", "Graphics.DrawMeshNow", "Canvas.BuildBatch", "GC.Alloc"
	};

	public static void Run()
	{
		string[] args = Environment.GetCommandLineArgs();
		string input = Arg(args, "-vitaprofile"), output = Arg(args, "-vitaprofileout");
		if (input == null || output == null)
		{
			throw new ArgumentException("needs -vitaprofile <capture.data> -vitaprofileout <report.txt>");
		}
		if (Directory.Exists(input))
		{
			Directory.CreateDirectory(output);
			foreach (string capture in Directory.GetFiles(input, "*.data").OrderBy(f => File.GetLastWriteTime(f)))
			{
				string report = Path.Combine(output, Path.GetFileNameWithoutExtension(capture) + ".txt");
				try
				{
					Dump(capture, report);
				}
				catch (Exception e)
				{
					File.WriteAllText(report, "# " + capture + ": " + e);
				}
			}
			return;
		}
		Dump(input, output);
	}

	[MenuItem("Tools/PS Vita/Profiler capture to text...", false, 40)]
	private static void DumpFromMenu()
	{
		string input = EditorUtility.OpenFilePanel("Saved Profiler capture", "", "data");
		if (string.IsNullOrEmpty(input))
		{
			return;
		}
		string output = Path.ChangeExtension(input, ".txt");
		Dump(input, output);
		EditorUtility.RevealInFinder(output);
	}

	private static void Dump(string input, string output)
	{
		ProfilerDriver.ClearAllFrames();
		if (!ProfilerDriver.LoadProfile(input, false))
		{
			throw new IOException("the Profiler could not load " + input);
		}
		int first = ProfilerDriver.firstFrameIndex, last = ProfilerDriver.lastFrameIndex;
		StringBuilder sb = new StringBuilder();
		sb.AppendLine("# " + input + ": frames " + first + "-" + last);

		// frame times and every thread's samples, from the raw timeline
		var frameMs = new List<double>();
		var threadBusy = new Dictionary<string, double>();       // top-level samples' time per thread
		var threadSamples = new Dictionary<string, Dictionary<string, Stat>>();
		var callers = new Dictionary<string, Dictionary<string, Stat>>();
		var it = new ProfilerFrameDataIterator();
		for (int f = first; f <= last; f++)
		{
			int threads = it.GetThreadCount(f);
			for (int t = 0; t < threads; t++)
			{
				it.SetRoot(f, t);
				string thread = it.GetThreadName();
				if (t == 0)
				{
					frameMs.Add(it.frameTimeMS);
				}
				Dictionary<string, Stat> samples;
				if (!threadSamples.TryGetValue(thread, out samples))
				{
					threadSamples[thread] = samples = new Dictionary<string, Stat>();
				}
				var seen = new HashSet<string>();
				// open samples: self time = own duration minus the children's
				var open = new List<KeyValuePair<int, Stat>>();
				var openDur = new List<double>();
				var openNames = new List<string>();
				var openChild = new List<double>();
				bool enter = true;
				while (it.Next(enter))
				{
					enter = true;
					int depth = it.depth;
					while (open.Count > 0 && open[open.Count - 1].Key >= depth)
					{
						Close(open, openDur, openChild);
						openNames.RemoveAt(openNames.Count - 1);
					}
					if (depth == 1)
					{
						double busy;
						threadBusy.TryGetValue(thread, out busy);
						threadBusy[thread] = busy + it.durationMS;
					}
					Stat s;
					if (!samples.TryGetValue(it.name, out s))
					{
						samples[it.name] = s = new Stat();
					}
					s.total += it.durationMS;
					s.calls++;
					if (seen.Add(it.name))
					{
						s.frames++;
					}
					if (openChild.Count > 0)
					{
						openChild[openChild.Count - 1] += it.durationMS;
					}
					if (Array.IndexOf(Traced, it.name) >= 0)
					{
						// (open holds the samples around this one, outermost first)
						string path = string.Join(" / ", Enumerable.Range(Math.Max(0, open.Count - 4), Math.Min(4, open.Count))
							.Select(k => openNames[k]).ToArray());
						Dictionary<string, Stat> byPath;
						if (!callers.TryGetValue(it.name, out byPath))
						{
							callers[it.name] = byPath = new Dictionary<string, Stat>();
						}
						Stat c;
						string key = thread + ": " + path;
						if (!byPath.TryGetValue(key, out c))
						{
							byPath[key] = c = new Stat();
						}
						c.total += it.durationMS;
						c.calls++;
						c.self = Math.Max(c.self, it.durationMS); // (here: the longest single one)
					}
					open.Add(new KeyValuePair<int, Stat>(depth, s));
					openNames.Add(it.name);
					openDur.Add(it.durationMS);
					openChild.Add(0.0);
				}
				while (open.Count > 0)
				{
					Close(open, openDur, openChild);
					openNames.RemoveAt(openNames.Count - 1);
				}
			}
		}
		int n = frameMs.Count;
		var sorted = frameMs.OrderBy(x => x).ToList();
		sb.AppendLine(string.Format("frames {0}: frame time mean {1:0.0} ms, median {2:0.0}, worst {3:0.0}", n,
			frameMs.Average(), sorted[n / 2], sorted[n - 1]));

		// the slowest frames: their main thread samples of 2 ms or more, as a tree
		sb.AppendLine();
		sb.AppendLine("## slowest frames: main thread samples of 2 ms or more (inclusive ms, depth as indent)");
		foreach (int k in Enumerable.Range(0, n).OrderByDescending(k => frameMs[k]).Take(5))
		{
			sb.AppendLine(string.Format("### frame {0}: {1:0.0} ms", first + k, frameMs[k]));
			var walk = new ProfilerFrameDataIterator();
			walk.SetRoot(first + k, 0);
			bool into = true;
			int shown = 0;
			while (walk.Next(into) && shown < 60)
			{
				into = walk.durationMS >= 2.0;
				if (into)
				{
					sb.AppendLine(string.Format("  {0,8:0.0}  {1}{2}", walk.durationMS, new string(' ', 2 * Math.Max(0, walk.depth - 1)), walk.name));
					shown++;
				}
			}
		}

		sb.AppendLine();
		sb.AppendLine("## threads: busy ms per frame (top-level samples), then their biggest samples (inclusive ms per frame, calls per frame)");
		foreach (var kv in threadBusy.OrderByDescending(kv => kv.Value))
		{
			sb.AppendLine(string.Format("{0,-40} {1,8:0.00} ms", kv.Key, kv.Value / n));
		}
		foreach (var kv in threadSamples.Where(kv => threadBusy.ContainsKey(kv.Key) && threadBusy[kv.Key] / n >= 0.5)
			.OrderByDescending(kv => threadBusy[kv.Key]))
		{
			sb.AppendLine();
			sb.AppendLine("### " + kv.Key);
			sb.AppendLine("  by self time (ms per frame: self, inclusive; calls per frame)");
			foreach (var s in kv.Value.OrderByDescending(s => s.Value.self).Take(kv.Key == "Main Thread" ? 60 : 30))
			{
				sb.AppendLine(string.Format("  {0,8:0.00} {1,8:0.00} {2,8:0.0}/f  {3}", s.Value.self / n, s.Value.total / n,
					(double)s.Value.calls / n, s.Key));
			}
		}

		sb.AppendLine();
		sb.AppendLine("## callers of chosen samples (thread: the 4 samples around it; ms per frame, calls per frame, longest single ms)");
		foreach (var kv in callers.OrderBy(kv => kv.Key))
		{
			sb.AppendLine("### " + kv.Key);
			foreach (var c in kv.Value.OrderByDescending(c => kv.Key == "GC.Alloc" ? c.Value.calls : c.Value.total).Take(kv.Key == "GC.Alloc" ? 40 : 15))
			{
				sb.AppendLine(string.Format("  {0,8:0.000} {1,7:0.00}/f  max {2,7:0.00}  {3}", c.Value.total / n, (double)c.Value.calls / n, c.Value.self, c.Key));
			}
		}

		// Rendering and Memory statistics
		foreach (ProfilerArea area in new[] { ProfilerArea.Rendering, ProfilerArea.Memory, ProfilerArea.Physics })
		{
			sb.AppendLine();
			sb.AppendLine("## " + area + " statistics (mean / max over the frames)");
			foreach (string stat in ProfilerDriver.GetGraphStatisticsPropertiesForArea(area))
			{
				int id = ProfilerDriver.GetStatisticsIdentifier(stat);
				float[] values = new float[last - first + 1];
				float max;
				ProfilerDriver.GetStatisticsValues(id, first, 1f, values, out max);
				sb.AppendLine(string.Format("  {0,-36} mean {1,12:0.0}  max {2,12:0.0}", stat, values.Average(), values.Max()));
			}
			sb.AppendLine("  median frame's overview:");
			foreach (string line in ProfilerDriver.GetOverviewText(area, first + n / 2).Split('\n'))
			{
				sb.AppendLine("    " + line.TrimEnd());
			}
		}
		File.WriteAllText(output, sb.ToString());
	}

	private static void Close(List<KeyValuePair<int, Stat>> open, List<double> dur, List<double> child)
	{
		int i = open.Count - 1;
		open[i].Value.self += Math.Max(0.0, dur[i] - child[i]);
		open.RemoveAt(i);
		dur.RemoveAt(i);
		child.RemoveAt(i);
	}

	private static string Arg(string[] args, string name)
	{
		int i = Array.IndexOf(args, name);
		return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
	}
}
