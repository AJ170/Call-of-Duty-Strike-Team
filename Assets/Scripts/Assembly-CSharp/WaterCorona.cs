using System;
using UnityEngine;

[ExecuteInEditMode]
public class WaterCorona : MonoBehaviour
{
	private static readonly int s_WaveSpeed = Shader.PropertyToID("WaveSpeed");

	private static readonly int s_WaveScale = Shader.PropertyToID("_WaveScale");

	private static readonly int s_WaveOffset = Shader.PropertyToID("_WaveOffset");

	private static readonly int s_WaveScale4 = Shader.PropertyToID("_WaveScale4");

	private void Update()
	{
		Renderer component = base.GetComponent<Renderer>();
		if ((bool)component)
		{
			Material sharedMaterial = component.sharedMaterial;
			if ((bool)sharedMaterial)
			{
				Vector4 vector = sharedMaterial.GetVector(s_WaveSpeed);
				float @float = sharedMaterial.GetFloat(s_WaveScale);
				Vector4 vector2 = new Vector4(@float, @float, @float * 0.4f, @float * 0.45f);
				double num = (double)Time.timeSinceLevelLoad / 20.0;
				Vector4 vector3 = new Vector4((float)Math.IEEERemainder((double)(vector.x * vector2.x) * num, 1.0), (float)Math.IEEERemainder((double)(vector.y * vector2.y) * num, 1.0), (float)Math.IEEERemainder((double)(vector.z * vector2.z) * num, 1.0), (float)Math.IEEERemainder((double)(vector.w * vector2.w) * num, 1.0));
				sharedMaterial.SetVector(s_WaveOffset, vector3);
				sharedMaterial.SetVector(s_WaveScale4, vector2);
			}
		}
	}
}
