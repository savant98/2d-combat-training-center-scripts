using UnityEngine;

// Supervisor 파괴 연출의 본체 사본에 죽는 순간의 자세를 옮긴다(2026-12-21 적 검수 1차 SV-death '파괴 Animation은 idle이 아니라 break 상태 기준').
// - 사본은 생성 도구(SupervisorEnemySetup)가 브레이크 자세(Supervisor_Break 0초 — 코어가 옆으로 눕고 칼날 그룹이 기운 자세, 연결 사슬도 그 자세로
//   푼 고리, 추진기 노즐은 아래)로 굽는다. 쉴드를 쓰는 Supervisor는 브레이크 중에만 체력 피해를 받으므로 보통 이 자세에서 죽는다.
// - 파괴 효과는 EnemyHealth.destroyFeedback의 입자 Prefab으로, 사망 순간 체력(HitBox — 코어 그룹 아래) 자리·회전에 켜진다. 켜지는 순간(OnEnable)
//   같은 자리에서 죽은(체력 0) Supervisor를 찾아(SupervisorRig.FindDying):
//   ① 본체 Model(파괴 Clip이 회전·크기만 움직인다)의 원점을 원본 코어 그룹 원점으로 옮긴다 — 좌우 반전·코어 기울기와 관계없이 흔들림·줄어듦의 중심이 코어다.
//   ② 사본 부품마다 원본 부품의 월드 행렬을 Model 쉬는 자세(구운 회전·크기) 기준 지역 자세로 옮긴다. 좌우 반전(행렬식 < 0)은 가로 Scale 음수.
//   ③ 원본 Renderer가 꺼진 부품(연결 사슬이 짧아져 남는 고리 등)은 사본도 끈다. 사본에 없는 고리(브레이크 자세보다 사슬이 길 때)는 그리지 않는다.
// - 원본을 못 찾으면(미리보기 등) 구운 브레이크 자세 그대로 둔다. 풀에서 다시 켤 때마다 구운 자세·보임으로 되돌린 뒤 옮긴다
//   (파괴 Clip 끝에 Model 배율이 0이 되므로 지금 Transform이 아니라 구운 값을 기준으로 쓴다).
// - 부품 대응은 생성 도구가 기록한 원본 루트 기준 자식 순번 경로다. 실행 중에 붙는 자식(대비 선·Trail)은 뒤에 붙어 순번이 바뀌지 않는다.
[DisallowMultipleComponent]
public sealed class SupervisorDeathPose : MonoBehaviour
{
    [Tooltip("본체 사본 Model(파괴 Clip Animator — 회전·크기만 움직인다)")]
    [SerializeField] private Transform model;
    [Tooltip("원본 루트 기준 코어 그룹 자식 순번 경로(사본 Model 원점이 놓일 자리)")]
    [SerializeField] private string corePath = "";
    [Tooltip("본체 사본 부품(Model 아래)")]
    [SerializeField] private Transform[] parts = System.Array.Empty<Transform>();
    [Tooltip("parts와 같은 순서 — 원본 루트 기준 자식 순번 경로(예: 0/2/3/0/1)")]
    [SerializeField] private string[] sourcePaths = System.Array.Empty<string>();

    private Vector3 modelPosition;
    private Quaternion modelRotation = Quaternion.identity;
    private Vector3 modelScale = Vector3.one;
    private Vector3[] bakedPosition;
    private Quaternion[] bakedRotation;
    private Vector3[] bakedScale;
    private bool[] bakedShown;
    private SpriteRenderer[] renderers;
    private int[][] paths;
    private int[] core;

    /// <summary>이번에 켜질 때 죽은 Supervisor의 자세를 옮겼는지.</summary>
    public bool Copied { get; private set; }
    /// <summary>이번에 옮길 때 원본이 꺼져 있어 함께 끈 부품 수.</summary>
    public int HiddenCount { get; private set; }
    /// <summary>이번에 옮길 때 원본 경로를 찾지 못한 부품 수(0이어야 한다).</summary>
    public int MissingCount { get; private set; }
    public int PartCount => parts.Length;
    public Transform Model => model;
    public Transform PartAt(int index) => parts[index];
    public string SourcePathAt(int index) => sourcePaths[index];
    public string CorePath => corePath;

    private void Awake()
    {
        if (model != null)
        {
            modelPosition = model.localPosition;
            modelRotation = model.localRotation;
            modelScale = model.localScale;
        }
        int n = Mathf.Min(parts.Length, sourcePaths.Length);
        bakedPosition = new Vector3[n];
        bakedRotation = new Quaternion[n];
        bakedScale = new Vector3[n];
        bakedShown = new bool[n];
        renderers = new SpriteRenderer[n];
        paths = new int[n][];
        for (int i = 0; i < n; i++)
        {
            var part = parts[i];
            if (part != null)
            {
                bakedPosition[i] = part.localPosition;
                bakedRotation[i] = part.localRotation;
                bakedScale[i] = part.localScale;
                renderers[i] = part.GetComponent<SpriteRenderer>();
                bakedShown[i] = renderers[i] != null && renderers[i].enabled;
            }
            paths[i] = Parse(sourcePaths[i]);
        }
        core = Parse(corePath);
    }

    private void OnEnable()
    {
        Restore();
        var rig = SupervisorRig.FindDying(transform.position);
        if (rig != null) Copy(rig.transform);
    }

    private void Restore()
    {
        Copied = false;
        HiddenCount = MissingCount = 0;
        if (bakedPosition == null) return;
        if (model != null)
        {
            model.SetLocalPositionAndRotation(modelPosition, modelRotation);
            model.localScale = modelScale;
        }
        for (int i = 0; i < bakedPosition.Length; i++)
        {
            if (parts[i] == null) continue;
            parts[i].SetLocalPositionAndRotation(bakedPosition[i], bakedRotation[i]);
            parts[i].localScale = bakedScale[i];
            if (renderers[i] != null && renderers[i].enabled != bakedShown[i]) renderers[i].enabled = bakedShown[i];
        }
    }

    // 원본 부품 월드 행렬 → 사본 Model 쉬는 자세(효과 루트 × 구운 회전·크기, 원점 = 원본 코어) 기준 행렬 → 부품 지역 자세.
    private void Copy(Transform source)
    {
        if (model == null) return;
        var coreGroup = Resolve(source, core);
        if (coreGroup != null)
        {
            Vector3 p = transform.InverseTransformPoint(coreGroup.position);
            model.localPosition = new Vector3(p.x, p.y, modelPosition.z);
        }
        Matrix4x4 toModel = (transform.localToWorldMatrix * Matrix4x4.TRS(model.localPosition, modelRotation, modelScale)).inverse;
        int hidden = 0, missing = 0;
        for (int i = 0; i < paths.Length; i++)
        {
            var part = parts[i];
            if (part == null) continue;
            var original = Resolve(source, paths[i]);
            var originalRenderer = original != null ? original.GetComponent<SpriteRenderer>() : null;
            if (originalRenderer == null) { missing++; continue; }
            Matrix4x4 m = toModel * original.localToWorldMatrix;
            Vector3 x = m.GetColumn(0), y = m.GetColumn(1), z = m.GetColumn(2);
            float sx = x.magnitude, sy = y.magnitude, sz = z.magnitude;
            if (sx > 1e-6f && sy > 1e-6f && sz > 1e-6f)
            {
                if (Vector3.Dot(Vector3.Cross(x, y), z) < 0f) sx = -sx;
                part.SetLocalPositionAndRotation(m.GetColumn(3), Quaternion.LookRotation(z / sz, y / sy));
                part.localScale = new Vector3(sx, sy, sz);
            }
            bool shown = originalRenderer.enabled && original.gameObject.activeInHierarchy;
            var copy = renderers[i];
            if (copy != null && !shown && copy.enabled)
            {
                copy.enabled = false;
                hidden++;
            }
        }
        HiddenCount = hidden;
        MissingCount = missing;
        Copied = true;
    }

    private static Transform Resolve(Transform root, int[] path)
    {
        if (path == null) return null;
        var t = root;
        foreach (int index in path)
        {
            if (t == null || index < 0 || index >= t.childCount) return null;
            t = t.GetChild(index);
        }
        return t;
    }

    private static int[] Parse(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var pieces = path.Split('/');
        var result = new int[pieces.Length];
        for (int i = 0; i < pieces.Length; i++)
            if (!int.TryParse(pieces[i], out result[i])) return null;
        return result;
    }
}
