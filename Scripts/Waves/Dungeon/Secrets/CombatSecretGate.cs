using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Stomper 방 왼쪽 비밀 통로 너머 방의 보안 잠금해제장치 콘솔 + 바닥 해치(문·엘리베이터 없음).
/// 잠금해제장치(Slot 0)에 올바른 암구호를 입력하면 볼트가 후퇴하며 아래 바닥 해치가 양옆으로 열리고,
/// 열린 해치 구멍으로 떨어지면 고속 자유낙하 연출을 거쳐 Pioneer 보스방으로 진입한다.
/// </summary>
public sealed class CombatSecretGate : MonoBehaviour, IFacilityInteractTarget, IFacilityHighlightSource
{
    private static readonly int ScrollId = Shader.PropertyToID("_ScrollOffset");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    [Header("잠금해제 콘솔 구동 부품")]
    [SerializeField] private Transform[] gears = Array.Empty<Transform>();
    [SerializeField] private float[] gearSpeeds = Array.Empty<float>();
    [SerializeField] private Renderer[] cableRenderers = Array.Empty<Renderer>();
    [SerializeField] private float cableScrollSpeed = -0.6f;
    [SerializeField] private Renderer[] headerLampGroups = Array.Empty<Renderer>();
    [SerializeField] private Transform lockIris;
    [SerializeField] private float lockIrisSpeed = 30f;

    [Header("바닥 해치 개방 부품")]
    [SerializeField] private Transform[] bolts = Array.Empty<Transform>();
    [SerializeField] private Renderer[] boltLamps = Array.Empty<Renderer>();
    [SerializeField] private Transform hatchLeft;
    [SerializeField] private Transform hatchRight;
    [SerializeField] private BoxCollider2D[] hatchColliders = Array.Empty<BoxCollider2D>();
    [SerializeField] private GameObject openPitVisual;
    [SerializeField] private Renderer[] unlockedLights = Array.Empty<Renderer>();
    [SerializeField] private Renderer[] lockedLights = Array.Empty<Renderer>();
    [SerializeField] private ParticleSystem sealSparks;
    [SerializeField] private ParticleSystem leafDust;
    [SerializeField] private ParticleSystem openBurst;

    [Header("개방·추락 판정 수치")]
    [SerializeField, Min(0f)] private float boltTravel = 0.55f;
    [SerializeField, Min(0.03f)] private float boltInterval = 0.12f;
    [SerializeField, Min(0.05f)] private float boltSlide = 0.16f;
    [SerializeField, Min(0f)] private float hatchTravel = 2.95f;
    [SerializeField, Min(0.1f)] private float hatchDuration = 0.58f;
    [SerializeField, Min(0.5f)] private float hatchHalfWidth = 2.85f;
    [SerializeField, Min(0.1f)] private float fallStartDepth = 0.35f;
    [SerializeField, Min(0.2f), Tooltip("물리 중력으로 자유낙하한 뒤 컷씬 자유낙하 연출로 이어지는 시간(초)")]
    private float freeFallCutsceneDelay = 1.5f;
    [SerializeField, Min(4f), Tooltip("갱도 바닥에 닿기 전 컷씬으로 넘기기 위한 최대 물리 낙하 깊이(칸)")]
    private float maxPhysicalFallDepth = 38f;

    private CombatSecretEventSO settings;
    private CombatSecretKeypad keypad;
    private WaveManager waves;
    private Room room;
    private Action onHatchOpen;
    private readonly int[] combination = new int[CombatSecretEventSO.ColorCount];
    private bool unlocked, opening, falling;
    private bool physicalFalling;
    private float physicalFallTime;
    private bool cached;
    private Vector3 hatchLeftHome, hatchRightHome;
    private Vector3[] boltHomes = Array.Empty<Vector3>();
    private float cableScroll;
    private MaterialPropertyBlock block;

    public bool IsUnlocked => unlocked;
    public bool IsOpening => opening;
    public bool IsFalling => falling;
    public bool IsPhysicalFalling => physicalFalling;
    public float PhysicalFallTime => physicalFallTime;
    public float FreeFallCutsceneDelay => freeFallCutsceneDelay;
    public bool IsHatchOpen => unlocked && !opening;
    public Vector3 HatchCenter => transform.position;
    public bool FacilityReady => !unlocked && !opening && !falling && keypad == null && settings != null;

    private void Awake() => Cache();

    private void Cache()
    {
        if (cached) return;
        cached = true;
        block = new MaterialPropertyBlock();
        if (hatchLeft != null) hatchLeftHome = hatchLeft.localPosition;
        if (hatchRight != null) hatchRightHome = hatchRight.localPosition;
        boltHomes = new Vector3[bolts != null ? bolts.Length : 0];
        for (int i = 0; i < boltHomes.Length; i++)
            boltHomes[i] = bolts[i] != null ? bolts[i].localPosition : Vector3.zero;
        SetLights(unlockedLights, false, 1f);
        SetLights(boltLamps, false, 1f);
        SetLights(lockedLights, true, 1f);
        SetHatchColliders(true);
        if (openPitVisual != null) openPitVisual.SetActive(false);
    }

    internal void Configure(CombatSecretEventSO asset, DungeonSecretRoom[] clues, Room owner, WaveManager host, Action hatchOpenCallback = null)
    {
        Cache();
        settings = asset;
        room = owner;
        waves = host;
        onHatchOpen = hatchOpenCallback;
        Array.Fill(combination, -1);
        if (clues != null)
            foreach (var clue in clues)
                if (clue != null && clue.ColorSlot >= 0 && clue.ColorSlot < combination.Length)
                    combination[clue.ColorSlot] = clue.Digit;
    }

    private void Update()
    {
        Cache();
        float dt = Time.deltaTime;
        float time = Time.time;

        if (gears != null)
        {
            float speedMul = opening ? 3.0f : (unlocked ? 1.45f : 1f);
            for (int i = 0; i < gears.Length; i++)
            {
                var g = gears[i];
                if (g == null) continue;
                float spd = gearSpeeds != null && i < gearSpeeds.Length ? gearSpeeds[i] : (i % 2 == 0 ? 22f : -22f);
                g.Rotate(0f, 0f, spd * speedMul * dt, Space.Self);
            }
        }

        if (lockIris != null)
            lockIris.Rotate(0f, 0f, lockIrisSpeed * (opening ? 5f : unlocked ? 2f : 1f) * dt, Space.Self);

        if (cableRenderers != null && cableRenderers.Length > 0)
        {
            cableScroll = Mathf.Repeat(cableScroll + cableScrollSpeed * dt, 1f);
            for (int i = 0; i < cableRenderers.Length; i++)
            {
                var r = cableRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetFloat(ScrollId, cableScroll);
                r.SetPropertyBlock(block);
            }
        }

        if (headerLampGroups != null && headerLampGroups.Length > 0)
        {
            for (int i = 0; i < headerLampGroups.Length; i++)
            {
                var r = headerLampGroups[i];
                if (r == null || !r.enabled) continue;
                var mat = r.sharedMaterial;
                if (mat == null || !mat.HasProperty(IntensityId)) continue;
                float phase = Mathf.Repeat(time - i * 0.45f, 2.7f) / 2.7f;
                float pulse = Mathf.Lerp(0.45f, unlocked ? 2.4f : 1.7f, 0.5f + 0.5f * Mathf.Sin(phase * Mathf.PI * 2f));
                r.GetPropertyBlock(block);
                block.SetFloat(IntensityId, pulse);
                r.SetPropertyBlock(block);
            }
        }

        // 해치가 열린 뒤 Player가 구멍 아래로 물리 낙하를 시작하면 약 1.5초간 실제로 떨어진 뒤 고속 낙하 컷씬으로 자연스럽게 이어진다.
        if (unlocked && !opening && !falling)
        {
            var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
            if (player != null && player.isActiveAndEnabled && player.Health != null && !player.Health.IsDead
                && player.Motor != null && !player.Motor.IsConfined
                && (RoomTransitionManager.Instance == null || !RoomTransitionManager.Instance.IsTransitioning))
            {
                Vector3 pos = player.transform.position;
                Vector3 center = transform.position;
                bool insideChute = Mathf.Abs(pos.x - center.x) <= hatchHalfWidth + 0.35f && pos.y <= center.y - fallStartDepth;
                if (insideChute)
                {
                    if (!physicalFalling)
                    {
                        physicalFalling = true;
                        physicalFallTime = 0f;
                    }
                    else
                    {
                        physicalFallTime += dt;
                    }

                    float fallenDepth = center.y - pos.y;
                    if (physicalFallTime >= freeFallCutsceneDelay || fallenDepth >= maxPhysicalFallDepth)
                    {
                        float speed = Mathf.Max(14f, -player.Velocity.y);
                        StartFreeFall(player, speed);
                    }
                }
                else
                {
                    physicalFalling = false;
                    physicalFallTime = 0f;
                }
            }
            else
            {
                physicalFalling = false;
                physicalFallTime = 0f;
            }
        }
    }

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint point)
    {
        if (settings == null || opening || falling || unlocked || player == null || player.Health == null || player.Health.IsDead)
            return false;
        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning)
            return false;
        return point.Slot == 0 && keypad == null;
    }

    public void FacilityInteract(PlayerController player, FacilityInteractPoint point)
    {
        if (!ShowFacilityHint(player, point)) { point.Reject(); return; }
        if (point.Slot == 0) OpenKeypad();
    }

    private void OpenKeypad()
    {
        if (settings == null || settings.keypad == null) return;
        var canvas = FindUiCanvas();
        if (canvas == null) return;
        keypad = Instantiate(settings.keypad, canvas);
        keypad.Open(Submit);
    }

    private static Transform FindUiCanvas()
    {
        var effect = FindFirstObjectByType<ScreenEffect>(FindObjectsInactive.Include);
        return effect != null && effect.OverlayRoot != null ? effect.OverlayRoot.parent : null;
    }

    private bool Submit(int[] entries)
    {
        if (entries == null || entries.Length != combination.Length) return false;
        for (int i = 0; i < combination.Length; i++)
            if (entries[i] != combination[i]) return false;

        keypad = null;
        if (!unlocked && !opening)
            StartCoroutine(OpenHatchSequence());
        return true;
    }

    private IEnumerator OpenHatchSequence()
    {
        opening = true;
        SetLights(lockedLights, false, 1f);
        if (sealSparks != null) sealSparks.Play();

        // 1. 바닥 해치 잠금 볼트 순차 후퇴
        int boltCount = bolts != null ? bolts.Length : 0;
        if (boltCount > 0)
        {
            for (int i = 0; i < boltCount; i++)
            {
                PlaySound(settings != null ? settings.boltSound : null, transform.position);
                if (boltLamps != null && i < boltLamps.Length) SetLamp(boltLamps[i], true, 2.2f);
                StartCoroutine(SlideBolt(i));
                if (i < boltCount - 1) yield return new WaitForSeconds(boltInterval);
            }
            yield return new WaitForSeconds(boltSlide);
        }

        // 2. 바닥 지형 구덩이 파기 + 해치 충돌 해제 + 좌우 바닥 해치 개방
        onHatchOpen?.Invoke();
        SetHatchColliders(false);
        if (openPitVisual != null) openPitVisual.SetActive(true);
        if (leafDust != null) leafDust.Play();
        PlaySound(settings != null ? settings.openSound : null, transform.position);

        float dur = Mathf.Max(0.1f, hatchDuration);
        for (float t = 0f; t < dur; t += Time.deltaTime)
        {
            float p = Smooth(t / dur);
            if (hatchLeft != null) hatchLeft.localPosition = hatchLeftHome + Vector3.left * (hatchTravel * p);
            if (hatchRight != null) hatchRight.localPosition = hatchRightHome + Vector3.right * (hatchTravel * p);
            yield return null;
        }
        if (hatchLeft != null) hatchLeft.localPosition = hatchLeftHome + Vector3.left * hatchTravel;
        if (hatchRight != null) hatchRight.localPosition = hatchRightHome + Vector3.right * hatchTravel;

        if (leafDust != null) leafDust.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (sealSparks != null) sealSparks.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        if (openBurst != null) openBurst.Play();

        SetLights(unlockedLights, true, 1.5f);
        unlocked = true;
        opening = false;
    }

    private IEnumerator SlideBolt(int index)
    {
        if (bolts == null || index >= bolts.Length || bolts[index] == null) yield break;
        var bolt = bolts[index];
        Vector3 home = boltHomes[index];
        Vector3 dir = home.x >= 0f ? Vector3.right : Vector3.left;
        float dur = Mathf.Max(0.05f, boltSlide);
        for (float t = 0f; t < dur; t += Time.deltaTime)
        {
            bolt.localPosition = home + dir * (boltTravel * Smooth(t / dur));
            yield return null;
        }
        bolt.localPosition = home + dir * boltTravel;
    }

    private void StartFreeFall(PlayerController player, float initialFallSpeed)
    {
        if (falling || settings == null || settings.shaft == null || settings.pioneerArena == null) return;
        var host = room != null ? room.GetComponent<TrainingRoomHost>() : null;
        if (host == null || host.entryPoint == null || RoomTransitionManager.Instance == null) return;

        falling = true;
        physicalFalling = false;

        // 씬 루트에 독립된 자유낙하 갱도 리그를 생성해 방 내용 교체 시에도 파괴되지 않도록 한다.
        var fallShaft = Instantiate(settings.shaft);
        var effect = ScriptableObject.CreateInstance<CombatSecretTransitSO>();
        effect.ConfigureFreeFall(settings, fallShaft, transform.position, initialFallSpeed, openPitVisual);

        RoomTransitionManager.Instance.RequestTransition(new RoomTransitionRequest
        {
            targetRoom = room,
            teleportPoint = host.entryPoint,
            waveData = settings.pioneerArena,
            transitionEffect = effect,
        });
    }

    private void SetHatchColliders(bool enabled)
    {
        if (hatchColliders == null) return;
        for (int i = 0; i < hatchColliders.Length; i++)
            if (hatchColliders[i] != null) hatchColliders[i].enabled = enabled;
        RaycastMotor2D.InvalidateAttackQuerySync();
    }

    private void SetLights(Renderer[] list, bool visible, float intensity)
    {
        if (list == null) return;
        for (int i = 0; i < list.Length; i++) SetLamp(list[i], visible, intensity);
    }

    private void SetLamp(Renderer r, bool visible, float intensity)
    {
        if (r == null) return;
        if (r.enabled != visible) r.enabled = visible;
        if (!visible) return;
        var mat = r.sharedMaterial;
        if (mat != null && mat.HasProperty(IntensityId))
        {
            r.GetPropertyBlock(block);
            block.SetFloat(IntensityId, intensity);
            r.SetPropertyBlock(block);
        }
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

    private void OnDestroy()
    {
        if (keypad != null) keypad.Close();
    }
}
