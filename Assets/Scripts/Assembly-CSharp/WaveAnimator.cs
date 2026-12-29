using UnityEngine;

[RequireComponent(typeof(Renderer))]
public class WaveAnimator : MonoBehaviour
{
	private static readonly int s_MainTex1 = Shader.PropertyToID("_MainTex1");

	private static readonly int s_MainTex2 = Shader.PropertyToID("_MainTex2");

	private static readonly int s_Waves1 = Shader.PropertyToID("_Waves1");

	private static readonly int s_Waves2 = Shader.PropertyToID("_Waves2");

	private Material m_material;

	[SerializeField]
	private float m_colour1ScrollSpeed = 0.025f;

	[SerializeField]
	private float m_colour2ScrollSpeed = 0.025f;

	[SerializeField]
	private float m_waves1ScrollSpeed = -0.15f;

	[SerializeField]
	private float m_waves2ScrollSpeed = 0.15f;

	private void Awake()
	{
		m_material = base.GetComponent<Renderer>().material;
		base.enabled = false;
	}

	private void OnDestroy()
	{
		if (m_material != null)
		{
			Object.Destroy(m_material);
			m_material = null;
		}
	}

	private void OnBecameVisible()
	{
		base.enabled = true;
	}

	private void OnBecameInvisible()
	{
		base.enabled = false;
	}

	private void LateUpdate()
	{
		float deltaTime = Time.deltaTime;
		Vector2 textureOffset = m_material.GetTextureOffset(s_MainTex1);
		textureOffset.x = Mathf.Repeat(textureOffset.x + deltaTime * m_colour1ScrollSpeed, 1f);
		m_material.SetTextureOffset(s_MainTex1, textureOffset);
		textureOffset = m_material.GetTextureOffset(s_MainTex2);
		textureOffset.x = Mathf.Repeat(textureOffset.x + deltaTime * m_colour2ScrollSpeed, 1f);
		m_material.SetTextureOffset(s_MainTex2, textureOffset);
		textureOffset = m_material.GetTextureOffset(s_Waves1);
		textureOffset.x = Mathf.Repeat(textureOffset.x + deltaTime * m_waves1ScrollSpeed, 1f);
		m_material.SetTextureOffset(s_Waves1, textureOffset);
		textureOffset = m_material.GetTextureOffset(s_Waves2);
		textureOffset.x = Mathf.Repeat(textureOffset.x + deltaTime * m_waves2ScrollSpeed, 1f);
		m_material.SetTextureOffset(s_Waves2, textureOffset);
	}
}
