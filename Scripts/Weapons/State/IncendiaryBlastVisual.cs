using UnityEngine;

// FeedbackPlayer가 위치를 지정하고 활성화할 때마다 발화 시점과 불씨 배치를 새로 잡는다.
// 수명이 끝난 인스턴스의 반환은 기존 피드백 풀에서 처리한다.
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshRenderer), typeof(MeshFilter))]
public sealed class IncendiaryBlastVisual : MonoBehaviour
{
    public const int PatternCount = 7;
    public const int CinderCount = 104;
    public const int DustCount = 13;
    public const float BurnTimeScale = .75f;
    public const float SheetSpan = 3.02f;

    [SerializeField] private bool detonation;
    [SerializeField] private float radius;
    [SerializeField] private Mesh[] patterns;
    [SerializeField] private MeshRenderer rim;
    public const int FirstOrder = 5;
    public const int RimOrder = FirstOrder + 64;

    private static readonly int Playback = Shader.PropertyToID("_Playback");
    private static readonly int RimIndex = Shader.PropertyToID("_RimIndex");
    private static readonly int Rim = Shader.PropertyToID("_Rim");
    private static Sequence impacts, burns, overlapping;

    // 두 종류의 연속 폭발은 같은 프레임에 겹쳐도 각자의 순서로 진행한다.
    private struct Sequence
    {
        private double last;
        private int count;
        public int Next(double now, float interval)
        {
            if (now < last || now - last > interval) count = 0;
            last = now;
            return count++;
        }
    }

    private MeshRenderer view;
    private MeshFilter geometry, rimGeometry;
    private MaterialPropertyBlock block, rimBlock;
    private double started;

    public bool IsDetonation => detonation;
    public float Radius => radius;
    public int Pattern { get; private set; }

    // 웹 시트의 경계는 각각 20번, 44번 프레임이다. 기폭은 같은 시간축을 75% 길이로 재생한다.
    public static float FrameAt(float age)
    {
        if (age < 1f / 6f) return age * 120f;
        if (age < 2f / 3f) return 20f + (age - 1f / 6f) * 48f;
        return 44f + (age - 2f / 3f) * 20f;
    }

    // 시안과 같이 120Hz로 계산한 팽창 반경 사이를 보간한다. 후속 화염 위에 그려야 하므로 시트와 분리한다.
    public static Vector4 RimAt(float age, float radius, bool small)
    {
        if (age <= .021f || age >= .30f) return Vector4.zero;
        float at = Mathf.Min(age * 120f, 18f);
        float index = Mathf.Floor(at);
        float Front(float frame) => 1f - .98f * Mathf.Pow(Mathf.Max(0f, 1f - frame / 18f), 2.2f);
        float front = Mathf.Lerp(Front(index), Front(index + 1), at - index);
        float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.021f, .081f, age))
                    * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.30f, .128f, age));
        return new Vector4(radius * front, alpha * (small ? .76f : 1f), age, small ? 1f : 0f);
    }

    private void OnEnable()
    {
        if (view == null)
        {
            view = GetComponent<MeshRenderer>();
            geometry = GetComponent<MeshFilter>();
            rimGeometry = rim.GetComponent<MeshFilter>();
            block = new MaterialPropertyBlock();
            rimBlock = new MaterialPropertyBlock();
        }
        started = Time.timeAsDouble;
        Pattern = (detonation ? burns.Next(started, .17f) : impacts.Next(started, .46f)) % PatternCount;
        geometry.sharedMesh = rimGeometry.sharedMesh = patterns[Pattern];
        // 관통으로 일곱 패턴이 한 바퀴 돌더라도 새 폭발은 이전 연기 위에 놓는다.
        view.sortingOrder = FirstOrder + overlapping.Next(started, 1.45f) % (RimOrder - FirstOrder);
        rimBlock.SetFloat(RimIndex, Pattern);
        SetTime(0f);
    }

    private void SetTime(float age)
    {
        block.SetVector(Playback, new Vector4(age, FrameAt(age), radius, detonation ? 1f : 0f));
        view.SetPropertyBlock(block);
        Vector4 ring = RimAt(age, radius, detonation);
        rim.enabled = ring.x > 0f;
        if (rim.enabled)
        {
            rimBlock.SetVector(Rim, ring);
            rim.SetPropertyBlock(rimBlock);
        }
    }

    private void LateUpdate()
    {
        float elapsed = Mathf.Max(0f, (float)(Time.timeAsDouble - started));
        SetTime(detonation ? elapsed / BurnTimeScale : elapsed);
    }
}
