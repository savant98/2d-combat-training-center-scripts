using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 화면 어둠(시야) 설정 Volume 구성요소(2026-12-08). DarknessPass가 메인 카메라를 그릴 때 Volume 스택에서 읽는다
// (Render Graph 기록 시점 — beginCameraRendering은 Volume 갱신보다 먼저 돈다). intensity가 0이면 비활성이라 패스를 기록하지 않는다.
// 피격 연출이 실행 중에 움직이는 Vignette·Bloom·ChromaticAberration·ColorAdjustments(FeedbackPlayer)를 가리지 않게
// 어둠은 이 구성요소 하나로만 표현한다(어둠 프로필에 그 항목들을 넣지 않는다).
// 빌드에서는 VolumeManager가 URP 기본 Volume 프로필(Default Volume Profile)에 든 형식만 스택에 만든다. URP 빌드 전처리가
// 빠진 형식을 그 프로필에 자동으로 넣는다(편집기에서는 모든 형식을 리플렉션으로 넣는다).
[Serializable, VolumeComponentMenu("2DCTC/Darkness")]
[SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
public sealed class DarknessVolume : VolumeComponent, IPostProcessComponent
{
    [Tooltip("어둠 전체 세기. 0이면 꺼짐(패스를 기록하지 않는다)")]
    public ClampedFloatParameter intensity = new(0f, 0f, 1f);

    [Header("어둠 바닥")]
    [Tooltip("빛이 닿지 않는 곳의 밝기 배율(화면 색에 곱한다). 0이면 빛 밖은 완전한 어둠(발광 보존분만 남음)")]
    public ClampedFloatParameter ambient = new(0.1f, 0f, 1f);
    [Tooltip("어둠 바닥 색조(ambient에 곱한다)")]
    public ColorParameter ambientTint = new(Color.white, false, false, true);

    [Header("Player 시야")]
    [Tooltip("Player 시야 반경(칸). DarknessSight의 시간 부스트 배수를 곱한다")]
    public MinFloatParameter sightRadius = new(9f, 0f);
    [Tooltip("시야 가장자리 부드러움. 1 = 중심부터 감쇠 곡선 (1 − (d/r)²)², 0 = 반경에서 딱 끊김")]
    public ClampedFloatParameter sightSoftness = new(0.6f, 0f, 1f);
    [Tooltip("시야 꼬리 F(DarknessLight와 같은 식 — 0이면 옛 감쇠, 클수록 가장자리로 빨리 어두워짐)")]
    public MinFloatParameter sightTail = new(0f, 0f);
    [Tooltip("시야(헬멧등) 세기(0~2)")]
    public ClampedFloatParameter sightIntensity = new(1f, 0f, 2f);
    [Tooltip("시야 가운데 색")]
    public ColorParameter sightColor = new(Color.white, false, false, true);
    [Tooltip("시야 가장자리 색")]
    public ColorParameter sightEdgeColor = new(Color.white, false, false, true);

    [Header("발광 보존")]
    [Tooltip("이 값을 넘는 HDR 성분은 어둠 속에서도 남긴다: + max(c − T, 0)·(1 − vis). 흰 외곽 1.17 → 빛 밖 7%")]
    public MinFloatParameter emissionThreshold = new(1.1f, 0f);
    [Tooltip("배경 발광(BackdropGlow 재질 · BackdropGlowLayer 층)을 어둠 속에서 남기는 정도. 0 = 끔(지금과 같은 결과), 1 = 화면 기여분 그대로(앞 물체가 가리면 남기지 않음)")]
    public ClampedFloatParameter backdropGlowKeep = new(0f, 0f, 1f);

    [Header("어둠 속 색")]
    [Tooltip("어두운 곳일수록 채도를 낮추는 정도(0~1)")]
    public ClampedFloatParameter desaturation = new(0.35f, 0f, 1f);
    [Tooltip("어두운 곳일수록 명도를 유지한 채 푸르게 하는 정도(0~1)")]
    public ClampedFloatParameter blueShift = new(0.25f, 0f, 1f);
    [Tooltip("8비트 띠 방지 디더 세기(1 = 8비트 한 단계의 ±0.5)")]
    public ClampedFloatParameter dither = new(1f, 0f, 2f);

    public bool IsActive() => intensity.value > 0f;
}
