using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// PS Vita Development builds only. A retail console shows no player log, so this keeps a short one in
// ux0:data/CODStrikeTeam/boot.txt, rewritten on every launch: what the player reports at startup, whether a new file
// could be created and deleted (see VitaPaths), every scene load, the first touches and button presses, and the first
// log lines (errors and exceptions with their stack, a repeated message three times, up to MaxLines in total). It
// also writes frames.txt: where the frame time goes, every ten seconds (see FrameWatcher). A release build does
// nothing here.
public static class VitaBootLog
{
#if UNITY_PSP2 && !UNITY_EDITOR
	private const int MaxLines = 400;

	private static string s_File;

	private static StringBuilder s_Text = new StringBuilder();

	private static int s_Lines;

	private static float s_LastFlush;

	private static bool s_Writing;

	// a message that repeats is kept MaxRepeats times; the count of the rest is written when the log is full or at
	// a scene load
	private const int MaxRepeats = 3;

	private static System.Collections.Generic.Dictionary<string, int> s_Seen = new System.Collections.Generic.Dictionary<string, int>();

#endif

	// This method has to exist in the editor's compile as well: the build takes its list of start-up methods from the
	// editor's script assemblies, and one that is inside "#if !UNITY_EDITOR" is never called in the player (seen on the
	// console). So only its body is conditional.
	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
	private static void Begin()
	{
#if UNITY_PSP2 && !UNITY_EDITOR
		if (!Debug.isDebugBuild)
		{
			return;
		}
		try
		{
			bool folderWasThere = Directory.Exists(VitaPaths.VitaFolder);
			string folder = VitaPaths.PersistentDataPath;
			s_File = folder + "/boot.txt";
			bool fileWasThere = File.Exists(s_File);
			VitaPaths.PrepareWrite(s_File);
#if ENABLE_IL2CPP
			string backend = "IL2CPP";
#else
			string backend = "Mono";
#endif
			Add("boot " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ", Unity " + Application.unityVersion + ", " + backend + ", " + Application.platform);
			Add("processors " + SystemInfo.processorCount + ", memory " + SystemInfo.systemMemorySize + " MB");
			Add("Application.persistentDataPath '" + Application.persistentDataPath + "', dataPath '" + Application.dataPath + "'");
			Add("folder " + folder + (folderWasThere ? " was there" : " was missing") + ", now " + (Directory.Exists(folder) ? "exists" : "MISSING"));
			Add("boot.txt " + (fileWasThere ? "was there" : "was missing") + ", after PrepareWrite " + (File.Exists(s_File) ? "exists" : "MISSING"));
			Flush();
			// a file that does not exist yet, on every launch: create, write, read back, delete
			string probe = folder + "/probe.tmp";
			try
			{
				bool probeWasThere = File.Exists(probe);
				VitaPaths.PrepareWrite(probe);
				File.WriteAllText(probe, "probe");
				string back = File.ReadAllText(probe);
				File.Delete(probe);
				Add("new file: " + (probeWasThere ? "left over from last run, " : string.Empty) + "written and read back '" + back + "', after File.Delete " + (File.Exists(probe) ? "STILL THERE" : "gone"));
			}
			catch (Exception e)
			{
				Add("new file FAILED: " + e.GetType().Name + " " + e.Message);
			}
			Flush();
			Application.logMessageReceived += OnLog;
			SceneManager.sceneLoaded += OnSceneLoaded;
			GameObject watcher = new GameObject("VitaBootLog input watcher");
			watcher.hideFlags = HideFlags.HideAndDontSave;
			UnityEngine.Object.DontDestroyOnLoad(watcher);
			watcher.AddComponent<InputWatcher>();
			watcher.AddComponent<FrameWatcher>();
		}
		catch (Exception)
		{
		}
#endif
	}

#if UNITY_PSP2 && !UNITY_EDITOR
	// The first few touches and button presses as Unity reports them (which buttons count as "any key", whether a
	// touch carries a tap count or moves the mouse), so that input that the game ignores can be told from input that
	// never arrives.
	private class InputWatcher : MonoBehaviour
	{
		private const int MaxEach = 8;

		private int m_Touches;

		private int m_Keys;

		private void Update()
		{
			if (m_Touches < MaxEach)
			{
				for (int i = 0; i < Input.touchCount; i++)
				{
					Touch touch = Input.GetTouch(i);
					if (touch.phase == TouchPhase.Began || touch.phase == TouchPhase.Ended)
					{
						m_Touches++;
						AddNow("touch " + touch.phase + " finger " + touch.fingerId + " at " + touch.position.x.ToString("F0") + "," + touch.position.y.ToString("F0") +
							", tapCount " + touch.tapCount + ", touches " + Input.touchCount + ", mouse button " + Input.GetMouseButton(0) + ", anyKey " + Input.anyKey);
					}
				}
			}
			if (m_Keys < MaxEach && Input.anyKeyDown)
			{
				m_Keys++;
				string which = string.Empty;
				for (KeyCode key = KeyCode.JoystickButton0; key <= KeyCode.JoystickButton19; key++)
				{
					if (Input.GetKeyDown(key))
					{
						which += " " + key;
					}
				}
				if (Input.GetMouseButtonDown(0))
				{
					which += " Mouse0";
				}
				AddNow("anyKeyDown:" + (which.Length > 0 ? which : " (no joystick or mouse button)") + ", touches " + Input.touchCount);
			}
			if (m_Touches >= MaxEach && m_Keys >= MaxEach)
			{
				enabled = false;
			}
		}

		private static void AddNow(string line)
		{
			if (s_Lines < MaxLines + 2 * MaxEach)
			{
				Add(Time.realtimeSinceStartup.ToString("F1") + " s " + line);
				Flush();
			}
		}
	}

	// Where the frame time goes, without a profiler attached: Unity's own profiler markers, read with Recorder (works
	// in a Development player), averaged over windows of WindowSeconds and written to frames.txt beside boot.txt.
	// One line per window: scene, frames per second, average and longest frame, then every marker that took 0.1 ms
	// or more per frame, in milliseconds per frame. Markers nest (Culling, Drawing and Camera.ImageEffects are inside
	// Camera.Render; everything is inside PlayerLoop), so the columns do not add up. Gfx.WaitForPresent is the main
	// thread waiting for the render thread and the GPU: when that is large, the GPU side is the limit.
	private class FrameWatcher : MonoBehaviour
	{
		private const float WindowSeconds = 10f;

		private const int MaxWindows = 240;

		private static readonly string[] Names =
		{
			"PlayerLoop", "BehaviourUpdate", "LateBehaviourUpdate", "FixedBehaviourUpdate", "CoroutinesDelayedCalls",
			"Physics.Processing", "Physics.Simulate", "Physics.FetchResults", "Physics.Raycast",
			"Animators.Update", "Animation.Update", "Director.ProcessFrame", "MeshSkinning.Update",
			"PostLateUpdate.UpdateAllRenderers", "PostLateUpdate.UpdateAllSkinnedMeshes",
			"Camera.Render", "Culling", "Drawing", "Camera.ImageEffects", "Graphics.Blit", "BatchRenderer.Flush",
			"Shadows.RenderShadowMap", "Render.OpaqueGeometry", "Render.TransparentGeometry", "MeshSkinning.Render",
			"Gfx.WaitForPresent", "Graphics.PresentAndSync", "WaitForTargetFPS",
			"GUI.Repaint", "ParticleSystem.Update", "ParticleSystem.Draw", "AudioManager.Update", "NavMeshManager",
			"GC.Collect", "Loading.UpdatePreloading"
		};

		private UnityEngine.Profiling.Recorder[] m_Recorders;

		private long[] m_Nanoseconds;

		private int[] m_Calls;

		private string m_File;

		private StringBuilder m_Text = new StringBuilder();

		private float m_WindowStart;

		private float m_Longest;

		private int m_Frames;

		private int m_Windows;

		private bool m_SkipFrame;

		private void Start()
		{
			m_Recorders = new UnityEngine.Profiling.Recorder[Names.Length];
			m_Nanoseconds = new long[Names.Length];
			m_Calls = new int[Names.Length];
			int valid = 0;
			for (int i = 0; i < Names.Length; i++)
			{
				m_Recorders[i] = UnityEngine.Profiling.Recorder.Get(Names[i]);
				m_Recorders[i].enabled = true;
				if (m_Recorders[i].isValid)
				{
					valid++;
				}
			}
			m_File = VitaPaths.PersistentDataPath + "/frames.txt";
			m_Text.Append("frame times, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ", windows of " + WindowSeconds + " s, " + valid + " of " + Names.Length + " markers known to this player; ms per frame, (n) = calls per frame\r\n");
			try
			{
				VitaPaths.PrepareWrite(m_File);
			}
			catch (Exception)
			{
			}
			m_WindowStart = Time.realtimeSinceStartup;
		}

		private void Update()
		{
			// the recorders hold the frame before this one
			for (int i = 0; i < m_Recorders.Length; i++)
			{
				m_Nanoseconds[i] += m_Recorders[i].elapsedNanoseconds;
				m_Calls[i] += m_Recorders[i].sampleBlockCount;
			}
			m_Frames++;
			if (m_SkipFrame)
			{
				// the frame in which the file was written
				m_SkipFrame = false;
			}
			else if (Time.unscaledDeltaTime > m_Longest)
			{
				m_Longest = Time.unscaledDeltaTime;
			}
			float seconds = Time.realtimeSinceStartup - m_WindowStart;
			if (seconds < WindowSeconds)
			{
				return;
			}
			m_Text.Append(Time.realtimeSinceStartup.ToString("F0")).Append(" s ").Append(SceneManager.GetActiveScene().name);
			m_Text.Append(": ").Append((m_Frames / seconds).ToString("F1")).Append(" fps, frame ").Append((seconds * 1000f / m_Frames).ToString("F1"));
			m_Text.Append(" ms, longest ").Append((m_Longest * 1000f).ToString("F0")).Append(" ms |");
			for (int i = 0; i < Names.Length; i++)
			{
				float ms = m_Nanoseconds[i] / 1000000f / m_Frames;
				if (ms >= 0.1f)
				{
					m_Text.Append(' ').Append(Names[i]).Append(' ').Append(ms.ToString("F1"));
					float calls = (float)m_Calls[i] / m_Frames;
					if (calls >= 1.5f)
					{
						m_Text.Append('(').Append(calls.ToString("F0")).Append(')');
					}
					m_Text.Append(',');
				}
				m_Nanoseconds[i] = 0;
				m_Calls[i] = 0;
			}
			m_Text.Append("\r\n");
			try
			{
				File.WriteAllText(m_File, m_Text.ToString());
			}
			catch (Exception)
			{
			}
			m_Frames = 0;
			m_Longest = 0f;
			m_SkipFrame = true;
			m_WindowStart = Time.realtimeSinceStartup;
			m_Windows++;
			if (m_Windows >= MaxWindows)
			{
				for (int i = 0; i < m_Recorders.Length; i++)
				{
					m_Recorders[i].enabled = false;
				}
				enabled = false;
			}
		}
	}

	private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
	{
		Add(Time.realtimeSinceStartup.ToString("F1") + " s scene " + scene.name + " (" + mode + ")");
		if (mode == LoadSceneMode.Single)
		{
			AddRepeats();
		}
		Flush();
	}

	private static void OnLog(string message, string stack, LogType type)
	{
		if (s_Writing || s_Lines >= MaxLines)
		{
			return;
		}
		int seen;
		s_Seen.TryGetValue(message, out seen);
		s_Seen[message] = seen + 1;
		if (seen >= MaxRepeats)
		{
			return;
		}
		bool serious = type != LogType.Log && type != LogType.Warning;
		Add(Time.realtimeSinceStartup.ToString("F1") + " s " + type + ": " + message + ((serious && !string.IsNullOrEmpty(stack)) ? ("\n" + stack) : string.Empty));
		if (s_Lines == MaxLines)
		{
			Add("(no more lines kept)");
			AddRepeats();
			serious = true;
		}
		if (serious || Time.realtimeSinceStartup - s_LastFlush > 1f)
		{
			Flush();
		}
	}

	private static void AddRepeats()
	{
		foreach (System.Collections.Generic.KeyValuePair<string, int> pair in s_Seen)
		{
			if (pair.Value > MaxRepeats)
			{
				string first = pair.Key.Length > 120 ? pair.Key.Substring(0, 120) : pair.Key;
				Add("  " + pair.Value + " times so far: " + first.Replace("\n", " "));
			}
		}
	}

	private static void Add(string line)
	{
		s_Text.Append(line).Append("\r\n");
		s_Lines++;
	}

	private static void Flush()
	{
		if (s_Writing || s_File == null)
		{
			return;
		}
		s_Writing = true;
		try
		{
			File.WriteAllText(s_File, s_Text.ToString());
		}
		catch (Exception)
		{
		}
		s_LastFlush = Time.realtimeSinceStartup;
		s_Writing = false;
	}
#endif
}
