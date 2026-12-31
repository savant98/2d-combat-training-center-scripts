using System;
using UnityEngine;

/// <summary>
/// 추격하는 Destroyer의 부품 그림 묶음(tools/Art/DestroyerModel.py로 구운 것).
/// 주둥이는 네 갈래라 90도를 한 주기로 돈다. 다문 드릴과 활짝 벌린 입은 여러 장으로 매끈하게 돌고, 벌어지고 닫히는 짧은 동안만 단계 그림을 거친다.
/// 그림의 원점은 부품의 기준점이다.
/// </summary>
[CreateAssetMenu(menuName = "Training/Destroyer Chase Boss Art", fileName = "DestroyerChaseBossArt")]
public sealed class DestroyerChaseBossArtSO : ScriptableObject
{
    public const int SpinFrames = 48, WideFrames = 32, StepFrames = 8, PartFrames = 24;
    /// <summary>벌어지는 단계(도)와 활짝 벌린 각.</summary>
    public static readonly float[] OpenSteps = { 5, 11, 17, 23, 29, 35, 41, 47 };
    public const float OpenDegrees = 52;

    [Tooltip("다문 채 도는 머리 48장.")]
    public Sprite[] headSpin = Array.Empty<Sprite>();
    [Tooltip("벌어지는 머리: 단계(5·11·17·23·29·35·41·47도)마다 도는 8장씩 순서대로.")]
    public Sprite[] headStep = Array.Empty<Sprite>();
    [Tooltip("활짝 벌린 채(52도) 도는 머리 32장.")]
    public Sprite[] headWide = Array.Empty<Sprite>();
    [Tooltip("도는 드럼과 꼬리 24장씩.")]
    public Sprite[] drum = Array.Empty<Sprite>();
    public Sprite[] tail = Array.Empty<Sprite>();
    public Sprite plateSaw, platePlain, joint, saw;
    [Tooltip("머리와 나머지 부품은 텍스처가 달라 재질을 나눈다(같은 재질의 Sprite가 이어지면 발광 텍스처가 섞일 수 있다).")]
    public Material headMaterial, partMaterial;

    /// <summary>벌린 정도(0 다문 드릴 ~ 1 활짝)와 도는 자리(0~1)에 맞는 머리 그림.</summary>
    public Sprite Head(float open, float phase)
    {
        float degrees = Mathf.Clamp01(open) * OpenDegrees;
        int last = OpenSteps.Length - 1;
        if (degrees < OpenSteps[0] * 0.5f) return headSpin[Frame(phase, SpinFrames)];
        if (degrees > (OpenSteps[last] + OpenDegrees) * 0.5f) return headWide[Frame(phase, WideFrames)];
        int best = 0;
        for (int i = 1; i <= last; i++)
            if (Mathf.Abs(OpenSteps[i] - degrees) < Mathf.Abs(OpenSteps[best] - degrees)) best = i;
        return headStep[best * StepFrames + Frame(phase, StepFrames)];
    }

    /// <summary>도는 자리(0~1)를 몇 번째 그림인지로 바꾼다.</summary>
    public static int Frame(float phase, int count) => Mathf.Min(count - 1, (int)(Mathf.Repeat(phase, 1f) * count));

    public bool IsComplete =>
        headSpin.Length == SpinFrames && headStep.Length == StepFrames * OpenSteps.Length && headWide.Length == WideFrames
        && drum.Length == PartFrames && tail.Length == PartFrames
        && plateSaw != null && platePlain != null && joint != null && saw != null && headMaterial != null && partMaterial != null;
}
