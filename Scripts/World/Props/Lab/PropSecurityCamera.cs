using UnityEngine;

/// <summary>
/// 감시 카메라 장식(연구소, 2026-11-30 — 감시 카메라 특징). 가까이 있는 Player 쪽으로 천천히 고개를 돌리고(Visual/Pivot 회전만, 휴식 자세 기준 ±70도),
/// 멀면 좌우로 천천히 훑는다. 렌즈는 주황으로 깜박인다(기록 중). 화면 밖 멀리 있으면 갱신하지 않는다(장식 — 판정 없음).
/// 자식(설계 §4): Visual/Mount, Visual/Pivot, Visual/Pivot/Head, Visual/Pivot/Head/Lens, Visual/Pivot/Cone.
/// </summary>
[DisallowMultipleComponent]
public sealed class PropSecurityCamera : MonoBehaviour, IDungeonPropPart
{
    [SerializeField, Range(10f, 90f)] private float sweep = 70f;
    [SerializeField, Min(1f), Tooltip("Player를 따라보는 거리(칸)")] private float watchRange = 14f;
    [SerializeField, Min(10f), Tooltip("회전 속도(도/초)")] private float turnSpeed = 70f;

    private Transform pivot, head;
    private Renderer[] lens, cone;
    private float restZ, angle, clock, phase;
    private Vector2 restDir = Vector2.down;
    private bool cached;

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        pivot = LabPropSettings.Find(transform, "Visual/Pivot");
        head = LabPropSettings.Find(transform, "Visual/Pivot/Head");
        lens = LabPropSettings.Renderers(transform, "Visual/Pivot/Head/Lens");
        cone = LabPropSettings.Renderers(transform, "Visual/Pivot/Cone");
        if (pivot != null)
        {
            restZ = pivot.localEulerAngles.z;
            var target = lens.Length > 0 && lens[0] != null ? lens[0].transform : head;
            if (target != null)
            {
                var d = (Vector2)(target.position - pivot.position);
                if (d.sqrMagnitude > .0001f) restDir = d.normalized;
            }
        }
        phase = Random.value * 10f;
    }

    public void OnPropSpawned(DungeonProp prop) { Cache(); angle = 0f; }
    public void OnPropReturning(DungeonProp prop) { }

    private void Update()
    {
        clock += Time.deltaTime;
        var cam = Camera.main;
        if (cam != null && ((Vector2)(cam.transform.position - transform.position)).sqrMagnitude > 60f * 60f) return;
        float goal = Mathf.Sin((clock + phase) * .35f) * sweep * .6f;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (player != null && pivot != null)
        {
            Vector2 to = (Vector2)player.transform.position + Vector2.up * .75f - (Vector2)pivot.position;
            if (to.sqrMagnitude < watchRange * watchRange) goal = Mathf.Clamp(Vector2.SignedAngle(restDir, to), -sweep, sweep);
        }
        angle = Mathf.MoveTowardsAngle(angle, goal, turnSpeed * Time.deltaTime);
        if (pivot != null) pivot.localRotation = Quaternion.Euler(0f, 0f, restZ + angle);
        bool rec = Mathf.Repeat(clock + phase, 1.2f) < .6f;
        // 3차: 주황은 장식 — 발광 세기 1.0 이하.
        LabPropSettings.Tint(lens, rec ? LabColors.ThemeOrange : LabColors.Off, rec ? .95f : .25f);
        var c = LabColors.ThemeOrange;
        LabPropSettings.Tint(cone, new Color(c.r, c.g, c.b, .06f), .5f);
    }
}
