// PS Vita: the game's post-processing (PostProcessGFXInterface) drawn the way a tile-based GPU likes it.
//
//   pass 0  glow source: the 3D picture to 1/4 size, with the game's cut-off (same maths as Corona/PostProcess/Start)
//   pass 1  the one full-size pass: picture + colour ramp + glow            (Corona/PostProcess/Copy_Bloom_CC)
//   pass 2  the same with the aiming blur at the screen's edges             (Corona/PostProcess/Copy_Bloom_CC_DOF)
//   pass 3  the same with the drone-swap transition                         (Corona/PostProcess/Copy_Bloom_CC_Trans)
//
// The blur between pass 0 and the full-size pass is the game's own Corona/PostProcess/GausBlur.
//
// Passes 1 to 3 are drawn by a command buffer at the start of the next camera's own pass (the HUD camera), straight to
// the screen, on a unit square. _ProjectionParams.x is -1 when that camera draws into a flipped target and 1 on the
// screen, so the picture lands the right way up on both. They write the far depth, just short of the far plane so no
// rounding can clip the pass away.
Shader "Hidden/VitaStrikePost"
{
	Properties
	{
		_MainTex ("", 2D) = "black" {}
		_BloomTex ("", 2D) = "black" {}
		_RampTex ("", 2D) = "white" {}
		_TranTex ("", 2D) = "black" {}
		_TranRampTex ("", 2D) = "gray" {}
	}

	CGINCLUDE
	#include "UnityCG.cginc"

	sampler2D _MainTex;
	float4 _MainTex_TexelSize;
	sampler2D _BloomTex;
	sampler2D _RampTex;
	sampler2D _TranTex;
	sampler2D _TranRampTex;
	float _CutOff;
	float _Strength;
	float _Bloomification;
	float _TimeSin;
	float _YonTrans;
	float4 _ScreenPart;		// part of the screen the carrying camera covers: xy = corner, zw = size

	struct v2fBox
	{
		float4 pos : SV_POSITION;
		float2 uv0 : TEXCOORD0;
		float2 uv1 : TEXCOORD1;
		float2 uv2 : TEXCOORD2;
		float2 uv3 : TEXCOORD3;
	};

	struct v2fScreen
	{
		float4 pos : SV_POSITION;
		float2 uv : TEXCOORD0;
	};

	// four bilinear reads, one texel out from the centre: together the 4x4 source texels under a 1/4 size pixel
	v2fBox vertBox(appdata_img v)
	{
		v2fBox o;
		o.pos = UnityObjectToClipPos(v.vertex);
		float2 t = _MainTex_TexelSize.xy;
		o.uv0 = v.texcoord + t * float2(-1.0, -1.0);
		o.uv1 = v.texcoord + t * float2(1.0, -1.0);
		o.uv2 = v.texcoord + t * float2(-1.0, 1.0);
		o.uv3 = v.texcoord + t * float2(1.0, 1.0);
		return o;
	}

	v2fScreen vertScreen(float4 vertex : POSITION)
	{
		v2fScreen o;
		#if defined(UNITY_REVERSED_Z)
		float farDepth = 0.00001;
		#else
		float farDepth = 0.99999;
		#endif
		o.pos = float4(vertex.x * 2.0 - 1.0, (vertex.y * 2.0 - 1.0) * _ProjectionParams.x, farDepth, 1.0);
		o.uv = _ScreenPart.xy + vertex.xy * _ScreenPart.zw;
		return o;
	}

	// The game's glow strength for one read: brightness under the cut-off gives none, above it the cube
	float Glow(float3 c)
	{
		float a = (c.x + c.y + c.z) * 0.34;
		a *= step(_CutOff, a);
		return a * a * a;
	}

	// rgb = the picture (for the aiming blur), a = glow. The cut-off is taken per read, as the original took it per
	// pixel of its 512x512 copy, so a small bright spot glows as it did.
	float4 fragGlowSource(v2fBox i) : SV_Target
	{
		float3 a = tex2D(_MainTex, i.uv0).rgb;
		float3 b = tex2D(_MainTex, i.uv1).rgb;
		float3 c = tex2D(_MainTex, i.uv2).rgb;
		float3 d = tex2D(_MainTex, i.uv3).rgb;
		float4 o;
		o.rgb = (a + b + c + d) * 0.25;
		o.a = (Glow(a) + Glow(b) + Glow(c) + Glow(d)) * 0.25 * _Strength;
		return o;
	}

	// colour correction: one ramp read per channel, then the glow on top (as the original, constants included)
	float4 Finish(float4 col, float glow)
	{
		float4 o;
		o.w = col.w;
		o.x = tex2D(_RampTex, col.xx).x + 1e-05;
		o.y = tex2D(_RampTex, col.yy).y + 2e-05;
		o.z = tex2D(_RampTex, col.zz).z + 3e-05;
		o.xyz = o.xyz + glow * _Bloomification;
		return o;
	}

	float4 fragPlain(v2fScreen i) : SV_Target
	{
		float4 col = tex2D(_MainTex, i.uv);
		float4 bloom = tex2D(_BloomTex, i.uv);
		return Finish(col, bloom.w);
	}

	float4 fragAim(v2fScreen i) : SV_Target
	{
		float4 col = tex2D(_MainTex, i.uv);
		float4 bloom = tex2D(_BloomTex, i.uv);
		float2 d = float2(0.5, 0.5) - i.uv;
		float edge = min(dot(d, d) * 10.0, 1.0);
		col.xyz = (1.0 - edge) * col.xyz + edge * bloom.xyz;
		return Finish(col, bloom.w);
	}

	float4 fragSwap(v2fScreen i) : SV_Target
	{
		float v = _YonTrans + 0.033 * i.uv.y;
		float shift = 0.2 * (tex2D(_TranRampTex, float2(i.uv.x, v)).x - 0.5);
		float4 picture = tex2D(_MainTex, float2(i.uv.x + shift, i.uv.y));
		float4 swap = tex2D(_TranTex, float2(i.uv.x + shift, v));
		float4 col = picture * 0.5 + 0.5 * ((1.0 - _TimeSin) * picture + _TimeSin * swap);
		float4 bloom = tex2D(_BloomTex, i.uv);
		return Finish(col, bloom.w);
	}
	ENDCG

	SubShader
	{
		Pass
		{
			ZTest Always
			ZWrite Off
			Cull Off
			Blend Off
			Fog { Mode Off }

			CGPROGRAM
			#pragma vertex vertBox
			#pragma fragment fragGlowSource
			ENDCG
		}
		Pass
		{
			ZTest Always
			ZWrite On
			Cull Off
			Blend Off
			Fog { Mode Off }

			CGPROGRAM
			#pragma vertex vertScreen
			#pragma fragment fragPlain
			ENDCG
		}
		Pass
		{
			ZTest Always
			ZWrite On
			Cull Off
			Blend Off
			Fog { Mode Off }

			CGPROGRAM
			#pragma vertex vertScreen
			#pragma fragment fragAim
			ENDCG
		}
		Pass
		{
			ZTest Always
			ZWrite On
			Cull Off
			Blend Off
			Fog { Mode Off }

			CGPROGRAM
			#pragma vertex vertScreen
			#pragma fragment fragSwap
			ENDCG
		}
	}
	Fallback Off
}
