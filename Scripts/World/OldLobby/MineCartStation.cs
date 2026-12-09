using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// 구 로비 오른쪽 끝 광차 정거장(2026-12-08 사용자 요청: "이동은 광차로 구 로비 우측 통로에서 탑승").
/// - 평소: 광차가 정박대에 전원이 꺼진 채 서 있다(표시등 희미한 붉은빛, 행선판 STANDBY).
/// - 훈련 메뉴에서 '광차 호출'(RequestCall): 표시등이 흰빛으로 켜지고 광차 전조등·경고등이 들어온 뒤 탑승 지점이 열린다.
/// - 탑승(상호작용): 광차 이동(MineCartTransitSO, 출발)으로 훈련 방에 들어간다. 이동이 끝나면 호출이 풀린다.
/// - 훈련이 끝나 돌아올 때(귀환)는 광차가 오른쪽 갱도에서 들어와 이 정박대에 선다(OldLobbyRoom.CreateReturnRequest).
/// 광차 모델은 이동 중에 MineCartTransitRide가 가져가고, 끝나면 DockCar로 돌려 둔다.
/// </summary>
[DisallowMultipleComponent]
public sealed class MineCartStation : MonoBehaviour, IFacilityInteractTarget
{
    [Header("구성")]
    [SerializeField] private MineCartTransitCar car;
    [SerializeField, Tooltip("광차 정박 자리(레일 위 바퀴 바닥 가운데)")] private Transform dock;
    [SerializeField, Tooltip("귀환한 광차에서 내린 Player가 서는 곳(정박대 왼쪽 승강장)")] private Transform alightStand;
    [SerializeField] private FacilityInteractPoint boardPoint;
    [SerializeField, Tooltip("정거장 표시등(대기 = 희미한 붉은빛, 호출 = 흰빛)")] private Renderer[] lamps = System.Array.Empty<Renderer>();
    [SerializeField] private TMP_Text destinationBoard;
    [SerializeField, Tooltip("훈련 방. 비우면 TrainingRoomHost가 있는 방을 찾는다")] private Room trainingRoom;

    [Header("빛·글씨")]
    [SerializeField, ColorUsage(true, true)] private Color lampIdle = new Color(.55f, .05f, .04f, 1f);
    [SerializeField, ColorUsage(true, true)] private Color lampCalled = new Color(2.3f, 2.45f, 2.6f, 1f);
    [SerializeField] private string idleText = "LINE 02  |  STANDBY";
    [SerializeField, Tooltip("{0} = 훈련 제목")] private string calledFormat = "LINE 02  |  {0}";

    [Header("연출")]
    [SerializeField, Min(0f)] private float powerUpTime = 1.1f;
    [SerializeField] private SoundOptions callSound;
    [SerializeField] private SoundOptions powerSound;
    [SerializeField] private FeedbackDataSO powerFeedback;

    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private MaterialPropertyBlock block;
    private Coroutine powerRoutine;

    /// <summary>호출한 훈련(없으면 null).</summary>
    public WaveDataSO PendingWave { get; private set; }
    public bool IsCalled => PendingWave != null;
    public bool IsPoweringUp => powerRoutine != null;
    public MineCartTransitCar Car => car;
    public Transform Dock => dock;
    public Transform AlightStand => alightStand != null ? alightStand : dock;
    public FacilityInteractPoint BoardPoint => boardPoint;
    /// <summary>광차가 정박대에 붙어 있는가(이동 중에는 이동 장치가 가져간다).</summary>
    public bool HoldsCar => car != null && car.transform.parent == transform;
    public int Calls { get; private set; }

    private void OnEnable()
    {
        block ??= new MaterialPropertyBlock();
        if (HoldsCar) PlaceDocked();
        ApplyIdleOrCalled();
    }

    private void OnDisable()
    {
        if (powerRoutine != null) { StopCoroutine(powerRoutine); powerRoutine = null; }
    }

    /// <summary>훈련 메뉴의 '광차 호출'. 같은 훈련을 다시 골라도 된다(행선판만 바뀐다).</summary>
    public void RequestCall(WaveDataSO wave)
    {
        if (wave == null) return;
        bool already = IsCalled;
        PendingWave = wave;
        Calls++;
        SetBoard();
        if (already) return;
        if (powerRoutine != null) StopCoroutine(powerRoutine);
        powerRoutine = isActiveAndEnabled ? StartCoroutine(PowerUp()) : null;
        if (powerRoutine == null) ApplyIdleOrCalled();
    }

    /// <summary>이동을 마쳤거나 호출을 거둘 때.</summary>
    public void ClearCall()
    {
        PendingWave = null;
        if (powerRoutine != null) { StopCoroutine(powerRoutine); powerRoutine = null; }
        ApplyIdleOrCalled();
    }

    private IEnumerator PowerUp()
    {
        Vector3 at = dock != null ? dock.position : transform.position;
        FacilityFeedback.Play(callSound, at);
        // 표시등이 차례로 켜진다.
        for (int i = 0; i < lamps.Length; i++)
        {
            if (lamps[i] != null) Tint(lamps[i], lampCalled);
            for (float t = 0f; t < powerUpTime * .5f / Mathf.Max(1, lamps.Length); t += Time.deltaTime) yield return null;
        }
        FacilityFeedback.Play(powerSound, at);
        if (powerFeedback != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.Play(powerFeedback, at);
        if (car != null && HoldsCar)
        {
            car.SetPowered(true);
            car.SetBeacons(true);
        }
        for (float t = 0f; t < powerUpTime * .5f; t += Time.deltaTime) yield return null;
        if (car != null && HoldsCar) car.SetBeacons(false);
        powerRoutine = null;
    }

    // ===================== 탑승 =====================

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point) =>
        IsCalled && powerRoutine == null && HoldsCar && player != null && player.Health != null && !player.Health.IsDead
        && (RoomTransitionManager.Instance == null || !RoomTransitionManager.Instance.IsTransitioning)
        && (MineCartTransitRide.Instance == null || !MineCartTransitRide.Instance.IsBusy);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!ShowFacilityHint(player, point)) { point.Reject(); return; }
        var target = ResolveTrainingRoom(out var host);
        if (target == null || host == null || host.entryPoint == null) { point.Reject(); return; }
        point.HideHint();
        RoomTransitionManager.Instance.RequestTransition(new RoomTransitionRequest
        {
            targetRoom = target,
            waveData = PendingWave,
            teleportPoint = host.entryPoint,
            transitionEffect = MineCartTransitSO.Create(MineCartTransitRide.Mode.Outbound, this),
        });
    }

    private Room ResolveTrainingRoom(out TrainingRoomHost host)
    {
        host = trainingRoom != null ? trainingRoom.GetComponent<TrainingRoomHost>() : TrainingHome.FindTrainingHost();
        return host != null ? host.GetComponent<Room>() : null;
    }

    // ===================== 이동 장치와 주고받기 =====================

    /// <summary>이동 장치가 광차를 가져간다(부모만 바꾸고 월드 위치는 그대로).</summary>
    internal MineCartTransitCar DetachCar(Transform holder)
    {
        if (car == null) return null;
        car.transform.SetParent(holder, true);
        return car;
    }

    /// <summary>광차를 정박대로 돌려 둔다(전원은 호출 상태를 따른다).</summary>
    internal void DockCar()
    {
        if (car == null) return;
        if (car.transform.parent != transform) car.transform.SetParent(transform, true);
        PlaceDocked();
        car.SetBeacons(false);
        car.SetSparks(0f);
        car.SetPowered(IsCalled);
    }

    private void PlaceDocked()
    {
        if (car == null || dock == null) return;
        var t = car.transform;
        t.position = new Vector3(dock.position.x, dock.position.y, t.position.z);
        t.rotation = Quaternion.identity;
    }

    private void ApplyIdleOrCalled()
    {
        foreach (var lamp in lamps) if (lamp != null) Tint(lamp, IsCalled ? lampCalled : lampIdle);
        if (car != null && HoldsCar) car.SetPowered(IsCalled);
        SetBoard();
    }

    private void SetBoard()
    {
        if (destinationBoard == null) return;
        if (!IsCalled) { destinationBoard.text = idleText; return; }
        var entry = TrainingCatalogSO.Load()?.FindByWaveData(PendingWave);
        string title = entry != null ? entry.Title : PendingWave.name;
        destinationBoard.text = string.Format(calledFormat, title);
    }

    private void Tint(Renderer r, Color color)
    {
        block ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        var m = r.sharedMaterial;
        if (m != null && m.HasProperty(BaseColorId)) block.SetColor(BaseColorId, color);
        block.SetColor(ColorId, color);
        r.SetPropertyBlock(block);
    }
}
