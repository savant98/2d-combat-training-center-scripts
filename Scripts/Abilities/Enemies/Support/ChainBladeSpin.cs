using UnityEngine;

/// <summary>
/// 체인톱 칼날 그림을 정한 속도로 돌린다(2026-12-22 Supervisor 로켓 Thorn — 보스 칼날과 같은 부품 그림).
/// 보스 몸의 칼날은 SupervisorRig가 패턴 단계에 맞춰 돌리고, 이 컴포넌트는 Speed(초당 톱니 수)만 따른다 — 계산은 SupervisorRig와 같다:
/// 체인 프레임은 톱니 한 칸 동안 한 바퀴, 끝 톱니바퀴(noses)는 톱니 한 칸에 noseDegreesPerTooth만큼 돈다.
/// 켜질 때(풀에서 다시 나올 때) 첫 프레임부터 시작한다.
/// </summary>
public sealed class ChainBladeSpin : MonoBehaviour
{
    [Tooltip("체인 그림(프레임을 바꿔 돈다)")]
    [SerializeField] private SpriteRenderer[] chains = System.Array.Empty<SpriteRenderer>();
    [Tooltip("체인 실루엣(chains와 같은 순서)")]
    [SerializeField] private SpriteRenderer[] chainSilhouettes = System.Array.Empty<SpriteRenderer>();
    [SerializeField] private Sprite[] chainFrames = System.Array.Empty<Sprite>();
    [Tooltip("체인 실루엣 프레임(chainFrames와 같은 순서)")]
    [SerializeField] private Sprite[] chainSilhouetteFrames = System.Array.Empty<Sprite>();
    [Tooltip("끝 톱니바퀴")]
    [SerializeField] private Transform[] noses = System.Array.Empty<Transform>();
    [Tooltip("톱니바퀴마다 회전 방향(+1 반시계, -1 시계 — 체인이 도는 방향)")]
    [SerializeField] private float[] noseSigns = System.Array.Empty<float>();
    [SerializeField] private float noseDegreesPerTooth = 180f;
    [Tooltip("초당 톱니 수(0이면 멈춤)")]
    [SerializeField, Min(0f)] private float speed = 14f;

    private float phase;
    private int shownFrame = -1;

    public float Speed
    {
        get => speed;
        set => speed = Mathf.Max(0f, value);
    }

    public float Phase => phase;
    public int FrameCount => chainFrames.Length;

    private void OnEnable()
    {
        phase = 0f;
        shownFrame = -1;
        Apply();
    }

    private void LateUpdate()
    {
        if (speed <= 0f) return;
        phase = Mathf.Repeat(phase + speed * Time.deltaTime, 2f);
        Apply();
    }

    private void Apply()
    {
        int frames = chainFrames.Length;
        if (frames > 0)
        {
            int frame = Mathf.FloorToInt(phase * frames) % frames;
            if (frame != shownFrame)
            {
                shownFrame = frame;
                foreach (var chain in chains)
                    if (chain != null) chain.sprite = chainFrames[frame];
                if (chainSilhouetteFrames.Length == frames)
                    foreach (var silhouette in chainSilhouettes)
                        if (silhouette != null) silhouette.sprite = chainSilhouetteFrames[frame];
            }
        }
        for (int i = 0; i < noses.Length; i++)
            if (noses[i] != null)
                noses[i].localRotation = Quaternion.Euler(0f, 0f, (i < noseSigns.Length ? noseSigns[i] : -1f) * phase * noseDegreesPerTooth);
    }
}
