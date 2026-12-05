using UnityEngine;

// 헤비 펜서 2연타의 궤도면 궤적(표시 전용 — 판정은 HeavyFencerCleaveAbility가 모터로 한다).
// 4차(2026-12-05 사용자 요청: Player 무기의 궤적을 만든 방식처럼, 정면을 가로로 베는 궤적이 잘 보이게).
// - Player 칼 궤적(Player/SwordSlashArc)과 같은 방식이다. 칼이 도는 '궤도면'에 사각형을 놓고, 셰이더(Enemy/OrbitSlashArc)가
//   머리(칼 각도)·꼬리(궤적을 켠 각도)·폭·세기·칼끝 섬광으로 초승달 띠를 그린다. 기울인 면이라 화면에서는 몸 앞으로 넓게 퍼진 타원 고리가 된다.
// - 같은 면에 사각형 두 장(Front·Back)을 겹친다. Front는 화면 쪽 반(각도 0~180)만 코어 앞에, Back은 안쪽 반만 몸 뒤에 그린다
//   (_HalfMask — 경계는 서로 섞여 이음매가 없다). 칼이 몸 뒤를 지나는 동안의 궤적은 몸에 가려진다.
// - 타마다 한 벌(1타·2타)이라 1타 잔상이 사라지는 동안 2타 궤적이 겹쳐 그려진다.
// - Model 아래에 두어 몸(오프셋·기울기·좌우 반전)을 따라간다. 판정·물리에는 관여하지 않는다.
public sealed class HeavyFencerOrbitSlash : MonoBehaviour
{
    public const int Count = 2;

    [SerializeField] private Transform plane;
    [Tooltip("타마다(1타·2타) 화면 쪽 반을 그리는 렌더러입니다.")]
    [SerializeField] private SpriteRenderer[] fronts = new SpriteRenderer[Count];
    [Tooltip("타마다(1타·2타) 안쪽 반을 그리는 렌더러입니다.")]
    [SerializeField] private SpriteRenderer[] backs = new SpriteRenderer[Count];
    [Tooltip("셰이더 _RadiusUnit과 같은 값(사각형 UV 반폭 0.5에서 칼끝 반지름이 차지하는 비율)입니다.")]
    [SerializeField, Range(.1f, 1f)] private float radiusUnit = .72f;
    [Tooltip("사각형이 카메라 앞 클리핑에 걸리지 않도록 궤도면을 화면 안쪽으로 미는 거리(칸 — 정사영이라 보이는 자리는 같다)입니다.")]
    [SerializeField] private float depthPush = 6f;

    private static readonly int HeadId = Shader.PropertyToID("_Head"), TailId = Shader.PropertyToID("_Tail"), WidthId = Shader.PropertyToID("_Width");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha"), FlareId = Shader.PropertyToID("_Flare"), HalfMaskId = Shader.PropertyToID("_HalfMask");

    private MaterialPropertyBlock block;
    private readonly float[] heads = new float[Count], tails = new float[Count], alphas = new float[Count];

    public Transform Plane => plane;
    public float RadiusUnit => radiusUnit;
    /// <summary>검증용: 타 index의 궤적이 보이는지와 머리·꼬리 각도(도)·세기.</summary>
    public bool Visible(int index) => Valid(index) && fronts[index] != null && fronts[index].enabled;
    public float Head(int index) => Valid(index) ? heads[index] : 0f;
    public float Tail(int index) => Valid(index) ? tails[index] : 0f;
    public float Alpha(int index) => Valid(index) ? alphas[index] : 0f;
    public SpriteRenderer Front(int index) => Valid(index) ? fronts[index] : null;
    public SpriteRenderer Back(int index) => Valid(index) ? backs[index] : null;

    private void Awake() => block = new MaterialPropertyBlock();

    private void OnDisable() => HideAll();

    /// <summary>궤도면을 놓는다: 중심(Model 3D, z = 화면 쪽)과 각도 0(앞)·90(화면 쪽) 단위 벡터, 칼끝 반지름(칸).</summary>
    public void SetPlane(Vector3 center, Vector3 forward, Vector3 side, float tipRadius)
    {
        if (plane == null) return;
        // rig 3D(z = 화면 쪽) → Unity 로컬(z = 화면 안쪽). 사각형의 +X가 각도 0, +Y가 각도 90이 되게 돌린다.
        var a = new Vector3(forward.x, forward.y, -forward.z);
        var b = new Vector3(side.x, side.y, -side.z);
        plane.localPosition = new Vector3(center.x, center.y, depthPush - center.z);
        plane.localRotation = Quaternion.LookRotation(Vector3.Cross(a, b), b);
        plane.localScale = Vector3.one * (2f * tipRadius / Mathf.Max(.01f, radiusUnit));
    }

    /// <summary>타 index의 궤적을 그린다(세기가 0이거나 머리·꼬리가 같으면 숨긴다).</summary>
    public void Drive(int index, float head, float tail, float width, float alpha, float flare)
    {
        if (!Valid(index)) return;
        heads[index] = head;
        tails[index] = tail;
        alphas[index] = alpha;
        bool on = alpha > .001f && Mathf.Abs(head - tail) >= .5f && width > 1e-4f;
        Apply(fronts[index], on, 1f, head, tail, width, alpha, flare);
        Apply(backs[index], on, -1f, head, tail, width, alpha, flare);
    }

    public void Hide(int index)
    {
        if (!Valid(index)) return;
        alphas[index] = 0f;
        if (fronts[index] != null) fronts[index].enabled = false;
        if (backs[index] != null) backs[index].enabled = false;
    }

    public void HideAll()
    {
        for (int i = 0; i < Count; i++) Hide(i);
    }

    private bool Valid(int index) => index >= 0 && index < Count && fronts != null && backs != null && index < fronts.Length && index < backs.Length;

    private void Apply(SpriteRenderer view, bool on, float mask, float head, float tail, float width, float alpha, float flare)
    {
        if (view == null) return;
        view.enabled = on;
        if (!on) return;
        block ??= new MaterialPropertyBlock();
        view.GetPropertyBlock(block);
        block.SetFloat(HeadId, head);
        block.SetFloat(TailId, tail);
        block.SetFloat(WidthId, width);
        block.SetFloat(AlphaId, alpha);
        block.SetFloat(FlareId, flare);
        block.SetFloat(HalfMaskId, mask);
        view.SetPropertyBlock(block);
    }
}
