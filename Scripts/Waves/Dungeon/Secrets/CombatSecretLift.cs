using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Lobby의 승강기 원형(FieldElevatorCar + 정상 정박대 프레임·완충기·외문 애니메이션·효과음)과 동일한 연출로
/// Pioneer 결투장 우측 확장 방 ↔ Lobby 사이를 왕복한다.
/// - Pioneer 처치 후 우측 방 천장 승강로에서 모터음·경고등·케이블 회전·착지 완충기·먼지·외문 개방음과 함께 하강한다.
/// - 탑승 시 CombatSecretShaft.RunElevatorRide로 전투훈련 승강기(FieldElevatorRide)와 동일한 실시간 승강 연출을 수행한다.
/// </summary>
public sealed class CombatSecretLift : MonoBehaviour, IFacilityInteractTarget
{
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int ScrollId = Shader.PropertyToID("_ScrollOffset");

    [SerializeField] private CombatSecretEventSO settings;
    [SerializeField] private Transform leftDoor;
    [SerializeField] private Transform rightDoor;
    [SerializeField] private GameObject barrier;
    [SerializeField] private GameObject notice;
    [SerializeField] private Transform boardingStand;
    [SerializeField] private FacilityInteractPoint boarding;
    [SerializeField] private GameObject faultVisualRoot;
    [SerializeField] private Transform[] buffers = Array.Empty<Transform>();
    [SerializeField] private Renderer[] cableRenderers = Array.Empty<Renderer>();
    [SerializeField] private Renderer[] alarmLamps = Array.Empty<Renderer>();
    [SerializeField] private ParticleSystem arrivalDust;
    [SerializeField] private float doorSlideDistance = 2.5f;
    [SerializeField] private float doorSlideDuration = 0.45f;
    [SerializeField] private float arenaCableHeight = 22f;
    [SerializeField] private float lobbyCableHeight = 4.45f;
    [SerializeField] private float bufferStroke = 0.14f;
    [SerializeField] private float bufferDuration = 0.35f;
    [SerializeField, Min(1f)] private float autoCloseDistance = 3.5f;

    private Vector3 leftHome, rightHome;
    private Vector3[] bufferHomes;
    private float bufferKick = -1f;
    private float doorProgress;
    private float cableScroll;
    private bool alarmActive;
    private FieldElevatorCar car;
    private Animator lobbyAnimator;
    private LobbyPropAmbience lobbyAmbience;
    private Coroutine doorRoutine;
    private SoundHandle descentLoop;
    private MaterialPropertyBlock block;
    private bool inArena, ready, opened, riding;
    private bool closeAfterExit;
    private bool lobbyUnlockedApplied;

    public bool Ready => ready && !riding;
    public bool DoorsOpen => opened;
    public bool CanBoard => Ready && opened && doorRoutine == null && (car == null || car.DoorsSettled);
    public bool InArena => inArena;
    public Transform BoardingStand => boardingStand;
    public FieldElevatorCar Car => car;
    public float CableHeight => inArena ? arenaCableHeight : lobbyCableHeight;

    private bool LobbyUnlocked => DataManager.Instance != null && DataManager.Instance.HasCompletedEvent(CombatSecretEventSO.PioneerClearedEvent);

    private void Awake()
    {
        block = new MaterialPropertyBlock();
        if (leftDoor != null) leftHome = leftDoor.localPosition;
        if (rightDoor != null) rightHome = rightDoor.localPosition;
        CacheBuffers();
        lobbyAnimator = GetComponent<Animator>();
        lobbyAmbience = GetComponent<LobbyPropAmbience>();
        if (faultVisualRoot == null)
        {
            var spark = transform.Find("Model/Frame/Spark");
            if (spark != null) faultVisualRoot = spark.gameObject;
        }
    }

    private void Start()
    {
        if (!inArena) UpdateLobbyState(true);
    }

    private void OnDisable()
    {
        StopDescentLoop();
        ResetBuffers();
    }

    private void Update()
    {
        if (!inArena && !riding) UpdateLobbyState(false);

        // 10차: Lobby 전투훈련 엘리베이터(FieldElevatorTrigger)와 동일하게 문이 열려 있을 때 Player가 멀어지거나
        // 탑승 후 하차해 승강기를 벗어나면 내문·외문을 자동으로 다시 닫는다.
        if (Ready && opened && doorRoutine == null && (car == null || car.DoorsSettled))
        {
            var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
            if (player != null)
            {
                float dist = Mathf.Abs(player.transform.position.x - transform.position.x);
                float dy = Mathf.Abs(player.transform.position.y - transform.position.y);
                if (dist >= autoCloseDistance || dy >= 4.5f)
                {
                    closeAfterExit = false;
                    CloseDoorsAnimated();
                }
            }
        }

        float dt = Time.deltaTime;
        if (bufferKick >= 0f && bufferHomes != null)
        {
            bufferKick += dt;
            float k = Mathf.Clamp01(bufferKick / Mathf.Max(0.05f, bufferDuration));
            float depth = k < 0.2f ? k / 0.2f : 1f - Smooth((k - 0.2f) / 0.8f);
            for (int i = 0; i < buffers.Length; i++)
                if (buffers[i] != null) buffers[i].localPosition = bufferHomes[i] + Vector3.down * (bufferStroke * depth);
            if (k >= 1f) { bufferKick = -1f; ResetBuffers(); }
        }

        if (cableRenderers != null && cableRenderers.Length > 0)
        {
            cableScroll = Mathf.Repeat(cableScroll - dt * (alarmActive ? 1.8f : 0.45f), 1f);
            for (int i = 0; i < cableRenderers.Length; i++)
            {
                var r = cableRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetFloat(ScrollId, cableScroll);
                r.SetPropertyBlock(block);
            }
        }

        if (alarmLamps != null && alarmLamps.Length > 0)
        {
            float pulse = alarmActive ? Mathf.Lerp(0.4f, 4.2f, 0.5f + 0.5f * Mathf.Sin(Time.time * 12f)) : 0.2f;
            for (int i = 0; i < alarmLamps.Length; i++)
            {
                var r = alarmLamps[i];
                if (r == null) continue;
                var mat = r.sharedMaterial;
                if (mat == null || !mat.HasProperty(IntensityId)) continue;
                r.GetPropertyBlock(block);
                block.SetFloat(IntensityId, pulse);
                r.SetPropertyBlock(block);
            }
        }
    }

    private void UpdateLobbyState(bool instant)
    {
        bool active = GameManager.Instance != null && RoomManager.Instance?.CurrentRoom == GameManager.Instance.LobbyRoom && LobbyUnlocked;
        if (lobbyUnlockedApplied && ready == active) return;
        lobbyUnlockedApplied = true;
        ready = active;
        if (active && car == null && settings != null && settings.returnCar != null)
        {
            car = Instantiate(settings.returnCar, transform.position, Quaternion.identity, transform);
            // 10차: Lobby 전투훈련 엘리베이터처럼 기본 상태는 문이 닫혀 있다.
            car.SetDoors(false, true);
            car.SetBeacons(false);
            car.SetPanel(FieldElevatorCar.PanelMode.Idle);
            car.SetCableTop(transform.position + Vector3.up * lobbyCableHeight);
        }
        if (car != null) car.gameObject.SetActive(active);
        // 해금되어 정상 승강기가 도킹되면 로비의 고장 스파크·고장음·덜컥거림·출입금지 표지를 해제한다.
        if (faultVisualRoot != null) faultVisualRoot.SetActive(!active);
        if (lobbyAmbience != null) lobbyAmbience.enabled = !active;
        if (lobbyAnimator != null) lobbyAnimator.enabled = !active;
        if (notice != null) notice.SetActive(!active);
        if (barrier != null) barrier.SetActive(!active);
        SetOpen(false, true, false);
        if (boarding != null) boarding.gameObject.SetActive(active && !riding);
    }

    internal void ConfigureArena(CombatSecretEventSO asset, bool docked, bool suppressCarSpawn = false)
    {
        settings = asset;
        inArena = true;
        if (faultVisualRoot != null) faultVisualRoot.SetActive(false);
        if (lobbyAmbience != null) lobbyAmbience.enabled = false;
        if (lobbyAnimator != null) lobbyAnimator.enabled = false;
        if (notice != null) notice.SetActive(false);
        if (barrier != null) barrier.SetActive(false);

        if (!suppressCarSpawn && asset != null && asset.returnCar != null)
        {
            car = Instantiate(asset.returnCar, transform.position, Quaternion.identity, transform);
            car.SetDoors(false, true);
            car.SetCableTop(transform.position + Vector3.up * arenaCableHeight);
        }
        if (docked)
        {
            ready = true;
            SetOpen(false, true, false);
            if (boarding != null) boarding.gameObject.SetActive(true);
        }
        else if (!suppressCarSpawn)
        {
            StartCoroutine(LowerCar());
        }
        else
        {
            // 실시간 하강 도착 직전: 외문만 닫아 두고 도착하는 케이지를 받는다.
            ready = false;
            SetOpen(false, true, false);
        }
    }

    internal void MarkCloseAfterExit() => closeAfterExit = true;

    private void CloseDoorsAnimated()
    {
        if (car != null) car.SetDoors(false);
        SetOpen(false, false, true);
    }

    /// <summary>탑승 출발 시 정박된 케이지를 이동 갱도로 넘기고 외문을 닫는다.</summary>
    internal FieldElevatorCar DetachCarForRide(Transform holder)
    {
        riding = true;
        ready = false;
        if (boarding != null) boarding.gameObject.SetActive(false);
        if (car == null && settings != null && settings.returnCar != null)
        {
            car = Instantiate(settings.returnCar, transform.position, Quaternion.identity, transform);
            car.SetDoors(true, true);
            car.SetCableTop(transform.position + Vector3.up * CableHeight);
        }
        var detached = car;
        car = null;
        if (detached != null && holder != null)
            detached.transform.SetParent(holder, true);
        return detached;
    }

    /// <summary>실시간 이동을 마친 케이지를 목적지 승강기 정박대에 안착시킨다.</summary>
    internal void DockArrivedCar(FieldElevatorCar arrivedCar)
    {
        riding = false;
        if (car != null && car != arrivedCar) Destroy(car.gameObject);
        car = arrivedCar;
        if (car != null)
        {
            car.transform.SetParent(transform, true);
            car.transform.position = transform.position;
            car.transform.localRotation = Quaternion.identity;
            car.transform.localScale = Vector3.one;
            car.SetBeacons(false);
            car.SetPanel(FieldElevatorCar.PanelMode.Idle);
            car.SetCableTop(transform.position + Vector3.up * CableHeight);
            car.gameObject.SetActive(true);
        }
        if (faultVisualRoot != null) faultVisualRoot.SetActive(false);
        if (lobbyAmbience != null) lobbyAmbience.enabled = false;
        if (lobbyAnimator != null) lobbyAnimator.enabled = false;
        if (notice != null) notice.SetActive(false);
        if (barrier != null) barrier.SetActive(false);
        ready = true;
        if (boarding != null) boarding.gameObject.SetActive(true);
    }

    internal void SetRideAlarm(bool on) => alarmActive = on;

    internal void KickBuffers()
    {
        CacheBuffers();
        bufferKick = 0f;
        if (arrivalDust != null) { arrivalDust.Clear(true); arrivalDust.Play(true); }
    }

    internal IEnumerator AnimateOuterDoors(bool open, bool playSound = true)
    {
        if (doorRoutine != null) { StopCoroutine(doorRoutine); doorRoutine = null; }
        opened = open;
        if (boarding != null) boarding.gameObject.SetActive(ready && !riding);

        if (playSound) PlaySound(open ? settings?.openSound : settings?.sealSound, transform.position);

        float from = doorProgress;
        float to = open ? 1f : 0f;
        float dur = Mathf.Max(0.08f, doorSlideDuration);
        for (float t = 0f; t < dur; t += Time.deltaTime)
        {
            ApplyDoorProgress(Mathf.Lerp(from, to, Smooth(t / dur)));
            yield return null;
        }
        ApplyDoorProgress(to);
        doorRoutine = null;
        if (boarding != null) boarding.gameObject.SetActive(ready && !riding);
    }

    private IEnumerator LowerCar()
    {
        SetOpen(false, true, false);
        alarmActive = true;
        if (car != null)
        {
            car.SetBeacons(true);
            car.SetPanel(FieldElevatorCar.PanelMode.Down);
            Vector3 floor = transform.position;
            const float startHeight = 14.5f;
            const float duration = 1.95f;
            car.transform.position = floor + Vector3.up * startHeight;
            car.SetCableTop(floor + Vector3.up * arenaCableHeight);

            PlaySound(settings?.spinUpSound, floor + Vector3.up * 6f);
            StartDescentLoop(car.transform);

            float previous = startHeight;
            float railDist = 0f;
            for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
            {
                float height = Mathf.SmoothStep(startHeight, 0f, elapsed / duration);
                car.transform.position = floor + Vector3.up * height;
                car.SetCableTop(floor + Vector3.up * arenaCableHeight);
                float dy = height - previous;
                car.AddTravel(dy);
                railDist += Mathf.Abs(dy);
                if (railDist >= 3.2f)
                {
                    railDist %= 3.2f;
                    PlaySound(settings?.railTickSound, car.transform.position);
                }
                previous = height;
                yield return null;
            }
            car.transform.position = floor;
            car.SetCableTop(floor + Vector3.up * arenaCableHeight);
            StopDescentLoop();
            car.SetBeacons(false);
            car.SetPanel(FieldElevatorCar.PanelMode.Idle);
            car.PlayLandingDust();
            KickBuffers();
            if (settings != null && settings.landingFeedback != null)
                FeedbackPlayer.Instance?.Play(settings.landingFeedback, floor);

            // 10차: 하강 안착 후에도 기본은 문 닫힘(상호작용 시 문 열림 → 재상호작용 시 탑승)
            car.SetDoors(false, true);
        }
        alarmActive = false;
        ready = true;
        SetOpen(false, true, false);
        if (boarding != null) boarding.gameObject.SetActive(true);
    }

    internal void SetOpen(bool open, bool instant = true, bool playSound = false)
    {
        opened = open;
        if (doorRoutine != null) { StopCoroutine(doorRoutine); doorRoutine = null; }
        if (instant || !isActiveAndEnabled)
        {
            ApplyDoorProgress(open ? 1f : 0f);
            if (boarding != null) boarding.gameObject.SetActive(ready && !riding);
        }
        else
        {
            doorRoutine = StartCoroutine(AnimateOuterDoors(open, playSound));
        }
    }

    private void ApplyDoorProgress(float p)
    {
        doorProgress = Mathf.Clamp01(p);
        if (leftDoor != null) leftDoor.localPosition = leftHome + Vector3.left * (doorSlideDistance * doorProgress);
        if (rightDoor != null) rightDoor.localPosition = rightHome + Vector3.right * (doorSlideDistance * doorProgress);
    }

    private void CacheBuffers()
    {
        if (buffers == null || buffers.Length == 0) return;
        if (bufferHomes != null && bufferHomes.Length == buffers.Length) return;
        bufferHomes = new Vector3[buffers.Length];
        for (int i = 0; i < buffers.Length; i++)
            bufferHomes[i] = buffers[i] != null ? buffers[i].localPosition : Vector3.zero;
    }

    private void ResetBuffers()
    {
        if (bufferHomes == null || buffers == null) return;
        for (int i = 0; i < buffers.Length && i < bufferHomes.Length; i++)
            if (buffers[i] != null) buffers[i].localPosition = bufferHomes[i];
    }

    private void StartDescentLoop(Transform follow)
    {
        StopDescentLoop();
        if (settings == null || settings.motorLoopSound == null || settings.motorLoopSound.clip == null || SoundManager.Instance == null) return;
        descentLoop = SoundManager.Instance.PlayLoop(settings.motorLoopSound, follow.position, follow);
    }

    private void StopDescentLoop()
    {
        if (descentLoop != null && SoundManager.Instance != null) SoundManager.Instance.StopLoop(descentLoop);
        descentLoop = null;
    }

    private static void PlaySound(SoundOptions sound, Vector3 at)
    {
        if (sound != null && sound.clip != null && SoundManager.Instance != null)
            SoundManager.Instance.PlaySound(sound, at);
    }

    private static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point) =>
        Ready && doorRoutine == null && settings != null && player != null && player.Health != null && !player.Health.IsDead
        && RoomTransitionManager.Instance != null && !RoomTransitionManager.Instance.IsTransitioning
        && (inArena || !LobbyInteractionLock.IsBlocked(point))
        && (car == null || car.DoorsSettled);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!ShowFacilityHint(player, point)) { point.Reject(); return; }
        // 10차: Lobby 전투훈련 엘리베이터처럼 문이 닫혀 있으면 먼저 문을 열고, 열린 상태에서 다시 상호작용하면 탑승 출발한다.
        if (!opened)
        {
            closeAfterExit = false;
            if (car != null) car.SetDoors(true);
            SetOpen(true, false, true);
            return;
        }
        closeAfterExit = false;
        var lobby = GameManager.Instance.LobbyRoom;
        Room target;
        Transform stand;
        if (inArena)
        {
            var lobbyLift = FindLobbyLift(lobby);
            if (lobbyLift == null) { point.Reject(); return; }
            target = lobby;
            stand = lobbyLift.BoardingStand;
        }
        else
        {
            var host = FindFirstObjectByType<TrainingRoomHost>();
            if (host == null) { point.Reject(); return; }
            target = host.GetComponent<Room>();
            stand = host.entryPoint;
        }
        if (target == null || stand == null) { point.Reject(); return; }

        // 씬 루트에 독립된 승강기 이동 리그를 만들어 방 전환 중에도 끊기지 않는 실시간 이동 연출을 실행한다.
        var rideShaft = settings.shaft != null ? Instantiate(settings.shaft) : null;
        var effect = ScriptableObject.CreateInstance<CombatSecretTransitSO>();
        effect.ConfigureLiftRide(settings,
            inArena ? CombatSecretTransitSO.Destination.Lobby : CombatSecretTransitSO.Destination.PioneerReturn,
            rideShaft, this);
        RoomTransitionManager.Instance.RequestTransition(new RoomTransitionRequest
        {
            targetRoom = target,
            teleportPoint = stand,
            waveData = inArena ? null : settings.pioneerArena,
            transitionEffect = effect,
        });
    }

    internal static CombatSecretLift FindLobbyLift(Room lobby)
        => lobby != null && lobby.ContentRoot != null ? lobby.ContentRoot.GetComponentInChildren<CombatSecretLift>(true) : null;
}
