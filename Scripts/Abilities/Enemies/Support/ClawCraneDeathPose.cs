using UnityEngine;

// 집게 크레인 파괴 연출의 본체 사본에 죽는 순간의 자세를 옮긴다(2026-12-20 4차 검수 CC-hit '파괴될 때 오브젝트가 idle 모션 → break 모션').
// - 파괴 효과는 EnemyHealth.destroyFeedback의 입자 Prefab으로, 사망 순간 적 체력(HitBox) 자리·회전에 켜진다. 켜지는 순간(OnEnable) 같은 자리에서
//   죽은(체력 0) 집게 크레인을 찾아(ClawCraneRig.FindDying) 본체 사본 부품마다 원본 부품의 월드 자세를 효과 루트 기준 자세로 옮긴다.
//   브레이크로 떨어져 바닥에 놓이고 훅을 눕힌 자세·멈춘 팬 날·케이블 길이와 좌우 반전이 그대로 남는다(쉬는 자세 사본으로 일어서지 않는다).
// - 본체 사본은 Model 아래 평평한 부품들이고 Model의 흔들림·크기 맥동(파괴 Clip)은 그 위에 그대로 걸린다. 부품 자식인 대비 선도 함께 따른다.
// - 원본을 못 찾으면(미리보기 등) Prefab에 구운 쉬는 자세 그대로 둔다. 풀에서 다시 켤 때마다 구운 자세로 되돌린 뒤 옮긴다.
// - 부품 대응은 생성 도구(MineEnemySetup)가 기록한 원본 Body 기준 자식 순번 경로다(같은 이름 부품이 여럿이어도 맞는다).
[DisallowMultipleComponent]
public sealed class ClawCraneDeathPose : MonoBehaviour
{
    [Tooltip("본체 사본 부품(Model 아래)")]
    [SerializeField] private Transform[] parts = System.Array.Empty<Transform>();
    [Tooltip("parts와 같은 순서 — 원본 Body 기준 자식 순번 경로(예: 3/0/1)")]
    [SerializeField] private string[] sourcePaths = System.Array.Empty<string>();

    private Vector3[] bakedPosition;
    private Quaternion[] bakedRotation;
    private Vector3[] bakedScale;
    private int[][] paths;

    /// <summary>이번에 켜질 때 죽은 집게 크레인의 자세를 옮겼는지.</summary>
    public bool Copied { get; private set; }
    public int PartCount => parts.Length;
    public Transform PartAt(int index) => parts[index];
    public string SourcePathAt(int index) => sourcePaths[index];

    private void Awake()
    {
        int n = Mathf.Min(parts.Length, sourcePaths.Length);
        bakedPosition = new Vector3[n];
        bakedRotation = new Quaternion[n];
        bakedScale = new Vector3[n];
        paths = new int[n][];
        for (int i = 0; i < n; i++)
        {
            if (parts[i] != null)
            {
                bakedPosition[i] = parts[i].localPosition;
                bakedRotation[i] = parts[i].localRotation;
                bakedScale[i] = parts[i].localScale;
            }
            paths[i] = Parse(sourcePaths[i]);
        }
    }

    private void OnEnable()
    {
        Restore();
        var rig = ClawCraneRig.FindDying(transform.position);
        if (rig != null && rig.Body != null) Copy(rig.Body);
    }

    private void Restore()
    {
        Copied = false;
        if (bakedPosition == null) return;
        for (int i = 0; i < bakedPosition.Length; i++)
            if (parts[i] != null) { parts[i].SetLocalPositionAndRotation(bakedPosition[i], bakedRotation[i]); parts[i].localScale = bakedScale[i]; }
    }

    // 원본 부품 월드 행렬 → 효과 루트 기준 행렬 → 부품 지역 자세(Model이 쉬는 자세 = 단위 변환이라고 본다).
    // 좌우 반전(행렬식 < 0)은 가로 Scale을 음수로 두고 나머지를 순수 회전으로 푼다.
    private void Copy(Transform body)
    {
        Matrix4x4 toRoot = transform.worldToLocalMatrix;
        for (int i = 0; i < paths.Length; i++)
        {
            var part = parts[i];
            var source = Resolve(body, paths[i]);
            if (part == null || source == null) continue;
            Matrix4x4 m = toRoot * source.localToWorldMatrix;
            Vector3 x = m.GetColumn(0), y = m.GetColumn(1), z = m.GetColumn(2);
            float sx = x.magnitude, sy = y.magnitude, sz = z.magnitude;
            if (sx < 1e-6f || sy < 1e-6f || sz < 1e-6f) continue;
            if (Vector3.Dot(Vector3.Cross(x, y), z) < 0f) sx = -sx;
            Quaternion rotation = Quaternion.LookRotation(z / sz, y / sy);
            part.SetLocalPositionAndRotation(m.GetColumn(3), rotation);
            part.localScale = new Vector3(sx, sy, sz);
        }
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
