// Tenon Apple Liquid Glass HLSL Pixel Shader (ps_3_0)
// 实现：SDF 圆角矩形距离场 + 曲面法线 + 边缘厚玻璃透镜折射 + 轻量 RGB 色散 + 双层菲涅尔镜面高光

sampler2D inputTex : register(s0);

float2 cardSize : register(c0);       // 卡片像素宽高 (w, h)
float2 uvOrigin : register(c1);       // 该卡片左上角在背景采样纹理中的归一化 UV (x, y)
float2 uvScale  : register(c2);       // 该卡片在背景采样纹理中的归一化宽高 (dw, dh)
float4 params   : register(c3);       // x=cornerRadius(px), y=bezelWidth(px), z=refractStrength, w=dispersion
float4 tintCol  : register(c4);       // rgb=玻璃底色, a=底色浓度
float4 lightOpt : register(c5);       // x=rimIntensity, y=sheenIntensity, z=isDark(0/1), w=blurStep(px)

// 圆角矩形有向距离场（返回负值表示内部，正值表示外部）
float sdRoundedBox(float2 p, float2 b, float r)
{
    float2 q = abs(p) - b + float2(r, r);
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

// 轻量 5-tap 平滑采样（保证文字可读且 GPU 开销极低）
float3 sampleSoft(float2 uv, float2 texStep)
{
    float3 c = tex2D(inputTex, clamp(uv, 0.001, 0.999)).rgb * 0.36;
    c += tex2D(inputTex, clamp(uv + float2(texStep.x, texStep.y), 0.001, 0.999)).rgb * 0.16;
    c += tex2D(inputTex, clamp(uv + float2(-texStep.x, texStep.y), 0.001, 0.999)).rgb * 0.16;
    c += tex2D(inputTex, clamp(uv + float2(texStep.x, -texStep.y), 0.001, 0.999)).rgb * 0.16;
    c += tex2D(inputTex, clamp(uv + float2(-texStep.x, -texStep.y), 0.001, 0.999)).rgb * 0.16;
    return c;
}

float4 main(float2 localUv : TEXCOORD0) : COLOR0
{
    float2 halfSize = cardSize * 0.5;
    float2 p = (localUv - 0.5) * cardSize;
    float radius = min(params.x, min(halfSize.x, halfSize.y));
    float bezel = max(params.y, 4.0);

    float d = sdRoundedBox(p, halfSize, radius);
    // 平滑抗锯齿遮罩（外圆角主要交由 WPF 原生矢量容器裁剪，这里保持柔和过渡）
    float alphaMask = 1.0;

    // 数值梯度计算圆角边缘外法线
    float e = 1.5;
    float nx = sdRoundedBox(p + float2(e, 0.0), halfSize, radius) - sdRoundedBox(p - float2(e, 0.0), halfSize, radius);
    float ny = sdRoundedBox(p + float2(0.0, e), halfSize, radius) - sdRoundedBox(p - float2(0.0, e), halfSize, radius);
    float2 normal = normalize(float2(nx, ny) + float2(1e-5, 1e-5));

    // 边缘弯曲折射曲线（柔润液态透镜，无硬阶跃）
    float edgeDist = saturate(-d / bezel);
    float lensCurve = pow(1.0 - edgeDist, 2.6);
    float2 refractDir = -normal * lensCurve;

    float2 baseBgUv = uvOrigin + localUv * uvScale;
    float2 refractOffset = refractDir * params.z * uvScale;
    float2 dispOffset = refractDir * params.w * uvScale;
    float2 blurStep = (lightOpt.w / max(cardSize, float2(1.0, 1.0))) * uvScale;

    // RGB 轻色散采样（仅在边缘强折射带显现极细腻水光虹彩）
    float3 bgG = sampleSoft(baseBgUv + refractOffset, blurStep);
    float rCh = tex2D(inputTex, clamp(baseBgUv + refractOffset + dispOffset, 0.001, 0.999)).r;
    float bCh = tex2D(inputTex, clamp(baseBgUv + refractOffset - dispOffset, 0.001, 0.999)).b;
    float3 refracted = float3(lerp(bgG.r, rCh, 0.55), bgG.g, lerp(bgG.b, bCh, 0.55));

    // 玻璃微饱和增艳与深邃底色融合
    float luma = dot(refracted, float3(0.299, 0.587, 0.114));
    float3 saturated = lerp(float3(luma, luma, luma), refracted, lightOpt.z > 0.5 ? 1.18 : 1.10);
    float3 bodyColor = lerp(saturated, tintCol.rgb, tintCol.a);

    // 极其柔和的顶部镜面光泽弧（告别发白雾感）
    float sheenGrad = pow(saturate(1.0 - (localUv.y * 1.55 + localUv.x * 0.15)), 2.8);
    bodyColor += float3(1.0, 1.0, 1.0) * (sheenGrad * lightOpt.y);

    // 柔润内折射微光（绝不使用锐利硬白框）
    float2 lightDir = normalize(float2(-0.72, -0.69));
    float ndl = dot(normal, lightDir);
    float softWrap = pow(1.0 - edgeDist, 3.6) * (0.35 + 0.65 * saturate(ndl * 0.5 + 0.5));
    float3 finalRgb = bodyColor + float3(0.92, 0.96, 1.0) * (softWrap * lightOpt.x);

    return float4(finalRgb, 1.0);
}
