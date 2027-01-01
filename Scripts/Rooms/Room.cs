using Unity.Cinemachine;
using UnityEngine;
using System.Collections;

public class Room : MonoBehaviour
{
    [Header("Room Components")]
    public RoomType roomType;
    [SerializeField] private GameObject rootObject;
    [SerializeField] private WaveManager waveManager;
    [SerializeField] private RoomTrigger clearPortalPrefab;

    [Header("Camera")]
    [SerializeField] private CinemachineCamera virtualCamera;   // 해당 방이 담당하는 카메라

    [Tooltip("기본 직교 크기에 더할 값. 0은 표준, 양수는 더 넓게, 음수는 더 가깝게 비춘다.")]
    public float cameraZoomOffset;

    // 던전은 미리보기 중에도 지금 화면에 세운 방의 설정을 쓴다.
    public float CameraZoomOffset
    {
        get
        {
            var template = waveManager != null && waveManager.TryGetComponent<DungeonManager>(out var dungeon)
                ? dungeon.Stage?.Room?.node?.template : null;
            return cameraZoomOffset + (template != null ? template.cameraZoomOffset : 0f);
        }
    }

    [Header("Effects")]
    [SerializeField] private FeedbackDataSO spawnPortalFeedback;

    public WaveManager WaveManager => waveManager;
    public CinemachineCamera VirtualCamera => virtualCamera;
    public GameObject ContentRoot => rootObject;
    public bool SuppressAutomaticWaves { get; set; }
    public Vector3 SpawnPoint => currentSpawnPoint;

    private float waitForBossEntryTime = 3.5f;
    internal bool CoopBossFocus => ownsBossWarning || phaseFocus != null || IsHoldingLandingFocus;
    private bool ownsBossWarning;
    private uint bossEntryVersion;
    private Coroutine bossPhaseRoutine;
    private Transform phasePreviousFollow;
    private Transform phaseFocus;
    private Material phaseWarningMaterial;
    private Vector3 currentSpawnPoint;
    private Coroutine waveCompleteRoutine;
    private Transform landingFocus;

    public bool IsHoldingLandingFocus => landingFocus != null && virtualCamera != null && virtualCamera.Follow == landingFocus;
    public void ReleaseContent()
    {
        if (waveManager != null)
        {
            waveManager.OnAllWavesCleared -= HandleWavesCleared;
            waveManager.WavesReset -= CancelWaveComplete;
        }
        StopAllCoroutines();
        waveCompleteRoutine = null;
        ResetBossEntryCamera();
    }
    private void HandleWavesCleared()
    {
        CancelWaveComplete();
        if (!waveManager.SuppressCompletionPortal) waveCompleteRoutine = StartCoroutine(WaveCompleteRoutine());
    }
    // Wave가 다시 시작되거나 강제로 끝나면(재도전·로비 복귀) 진행 중이던 완료 연출을 멈춘다.
    private void CancelWaveComplete()
    {
        if (waveCompleteRoutine != null) StopCoroutine(waveCompleteRoutine);
        waveCompleteRoutine = null;
        if (clearPortalPrefab != null) clearPortalPrefab.gameObject.SetActive(false);
    }
    // 완료 연출 도중 플레이어가 패배(사망·훈련 성적 미흡)했으면 패배 연출만 진행한다.
    private static bool IsPlayerDefeated()
    {
        return GameManager.Instance != null && GameManager.Instance.Player != null && GameManager.Instance.Player.Health.IsDead;
    }
    public void BindContent(TrainingRoomContent content)
    {
        rootObject = content.gameObject;
        waveManager = content.waves;
        virtualCamera = content.roomCamera;
        clearPortalPrefab = content.clearPortal;
        virtualCamera.enabled = false;
        waveManager.OnAllWavesCleared += HandleWavesCleared;
        waveManager.WavesReset += CancelWaveComplete;
    }
    private void Awake()
    {
        if (GetComponent<RoomViewRules>() == null) gameObject.AddComponent<RoomViewRules>();
        var host = GetComponent<TrainingRoomHost>();
        if (host != null) { host.Load(host.defaultData); rootObject.SetActive(false); return; }
        virtualCamera.enabled = false;

        if (waveManager != null)
        {
            waveManager.OnAllWavesCleared += HandleWavesCleared;
            waveManager.WavesReset += CancelWaveComplete;
        }

        rootObject.SetActive(false);
    }
    public void ActivateRoom(Vector3 spawnPoint)
    {
        rootObject.SetActive(true);

        if (virtualCamera != null)
            virtualCamera.Priority = 20; // 활성화

        if (virtualCamera.Follow == null)
            virtualCamera.Follow = GameManager.Instance.Player.transform;

        if (roomType == RoomType.Training && !SuppressAutomaticWaves)
        {
            // 입장 로딩(Wave에 쓸 것을 미리 만들어 두는 단계)이 진행 중이면 끝난 뒤에 Wave를 시작한다.
            var host = GetComponent<TrainingRoomHost>();
            if (host != null && host.IsLoading) StartCoroutine(BeginWavesAfterLoading(host));
            else waveManager.BeginWaves(); // Wave 시작
        }

        virtualCamera.enabled = true;
        currentSpawnPoint = spawnPoint;
    }
    private IEnumerator BeginWavesAfterLoading(TrainingRoomHost host)
    {
        var content = rootObject;
        while (host != null && host.IsLoading) yield return null;
        // 로딩 도중 방을 떠났거나 내용이 바뀌었으면 시작하지 않는다.
        if (content == rootObject && rootObject.activeInHierarchy && RoomManager.Instance.CurrentRoom == this && !SuppressAutomaticWaves)
            waveManager.BeginWaves();
    }
    /// <summary>
    /// 착지·입장 연출 직후 Player로 바로 튀지 않도록 방 카메라를 고정 기준점에 잠시 머물게 한다.
    /// 보스 등장 연출이 끝나면 Player 쪽으로 부드럽게 블렌드해 넘긴다.
    /// </summary>
    public void HoldArenaLandingFocus(Vector3 worldPos)
    {
        if (virtualCamera == null) return;
        if (landingFocus == null)
        {
            landingFocus = new GameObject("ArenaLandingFocus").transform;
            landingFocus.SetParent(transform, false);
        }
        landingFocus.position = new Vector3(worldPos.x, worldPos.y, 0f);
        virtualCamera.Follow = landingFocus;
    }

    public void ReleaseLandingFocus()
    {
        if (landingFocus == null) return;
        if (virtualCamera != null && virtualCamera.Follow == landingFocus
            && GameManager.Instance != null && GameManager.Instance.Player != null)
            virtualCamera.Follow = GameManager.Instance.Player.transform;
        Destroy(landingFocus.gameObject);
        landingFocus = null;
    }

    public IEnumerator ActivateBossEntryCamera(Transform bossTr)
    {
        var pioneerIntro = bossTr != null ? bossTr.GetComponent<PioneerSpawnIntro>() : null;
        if (pioneerIntro != null && virtualCamera != null)
        {
            ResetBossEntryCameraInternal(releaseLanding: false);
            uint pioneerVersion = bossEntryVersion;
            UIManager.Instance.ShowWarningLine();
            ownsBossWarning = true;

            // Pioneer는 결투 렌즈를 유지한 채 아레나 착지 기준점 → 보스 등장 지점 → 보스 등장 완료 후 Player 순서로 부드럽게 블렌드한다.
            if (landingFocus == null)
            {
                Vector3 currentPos = virtualCamera.transform.position;
                HoldArenaLandingFocus(new Vector3(currentPos.x, currentPos.y, 0f));
            }
            else
            {
                virtualCamera.Follow = landingFocus;
            }

            Vector3 startFocusPos = landingFocus.position;
            float waited = 0f;
            const float glideToBossTime = 0.70f;
            const float minWait = 1.20f;
            const float maxWait = 6.50f;
            while (waited < maxWait && pioneerVersion == bossEntryVersion)
            {
                if (bossTr == null || !bossTr.gameObject.activeInHierarchy || RoomManager.Instance.CurrentRoom != this)
                    break;
                Vector3 bossAim = new Vector3(bossTr.position.x, bossTr.position.y + 2.2f, 0f);
                float t = Mathf.Clamp01(waited / glideToBossTime);
                float ease = t * t * (3f - 2f * t);
                if (landingFocus != null) landingFocus.position = Vector3.Lerp(startFocusPos, bossAim, ease);

                bool introFinished = pioneerIntro.HasPlayedIntro && !pioneerIntro.IsPlaying;
                bool noIntroFallback = pioneerIntro.IntroPlayCount == 0 && waited >= waitForBossEntryTime;
                if (waited >= minWait && (introFinished || noIntroFallback))
                    break;
                yield return null;
                waited += Time.deltaTime;
            }

            if (pioneerVersion != bossEntryVersion) yield break;

            if (bossTr == null || !bossTr.gameObject.activeInHierarchy || RoomManager.Instance.CurrentRoom != this)
            {
                ResetBossEntryCamera();
                yield break;
            }

            UIManager.Instance.HideWarningLine();
            ownsBossWarning = false;
            UIManager.Instance.ShowBossHP(true, bossTr.GetComponent<EnemyController>());

            // 보스 등장이 끝나면 Player 위치로 부드럽게 이동한 뒤 Follow를 Player로 넘겨 BossDuelFraming과 자연스럽게 잇는다.
            var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
            if (landingFocus != null && player != null)
            {
                Vector3 fromPos = landingFocus.position;
                const float glideToPlayerTime = 0.55f;
                for (float elapsed = 0f; elapsed < glideToPlayerTime && pioneerVersion == bossEntryVersion; elapsed += Time.deltaTime)
                {
                    if (player == null || RoomManager.Instance.CurrentRoom != this) break;
                    float t = Mathf.Clamp01(elapsed / glideToPlayerTime);
                    float ease = t * t * (3f - 2f * t);
                    Vector3 targetPos = new Vector3(player.transform.position.x, player.transform.position.y, 0f);
                    landingFocus.position = Vector3.Lerp(fromPos, targetPos, ease);
                    yield return null;
                }
            }
            if (pioneerVersion != bossEntryVersion) yield break;
            ReleaseLandingFocus();
            if (player != null) virtualCamera.Follow = player.transform;
            yield break;
        }

        ResetBossEntryCamera();
        uint entryVersion = bossEntryVersion;
        UIManager.Instance.ShowWarningLine();
        ownsBossWarning = true;

        virtualCamera.Follow = bossTr;

        yield return new WaitForSeconds(waitForBossEntryTime);

        if (entryVersion != bossEntryVersion) yield break;

        if (bossTr == null || !bossTr.gameObject.activeInHierarchy || RoomManager.Instance.CurrentRoom != this)
        {
            ResetBossEntryCamera();
            yield break;
        }
        UIManager.Instance.HideWarningLine();
        ownsBossWarning = false;
        UIManager.Instance.ShowBossHP(true, bossTr.GetComponent<EnemyController>());
        virtualCamera.Follow = GameManager.Instance.Player.transform;
    }
    public void PresentBossPhase(EnemyController boss)
    {
        if (ownsBossWarning || virtualCamera == null || !virtualCamera.isActiveAndEnabled
            || virtualCamera.Follow == null || RoomManager.Instance?.CurrentRoom != this) return;

        CancelBossPhase();
        bossPhaseRoutine = StartCoroutine(ShowBossPhase(boss, virtualCamera.Follow));
    }

    private IEnumerator ShowBossPhase(EnemyController boss, Transform previousFollow)
    {
        const float focusTime = 0.26f;
        const float holdTime = 0.36f;
        const float returnTime = 0.38f;
        var health = boss.Health;
        uint lifeVersion = health.LifeVersion;
        var hitbox = health.GetComponent<Collider2D>();
        phasePreviousFollow = previousFollow;
        phaseFocus = new GameObject("BossPhaseFocus").transform;
        phaseFocus.SetParent(transform, false);
        phaseFocus.position = previousFollow.position;
        virtualCamera.Follow = phaseFocus;

        Transform warning = new GameObject("BossPhaseWarning").transform;
        warning.SetParent(phaseFocus, false);
        var marks = CreatePhaseWarning(warning);
        var warningColor = new Color(1f, 0.32f, 0.16f);
        float elapsed = 0f;
        while (elapsed < focusTime + holdTime + returnTime && virtualCamera.Follow == phaseFocus
            && health != null && health.isActiveAndEnabled && health.currentHP > 0f && health.LifeVersion == lifeVersion
            && previousFollow != null)
        {
            float towardBoss = Mathf.SmoothStep(0f, 1f, elapsed / focusTime);
            float towardPlayer = Mathf.SmoothStep(0f, 1f, (elapsed - focusTime - holdTime) / returnTime);
            phaseFocus.position = Vector3.Lerp(previousFollow.position, boss.transform.position, towardBoss * (1f - towardPlayer));
            var bounds = hitbox != null ? hitbox.bounds : new Bounds(boss.transform.position, Vector3.one * 4f);
            warning.position = new Vector3(bounds.center.x, bounds.max.y + 0.48f, bounds.center.z);
            float pulse = Mathf.Sin(Mathf.PI * Mathf.Clamp01(elapsed / (focusTime + holdTime + 0.1f)));
            warning.localScale = Vector3.one * Mathf.Lerp(0.78f, 1.05f, towardBoss);
            warningColor.a = pulse;
            foreach (var mark in marks) mark.startColor = mark.endColor = warningColor;
            yield return null;
            elapsed += Time.unscaledDeltaTime;
        }

        bossPhaseRoutine = null;
        ReleaseBossPhase();
    }

    private LineRenderer[] CreatePhaseWarning(Transform marker)
    {
        var shader = Shader.Find("Sprites/Default");
        if (shader == null) return System.Array.Empty<LineRenderer>();
        phaseWarningMaterial = new Material(shader);
        return new[]
        {
            CreateMark(marker, "Outline", 0.034f, true, new Vector3(0f, 0.36f), new Vector3(0.43f, -0.22f), new Vector3(-0.43f, -0.22f)),
            CreateMark(marker, "Stem", 0.059f, false, new Vector3(0f, 0.18f), new Vector3(0f, -0.012f)),
            CreateMark(marker, "Dot", 0.066f, false, new Vector3(0f, -0.124f), new Vector3(0f, -0.087f))
        };
    }

    private LineRenderer CreateMark(Transform marker, string name, float width, bool loop, params Vector3[] points)
    {
        var mark = new GameObject(name).AddComponent<LineRenderer>();
        mark.transform.SetParent(marker, false);
        mark.useWorldSpace = false;
        mark.sortingLayerName = "Particle";
        mark.sortingOrder = 40;
        mark.sharedMaterial = phaseWarningMaterial;
        mark.widthMultiplier = width;
        mark.numCornerVertices = 2;
        mark.numCapVertices = 3;
        mark.loop = loop;
        mark.positionCount = points.Length;
        mark.SetPositions(points);
        return mark;
    }

    private void CancelBossPhase()
    {
        if (bossPhaseRoutine != null) StopCoroutine(bossPhaseRoutine);
        bossPhaseRoutine = null;
        ReleaseBossPhase();
    }

    private void ReleaseBossPhase()
    {
        if (phaseFocus != null)
        {
            if (virtualCamera != null && virtualCamera.Follow == phaseFocus) virtualCamera.Follow = phasePreviousFollow;
            Destroy(phaseFocus.gameObject);
        }
        if (phaseWarningMaterial != null) Destroy(phaseWarningMaterial);
        phaseFocus = null;
        phasePreviousFollow = null;
        phaseWarningMaterial = null;
    }

    private void OnDisable() => CancelBossPhase();

    public void ResetBossEntryCamera() => ResetBossEntryCameraInternal(releaseLanding: true);

    private void ResetBossEntryCameraInternal(bool releaseLanding)
    {
        CancelBossPhase();
        bossEntryVersion++;
        if (ownsBossWarning && UIManager.Instance != null) UIManager.Instance.HideWarningLine();
        ownsBossWarning = false;
        if (releaseLanding) ReleaseLandingFocus();
        if (virtualCamera == null) return;
        if (releaseLanding && GameManager.Instance != null && GameManager.Instance.Player != null)
            virtualCamera.Follow = GameManager.Instance.Player.transform;
    }

    public void DeactivateRoom()
    {
        ResetBossEntryCamera();
        if (virtualCamera != null)
            virtualCamera.Priority = 1; // 비활성화

        if (clearPortalPrefab != null)
            clearPortalPrefab.gameObject.SetActive(false);

        virtualCamera.enabled = false;
        rootObject.SetActive(false);
    }

    private IEnumerator WaveCompleteRoutine()
    {
        // Wave Clear이후 여유 시간
        yield return new WaitForSeconds(2f);
        if (IsPlayerDefeated()) yield break;
        UIManager.Instance.ShowBossHP(false);
        UIManager.Instance.StartTrainingCompletePanelEffect();

        yield return new WaitForSeconds(2f);
        if (IsPlayerDefeated()) yield break;

        var host = GetComponent<TrainingRoomHost>();
        var catalog = TrainingCatalogSO.Load();
        var entry = host != null ? catalog?.FindByWaveData(host.Data) : null;
        if (entry != null && catalog.NextCourse(entry.TrainingId) != null && TrainingAscent.CanCreate(catalog))
        {
            ShowCompletionPortal();
            OpenAscent(host, entry, false);
            yield break;
        }

        // 성적을 기록하지 않는 훈련(데모 훈련)은 이번 판의 결과가 없다. 앞서 끝낸 다른 훈련의 결과를 다시 띄우지 않는다.
        if (waveManager.HasTraining && TrainingRunTracker.Instance != null && TrainingRunTracker.Instance.LastRunResult.cleared)
        {
            UIManager.Instance.ShowCompleteScoreBoard(true, TrainingRunTracker.Instance.LastRunResult);

            yield return new WaitUntil(() => !UIManager.Instance.IsCompleteBoardOpen);
        }

        yield return new WaitForSeconds(1f);
        if (IsPlayerDefeated()) yield break;
        ShowCompletionPortal();
    }

    internal bool TryCombatPassArrival()
    {
        var host = GetComponent<TrainingRoomHost>();
        var catalog = TrainingCatalogSO.Load();
        var entry = host != null ? catalog?.FindByWaveData(host.Data) : null;
        if (entry?.TrainingId != "CombatBasic" || host.Dungeon == null || !TrainingAscent.CanCreate(catalog) || clearPortalPrefab == null
            || catalog.NextCourse(entry.TrainingId)?.waveData == null || DataManager.Instance.CombatPasses == 0
            || !waveManager.TryGetComponent<DungeonManager>(out var dungeon) || !dungeon.PrepareCombatExit()) return false;
        DataManager.Instance.TrySpendCombatPass();
        ShowCompletionPortal();
        OpenAscent(host, entry, true);
        return true;
    }

    private void OpenAscent(TrainingRoomHost host, TrainingCatalogSO.Entry entry, bool skipped)
    {
        if (!clearPortalPrefab.TryGetComponent<TrainingAscent>(out var ascent))
            ascent = clearPortalPrefab.gameObject.AddComponent<TrainingAscent>();
        ascent.Setup(host, entry, skipped);
    }

    internal void ShowCompletionPortal()
    {
        var terrain = waveManager != null ? waveManager.GetComponentInParent<WaveCellTerrain>(true) : null;
        WaveCompletionPortal.Apply(waveManager != null ? waveManager.Data : null, clearPortalPrefab,
            terrain != null ? terrain.transform : transform);
        FeedbackPlayer.Instance.Play(spawnPortalFeedback, clearPortalPrefab.transform);
        clearPortalPrefab.gameObject.SetActive(true);
    }


}
