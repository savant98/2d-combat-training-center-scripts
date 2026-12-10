using UnityEngine;

// 거미형 추적자의 머리 위 HUD(막대·넉다운 표시 묶음)를 몸 표시 위치로 옮기고, 경직 게이지 막대를 유지한다.
// - 게임플레이(PursuerHealth)는 읽기 전용 상태(Stage·StageTime·GaugeRatio)만 내고, 이 UI 쪽 컴포넌트가 읽어 표시한다.
// - 위치: hud.position = 리그 몸 중심 + offset(월드 위쪽 — 천장에 붙어도 막대는 위에 있다). 루트 아래 HUD라 몸의 거울 반전·기울기를 받지 않는다.
// - 막대: 경직 중이면 경직 진행(StageTime 합 / (staggerSeconds + staggerRebootSeconds)), 아니면 게이지가 있을 때 1 − GaugeRatio를
//   refreshInterval마다 EnemyUI.ShowHP로 다시 알린다(EnemyUI가 1초 뒤 막대를 숨기므로 유지가 필요하다).
[DefaultExecutionOrder(260)]
[DisallowMultipleComponent]
public sealed class PursuerHudAnchor : MonoBehaviour
{
    [SerializeField] private SpiderRig rig;
    [SerializeField] private PursuerHealth health;
    [SerializeField] private EnemyUI ui;
    [Tooltip("옮길 HUD 루트(Root 아래 HUD 노드).")]
    [SerializeField] private Transform hud;
    [Tooltip("몸 중심에서 HUD까지(월드, 칸).")]
    [SerializeField] private Vector3 offset = new(0f, 1.35f, 0f);
    [Tooltip("막대를 다시 알리는 간격(초).")]
    [SerializeField, Min(.02f)] private float refreshInterval = .1f;

    private float nextRefresh;

    private void Awake()
    {
        if (rig == null) rig = GetComponent<SpiderRig>();
        if (health == null) health = GetComponentInChildren<PursuerHealth>(true);
        if (ui == null) ui = GetComponentInChildren<EnemyUI>(true);
        if (hud == null)
        {
            hud = transform.Find("HUD");
            if (hud == null && ui != null) hud = ui.transform;
        }
    }

    private void OnEnable() => nextRefresh = 0f;

    private void LateUpdate()
    {
        if (hud != null && rig != null)
        {
            Vector3 position = rig.BodyWorld + offset;
            position.z = hud.position.z;
            hud.position = position;
        }
        if (Time.time < nextRefresh) return;
        nextRefresh = Time.time + refreshInterval;
        if (ui == null || health == null) return;

        float value;
        if (health.Stage != PursuerHealth.StaggerStage.None)
        {
            var settings = health.Settings;
            float down = settings != null ? settings.staggerSeconds : 3f;
            float reboot = settings != null ? settings.staggerRebootSeconds : .7f;
            float elapsed = health.Stage == PursuerHealth.StaggerStage.Down ? health.StageTime : down + health.StageTime;
            value = Mathf.Clamp01(elapsed / Mathf.Max(.01f, down + reboot));
        }
        else
        {
            float gauge = health.GaugeRatio;
            if (gauge <= 0f) return;
            value = 1f - gauge;
        }
        ui.ShowHP(value, health.IsBossEnemy);
    }
}
