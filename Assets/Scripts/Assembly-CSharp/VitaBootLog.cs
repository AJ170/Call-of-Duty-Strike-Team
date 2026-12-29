using System;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// PS Vita Development builds only. A retail console shows no player log, so this keeps a short one in
// ux0:data/CODStrikeTeam/boot.txt, rewritten on every launch: what the player reports at startup, whether a new file
// could be created and deleted (see VitaPaths), every scene load, the first touches and button presses, and the first
// log lines (errors and exceptions with their stack, a repeated message three times, up to MaxLines in total). It
// also writes frames.txt: where the frame time goes, every ten seconds (see FrameWatcher), and starts a mission by
// itself when autostart.txt asks for one (see AutoStart; used by Tools/VitaDevKit/vita_playtest.py). A release build
// does nothing here.
public static class VitaBootLog
{
#if UNITY_PSP2 && !UNITY_EDITOR
	private const int MaxLines = 400;

	private static string s_File;

	private static StringBuilder s_Text = new StringBuilder();

	private static int s_Lines;

	private static float s_LastFlush;

	private static bool s_Writing;

	private static bool s_NoHalos;

	// auto-start word "ab": windows of the frame log take turns with VitaPerf on and off, and with and without the
	// profiler recorders, whose own cost would otherwise be part of every number
	private static bool s_Compare;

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
		// a release player logs only when a test run has left its start file
		if (!Debug.isDebugBuild && !File.Exists(VitaPaths.PersistentDataPath + "/autostart.txt"))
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
			Add((Debug.isDebugBuild ? "Development" : "RELEASE") + " player, boot " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ", Unity " + Application.unityVersion + ", " + backend + ", " + Application.platform);
			Add("processors " + SystemInfo.processorCount + ", memory " + SystemInfo.systemMemorySize + " MB");
			Add("graphics '" + SystemInfo.graphicsDeviceName + "', render thread " + (SystemInfo.graphicsMultiThreaded ? "yes" : "NO")
				+ ", fixed step " + Time.fixedDeltaTime.ToString("F3") + " s, longest step " + Time.maximumDeltaTime.ToString("F2") + " s, physics auto sync " + Physics.autoSyncTransforms
				+ ", vsync " + QualitySettings.vSyncCount + ", target fps " + Application.targetFrameRate + ", quality " + QualitySettings.GetQualityLevel() + " '" + QualitySettings.names[QualitySettings.GetQualityLevel()] + "'");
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
			ReadAutoStart(folder, watcher);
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
			if (s_Compare)
			{
				return;
			}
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
			// every button the first time it goes down, and every axis the first time it is pushed each way: one
			// session of play gives the console's whole numbering
			if (Input.anyKeyDown)
			{
				string which = string.Empty;
				for (int i = 0; i < m_ButtonSeen.Length; i++)
				{
					if (!m_ButtonSeen[i] && Input.GetKeyDown(KeyCode.JoystickButton0 + i))
					{
						m_ButtonSeen[i] = true;
						which += " JoystickButton" + i;
					}
				}
				if (which.Length > 0)
				{
					AddNow("first press:" + which + ", touches " + Input.touchCount + ", axes" + Axes());
				}
				else if (m_Keys < MaxEach)
				{
					m_Keys++;
					AddNow("anyKeyDown:" + (Input.GetMouseButtonDown(0) ? " Mouse0" : " (no new joystick button)") + ", touches " + Input.touchCount);
				}
			}
			for (int i = 0; i < AxisNames.Length; i++)
			{
				float value = Input.GetAxisRaw(AxisNames[i]);
				int way = value > 0.6f ? 0 : (value < -0.6f ? 1 : -1);
				if (way >= 0 && !m_AxisSeen[i * 2 + way])
				{
					m_AxisSeen[i * 2 + way] = true;
					AddNow("first push: axis " + i + (way == 0 ? " positive" : " negative") + ", axes" + Axes());
				}
			}
		}

		// the input settings' AndAxis1 to AndAxis6 are the joystick's axes 0 to 5, nearly raw
		private static readonly string[] AxisNames = new string[6] { "AndAxis1", "AndAxis2", "AndAxis3", "AndAxis4", "AndAxis5", "AndAxis6" };

		private readonly bool[] m_ButtonSeen = new bool[20];

		private readonly bool[] m_AxisSeen = new bool[12];

		private static string Axes()
		{
			string text = string.Empty;
			for (int i = 0; i < AxisNames.Length; i++)
			{
				text += " " + Input.GetAxisRaw(AxisNames[i]).ToString("F2");
			}
			return text;
		}

		private static void AddNow(string line)
		{
			// not held back when the log is full: there are at most 2 * MaxEach + 32 of these lines
			Add(Time.realtimeSinceStartup.ToString("F1") + " s " + line);
			Flush();
		}
	}

	// An unattended run. A file autostart.txt beside boot.txt holds one line: a mission scene's name (for example
	// 01_Arc_Mission_S1_Baked), then optionally "invulnerable" (the player's soldiers cannot be hurt) and "combat"
	// (every enemy is told where the player's soldiers are, the way the game's own spotting does). The file is
	// deleted as soon as it is read, so the next launch by hand is a normal one.
	private static void ReadAutoStart(string folder, GameObject watcher)
	{
		string file = folder + "/autostart.txt";
		if (!File.Exists(file))
		{
			return;
		}
		string text = string.Empty;
		try
		{
			text = File.ReadAllText(file);
			File.Delete(file);
			if (File.Exists(file))
			{
				File.WriteAllText(file, string.Empty);
			}
		}
		catch (Exception e)
		{
			Add("[autostart] autostart.txt: " + e.GetType().Name + " " + e.Message);
		}
		string scene = null;
		bool invulnerable = false;
		bool combat = false;
		bool profile = false;
		foreach (string word in text.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
		{
			long number;
			if (word == "nocull")
			{
				// leave every sound playing, to measure what culling the inaudible ones saves
				SoundManager.SoundInstance.CullInaudible = false;
				Add("[autostart] inaudible sounds are not culled in this run");
			}
			else if (word == "occlusion")
			{
				// cameras use the baked occlusion query again (the Vita default is off), to compare
				CameraManager.VitaUseOcclusionCulling = true;
				Add("[autostart] cameras use occlusion culling in this run");
			}
			else if (word == "ab")
			{
				s_Compare = true;
				Add("[autostart] VitaPerf and the recorders are switched on and off in turn in this run");
			}
			else if (word == "nohalos")
			{
				// test only: lamp halos off, to see whether the render thread's ScheduleGeometryJobs time goes with them
				s_NoHalos = true;
				Add("[autostart] lamp halos are switched off in this run (test only, the picture is not the game's)");
			}
			else if (word == "meshblit")
			{
				PostProcessGFXInterface.VitaMeshBlit = true;
				Add("[autostart] the glow passes draw a static square instead of Graphics.Blit in this run");
			}
			else if (word == "invulnerable")
			{
				invulnerable = true;
			}
			else if (word == "combat")
			{
				combat = true;
			}
			else if (word == "profile")
			{
				profile = true;
			}
			else if (scene == null && !long.TryParse(word, out number))
			{
				scene = word;
			}
		}
		if (scene == null)
		{
			Add("[autostart] autostart.txt names no scene; normal launch");
			Flush();
			return;
		}
		Add("[autostart] asked for " + scene + (invulnerable ? ", invulnerable" : string.Empty) + (combat ? ", combat" : string.Empty) + "; autostart.txt " + (File.Exists(file) ? "emptied" : "deleted"));
		Flush();
		AutoStart auto = watcher.AddComponent<AutoStart>();
		auto.Scene = scene;
		auto.Invulnerable = invulnerable;
		auto.Combat = combat;
		auto.Profile = profile;
	}

	private class AutoStart : MonoBehaviour
	{
		public string Scene;

		// how much the cameras draw, a few times during the run: the number to compare when a culling setting changes
		private System.Collections.IEnumerator VisibleCensus()
		{
			if (s_NoHalos)
			{
				int halos = 0;
				foreach (Transform t in UnityEngine.Object.FindObjectsOfType<Transform>())
				{
					Behaviour halo = t.GetComponent("Halo") as Behaviour;
					if (halo != null && halo.enabled)
					{
						halo.enabled = false;
						halos++;
					}
				}
				Say("halos switched off: " + halos);
			}
			for (int round = 0; round < 6; round++)
			{
				yield return new WaitForSeconds(20f);
				if (round == 0)
				{
					// Which physics bodies there are and which of them move: every moving one costs each physics step.
					Rigidbody[] bodies = UnityEngine.Object.FindObjectsOfType<Rigidbody>();
					Vector3[] before = new Vector3[bodies.Length];
					int[] moved = new int[bodies.Length];
					for (int i = 0; i < bodies.Length; i++)
					{
						before[i] = bodies[i].transform.position;
					}
					for (int f = 0; f < 30; f++)
					{
						yield return null;
						for (int i = 0; i < bodies.Length; i++)
						{
							if (bodies[i] != null && bodies[i].transform.position != before[i])
							{
								before[i] = bodies[i].transform.position;
								moved[i]++;
							}
						}
					}
					System.Collections.Generic.Dictionary<string, int> kinds = new System.Collections.Generic.Dictionary<string, int>();
					for (int i = 0; i < bodies.Length; i++)
					{
						if (bodies[i] == null)
						{
							continue;
						}
						string kind = bodies[i].name + (bodies[i].isKinematic ? " kinematic" : " free") + (bodies[i].IsSleeping() ? " asleep" : " awake") + (moved[i] > 5 ? " moving" : " still");
						int n;
						kinds.TryGetValue(kind, out n);
						kinds[kind] = n + 1;
					}
					StringBuilder list = new StringBuilder();
					foreach (System.Collections.Generic.KeyValuePair<string, int> pair in kinds)
					{
						list.Append(' ').Append(pair.Value).Append(" x ").Append(pair.Key).Append(';');
					}
					Say("physics bodies: " + bodies.Length + ":" + list);
				}
				if (round == 1)
				{
					// Which renderers move while nothing happens: each one has its bounds worked out again every frame.
					Renderer[] watched = UnityEngine.Object.FindObjectsOfType<Renderer>();
					Vector3[] was = new Vector3[watched.Length];
					int[] moves = new int[watched.Length];
					for (int i = 0; i < watched.Length; i++)
					{
						was[i] = watched[i].transform.position;
					}
					const int frames = 30;
					for (int f = 0; f < frames; f++)
					{
						yield return null;
						for (int i = 0; i < watched.Length; i++)
						{
							if (watched[i] == null)
							{
								continue;
							}
							Vector3 now = watched[i].transform.position;
							if (now != was[i])
							{
								moves[i]++;
								was[i] = now;
							}
						}
					}
					System.Collections.Generic.Dictionary<string, int> byType = new System.Collections.Generic.Dictionary<string, int>();
					StringBuilder names = new StringBuilder();
					int moving = 0;
					int listed = 0;
					for (int i = 0; i < watched.Length; i++)
					{
						if (watched[i] == null || moves[i] < frames / 2)
						{
							continue;
						}
						moving++;
						string type = watched[i].GetType().Name + (watched[i].isVisible ? " seen" : " unseen");
						int n;
						byType.TryGetValue(type, out n);
						byType[type] = n + 1;
						if (listed < 25)
						{
							listed++;
							Transform t = watched[i].transform;
							names.Append(' ').Append(t.root.name).Append('/').Append(t.name).Append(';');
						}
					}
					StringBuilder types = new StringBuilder();
					foreach (System.Collections.Generic.KeyValuePair<string, int> pair in byType)
					{
						types.Append(' ').Append(pair.Key).Append(' ').Append(pair.Value).Append(',');
					}
					Say("renderers that moved in most of " + frames + " frames: " + moving + " of " + watched.Length + ":" + types + " first ones:" + names);
				}
				int all = 0;
				int visible = 0;
				int batched = 0;
				int big = 0;
				float area = 0f;
				foreach (Renderer renderer in UnityEngine.Object.FindObjectsOfType<Renderer>())
				{
					all++;
					if (renderer.enabled && renderer.isVisible)
					{
						visible++;
						if (renderer.isPartOfStaticBatch)
						{
							batched++;
						}
						Vector3 size = renderer.bounds.size;
						if (size.x > 10f || size.y > 10f || size.z > 10f)
						{
							big++;
						}
						area += size.x * size.z;
					}
				}
				Camera main = null;
				foreach (Camera camera in Camera.allCameras)
				{
					if (main == null || camera.depth < main.depth)
					{
						main = camera;
					}
				}
				int actors = 0;
				int players = 0;
				foreach (Actor actor in UnityEngine.Object.FindObjectsOfType<Actor>())
				{
					actors++;
					if (actor.awareness != null && actor.awareness.faction == FactionHelper.Category.Player)
					{
						players++;
					}
				}
				Say("actors " + actors + ", the player's " + players + ", time scale " + Time.timeScale.ToString("F2"));
				Say("visible renderers " + visible + " of " + all + " (static-batched " + batched + ", over 10 m " + big + ", ground area " + area.ToString("F0") + " m2)"
					+ (main != null ? "; " + main.name + " at " + main.transform.position.ToString("F0") + " facing " + main.transform.forward.ToString("F1") + ", occlusion " + (main.useOcclusionCulling ? "on" : "off") : string.Empty));
			}
		}

		public bool Invulnerable;

		public bool Combat;

		// "profile": 30 s into the mission, Unity's own profiler records ProfileFrames frames into profile.raw beside
		// boot.txt (every thread, every script call); Tools > PS Vita > Dump a profile reads it on the PC.
		public bool Profile;

		private const int ProfileFrames = 150;

		private System.Collections.IEnumerator Record()
		{
			// in a firefight run, wait until the fight is going
			yield return new WaitForSeconds(Combat ? 70f : 30f);
			string file = VitaPaths.PersistentDataPath + "/profile";
			try
			{
				VitaPaths.PrepareWrite(file);
				VitaPaths.PrepareWrite(file + ".raw");
			}
			catch (Exception)
			{
			}
			UnityEngine.Profiling.Profiler.logFile = file;
			UnityEngine.Profiling.Profiler.enableBinaryLog = true;
			UnityEngine.Profiling.Profiler.enabled = true;
			Say("profiler recording " + ProfileFrames + " frames to " + file + ".raw");
			int first = Time.frameCount;
			float begun = Time.realtimeSinceStartup;
			while (Time.frameCount - first < ProfileFrames)
			{
				yield return null;
			}
			UnityEngine.Profiling.Profiler.enabled = false;
			UnityEngine.Profiling.Profiler.enableBinaryLog = false;
			UnityEngine.Profiling.Profiler.logFile = string.Empty;
			yield return null;
			string sizes = string.Empty;
			foreach (string name in new string[] { file, file + ".raw" })
			{
				if (File.Exists(name))
				{
					sizes += " " + name + " " + new FileInfo(name).Length + " bytes";
				}
			}
			Say("profiler stopped after " + (Time.realtimeSinceStartup - begun).ToString("F1") + " s:" + (sizes.Length > 0 ? sizes : " NO FILE"));
		}

		private static void Say(string line)
		{
			Add(Time.realtimeSinceStartup.ToString("F1") + " s [autostart] " + line);
			Flush();
		}

		private System.Collections.IEnumerator Start()
		{
			// the front end: the splash screen (the globe loads on top of it) with the game's managers alive, for 10 s
			float begun = Time.realtimeSinceStartup;
			float since = -1f;
			while (true)
			{
				string level = SceneManager.GetActiveScene().name;
				bool frontEnd = (level == "Splash" || level.StartsWith("GlobeSelect")) && ActStructure.Instance != null && MissionListings.Instance != null;
				if (!frontEnd)
				{
					since = -1f;
				}
				else if (since < 0f)
				{
					since = Time.realtimeSinceStartup;
				}
				else if (Time.realtimeSinceStartup - since > 10f)
				{
					break;
				}
				if (Time.realtimeSinceStartup - begun > 240f)
				{
					Say("FAILED: no front end after 240 s, scene " + level);
					yield break;
				}
				yield return null;
			}
			// As the game's own mission screen does before it loads (MissionOverviewController.DelayedLoadMission): put the
			// front end away, or its title bar and news ticker stay up and keep updating over the mission.
			FrontEndController frontEndController = FrontEndController.Instance;
			if (frontEndController != null)
			{
				bool asked = false;
				try
				{
					frontEndController.TransitionTo(ScreenID.None);
					asked = true;
				}
				catch (Exception e)
				{
					Say("front end not put away: " + e.GetType().Name + " " + e.Message);
				}
				float waited = Time.realtimeSinceStartup;
				while (asked && frontEndController != null && frontEndController.IsBusy && Time.realtimeSinceStartup - waited < 8f)
				{
					yield return null;
				}
				Say("front end put away: " + (asked ? "yes" : "no") + ", after " + (Time.realtimeSinceStartup - waited).ToString("F1") + " s");
			}
			GameSettings.LaunchedFromGlobe = true;
			string full = null;
			try
			{
				int section;
				MissionListings.eMissionID id = MissionListings.Instance.FindIDAndSectionForScene(Scene, out section);
				if (section < 0)
				{
					Say("FAILED: " + Scene + " is not in the mission list");
					yield break;
				}
				GameSettings.DisableLoadoutAndBriefing = true;
				ActStructure.Instance.MissionStart(id, DifficultyMode.Regular, section);
				full = MissionListings.Instance.Mission(id).Sections[section].SceneName;
				Say("starting mission " + id + " section " + section + ", scene " + full + ", from " + SceneManager.GetActiveScene().name);
				SceneLoader.AsyncLoadSceneWithLoadingScreen(full);
			}
			catch (Exception e)
			{
				Say("FAILED: " + e.GetType().Name + " " + e.Message);
				yield break;
			}
			// in the mission: its scene is the active one and the HUD is a play HUD (after the opening cutscene)
			begun = Time.realtimeSinceStartup;
			since = -1f;
			string last = null;
			while (true)
			{
				GameSettings.DisableLoadoutAndBriefing = true;
				string level = SceneManager.GetActiveScene().name;
				HudStateController hud = HudStateController.Instance;
				string state = level + ", hud " + (hud != null ? hud.State.ToString() : "none");
				if (state != last)
				{
					last = state;
					Say("now in " + state);
				}
				bool play = level.StartsWith(Scene) && hud != null && (hud.State == HudStateController.HudState.TPP || hud.State == HudStateController.HudState.FPP
					|| hud.State == HudStateController.HudState.FPPLockedMountedWeapon || hud.State == HudStateController.HudState.Strategy);
				if (!play)
				{
					since = -1f;
				}
				else if (since < 0f)
				{
					since = Time.realtimeSinceStartup;
				}
				else if (Time.realtimeSinceStartup - since > 3f)
				{
					break;
				}
				if (Time.realtimeSinceStartup - begun > 400f)
				{
					Say("FAILED: not playing 400 s after the load began, " + state);
					yield break;
				}
				yield return null;
			}
			int soldiers = 0;
			int mine = 0;
			foreach (Actor actor in UnityEngine.Object.FindObjectsOfType<Actor>())
			{
				soldiers++;
				if (actor.behaviour != null && actor.behaviour.PlayerControlled)
				{
					mine++;
					if (Invulnerable && actor.health != null)
					{
						actor.health.Invulnerable = true;
					}
				}
			}
			Say("in mission " + SceneManager.GetActiveScene().name + ", hud " + HudStateController.Instance.State + ", soldiers " + soldiers + ", the player's " + mine
				+ ", time scale " + Time.timeScale.ToString("F2"));
			if (Profile)
			{
				StartCoroutine(Record());
			}
			StartCoroutine(VisibleCensus());
			// what the frame is made of, once: the cameras, and how much there is to draw
			try
			{
				string cameras = string.Empty;
				foreach (Camera camera in Camera.allCameras)
				{
					cameras += " " + camera.name + "(depth " + camera.depth + ", mask " + camera.cullingMask.ToString("X") + ", clear " + camera.clearFlags + ", far " + camera.farClipPlane.ToString("F0")
						+ (camera.targetTexture != null ? ", to " + camera.targetTexture.width + "x" + camera.targetTexture.height : string.Empty) + ")";
				}
				Say("cameras:" + cameras);
				int renderers = 0;
				int visible = 0;
				int skinned = 0;
				int skinnedVisible = 0;
				foreach (Renderer renderer in UnityEngine.Object.FindObjectsOfType<Renderer>())
				{
					bool seen = renderer.enabled && renderer.isVisible;
					renderers++;
					if (seen)
					{
						visible++;
					}
					if (renderer is SkinnedMeshRenderer)
					{
						skinned++;
						if (seen)
						{
							skinnedVisible++;
						}
					}
				}
				Say("renderers " + renderers + ", visible to some camera " + visible + "; skinned " + skinned + ", visible " + skinnedVisible
					+ "; lights " + UnityEngine.Object.FindObjectsOfType<Light>().Length + ", particle systems " + UnityEngine.Object.FindObjectsOfType<ParticleSystem>().Length
					+ ", legacy animations " + UnityEngine.Object.FindObjectsOfType<Animation>().Length + ", audio sources " + UnityEngine.Object.FindObjectsOfType<AudioSource>().Length
					+ ", rigidbodies " + UnityEngine.Object.FindObjectsOfType<Rigidbody>().Length + ", colliders " + UnityEngine.Object.FindObjectsOfType<Collider>().Length);
				// which audio sources the engine updates every frame (enabled, on an active object), and whether each
				// could be heard: the answer decides what a culling rule may touch
				AudioListener listener = UnityEngine.Object.FindObjectOfType<AudioListener>();
				Vector3 ear = listener != null ? listener.transform.position : Vector3.zero;
				AudioSource[] sources = UnityEngine.Object.FindObjectsOfType<AudioSource>();
				int live = 0;
				for (int i = 0; i < sources.Length; i++)
				{
					AudioSource a = sources[i];
					if (!a.enabled || !a.gameObject.activeInHierarchy)
					{
						continue;
					}
					live++;
					Say("audio " + a.gameObject.name + (a.transform.parent != null ? " <" + a.transform.parent.name : "") + ": clip " + (a.clip != null ? a.clip.name : "none")
						+ (a.isPlaying ? ", playing" : ", silent") + (a.loop ? ", loop" : "") + ", 3D " + a.spatialBlend.ToString("F1") + ", " + a.rolloffMode
						+ " " + a.minDistance.ToString("F0") + "-" + a.maxDistance.ToString("F0") + " m, volume " + a.volume.ToString("F2") + (a.mute ? " muted" : "")
						+ ", " + (a.transform.position - ear).magnitude.ToString("F0") + " m away");
				}
				Say("audio: " + live + " of " + sources.Length + " sources are updated every frame, " + SoundManager.SoundInstance.CulledNow + " culled as inaudible");
			}
			catch (Exception e)
			{
				Say("scene count failed: " + e.GetType().Name + " " + e.Message);
			}
			if (Combat)
			{
				yield return StartCoroutine(Firefight());
			}
		}

		// "combat": a firefight on demand, so the console can be measured while the game is busy. The mission's own
		// script is left to bring the player's squad in for 12 s; if it has not (the opening cutscene never ends
		// in an unattended run), every spawner in the scene is made to spawn: the player's soldiers first, then
		// enemies until 6 actor slots are left. Everybody is then told where their enemies are every 3 s, the camera
		// is put on the squad, and nobody can die for the first 60 s (a steady fight to measure); after that the
		// enemies can be killed, which adds deaths and ragdolls.
		private System.Collections.IEnumerator Firefight()
		{
			yield return new WaitForSeconds(12f);
			int mine = CountFaction(true);
			string why = "gameplay started " + (GameController.Instance != null && GameController.Instance.GameplayStarted)
				+ ", in a cinematic " + CinematicHelper.IsInCinematic
				+ ", section activated " + (SectionManager.GetSectionManager() == null ? "no manager" : SectionManager.GetSectionManager().SectionActivated.ToString());
			Spawner[] spawners = UnityEngine.Object.FindObjectsOfType<Spawner>();
			int forPlayer = 0;
			int unspawned = 0;
			foreach (Spawner spawner in spawners)
			{
				if (spawner.Spawn != null && spawner.Spawn.PlayerControlled)
				{
					forPlayer++;
				}
				if (spawner.spawned == null)
				{
					unspawned++;
				}
			}
			Say("firefight: the player's soldiers " + mine + "; " + why + "; spawners " + spawners.Length + " (for the player " + forPlayer + ", not spawned yet " + unspawned + ")");
			if (CinematicHelper.IsInCinematic)
			{
				try
				{
					CinematicHelper.End(true, false, true, true, false);
					Say("firefight: cinematic ended by the test");
				}
				catch (Exception e)
				{
					Say("firefight: ending the cinematic failed: " + e.GetType().Name + " " + e.Message);
				}
				yield return new WaitForSeconds(1f);
			}
			for (int pass = 0; pass < 2; pass++)
			{
				// pass 0 the player's soldiers, pass 1 the enemies
				int made = 0;
				int failed = 0;
				foreach (Spawner spawner in spawners)
				{
					if (spawner == null || spawner.Spawn == null || spawner.spawned != null || spawner.Spawn.PlayerControlled != (pass == 0))
					{
						continue;
					}
					if (pass == 0 && mine > 0)
					{
						continue;
					}
					if (GKM.AvailableSpawnSlots() <= 6)
					{
						break;
					}
					try
					{
						spawner.ProcessSpawn();
						made++;
					}
					catch (Exception e)
					{
						failed++;
						if (failed <= 3)
						{
							Say("firefight: spawner " + spawner.name + " failed: " + e.GetType().Name + " " + e.Message);
						}
					}
					yield return null;
					yield return null;
				}
				Say("firefight: " + (pass == 0 ? "player soldiers" : "enemies") + " spawned by the test " + made + ", failed " + failed + ", actor slots left " + GKM.AvailableSpawnSlots());
				if (pass == 0)
				{
					// The mission's tutorial steps expect a soldier in first person as soon as the squad exists.
					EnterFirstPerson();
					yield return new WaitForSeconds(1f);
				}
			}
			try
			{
				if (GameplayController.Instance() != null)
				{
					GameplayController.Instance().EnableInput();
					GameplayController.Instance().SelectAll();
				}
			}
			catch (Exception e)
			{
				Say("firefight: selecting the squad failed: " + e.GetType().Name + " " + e.Message);
			}
			float begun = Time.realtimeSinceStartup;
			int round = 0;
			while (true)
			{
				bool steady = Time.realtimeSinceStartup - begun < 60f;
				Actor[] all = UnityEngine.Object.FindObjectsOfType<Actor>();
				Vector3 centre = Vector3.zero;
				int players = 0;
				int enemies = 0;
				int alerted = 0;
				foreach (Actor p in all)
				{
					if (p.awareness == null)
					{
						continue;
					}
					bool player = p.awareness.faction == FactionHelper.Category.Player;
					if (player)
					{
						players++;
						centre += p.transform.position;
					}
					else if (FactionHelper.AreEnemies(FactionHelper.Category.Player, p.awareness.faction))
					{
						enemies++;
						if (p.behaviour != null && p.behaviour.InActiveAlertState())
						{
							alerted++;
						}
					}
					if (p.health != null && (player ? Invulnerable : true))
					{
						p.health.Invulnerable = player || steady;
					}
					if (p.behaviour != null)
					{
						p.behaviour.aggressive = true;
					}
					if (!player)
					{
						continue;
					}
					foreach (Actor e in all)
					{
						if (e == p || e.awareness == null || !FactionHelper.AreEnemies(p.awareness.faction, e.awareness.faction))
						{
							continue;
						}
						try
						{
							e.awareness.BecomeAware(p);
							p.awareness.BecomeAware(e);
						}
						catch (Exception)
						{
						}
					}
				}
				if (players > 0 && round % 5 == 0)
				{
					centre /= players;
					try
					{
						CameraController controller = CameraManager.Instance.PlayCameraController;
						NavMeshCamera nav = controller != null ? controller.CurrentCameraBase as NavMeshCamera : null;
						if (nav == null && controller != null)
						{
							nav = controller.StartCamera as NavMeshCamera;
						}
						bool first = GameController.Instance != null && GameController.Instance.IsFirstPerson;
						if (nav != null && !first)
						{
							nav.FocusOnPoint(centre);
						}
						Say("firefight: " + players + " of the player's, " + enemies + " enemies (" + alerted + " alerted), " + (steady ? "nobody can die" : "enemies can die")
							+ ", squad at " + centre.ToString("F0") + ", camera " + (first ? "first person" : nav != null ? "put on it" : "NOT a play camera") + ", in a cinematic " + CinematicHelper.IsInCinematic);
					}
					catch (Exception e)
					{
						Say("firefight: camera: " + e.GetType().Name + " " + e.Message);
					}
				}
				round++;
				yield return new WaitForSeconds(3f);
			}
		}

		private static void EnterFirstPerson()
		{
			try
			{
				GameController game = GameController.Instance;
				if (game == null || game.IsFirstPerson)
				{
					Say("firefight: first person already " + (game != null));
					return;
				}
				foreach (Actor actor in UnityEngine.Object.FindObjectsOfType<Actor>())
				{
					if (actor.awareness != null && actor.awareness.faction == FactionHelper.Category.Player
						&& actor.behaviour != null && actor.behaviour.PlayerControlled && actor.realCharacter != null)
					{
						game.SwitchToFirstPerson(actor, false);
						Say("firefight: first person on " + actor.name + ": " + (game.mFirstPersonActor == actor));
						return;
					}
				}
				Say("firefight: no soldier of the player's to put in first person");
			}
			catch (Exception e)
			{
				Say("firefight: first person failed: " + e.GetType().Name + " " + e.Message);
			}
		}

		private static int CountFaction(bool player)
		{
			int count = 0;
			foreach (Actor actor in UnityEngine.Object.FindObjectsOfType<Actor>())
			{
				if (actor.awareness != null && (actor.awareness.faction == FactionHelper.Category.Player) == player)
				{
					count++;
				}
			}
			return count;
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
			"GC.Collect", "Loading.UpdatePreloading",
			// the engine's own per-frame work on the main thread, for the question of what can leave it
			"TransformChangedDispatch", "UpdateRendererBoundingVolumes", "FinalizeUpdateRendererBoundingVolumes",
			"SkinnedMeshFinalizeUpdate", "SceneCulling", "CullSendEvents", "PrepareSceneNodes", "CullResults.CreateSharedRendererScene",
			"RenderForward.RenderLoopJob", "Render.Mesh", "Material.SetPassUncached", "RenderTexture.SetActive",
			"Physics.SyncColliderTransform", "Physics.SyncRigidbodyTransform", "Physics.UpdateBodies", "Physics.Interpolation",
			"PreUpdate.AIUpdate", "Crowd.Pathfinding", "SynchronizeAgentTransformsToSimulation", "SynchronizeSimulationToAgentTransforms",
			"AudioSource.Update", "PreUpdate.SendMouseEvents", "ParticleSystem.ScheduleGeometryJobs", "WaitForJobGroupID",
			"UpdateScreenManagerAndInput", "PostLateUpdate.UpdateAudio",
			// render thread and its waits (every marker here is the sum over all threads)
			"ScheduleGeometryJobs", "FillQuadIndexBuffer", "Halo.Render", "Halo.GeometryJob", "Gfx.PresentFrame",
			"Gfx.SetRenderTarget", "Gfx.WaitForCommands", "RenderForwardOpaque.Sort", "Mesh.CreateVBO"
		};

		// Every script callback and coroutine that has run has a profiler marker of its own ("RealCharacter.Update()",
		// "SpriteAnimationPump.AnimationPump() [Coroutine: MoveNext]"). They are looked up again every third window and
		// at a change of scene; the thirty that took most are written as a third line, "scripts".
		private const int MaxScripts = 700;

		private const int ScriptsShown = 30;

		private System.Collections.Generic.List<string> m_ScriptNames = new System.Collections.Generic.List<string>();

		private System.Collections.Generic.List<UnityEngine.Profiling.Recorder> m_ScriptRecorders = new System.Collections.Generic.List<UnityEngine.Profiling.Recorder>();

		private long[] m_ScriptNanoseconds = new long[MaxScripts];

		private int[] m_ScriptCalls = new int[MaxScripts];

		private System.Collections.Generic.Dictionary<string, bool> m_ScriptKnown = new System.Collections.Generic.Dictionary<string, bool>();

		private System.Collections.Generic.List<string> m_AllNames = new System.Collections.Generic.List<string>();

		private string m_ScannedScene;

		private void ScanScripts()
		{
			try
			{
				m_AllNames.Clear();
				UnityEngine.Profiling.Sampler.GetNames(m_AllNames);
				for (int i = 0; i < m_AllNames.Count && m_ScriptNames.Count < MaxScripts; i++)
				{
					string name = m_AllNames[i];
					if (name == null || !(name.EndsWith("()") || name.IndexOf("[Coroutine") >= 0) || m_ScriptKnown.ContainsKey(name))
					{
						continue;
					}
					m_ScriptKnown[name] = true;
					UnityEngine.Profiling.Recorder recorder = UnityEngine.Profiling.Recorder.Get(name);
					if (!recorder.isValid)
					{
						continue;
					}
					recorder.enabled = true;
					m_ScriptNames.Add(name);
					m_ScriptRecorders.Add(recorder);
				}
				m_AllNames.Clear();
			}
			catch (Exception)
			{
			}
		}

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

		private bool m_Measuring = true;

		private void NextComparison()
		{
			// both on, plain new, plain old, both off: each neighbour differs in one thing only
			int phase = (m_Windows + 1) % 4;
			VitaPerf.Enabled = phase < 2;
			m_Measuring = phase == 0 || phase == 3;
			for (int i = 0; i < m_Recorders.Length; i++)
			{
				m_Recorders[i].enabled = m_Measuring;
			}
			for (int i = 0; i < m_ScriptRecorders.Count; i++)
			{
				m_ScriptRecorders[i].enabled = m_Measuring;
			}
		}

		// How long the frames of a window were: with vsync a frame is a whole number of 16.7 ms refreshes, so an
		// average of 22 ms can be a mix of 60 and 30 fps frames rather than a steady 45.
		private static readonly float[] BucketEdges = { 0.014f, 0.019f, 0.028f, 0.038f };

		private int[] m_Buckets = new int[5];

		// Main-thread time per camera, from its culling to the end of its drawing (image effects come after that and
		// are not in it; a camera rendered from inside another one's image effect is counted on its own).
		private System.Collections.Generic.Dictionary<string, long> m_CameraTicks = new System.Collections.Generic.Dictionary<string, long>();

		private System.Collections.Generic.Dictionary<string, int> m_CameraCalls = new System.Collections.Generic.Dictionary<string, int>();

		private long[] m_CameraStart = new long[8];

		private int m_CameraDepth;

		private void OnEnable()
		{
			Camera.onPreCull += CameraBegins;
			Camera.onPostRender += CameraEnds;
		}

		private void OnDisable()
		{
			Camera.onPreCull -= CameraBegins;
			Camera.onPostRender -= CameraEnds;
		}

		private void CameraBegins(Camera camera)
		{
			if (m_CameraDepth < m_CameraStart.Length)
			{
				m_CameraStart[m_CameraDepth] = System.Diagnostics.Stopwatch.GetTimestamp();
			}
			m_CameraDepth++;
		}

		private void CameraEnds(Camera camera)
		{
			if (m_CameraDepth == 0)
			{
				return;
			}
			m_CameraDepth--;
			if (m_CameraDepth >= m_CameraStart.Length)
			{
				return;
			}
			long ticks = System.Diagnostics.Stopwatch.GetTimestamp() - m_CameraStart[m_CameraDepth];
			string name = camera.name;
			long sum;
			int calls;
			m_CameraTicks.TryGetValue(name, out sum);
			m_CameraCalls.TryGetValue(name, out calls);
			m_CameraTicks[name] = sum + ticks;
			m_CameraCalls[name] = calls + 1;
		}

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
			m_Text.Append("frame times, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + ", windows of " + WindowSeconds + " s, " + valid + " of " + Names.Length + " markers known to this player; ms per frame summed over ALL threads, (n) = calls per frame\r\n");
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
			for (int i = 0; m_Measuring && i < m_Recorders.Length; i++)
			{
				m_Nanoseconds[i] += m_Recorders[i].elapsedNanoseconds;
				m_Calls[i] += m_Recorders[i].sampleBlockCount;
			}
			for (int i = 0; m_Measuring && i < m_ScriptRecorders.Count; i++)
			{
				m_ScriptNanoseconds[i] += m_ScriptRecorders[i].elapsedNanoseconds;
				m_ScriptCalls[i] += m_ScriptRecorders[i].sampleBlockCount;
			}
			m_Frames++;
			if (m_SkipFrame)
			{
				// the frame in which the file was written
				m_SkipFrame = false;
			}
			else
			{
				float delta = Time.unscaledDeltaTime;
				if (delta > m_Longest)
				{
					m_Longest = delta;
				}
				int bucket = 0;
				while (bucket < BucketEdges.Length && delta >= BucketEdges[bucket])
				{
					bucket++;
				}
				m_Buckets[bucket]++;
			}
			float seconds = Time.realtimeSinceStartup - m_WindowStart;
			if (seconds < WindowSeconds)
			{
				return;
			}
			m_Text.Append(Time.realtimeSinceStartup.ToString("F0")).Append(" s ").Append(SceneManager.GetActiveScene().name);
			m_Text.Append(": ").Append((m_Frames / seconds).ToString("F1")).Append(" fps, frame ").Append((seconds * 1000f / m_Frames).ToString("F1"));
			m_Text.Append(" ms, longest ").Append((m_Longest * 1000f).ToString("F0")).Append(" ms |");
			if (s_Compare)
			{
				m_Text.Append(VitaPerf.Enabled ? " [new" : " [old").Append(m_Measuring ? ", recorders]" : ", plain]");
			}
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
			m_Text.Append("    frame lengths: under 14 ms ").Append(m_Buckets[0]).Append(", 14-19 ms ").Append(m_Buckets[1]);
			m_Text.Append(", 19-28 ms ").Append(m_Buckets[2]).Append(", 28-38 ms ").Append(m_Buckets[3]).Append(", longer ").Append(m_Buckets[4]);
			m_Text.Append("; vsync ").Append(QualitySettings.vSyncCount).Append(", target fps ").Append(Application.targetFrameRate).Append("\r\n");
			Array.Clear(m_Buckets, 0, m_Buckets.Length);
			if (m_CameraTicks.Count > 0)
			{
				m_Text.Append("    cameras, ms per frame (renders per frame):");
				foreach (System.Collections.Generic.KeyValuePair<string, long> pair in m_CameraTicks)
				{
					float ms = pair.Value * 1000f / System.Diagnostics.Stopwatch.Frequency / m_Frames;
					if (ms >= 0.1f)
					{
						m_Text.Append(' ').Append(pair.Key).Append(' ').Append(ms.ToString("F1")).Append('(').Append(((float)m_CameraCalls[pair.Key] / m_Frames).ToString("F1")).Append("),");
					}
				}
				m_Text.Append("\r\n");
				m_CameraTicks.Clear();
				m_CameraCalls.Clear();
			}
			m_CameraDepth = 0;
			if (m_Measuring && m_ScriptRecorders.Count > 0)
			{
				int[] order = new int[m_ScriptRecorders.Count];
				for (int i = 0; i < order.Length; i++)
				{
					order[i] = i;
				}
				Array.Sort(order, (a, b) => m_ScriptNanoseconds[b].CompareTo(m_ScriptNanoseconds[a]));
				m_Text.Append("    scripts, ms per frame (calls per frame), " + order.Length + " known:");
				for (int i = 0; i < order.Length && i < ScriptsShown; i++)
				{
					int which = order[i];
					float ms = m_ScriptNanoseconds[which] / 1000000f / m_Frames;
					if (ms < 0.05f)
					{
						break;
					}
					m_Text.Append(' ').Append(m_ScriptNames[which]).Append(' ').Append(ms.ToString("F2")).Append('(').Append(((float)m_ScriptCalls[which] / m_Frames).ToString("F1")).Append(");");
				}
				m_Text.Append("\r\n");
				for (int i = 0; i < order.Length; i++)
				{
					m_ScriptNanoseconds[i] = 0;
					m_ScriptCalls[i] = 0;
				}
			}
			string scene = SceneManager.GetActiveScene().name;
			if (scene != m_ScannedScene || (s_Compare ? m_Windows % 4 == 0 : m_Windows % 3 == 0))
			{
				m_ScannedScene = scene;
				ScanScripts();
			}
			try
			{
				File.WriteAllText(m_File, m_Text.ToString());
			}
			catch (Exception)
			{
			}
			if (s_Compare)
			{
				NextComparison();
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
				for (int i = 0; i < m_ScriptRecorders.Count; i++)
				{
					m_ScriptRecorders[i].enabled = false;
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
