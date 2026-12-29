#if UNITY_PSP2 && !UNITY_EDITOR
#define VITA_FOLD
#endif
using System;
using UnityEngine;
#if VITA_FOLD
using System.Collections;
using UnityEngine.Rendering;
#endif

[AddComponentMenu("PostProcessGFXInterface")]
public class PostProcessGFXInterface : MonoBehaviour
{
	public static PostProcessGFXInterface Instance;

	public float BloomStartStrength = 0.5f;

	public float Bloomification = 2f;

	public float BlurWidthScaler = 1f;

	public float CutOff = 0.95f;

	public Texture RampTex;

	public Texture TransitionTex;

	public Texture TransitionRampTex;

	private bool mDoTrans;

	private Shader CopyShader;

	private Shader CopyDOFShader;

	private Shader CopyTransShader;

	private Shader StartShader;

	private Shader BlurShader;

	private Material mMaterial;

	private Material mBloomMaterial;

	private Material mBloomBlurMaterial;

	private RenderTexture mRenderTex;

	private RenderTexture mRenderTexBlurH;

	private RenderTexture mRenderTexBlurV;

	private float mBlurWidthW;

	private float mBlurWidthH;

	private float mYonTrans = -1f;

	private Camera RefractionCam;

	protected Material copyMaterial
	{
		get
		{
			if (mMaterial == null)
			{
				mMaterial = new Material(CopyShader);
				mMaterial.hideFlags = HideFlags.HideAndDontSave;
				mMaterial.SetTexture("_RampTex", RampTex);
			}
			return mMaterial;
		}
	}

	protected Material blurMaterial
	{
		get
		{
			if (mBloomBlurMaterial == null)
			{
				mBloomBlurMaterial = new Material(BlurShader);
				mBloomBlurMaterial.hideFlags = HideFlags.HideAndDontSave;
			}
			return mBloomBlurMaterial;
		}
	}

	protected Material bloomMaterial
	{
		get
		{
			if (mBloomMaterial == null)
			{
				mBloomMaterial = new Material(StartShader);
				mBloomMaterial.hideFlags = HideFlags.HideAndDontSave;
			}
			return mBloomMaterial;
		}
	}

	protected void Start()
	{
		if (MissionSetup.Instance != null)
		{
			BloomStartStrength = MissionSetup.Instance.BloomStartStrength;
			Bloomification = MissionSetup.Instance.Bloomification;
			CutOff = MissionSetup.Instance.BloomPixelColourCutOff;
			BlurWidthScaler = MissionSetup.Instance.BlurWidthScaler;
			if (MissionSetup.Instance.ColourCorrectionRampTexture != null)
			{
				RampTex = MissionSetup.Instance.ColourCorrectionRampTexture;
			}
		}
		if (TransitionTex == null)
		{
			TransitionTex = Resources.Load("Shaders/MiscTextures/fx_droneswap") as Texture;
		}
		if (TransitionRampTex == null)
		{
			TransitionRampTex = Resources.Load("Shaders/MiscTextures/fx_droneswap_a") as Texture;
		}
	}

	private void OnDestroy()
	{
		Instance = null;
		if (RefractionCam != null)
		{
			UnityEngine.Object.Destroy(RefractionCam.gameObject);
		}
	}

	protected void OnDisable()
	{
		if ((bool)mMaterial)
		{
			UnityEngine.Object.DestroyImmediate(mMaterial);
		}
		if ((bool)mBloomMaterial)
		{
			UnityEngine.Object.DestroyImmediate(mBloomMaterial);
		}
		if ((bool)mBloomBlurMaterial)
		{
			UnityEngine.Object.DestroyImmediate(mBloomBlurMaterial);
		}
		if ((bool)mRenderTex)
		{
			UnityEngine.Object.DestroyImmediate(mRenderTex);
		}
		if ((bool)mRenderTexBlurH)
		{
			UnityEngine.Object.DestroyImmediate(mRenderTexBlurH);
		}
		if ((bool)mRenderTexBlurV)
		{
			UnityEngine.Object.DestroyImmediate(mRenderTexBlurV);
		}
		if (CommonHudController.Instance != null)
		{
			CommonHudController.Instance.OnZoomOutTriggered -= OnZoomOutTriggered;
		}
		if (RefractionCam != null)
		{
			UnityEngine.Object.Destroy(RefractionCam.gameObject);
			RefractionCam = null;
		}
#if VITA_FOLD
		FoldDisable();
#endif
	}

	private void Awake()
	{
		if (RampTex == null)
		{
			Debug.LogWarning("No Ramp Texture present on interface");
		}
		if (!OptimisationManager.CanUseOptmisation(OptimisationManager.OptimisationType.Bloom))
		{
			UnityEngine.Object.Destroy(this);
		}
		else
		{
			Instance = this;
		}
	}

	private void OnEnable()
	{
		StartShader = Shader.Find("Corona/PostProcess/Start");
		CopyShader = Shader.Find("Corona/PostProcess/Copy_Bloom_CC");
		CopyDOFShader = Shader.Find("Corona/PostProcess/Copy_Bloom_CC_DOF");
		CopyTransShader = Shader.Find("Corona/PostProcess/Copy_Bloom_CC_Trans");
		BlurShader = Shader.Find("Corona/PostProcess/GausBlur");
		mBloomBlurMaterial = null;
#if VITA_FOLD
		FoldReadSwitches();
		if (s_FoldOn)
		{
			FoldEnable();
		}
		else
		{
			MakeOldChain(true);
			SetRelay(true);
		}
#else
		MakeOldChain(true);
#endif
		if (CommonHudController.Instance != null)
		{
			CommonHudController.Instance.OnZoomOutTriggered += OnZoomOutTriggered;
		}
	}

	// The three 512x512 textures of the original chain and its refraction camera
	private void MakeOldChain(bool refraction)
	{
		if (mRenderTex == null)
		{
			mRenderTex = new RenderTexture(512, 512, 0, RenderTextureFormat.ARGB32);
			mRenderTex.name = "Bloom";
			mBlurWidthW = 1f / (float)mRenderTex.width;
		}
		if (mRenderTexBlurH == null)
		{
			mRenderTexBlurH = new RenderTexture(512, 512, 0, RenderTextureFormat.ARGB32);
			mRenderTexBlurH.name = "RenderTexBlurH";
			mBlurWidthH = 1f / (float)mRenderTexBlurH.height;
		}
		if (mRenderTexBlurV == null)
		{
			mRenderTexBlurV = new RenderTexture(512, 512, 0, RenderTextureFormat.ARGB32);
			mRenderTexBlurV.name = "RenderTexBlurV";
		}
		if (refraction && RefractionCam == null && OptimisationManager.CanUseOptmisation(OptimisationManager.OptimisationType.RefractionEffects))
		{
			GameObject gameObject = new GameObject();
			gameObject.name = "RefractionCamera";
			gameObject.transform.parent = base.GetComponent<Camera>().transform;
			RefractionCam = gameObject.AddComponent<Camera>();
			RefractionCam.CopyFrom(base.GetComponent<Camera>());
			RefractionCam.clearFlags = CameraClearFlags.Nothing;
			RefractionCam.backgroundColor = Color.black;
			RefractionCam.cullingMask = 1 << LayerMask.NameToLayer("Refraction");
			RefractionCam.enabled = false;
		}
	}

#if !VITA_FOLD
	private void OnRenderImage(RenderTexture source, RenderTexture destination)
	{
		RenderImage(source, destination);
	}
#endif

	// The original chain: Unity hands the camera's picture over as a texture, five passes bring it to the screen
	private void RenderImage(RenderTexture source, RenderTexture destination)
	{
#if VITA_FOLD
		MakeOldChain(false);
#endif
		bloomMaterial.SetFloat("_Strength", BloomStartStrength);
		bloomMaterial.SetFloat("_CutOff", CutOff);
		if (RefractionCam != null && OptimisationManager.CanUseOptmisation(OptimisationManager.OptimisationType.RefractionEffects))
		{
			Graphics.Blit(source, mRenderTex);
			Shader.SetGlobalTexture("_SourceRefTex", mRenderTex);
			RefractionCam.targetTexture = source;
			RefractionCam.Render();
		}
		Graphics.Blit(source, mRenderTex, bloomMaterial);
		blurMaterial.SetVector("_BlurWidth", new Vector4(mBlurWidthW * BlurWidthScaler, 0f, mBlurWidthW * BlurWidthScaler, 0f));
		Graphics.Blit(mRenderTex, mRenderTexBlurH, blurMaterial);
		blurMaterial.SetVector("_BlurWidth", new Vector4(0f, mBlurWidthH * BlurWidthScaler, 0f, mBlurWidthH * BlurWidthScaler));
		Graphics.Blit(mRenderTexBlurH, mRenderTexBlurV, blurMaterial);
		copyMaterial.SetTexture("_BloomTex", mRenderTexBlurV);
		if (OptimisationManager.CanUseOptmisation(OptimisationManager.OptimisationType.DepthOfField) && (bool)GameController.Instance)
		{
			if (DoDOF())
			{
				copyMaterial.shader = CopyDOFShader;
			}
			else if (mYonTrans >= 0f)
			{
				copyMaterial.shader = CopyTransShader;
				float num = Mathf.Sin((float)Math.PI * mYonTrans);
				num = num * num * num;
				copyMaterial.SetFloat("_TimeSin", num);
				copyMaterial.SetTexture("_TranTex", TransitionTex);
				copyMaterial.SetTexture("_TranRampTex", TransitionRampTex);
			}
			else
			{
				copyMaterial.shader = CopyShader;
			}
		}
		copyMaterial.SetFloat("_Bloomification", Bloomification);
		copyMaterial.SetFloat("_YonTrans", mYonTrans);
		if (mDoTrans)
		{
			mYonTrans = 0f;
			mDoTrans = false;
		}
		Graphics.Blit(source, destination, copyMaterial);
		if (mYonTrans >= 0f)
		{
			mYonTrans += Time.deltaTime;
			if ((double)mYonTrans > 0.967)
			{
				mYonTrans = -1f;
			}
		}
	}

	public void OnZoomOutTriggered(object sender, EventArgs args)
	{
		DoTrans();
	}

	public void OnZoomInTriggered(object sender, EventArgs args)
	{
		DoTrans();
	}

	public void DoTrans()
	{
		mDoTrans = true;
	}

	private bool DoDOF()
	{
		if (GameController.Instance.mFirstPersonActor != null && GameController.Instance.mFirstPersonActor.realCharacter.IsAimingDownSights && !GameController.Instance.mFirstPersonActor.weapon.IsReloading() && GameController.Instance.mFirstPersonActor.weapon.ActiveWeapon.GetClass() != WeaponDescriptor.WeaponClass.Special && !InteractionsManager.IsBusy())
		{
			return true;
		}
		return false;
	}

#if VITA_FOLD
	// ------------------------------------------------------------------------------------------------------------
	// PS Vita: the same picture, drawn the way Life is Strange's Vita port draws its post-processing.
	//
	// The original chain costs the console far more than its five passes look like (frames.txt 2026-12-25, first
	// mission: Camera.ImageEffects 15 to 50 ms of a 67 ms frame on the main thread): Unity draws the camera into a
	// texture of its own, the chain copies that to 512x512, renders a refraction camera BACK into the full-size
	// texture (a second scene on a target already left, and a second culling of the level; nothing in the game is on
	// the Refraction layer, so it draws nothing), then three 512x512 passes and the full-size one.
	//
	// Here OnRenderImage does not exist, so Unity's image-effect path never runs:
	//   - the camera draws into one texture of ours (set after all Updates, taken away at the end of the frame, so
	//     game code that asks the camera for screen positions sees a screen camera);
	//   - the glow is made at 1/4 size (cut-off, blur across, blur down: 3 small passes);
	//   - ONE full-size pass brings picture + colour ramp + glow (+ aiming blur or drone-swap) to the screen, at the
	//     start of the next camera's own pass (the HUD camera), by a command buffer;
	//   - no refraction copy and no refraction camera.
	// When the camera draws into somebody else's texture (the sniper scope) the original chain runs, through Relay.
	//
	// Files in ux0:data/CODStrikeTeam, read once:
	//   post_old.txt      (empty)  the original chain every frame, as before 2026-12-25 (to compare)
	//   bloom_off.txt     (empty)  no glow passes (the picture and the colour ramp stay)
	//   bloom_spread.txt  (empty)  one of the three glow passes a frame in turn (the glow is up to 3 frames old)

	// Unity looks for OnRenderImage on enabled components: this one is enabled only while the original chain is wanted
	private class Relay : MonoBehaviour
	{
		public PostProcessGFXInterface Owner;

		private void OnRenderImage(RenderTexture source, RenderTexture destination)
		{
			if (Owner != null && Owner.isActiveAndEnabled)
			{
				Owner.RenderImage(source, destination);
			}
			else
			{
				Graphics.Blit(source, destination);
			}
		}
	}

	private static readonly int s_MainTexId = Shader.PropertyToID("_MainTex");
	private static readonly int s_BloomTexId = Shader.PropertyToID("_BloomTex");
	private static readonly int s_RampTexId = Shader.PropertyToID("_RampTex");
	private static readonly int s_TranTexId = Shader.PropertyToID("_TranTex");
	private static readonly int s_TranRampTexId = Shader.PropertyToID("_TranRampTex");
	private static readonly int s_StrengthId = Shader.PropertyToID("_Strength");
	private static readonly int s_CutOffId = Shader.PropertyToID("_CutOff");
	private static readonly int s_BloomificationId = Shader.PropertyToID("_Bloomification");
	private static readonly int s_TimeSinId = Shader.PropertyToID("_TimeSin");
	private static readonly int s_YonTransId = Shader.PropertyToID("_YonTrans");
	private static readonly int s_BlurWidthId = Shader.PropertyToID("_BlurWidth");
	private static readonly int s_ScreenPartId = Shader.PropertyToID("_ScreenPart");

	private const int PassGlowSource = 0;
	private const int PassPlain = 1;
	private const int PassAim = 2;
	private const int PassSwap = 3;

	private static bool s_FoldRead;
	private static bool s_FoldOn = true;
	private static bool s_GlowOn = true;
	private static bool s_GlowSpread;

	private Camera mFoldCamera;
	private Relay mRelay;
	private RenderTexture mScene;
	private Rect mSceneRect;
	private readonly RenderTexture[] mGlow = new RenderTexture[3];
	private int mGlowStage;
	private bool mGlowReady;
	private Material mFoldMaterial;
	private Mesh mQuad;
	private Texture2D mPlainRamp;
	private Texture2D mNoGlow;
	private CommandBuffer mCommands;
	private bool mCommandsDraw;
	private Camera mAttachedTo;
	private Camera mOverlay;
	private Camera mCarrier;
	private Camera[] mAllCameras = new Camera[16];
	private bool mTaken;
	private bool mDrawn;
	private bool mComposed;
	private bool mTargetOpened;
	private bool mFoldBroken;

	private static void FoldReadSwitches()
	{
		if (s_FoldRead)
		{
			return;
		}
		s_FoldRead = true;
		s_FoldOn = !FoldFile("post_old.txt");
		s_GlowOn = !FoldFile("bloom_off.txt");
		s_GlowSpread = FoldFile("bloom_spread.txt");
		Debug.Log("[Vita] post-processing: " + (s_FoldOn ? "one pass" : "ORIGINAL chain (post_old.txt)") + ", glow " + (s_GlowOn ? (s_GlowSpread ? "one pass a frame" : "every frame") : "off"));
	}

	private static bool FoldFile(string name)
	{
		try
		{
			return System.IO.File.Exists(VitaPaths.PersistentDataPath + "/" + name);
		}
		catch (Exception)
		{
			return false;
		}
	}

	private void FoldEnable()
	{
		mFoldCamera = base.GetComponent<Camera>();
		mFoldBroken = false;
		Camera.onPreCull += FoldPreCull;
		Camera.onPostRender += FoldPostRender;
		StartCoroutine(FoldEndOfFrame());
	}

	private void FoldDisable()
	{
		Camera.onPreCull -= FoldPreCull;
		Camera.onPostRender -= FoldPostRender;
		FoldGiveBack();
		FoldDetach();
		if (mCarrier != null)
		{
			UnityEngine.Object.Destroy(mCarrier.gameObject);
			mCarrier = null;
		}
		if (mRelay != null && mRelay.enabled)
		{
			mRelay.enabled = false;
		}
		FoldFree(ref mScene);
		for (int i = 0; i < mGlow.Length; i++)
		{
			FoldFree(ref mGlow[i]);
		}
		mGlowReady = false;
		mGlowStage = 0;
		if (mFoldMaterial != null)
		{
			UnityEngine.Object.Destroy(mFoldMaterial);
			mFoldMaterial = null;
		}
		if (mQuad != null)
		{
			UnityEngine.Object.Destroy(mQuad);
			mQuad = null;
		}
		if (mPlainRamp != null)
		{
			UnityEngine.Object.Destroy(mPlainRamp);
			mPlainRamp = null;
		}
		if (mNoGlow != null)
		{
			UnityEngine.Object.Destroy(mNoGlow);
			mNoGlow = null;
		}
		if (mCommands != null)
		{
			mCommands.Release();
			mCommands = null;
		}
	}

	private static void FoldFree(ref RenderTexture texture)
	{
		if (texture != null)
		{
			texture.Release();
			UnityEngine.Object.Destroy(texture);
			texture = null;
		}
	}

	private void SetRelay(bool on)
	{
		if (on)
		{
			if (mRelay == null)
			{
				mRelay = base.gameObject.AddComponent<Relay>();
				mRelay.Owner = this;
			}
			if (!mRelay.enabled)
			{
				mRelay.enabled = true;
			}
		}
		else if (mRelay != null && mRelay.enabled)
		{
			mRelay.enabled = false;
		}
	}

	// Back to the original chain for good
	private void FoldFail(string why)
	{
		Debug.LogWarning("[Vita] post-processing: " + why + "; the original chain draws from here on");
		mFoldBroken = true;
		FoldGiveBack();
		FoldIdle();
		SetRelay(true);
	}

	private void FoldIdle()
	{
		FoldDetach();
		if (mCarrier != null && mCarrier.enabled)
		{
			mCarrier.enabled = false;
		}
	}

	// After the Updates (CameraManager decides there whether the camera draws to the screen or into the scope's texture)
	private void LateUpdate()
	{
		if (!s_FoldOn || mFoldBroken)
		{
			return;
		}
		// a frame in which the camera did not draw
		FoldGiveBack();
		mDrawn = false;
		mComposed = false;
		mTargetOpened = false;
		mOverlay = null;
		if (mFoldCamera == null || !mFoldCamera.enabled)
		{
			FoldIdle();
			return;
		}
		if (mFoldCamera.targetTexture != null)
		{
			// somebody else's texture (the sniper scope): the original chain draws into it
			SetRelay(true);
			FoldIdle();
			return;
		}
		SetRelay(false);
		if (!FoldPrepare())
		{
			FoldFail("shader, texture or memory missing");
			return;
		}
		FoldFindOverlay();
		CameraClearFlags clear = mFoldCamera.clearFlags;
		if (mFoldCamera.rect != mSceneRect || clear == CameraClearFlags.Depth || clear == CameraClearFlags.Nothing)
		{
			// a camera that covers part of the screen clears only its part: nothing old may stay around it
			mSceneRect = mFoldCamera.rect;
			RenderTexture before = RenderTexture.active;
			RenderTexture.active = mScene;
			GL.Clear(true, true, Color.black);
			RenderTexture.active = before;
		}
		mFoldCamera.targetTexture = mScene;
		mTaken = true;
		bool own = mOverlay == null;
		if (own)
		{
			// no camera above ours this frame: one of our own that sees nothing carries the picture to the screen
			if (mCarrier == null)
			{
				GameObject go = new GameObject("VitaPostCarrier");
				mCarrier = go.AddComponent<Camera>();
				mCarrier.cullingMask = 0;
				mCarrier.clearFlags = CameraClearFlags.Nothing;
				mCarrier.allowHDR = false;
				mCarrier.allowMSAA = false;
				mCarrier.useOcclusionCulling = false;
				mCarrier.renderingPath = RenderingPath.Forward;
			}
			mCarrier.depth = mFoldCamera.depth + 0.01f;
			mOverlay = mCarrier;
		}
		if (mCarrier != null && mCarrier.enabled != own)
		{
			mCarrier.enabled = own;
		}
	}

	// The lowest camera that draws to the screen above ours: the picture goes to the screen at the start of its pass
	private void FoldFindOverlay()
	{
		int count = Camera.allCamerasCount;
		if (count > mAllCameras.Length)
		{
			mAllCameras = new Camera[count + 8];
		}
		count = Camera.GetAllCameras(mAllCameras);
		float depth = mFoldCamera.depth;
		for (int i = 0; i < count; i++)
		{
			Camera c = mAllCameras[i];
			if (c == mFoldCamera || c == mCarrier || c.targetTexture != null || c.cameraType != CameraType.Game || c.depth <= depth)
			{
				continue;
			}
			if (mOverlay == null || c.depth < mOverlay.depth)
			{
				mOverlay = c;
			}
		}
		Array.Clear(mAllCameras, 0, count);
	}

	// The shader is not in the player's own asset files but in a small bundle beside the movies (Assets/VitaBundle,
	// built by VitaDevBuild into StreamingAssets/vitabundle): an asset added to Resources renumbers every level file
	// of the build, and then a changed-files update of the installed game is 580 MB instead of 45.
	private static Shader s_FoldShader;

	private static bool s_FoldShaderTried;

	private static Shader FoldShader()
	{
		if (s_FoldShader != null || s_FoldShaderTried)
		{
			return s_FoldShader;
		}
		s_FoldShaderTried = true;
		s_FoldShader = Shader.Find("Hidden/VitaStrikePost");
		if (s_FoldShader != null)
		{
			return s_FoldShader;
		}
		string file = Application.streamingAssetsPath + "/vitabundle";
		AssetBundle bundle = AssetBundle.LoadFromFile(file);
		if (bundle != null)
		{
			Shader[] shaders = bundle.LoadAllAssets<Shader>();
			for (int i = 0; i < shaders.Length; i++)
			{
				if (shaders[i] != null && shaders[i].name == "Hidden/VitaStrikePost")
				{
					s_FoldShader = shaders[i];
				}
			}
		}
		Debug.Log("[Vita] post-processing shader from " + file + ": " + (bundle == null ? "bundle NOT loaded" : (s_FoldShader == null ? "bundle loaded, shader NOT in it" : (s_FoldShader.isSupported ? "loaded" : "loaded but NOT supported"))));
		return s_FoldShader;
	}

	private bool FoldPrepare()
	{
		if (mFoldMaterial == null)
		{
			Shader shader = FoldShader();
			if (shader == null || !shader.isSupported || BlurShader == null)
			{
				return false;
			}
			mFoldMaterial = new Material(shader);
			mFoldMaterial.hideFlags = HideFlags.HideAndDontSave;
		}
		if (mQuad == null)
		{
			mQuad = new Mesh();
			mQuad.name = "VitaPost square";
			mQuad.hideFlags = HideFlags.HideAndDontSave;
			mQuad.vertices = new Vector3[4] { new Vector3(0f, 0f, 0f), new Vector3(0f, 1f, 0f), new Vector3(1f, 1f, 0f), new Vector3(1f, 0f, 0f) };
			mQuad.uv = new Vector2[4] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
			mQuad.triangles = new int[6] { 0, 1, 2, 0, 2, 3 };
			mQuad.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
			mQuad.UploadMeshData(true);
			s_BlitQuad = mQuad;
		}
		if (mCommands == null)
		{
			mCommands = new CommandBuffer();
			mCommands.name = "VitaPost";
		}
		int w = Screen.width;
		int h = Screen.height;
		// the same anti-aliasing the screen has: Unity's own image-effect texture had it too
		int samples = mFoldCamera.allowMSAA ? Mathf.Max(QualitySettings.antiAliasing, 1) : 1;
		if (mScene != null && (mScene.width != w || mScene.height != h || mScene.antiAliasing != samples))
		{
			FoldFree(ref mScene);
		}
		if (mScene == null)
		{
			mScene = new RenderTexture(w, h, 24, RenderTextureFormat.Default);
			mScene.name = "VitaPost 3D";
			mScene.antiAliasing = samples;
			mScene.filterMode = FilterMode.Bilinear;
			mScene.wrapMode = TextureWrapMode.Clamp;
			mScene.hideFlags = HideFlags.HideAndDontSave;
			if (!mScene.Create())
			{
				FoldFree(ref mScene);
				return false;
			}
			// has the texture cleared once
			mSceneRect = new Rect(0f, 0f, 0f, 0f);
			Debug.Log("[Vita] post-processing: 3D picture " + w + "x" + h + ", " + samples + " sample(s), glow " + Mathf.Max(w / 4, 8) + "x" + Mathf.Max(h / 4, 8));
			return true;
		}
		return mScene.IsCreated() || mScene.Create();
	}

	private IEnumerator FoldEndOfFrame()
	{
		WaitForEndOfFrame wait = new WaitForEndOfFrame();
		while (true)
		{
			yield return wait;
			// Only now. Measured in the Life is Strange port: a camera that loses its texture in its own OnPostRender
			// is drawn a second time in the same frame, as a screen camera.
			FoldGiveBack();
		}
	}

	private void FoldGiveBack()
	{
		if (mTaken && mFoldCamera != null && mScene != null && mFoldCamera.targetTexture == mScene)
		{
			mFoldCamera.targetTexture = null;
		}
		mTaken = false;
	}

	private void FoldPostRender(Camera c)
	{
		if (mTaken && c == mFoldCamera && mScene != null && c.targetTexture == mScene)
		{
			mDrawn = true;
		}
	}

	private void FoldPreCull(Camera c)
	{
		if (!mTaken)
		{
			return;
		}
		if (c == mFoldCamera)
		{
			// Found in the player's code by the Life is Strange port: all dynamic vertices (particles, GUI) share one
			// buffer that starts again at 0 every frame, and the player waits for the GPU before it writes there only
			// while a scene is open. A camera with a texture draws first in the frame and hands out its particles'
			// vertices before it sets that texture, so they would overwrite last frame's HUD while the GPU may still
			// read it. The camera then sets the same texture: no extra pass.
			if (!mTargetOpened && mScene != null && c.targetTexture == mScene)
			{
				mTargetOpened = true;
				RenderTexture.active = mScene;
			}
			return;
		}
		if (c != mAttachedTo && c != mOverlay)
		{
			return;
		}
		if (!mComposed && mDrawn && c == mOverlay)
		{
			FoldCompose();
		}
		if (!mComposed)
		{
			// our camera did not draw this frame: no old picture over the screen
			FoldRecord(false, PassPlain);
		}
	}

	// Our camera has drawn; the camera above it is about to. Glow passes now, the full-size pass in that camera's own.
	private void FoldCompose()
	{
		mComposed = true;
		if (mOverlay == null)
		{
			FoldDetach();
			return;
		}
		CameraClearFlags clear = mOverlay.clearFlags;
		if (mOverlay != mCarrier && (clear == CameraClearFlags.Skybox || clear == CameraClearFlags.SolidColor))
		{
			// that camera wipes the screen: the 3D picture was never seen in such a frame
			FoldRecord(false, PassPlain);
			return;
		}
		bool aim = false;
		bool swap = false;
		if (OptimisationManager.CanUseOptmisation(OptimisationManager.OptimisationType.DepthOfField) && (bool)GameController.Instance)
		{
			if (DoDOF())
			{
				aim = true;
			}
			else if (mYonTrans >= 0f)
			{
				swap = true;
			}
		}
		Texture glow = null;
		if (s_GlowOn)
		{
			glow = FoldGlow(aim);
		}
		if (glow == null)
		{
			// the aiming blur is the glow texture's picture: without it the plain pass
			glow = NoGlow();
			aim = false;
		}
		mFoldMaterial.SetTexture(s_MainTexId, mScene);
		mFoldMaterial.SetTexture(s_BloomTexId, glow);
		mFoldMaterial.SetTexture(s_RampTexId, RampTex != null ? RampTex : PlainRamp());
		if (swap)
		{
			float num = Mathf.Sin((float)Math.PI * mYonTrans);
			num = num * num * num;
			mFoldMaterial.SetFloat(s_TimeSinId, num);
			mFoldMaterial.SetTexture(s_TranTexId, TransitionTex);
			mFoldMaterial.SetTexture(s_TranRampTexId, TransitionRampTex);
		}
		mFoldMaterial.SetFloat(s_BloomificationId, Bloomification);
		mFoldMaterial.SetFloat(s_YonTransId, mYonTrans);
		if (mDoTrans)
		{
			mYonTrans = 0f;
			mDoTrans = false;
		}
		FoldRecord(true, aim ? PassAim : (swap ? PassSwap : PassPlain));
		if (mYonTrans >= 0f)
		{
			mYonTrans += Time.deltaTime;
			if ((double)mYonTrans > 0.967)
			{
				mYonTrans = -1f;
			}
		}
	}

	// The game's glow at 1/4 size: cut-off, the game's blur across, the game's blur down. Returns null when it cannot be made.
	private RenderTexture FoldGlow(bool everyPass)
	{
		int w = Mathf.Max(mScene.width / 4, 8);
		int h = Mathf.Max(mScene.height / 4, 8);
		if (mGlow[0] != null && (mGlow[0].width != w || mGlow[0].height != h))
		{
			for (int i = 0; i < mGlow.Length; i++)
			{
				FoldFree(ref mGlow[i]);
			}
		}
		if (mGlow[0] == null)
		{
			mGlowReady = false;
			mGlowStage = 0;
			for (int i = 0; i < mGlow.Length; i++)
			{
				mGlow[i] = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32);
				mGlow[i].name = "VitaPost glow " + i;
				mGlow[i].filterMode = FilterMode.Bilinear;
				mGlow[i].wrapMode = TextureWrapMode.Clamp;
				mGlow[i].hideFlags = HideFlags.HideAndDontSave;
				if (!mGlow[i].Create())
				{
					Debug.LogWarning("[Vita] post-processing: no memory for the glow textures, no glow");
					for (int j = 0; j <= i; j++)
					{
						FoldFree(ref mGlow[j]);
					}
					s_GlowOn = false;
					return null;
				}
			}
		}
		mFoldMaterial.SetFloat(s_StrengthId, BloomStartStrength);
		mFoldMaterial.SetFloat(s_CutOffId, CutOff);
		// the original blurs a 512x512 copy of the screen: the same widths, as parts of the picture
		float width = BlurWidthScaler / 512f;
		if (!s_GlowSpread || everyPass || !mGlowReady)
		{
			FoldBlit(mScene, mGlow[0], mFoldMaterial, PassGlowSource);
			blurMaterial.SetVector(s_BlurWidthId, new Vector4(width, 0f, width, 0f));
			FoldBlit(mGlow[0], mGlow[1], blurMaterial, 0);
			blurMaterial.SetVector(s_BlurWidthId, new Vector4(0f, width, 0f, width));
			FoldBlit(mGlow[1], mGlow[2], blurMaterial, 0);
			mGlowReady = true;
			mGlowStage = 0;
			return mGlow[2];
		}
		// Measured in the Life is Strange port: every texture a frame draws into costs the console about 1 ms whatever
		// its size. One pass a frame in turn: the glow is three frames old at most, and it is a blur.
		switch (mGlowStage)
		{
		case 0:
			FoldBlit(mScene, mGlow[0], mFoldMaterial, PassGlowSource);
			break;
		case 1:
			blurMaterial.SetVector(s_BlurWidthId, new Vector4(width, 0f, width, 0f));
			FoldBlit(mGlow[0], mGlow[1], blurMaterial, 0);
			break;
		default:
			blurMaterial.SetVector(s_BlurWidthId, new Vector4(0f, width, 0f, width));
			FoldBlit(mGlow[1], mGlow[2], blurMaterial, 0);
			break;
		}
		mGlowStage = (mGlowStage + 1) % 3;
		return mGlow[2];
	}

	// Test switch (play test word "meshblit"): the glow passes draw the static square instead of Graphics.Blit.
	// Graphics.Blit fills a dynamic vertex buffer; in the console profile the first one of a frame took the render
	// thread 3 to 5 ms (FillQuadIndexBuffer). Off until it is measured and the picture is checked.
	public static bool VitaMeshBlit;

	private static Mesh s_BlitQuad;

	private static void FoldBlit(Texture from, RenderTexture to, Material material, int pass)
	{
		// every pixel is written, so the old content need not be loaded into the tiles
		to.DiscardContents(true, true);
		if (VitaMeshBlit && s_BlitQuad != null)
		{
			RenderTexture before = RenderTexture.active;
			Graphics.SetRenderTarget(to);
			material.SetTexture(s_MainTexId, from);
			GL.PushMatrix();
			GL.LoadOrtho();
			if (material.SetPass(pass))
			{
				Graphics.DrawMeshNow(s_BlitQuad, Matrix4x4.identity);
			}
			GL.PopMatrix();
			RenderTexture.active = before;
			return;
		}
		Graphics.Blit(from, to, material, pass);
	}

	// One pixel with no glow in it (alpha 0)
	private Texture2D NoGlow()
	{
		if (mNoGlow == null)
		{
			mNoGlow = new Texture2D(1, 1, TextureFormat.RGBA32, false);
			mNoGlow.name = "VitaPost no glow";
			mNoGlow.hideFlags = HideFlags.HideAndDontSave;
			mNoGlow.SetPixels32(new Color32[1] { new Color32(0, 0, 0, 0) });
			mNoGlow.Apply(false, true);
		}
		return mNoGlow;
	}

	// A ramp that changes nothing, for a mission without a colour correction texture
	private Texture2D PlainRamp()
	{
		if (mPlainRamp == null)
		{
			mPlainRamp = new Texture2D(256, 1, TextureFormat.RGB24, false);
			mPlainRamp.name = "VitaPost plain ramp";
			mPlainRamp.hideFlags = HideFlags.HideAndDontSave;
			mPlainRamp.wrapMode = TextureWrapMode.Clamp;
			mPlainRamp.filterMode = FilterMode.Bilinear;
			Color32[] colours = new Color32[256];
			for (int i = 0; i < 256; i++)
			{
				colours[i] = new Color32((byte)i, (byte)i, (byte)i, 255);
			}
			mPlainRamp.SetPixels32(colours);
			mPlainRamp.Apply(false, true);
		}
		return mPlainRamp;
	}

	// The command buffer on the camera above ours: the full-size pass, or nothing
	private void FoldRecord(bool draw, int pass)
	{
		if (mOverlay != mAttachedTo)
		{
			FoldDetach();
			if (mOverlay == null)
			{
				return;
			}
			mOverlay.AddCommandBuffer(CameraEvent.BeforeForwardOpaque, mCommands);
			mAttachedTo = mOverlay;
			mCommandsDraw = false;
			mCommands.Clear();
			Debug.Log("[Vita] post-processing: '" + mFoldCamera.name + "' goes to the screen at the start of '" + mOverlay.name + "'");
		}
		if (draw)
		{
			// The camera above may cover less than the screen; then it shows its part of the picture. Only when our
			// camera reaches beyond it is the whole screen drawn.
			Rect part = FoldVisible(mOverlay.rect);
			Rect ours = FoldVisible(mFoldCamera.rect);
			const float slack = 0.002f; // about a pixel
			bool whole = ours.xMin < part.xMin - slack || ours.yMin < part.yMin - slack || ours.xMax > part.xMax + slack || ours.yMax > part.yMax + slack;
			mFoldMaterial.SetVector(s_ScreenPartId, whole ? new Vector4(0f, 0f, 1f, 1f) : new Vector4(part.x, part.y, part.width, part.height));
			mCommands.Clear();
			if (whole)
			{
				mCommands.SetViewport(new Rect(0f, 0f, Screen.width, Screen.height));
			}
			mCommands.DrawMesh(mQuad, Matrix4x4.identity, mFoldMaterial, 0, pass);
			if (whole)
			{
				mCommands.SetViewport(mOverlay.pixelRect);
			}
		}
		else if (mCommandsDraw)
		{
			mCommands.Clear();
		}
		mCommandsDraw = draw;
	}

	private static Rect FoldVisible(Rect r)
	{
		return Rect.MinMaxRect(Mathf.Clamp01(r.xMin), Mathf.Clamp01(r.yMin), Mathf.Clamp01(r.xMax), Mathf.Clamp01(r.yMax));
	}

	private void FoldDetach()
	{
		if (mAttachedTo != null && mCommands != null)
		{
			mAttachedTo.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, mCommands);
		}
		mAttachedTo = null;
		mCommandsDraw = false;
	}
#endif
}
