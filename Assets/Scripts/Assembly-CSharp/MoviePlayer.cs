using System;
using System.Collections;
using UnityEngine;
#if !UNITY_PSP2 || UNITY_EDITOR
using UnityEngine.Video;
#endif

public class MoviePlayer : MonoBehaviour
{
	public string MovieName;

	public string NextScene;

	public bool LoadIntoMission;

	public bool Wait;

	public string SubtitlesFile;

	public SpriteText SubtitleText;

	public bool forcePlugin;

	public bool hideAnimatedScreenBackground = true;

	private bool mLoadNextSection;

	private Camera mVideoCamera;

	private MediaPlayerCtrl mVideoTexture;

	private SrtLoader mSubtitles;

	private float mPlayTime;

	// The scene's VideoPlayer. Declared as Behaviour because the PS Vita player has no VideoPlayer class and Unity
	// refuses a build in which a serialized field has one type in the editor and another in the player. The scene
	// data is the same either way. It is not used on the Vita, where the movie is played by MovieManager (Unity PS
	// Vita Video Player) from StreamingAssets/Movies.
	public Behaviour player;

#if UNITY_PSP2 && !UNITY_EDITOR
	private bool mVitaRequested;

	private bool mVitaFinished;

	private void VitaPlay()
	{
		mVitaRequested = true;
		MovieManager.getInstance().Play("StreamingAssets\\Movies\\" + MovieName + ".mp4", delegate
		{
			mVitaFinished = true;
		});
	}

	private void VitaStop()
	{
		if (mVitaRequested && !mVitaFinished)
		{
			MovieManager.getInstance().SkipAll();
		}
	}
#else
	private VideoPlayer Video
	{
		get { return (VideoPlayer)player; }
	}
#endif

	bool isPlaying;

	// True once the movie has been started.
	private bool HasMovieBegun()
	{
#if UNITY_PSP2 && !UNITY_EDITOR
		return mVitaRequested;
#else
		return Video.isPlaying;
#endif
	}

	private bool IsMoviePlaying()
	{
#if UNITY_PSP2 && !UNITY_EDITOR
		return mVitaRequested && !mVitaFinished;
#else
		return Video.isPlaying;
#endif
	}

	private float MovieTime()
	{
#if UNITY_PSP2 && !UNITY_EDITOR
		return IsMoviePlaying() ? MovieManager.getInstance().movieTime : mPlayTime;
#else
		return (float)Video.time;
#endif
	}
	public void Start()
	{
		if (Wait)
		{
			StartCoroutine(WaitRoutine());
		}
		else
		{
			PlayMovie();
		}
	}

	private void PlayMovie()
	{
		//PlayHandheld();
#if UNITY_PSP2 && !UNITY_EDITOR
		VitaPlay();
#else
		Video.Play();
#endif

        if (!string.IsNullOrEmpty(SubtitlesFile))
        {
            mSubtitles = new SrtLoader(SubtitlesFile);
        }
    }

	private void Update()
	{
		if (!isPlaying)
		{
			if (HasMovieBegun()) isPlaying = true;
			return;
		}

		if (mLoadNextSection)
		{
#if UNITY_PSP2 && !UNITY_EDITOR
			VitaStop();
#endif
			if (SoundManager.Instance != null)
			{
				SoundManager.Instance.MuteVolumeGroups(false);
			}
			if (LoadIntoMission)
			{
				SceneLoader.AsyncLoadSceneWithLoadingScreen(NextScene);
			}
			else
			{
				Application.LoadLevel(NextScene);
			}
			return;
		}
		mPlayTime = MovieTime();
		if (SubtitleText != null && mSubtitles != null)
		{
			SubtitleText.Text = mSubtitles.GetTextForTime(mPlayTime);
		}
#if UNITY_PSP2 && !UNITY_EDITOR
		// The movie covers the scene on the Vita, so the subtitle is handed to the player to draw over the picture.
		if (mSubtitles != null && IsMoviePlaying())
		{
			MovieManager.getInstance().overlayText = mSubtitles.GetTextForTime(mPlayTime);
		}
#endif

		if (!IsMoviePlaying()) mLoadNextSection = true;

		if (Input.GetMouseButton(0)) mLoadNextSection = true;

        for (int i = 0; i < Input.touchCount; i++)
		{
			if (mLoadNextSection)
			{
				break;
			}
			if (Input.GetTouch(i).tapCount > 0)
			{
				mLoadNextSection = true;
				Stop();
			}
		}
	}

	private void Stop()
	{
#if UNITY_PSP2 && !UNITY_EDITOR
		VitaStop();
#else
		Video.Pause();
#endif
		/*if (mVideoTexture != null)
		{
			mVideoTexture.stop();
		}
		if (mVideoCamera != null)
		{
			if (mVideoCamera.GetComponent<Renderer>() != null)
			{
				mVideoCamera.GetComponent<Renderer>().enabled = false;
			}
			UnityEngine.Object.Destroy(mVideoCamera);
		}*/
	}

	private IEnumerator WaitRoutine()
	{
		yield return new WaitForSeconds(1f);
		PlayMovie();
	}

	private void PlayHandheld()
	{
		bool flag = false;
		if (!string.IsNullOrEmpty(SubtitlesFile) || forcePlugin)
		{
			Stop();
			if (SoundManager.Instance != null)
			{
				SoundManager.Instance.MuteVolumeGroups(true);
			}
			mSubtitles = null;
			if (!string.IsNullOrEmpty(SubtitlesFile))
			{
				mSubtitles = new SrtLoader(SubtitlesFile);
			}
			Camera camera = new GameObject("LiveTextureCamera").AddComponent<Camera>();
			camera.nearClipPlane = -1f;
			camera.farClipPlane = 1f;
			camera.orthographic = true;
			camera.orthographicSize = 1f;
			camera.cullingMask = -1;
			camera.clearFlags = CameraClearFlags.Color;
			camera.backgroundColor = Color.black;
			mVideoCamera = camera;
			float pixelWidth = camera.pixelWidth;
			float pixelHeight = camera.pixelHeight;
			float num = pixelWidth / pixelHeight;
			float num2 = 960f;
			float num3 = 540f;
			float num4 = num2 / num3;
			float num5 = ((!(num < num4)) ? 1f : (num / num4));
			GameObject gameObject = camera.gameObject;
			gameObject.transform.localPosition = Vector3.forward;
			gameObject.layer = LayerMask.NameToLayer("Default");
			Mesh mesh = new Mesh();
			mesh.name = "VideoPlayer";
			mesh.vertices = new Vector3[4]
			{
				num5 * new Vector3(0f - num4, 1f, 0f),
				num5 * new Vector3(num4, 1f, 0f),
				num5 * new Vector3(0f - num4, -1f, 0f),
				num5 * new Vector3(num4, -1f, 0f)
			};
			mesh.uv = new Vector2[4]
			{
				new Vector2(1f, 0f),
				new Vector2(0f, 0f),
				new Vector2(1f, 1f),
				new Vector2(0f, 1f)
			};
			mesh.triangles = new int[6] { 0, 1, 2, 2, 1, 3 };
			MeshFilter meshFilter = gameObject.AddComponent<MeshFilter>();
			meshFilter.mesh = mesh;
			MeshRenderer meshRenderer = gameObject.AddComponent<MeshRenderer>();
			float startAudioVolume = ((!(base.GetComponent<AudioSource>() != null)) ? 1f : 0f);
			mVideoTexture = gameObject.AddComponent<MediaPlayerCtrl>();
			mVideoTexture.Load(MovieName + ".mp4", false, true, startAudioVolume);
			Material material = new Material(Shader.Find("Unlit/Transparent"));
			material.mainTexture = mVideoTexture.texture;
			meshRenderer.material = material;
			MediaPlayerCtrl mediaPlayerCtrl = mVideoTexture;
			mediaPlayerCtrl.videoDidStartEvent = (Action)Delegate.Combine(mediaPlayerCtrl.videoDidStartEvent, (Action)delegate
			{
				if (base.GetComponent<AudioSource>() != null)
				{
					base.GetComponent<AudioSource>().Play();
				}
				mPlayTime = 0f;
				if (hideAnimatedScreenBackground && AnimatedScreenBackground.Instance != null)
				{
					AnimatedScreenBackground.Instance.Hide();
				}
			});
			MediaPlayerCtrl mediaPlayerCtrl2 = mVideoTexture;
			mediaPlayerCtrl2.videoDidFinishEvent = (Action)Delegate.Combine(mediaPlayerCtrl2.videoDidFinishEvent, (Action)delegate
			{
				Stop();
				mLoadNextSection = true;
			});
			flag = true;
		}
		if (!flag)
		{
			//Handheld.PlayFullScreenMovie(MovieName + ".mp4", Color.black, FullScreenMovieControlMode.CancelOnInput, FullScreenMovieScalingMode.AspectFit);
			mLoadNextSection = true;
		}
	}

	public void WPVideoPlayed()
	{
	}
}
