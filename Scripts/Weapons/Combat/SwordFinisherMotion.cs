using UnityEngine;
using static UnityEngine.Mathf;
using static SwordFinisherSlash;

// 시안과 같은 60Hz 변환 표를 실제 애니메이션 클립에서 한 번만 읽는다.
// 빈 Transform만 샘플링한다. 실물 Animator, 재질, 렌더러, 판정에는 키를 기록하지 않는다.
internal sealed class SwordFinisherMotion
{
    internal const float Strike = .8f;
    private const int Rate = 60, Count = 5;
    private const int From = 33, Start = 48, End = 60;
    private readonly SwordGearAxes[,] keys = new SwordGearAxes[End - From + 1, Count];
    private static readonly float[] Times = { .56f, .64f, SwingStart, Strike, .831f, .885f, .98f, 1.02f };
    private static readonly float[] Samples = { .56f, .656f, .80f, .815f, .826f, .86f, .98f, 1.02f };
    private readonly SwordGearAxes[] axes = new SwordGearAxes[Count];
    internal SwordGearAxes this[int i] => axes[i];

    internal SwordFinisherMotion(Transform model, SwordGearChargeRig rig, AnimationSetSO clips)
    {
        var root = new GameObject("FinisherClipSampler") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            Transform CopyPath(Transform source)
            {
                if (source == model) return root.transform;
                var parent = CopyPath(source.parent);
                var node = parent.Find(source.name);
                if (node != null) return node;
                node = new GameObject(source.name).transform;
                node.SetParent(parent, false);
                node.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
                node.localScale = source.localScale;
                return node;
            }

            var parts = new Transform[Count];
            for (int i = 0; i < Count; i++) parts[i] = CopyPath(rig.Part(i));
            var space = Matrix4x4.Translate(Vector3.up * SwordGearChargeCanvas.CenterY);
            for (int frame = From; frame <= End; frame++)
            {
                bool draw = frame >= Start;
                var clip = draw ? clips.execute : clips.windup;
                clip.SampleAnimation(root, (frame - (draw ? Start : 0)) / (float)Rate);
                for (int i = 0; i < Count; i++)
                    keys[frame - From, i] = rig.Axes(i, space * parts[i].localToWorldMatrix);
            }
        }
        finally { Object.Destroy(root); }
    }

    internal static float Ramp(float t, float a, float b) => SmoothStep(0f, 1f, InverseLerp(a, b, t));

    // 발도 시작점에서 역회전하지 않도록 시안의 접선과 보간을 따른다.
    private static float Follow(float t)
    {
        t -= (Strike - SwingStart) * Ramp(t, Wind, Strike) * (1f - Ramp(t, Strike, Strike + .15f));
        if (t <= Times[0] || t >= Times[Times.Length - 1]) return t;
        int k = 0;
        while (t >= Times[k + 1]) k++;
        static float Slope(int i) => (Samples[i + 1] - Samples[i]) / (Times[i + 1] - Times[i]);
        static float Tangent(int i) => i == 0 || i == Times.Length - 1 ? 1f :
            2f / (1f / Slope(i - 1) + 1f / Slope(i));
        float span = Times[k + 1] - Times[k], u = (t - Times[k]) / span, v = 1f - u;
        return SmoothStep(Samples[k], Samples[k + 1], u)
            + u * v * span * (v * Tangent(k) - u * Tangent(k + 1));
    }

    private SwordGearAxes Sample(int i, float t)
    {
        float frame = Clamp(Follow(t) * Rate, From, End) - From;
        int k = Min(FloorToInt(frame), End - From - 1);
        return SwordGearAxes.Blend(keys[k, i], keys[k + 1, i], frame - k);
    }

    internal void Read(float t)
    {
        for (int i = 0; i < Count; i++) axes[i] = Sample(i, t);
    }

    internal Vector2 Tip(float t) => Sample(4, t).Point(-.085f, 1.33f);
}
