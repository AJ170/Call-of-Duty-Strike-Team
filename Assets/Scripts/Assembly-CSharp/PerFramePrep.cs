using UnityEngine;

public class PerFramePrep : MonoBehaviour
{
	private void Start()
	{
	}

	private void OnDestroy()
	{
		VitaPerf.MissionEnds();
	}

	private void Update()
	{
		VitaPerf.FrameBegin();
		WorldHelper.PerFramePrep();
	}
}
