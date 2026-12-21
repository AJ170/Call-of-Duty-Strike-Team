using System;
using UnityEngine;
#if UNITY_PSP2 && !UNITY_EDITOR
using UnityEngine.PSVita;
#endif

// Plays more than one .mp4 on the PS Vita. The package's own example (ExampleRenderTexturePlayback) is limited to a
// single file; this is the MovieManager script that gets around that: the video player is initialised again before
// every file (ActivateMovie) and the next file starts when the STOP event of the one before arrives
// (MoveOntoNextMovie).
//
// What this game's copy adds to that script:
//   * the list advances and ends (the original test never moved past the first file), and a callback says when it
//     is done, so the game can load its next scene;
//   * Play(...) starts a list or a single file on request; the game has three movies, one per movie scene;
//   * a camera of its own calls PSVitaVideoPlayer.Update from OnPreRender and the picture is drawn full screen;
//   * a file that does not start within startTimeout seconds is passed over instead of hanging the game;
//   * any button or touch skips; text given in overlayText (the game's subtitles) is drawn over the picture;
//   * off the PS Vita it plays nothing and reports "done" at once: the editor and PC builds keep using Unity's
//     VideoPlayer in MoviePlayer.
//
//   MovieManager.getInstance().Play("StreamingAssets\\Movies\\COD_INTRO.mp4", onDone);
[RequireComponent(typeof(Camera))]
public class MovieManager : MonoBehaviour
{
    public RenderTexture vidTex;
    public bool isPlaying;

    public int movieCount = 0;
    public string[] movies = { "StreamingAssets\\Movies\\TBFSting_720p_HiQ.mp4", "StreamingAssets\\Movies\\COD_INTRO.mp4", "StreamingAssets\\Movies\\COD_EPILOGUE.mp4" };

    [Tooltip("Play the whole list when this object starts. Off here: the game's movie scenes call Play.")]
    public bool playOnStart = false;
    [Tooltip("Size of the texture made when vidTex is empty")]
    public int textureWidth = 960;
    public int textureHeight = 544;
    [Range(0f, 1f)] public float volume = 1f;
    public bool canSkip = true;
    [Tooltip("Seconds before a press can skip, so the press that started the movie does not skip it")]
    public float skipDelay = 0.75f;
    [Tooltip("Give up on a movie that has not started after this many seconds (missing or unsupported file)")]
    public float startTimeout = 5f;
    [Tooltip("The PS Vita decoder's picture came out upside down when drawn this way on a console; untick if it is now the wrong way up")]
    public bool flipVertically = true;
    [Tooltip("Text drawn over the picture, for subtitles")]
    public string overlayText;

    Action onFinished;
    bool sessionActive;           // between Play() and the last movie ending
    bool started;                 // the current movie has begun playing
    bool stopRequested;           // Skip() asked the player to stop; waiting for its STOP event
    float movieStartTime, stopRequestTime;
    Camera cam;
    GUIStyle overlayStyle;

    static MovieManager instance;
    static Texture2D black;

    public static MovieManager getInstance()
    {
        if (!instance)
        {
            instance = FindObjectOfType<MovieManager>();
            if (!instance)
            {
                instance = new GameObject("MovieManager").AddComponent<MovieManager>();
            }
        }
        return instance;
    }

    // Seconds into the current movie.
    public float movieTime
    {
        get
        {
#if UNITY_PSP2 && !UNITY_EDITOR
            return (isPlaying && started) ? (float)PSVitaVideoPlayer.videoTime / 1000f : 0f;
#else
            return 0f;
#endif
        }
    }

    void Awake()
    {
        if (instance && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        cam = GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.cullingMask = 0;
        cam.depth = 100f;
        cam.enabled = false;
    }

    void Start()
    {
        if (playOnStart && !sessionActive)
        {
            Play(movies, null);
        }
    }

    void OnDestroy()
    {
        if (instance != this) return;
        if (isPlaying) StopPlayer();
        instance = null;
    }

    public void Play(string movie, Action done)
    {
        Play(new[] { movie }, done);
    }

    // Plays the files one after another, then calls done.
    public void Play(string[] list, Action done)
    {
        if (isPlaying) StopPlayer();
        movies = list ?? new string[0];
        movieCount = 0;
        onFinished = done;
        sessionActive = true;
        overlayText = null;
        cam.enabled = true;
        EnsureTexture();
        ActivateMovie();
    }

    void ActivateMovie()
    {
        isPlaying = false;
        started = false;
        stopRequested = false;
        if (movieCount >= movies.Length)
        {
            Finish();
            return;
        }
        movieStartTime = Time.realtimeSinceStartup;
        isPlaying = true;
#if UNITY_PSP2 && !UNITY_EDITOR
        // Let's activate the movie player and then play it.
        PSVitaVideoPlayer.Init(vidTex);
        if (!PSVitaVideoPlayer.Play(movies[movieCount], PSVitaVideoPlayer.Looping.None, PSVitaVideoPlayer.Mode.RenderToTexture))
        {
            Debug.LogWarning("MovieManager: could not play " + movies[movieCount]);
            MoveOntoNextMovie();
            return;
        }
        PSVitaVideoPlayer.SetVolume(volume);
        Debug.Log("MovieManager: playing " + movies[movieCount]);
#else
        // Only the PS Vita plays through this script.
        movieCount = movies.Length;
        Finish();
#endif
    }

    void MoveOntoNextMovie()
    {
        // On to the next file of the list; ActivateMovie ends the list once the count has passed it.
        movieCount++;
        ActivateMovie();
    }

    // Ends the current movie early and goes on to the next one.
    public void Skip()
    {
        if (!isPlaying || stopRequested) return;
#if UNITY_PSP2 && !UNITY_EDITOR
        if (started)
        {
            // Wait for the player's STOP event before starting anything else
            stopRequested = true;
            stopRequestTime = Time.realtimeSinceStartup;
            PSVitaVideoPlayer.Stop();
            return;
        }
#endif
        StopPlayer();
        MoveOntoNextMovie();
    }

    // Ends the current movie and drops the rest of the list.
    public void SkipAll()
    {
        if (!isPlaying) return;
        string[] current = new string[movieCount + 1];
        Array.Copy(movies, current, movieCount + 1);
        movies = current;
        Skip();
    }

    void Finish()
    {
        isPlaying = false;
        sessionActive = false;
        overlayText = null;
        if (cam) cam.enabled = false;
        Action done = onFinished;
        onFinished = null;
        if (done != null) done();
    }

    void StopPlayer()
    {
#if UNITY_PSP2 && !UNITY_EDITOR
        PSVitaVideoPlayer.Stop();
#endif
    }

    void Update()
    {
        if (!isPlaying) return;
        float now = Time.realtimeSinceStartup;
        if (stopRequested && now - stopRequestTime > 1f)
        {
            MoveOntoNextMovie();   // the STOP event never came
            return;
        }
        if (!started && !stopRequested && now - movieStartTime > startTimeout)
        {
            Debug.LogWarning("MovieManager: " + movies[movieCount] + " did not start, skipping it");
            StopPlayer();
            MoveOntoNextMovie();
            return;
        }
        if (canSkip && now - movieStartTime > skipDelay && SkipPressed())
        {
            Skip();
        }
    }

    static bool SkipPressed()
    {
        if (Input.anyKeyDown || Input.GetMouseButtonDown(0)) return true;
        for (int i = 0; i < Input.touchCount; i++)
        {
            if (Input.GetTouch(i).phase == TouchPhase.Began) return true;
        }
        return false;
    }

#if UNITY_PSP2 && !UNITY_EDITOR
    void OnPreRender()
    {
        PSVitaVideoPlayer.Update();
    }

    // Sent by the PS Vita video player
    void OnMovieEvent(int eventID)
    {
        PSVitaVideoPlayer.MovieEvent movieEvent = (PSVitaVideoPlayer.MovieEvent)eventID;

        switch (movieEvent)
        {
            case PSVitaVideoPlayer.MovieEvent.PLAY:
                started = true;
                break;
            case PSVitaVideoPlayer.MovieEvent.STOP:
                // Once the movie's done playing (or if the player has stopped it), go on to the next one. A STOP
                // only counts for a movie that started (or that Skip() stopped), never a stale one from the movie before.
                if (isPlaying && (started || stopRequested)) MoveOntoNextMovie();
                break;
        }
    }
#endif

    void EnsureTexture()
    {
        if (vidTex) return;
        vidTex = new RenderTexture(textureWidth, textureHeight, 0, RenderTextureFormat.ARGB32);
        vidTex.name = "MovieManager video";
        vidTex.Create();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = vidTex;
        GL.Clear(false, true, Color.black);
        RenderTexture.active = previous;
    }

    void OnGUI()
    {
        if (!sessionActive || !vidTex) return;
        if (!black)
        {
            black = new Texture2D(1, 1, TextureFormat.RGB24, false);
            black.SetPixel(0, 0, Color.black);
            black.Apply();
        }
        GUI.depth = -1000;
        Rect screen = new Rect(0f, 0f, Screen.width, Screen.height);
        GUI.DrawTexture(screen, black, ScaleMode.StretchToFill, false);
        if (started)
        {
            // Scaled to fit the screen, keeping the texture's shape
            float scale = Mathf.Min(screen.width / vidTex.width, screen.height / vidTex.height);
            float w = vidTex.width * scale;
            float h = vidTex.height * scale;
            Rect picture = new Rect((screen.width - w) * 0.5f, (screen.height - h) * 0.5f, w, h);
            Rect uv = flipVertically ? new Rect(0f, 1f, 1f, -1f) : new Rect(0f, 0f, 1f, 1f);
            GUI.DrawTextureWithTexCoords(picture, vidTex, uv, false);
        }
        if (!string.IsNullOrEmpty(overlayText))
        {
            if (overlayStyle == null)
            {
                overlayStyle = new GUIStyle(GUI.skin.label);
                overlayStyle.alignment = TextAnchor.LowerCenter;
                overlayStyle.wordWrap = true;
                overlayStyle.fontSize = Mathf.Max(14, Screen.height / 24);
            }
            Rect area = new Rect(screen.width * 0.08f, screen.height * 0.7f, screen.width * 0.84f, screen.height * 0.26f);
            Rect shadow = area;
            shadow.x += 2f;
            shadow.y += 2f;
            overlayStyle.normal.textColor = Color.black;
            GUI.Label(shadow, overlayText, overlayStyle);
            overlayStyle.normal.textColor = Color.white;
            GUI.Label(area, overlayText, overlayStyle);
        }
    }
}
