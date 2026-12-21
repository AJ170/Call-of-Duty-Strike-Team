using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

// PS Vita builds only: the Vita player has no VideoPlayer component, and a scene that contains one cannot be loaded
// properly there. The three movie scenes each have one for the PC build. While a PS Vita player is being built this
// takes the component out of the scene copy that goes into the build; the scene files are not changed, and no
// other platform is affected. On the Vita the movies are played by MovieManager (Unity PS Vita Video Player) from
// StreamingAssets/Movies; see MoviePlayer.
public class VitaStripVideoPlayers : IProcessSceneWithReport
{
	public int callbackOrder
	{
		get { return 0; }
	}

	public void OnProcessScene(Scene scene, BuildReport report)
	{
		// report is null when the editor enters play mode
		if (report == null || report.summary.platform != BuildTarget.PSP2)
		{
			return;
		}
		int removed = 0;
		foreach (GameObject root in scene.GetRootGameObjects())
		{
			foreach (VideoPlayer player in root.GetComponentsInChildren<VideoPlayer>(true))
			{
				Object.DestroyImmediate(player);
				removed++;
			}
		}
		if (removed > 0)
		{
			Debug.Log("[VitaStripVideoPlayers] " + scene.path + ": removed " + removed + " VideoPlayer component(s) for the PS Vita build");
		}
	}
}
