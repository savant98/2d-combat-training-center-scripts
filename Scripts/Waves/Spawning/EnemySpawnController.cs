using UnityEngine;
using UnityEngine.Rendering;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// 등장 연출의 재생·취소·즉시 완료를 한 단위로 구현합니다.
/// Prefab 루트에 구현 컴포넌트를 붙이면 기본 분류보다 먼저 적용됩니다.
/// </summary>
public interface IEnemyCustomSpawn
{
    IEnumerator PlayCustomSpawn();
    void ResetCustomSpawn();
    void CompleteCustomSpawnInstantly();
}

// 적의 분류와 실제로 재생할 연출을 분리한다. 엘리트 속성은 분류에 영향을 주지 않는다.
public enum EnemySpawnGroup
{
    Dedicated,
    Heavy,
    Ground,
    Flying
}

public class EnemySpawnController : MonoBehaviour
{
    // 기존 Prefab과 제작 도구의 직렬화 참조는 유지하되 Warning 피드백은 재생하지 않는다.
    [SerializeField, HideInInspector] private FeedbackDataSO spawnFeedback;
    [SerializeField, HideInInspector] private Transform spawnFeedbackTr;
    [SerializeField] private GameObject laserParticle;

    [Header("Reveal Loop Sound")]
    [SerializeField] private SoundOptions revealLoopSound;

    // 전용 BGM이 있는 보스(예: Nightmare)만 채운다. 비워 두면 방의 RoomBgmPlayer가 공용 보스 BGM을 재생한다.
    [Header("Dedicated Boss Music")]
    [SerializeField] private AudioClip bossBgmPrelude;
    [SerializeField] private AudioClip bossBgmLoop;
    [SerializeField, Min(0f), Tooltip("전주가 끝나고 메인으로 넘어가는 시각(초)입니다.")]
    private float bossBgmLoopStart = 16.2f;
    [SerializeField, Min(0f), Tooltip("메인을 처음 시작할 위치(초)입니다. 전주가 메인의 도입부를 대신할 때 쓰며, 반복은 메인 전체를 돕니다.")]
    private float bossBgmLoopOffset;
    [SerializeField, Range(0f, 1f)] private float bossBgmVolume = .38f;
    private int bossBgmPlaybackId;

    public bool HasDedicatedBossMusic => bossBgmPrelude != null && bossBgmLoop != null;

    [Header("Reveal Settings")]
    [SerializeField] private bool animationOnly = false;
    [SerializeField] private SpriteMask revealMask;
    [SerializeField] private GameObject laserLine;
    [SerializeField] private Transform maskStart;
    [SerializeField] private Transform maskEnd;
    [SerializeField] private float revelDuration = 1.0f; // 등장 애니메이션 시간
    [SerializeField] private float spareTime = 0f;

    [Header("MaskOff Sprites")]
    [SerializeField] private SpriteRenderer[] maskOffSprites;
    [SerializeField] private LineRenderer maskLine;

    private SoundHandle revealLoopHandle;
    private Vector3 initialMaskPosition;
    private Vector3 initialLaserPosition;
    private SpriteMaskInteraction[] initialMaskInteractions;
    private SpriteMaskInteraction initialLineMaskInteraction;
    // SpriteMask는 기본적으로 겹치는 모든 Sprite에 적용된다. 생성 연출 동안 이 적의 Renderer를 하나의 Sorting Group으로 묶어
    // 같은 자리에 함께 생성된 다른 적의 Mask가 아직 드러나지 않은 이 적의 Sprite를 미리 보여 주지 않게 한다.
    // 평소 그리기 순서를 바꾸지 않도록 연출이 끝나면 끈다.
    private SortingGroup revealSortingGroup;

    private IEnemyCustomSpawn presentation;
    private EnemyController enemy;
    private EnemySpawnDevice device;

    /// <summary>전용 연출을 우선하고, 기본 쉴드와 추적자의 전용 경직 게이지를 강적으로 분류합니다.</summary>
    public EnemySpawnGroup SpawnGroup
    {
        get
        {
            if (animationOnly || GetComponent<IEnemyCustomSpawn>() != null)
                return EnemySpawnGroup.Dedicated;

            var controller = GetComponent<EnemyController>();
            if (EnemyEliteAffix.HasInnateShield(controller) || TryGetComponent<IDungeonPursuer>(out _))
                return EnemySpawnGroup.Heavy;

            // 고정 포탑과 훈련 더미도 중력을 끌 수 있으므로 비행 무리 등록을 기준으로 한다.
            return TryGetComponent<EnemyFlockMember>(out _) ? EnemySpawnGroup.Flying : EnemySpawnGroup.Ground;
        }
    }

    private IEnemyCustomSpawn CreatePresentation() => SpawnGroup switch
    {
        EnemySpawnGroup.Dedicated => GetComponent<IEnemyCustomSpawn>() ?? new AnimatorSpawn(this),
        EnemySpawnGroup.Heavy => new RisingSpawn(this),
        EnemySpawnGroup.Flying => new BeamSpawn(this),
        EnemySpawnGroup.Ground => new CarrierSpawn(this),
        _ => throw new System.InvalidOperationException("등장 분류에 대응하는 연출이 없습니다.")
    };

    private void Awake()
    {
        enemy = GetComponent<EnemyController>();
        presentation = CreatePresentation();
        if (revealMask != null) initialMaskPosition = revealMask.transform.localPosition;
        if (laserLine != null) initialLaserPosition = laserLine.transform.localPosition;
        initialMaskInteractions = new SpriteMaskInteraction[maskOffSprites == null ? 0 : maskOffSprites.Length];
        for (int i = 0; i < initialMaskInteractions.Length; i++)
            if (maskOffSprites[i] != null) initialMaskInteractions[i] = maskOffSprites[i].maskInteraction;
        if (maskLine != null) initialLineMaskInteraction = maskLine.maskInteraction;
        if (presentation is DeviceSpawn && GetComponent<SortingGroup>() == null)
        {
            revealSortingGroup = gameObject.AddComponent<SortingGroup>();
            revealSortingGroup.enabled = false;
        }
    }

    private void OnDestroy() => device?.Dispose();

    public bool IsRevealIsolated => revealSortingGroup != null && revealSortingGroup.enabled;

    private void SetRevealIsolation(bool active)
    {
        if (revealSortingGroup == null) return;
        if (active)
        {
            // 본체가 평소 그려지는 순서를 그대로 써서 주변 오브젝트와의 앞뒤 관계를 유지한다.
            var reference = maskOffSprites != null && maskOffSprites.Length > 0 ? maskOffSprites[0] : null;
            if (reference != null)
            {
                revealSortingGroup.sortingLayerID = reference.sortingLayerID;
                revealSortingGroup.sortingOrder = reference.sortingOrder;
            }
        }
        revealSortingGroup.enabled = active;
    }

    public void ResetSpawnSequence()
    {
        StopBossMusic();
        if (laserLine != null)
        {
            laserLine.SetActive(false);
            laserLine.transform.localPosition = initialLaserPosition;
        }
        if (laserParticle != null)
        {
            foreach (var particle in laserParticle.GetComponentsInChildren<ParticleSystem>(true))
                particle.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            laserParticle.SetActive(false);
        }
        if (revealMask != null)
        {
            revealMask.enabled = false;
            revealMask.transform.localPosition = initialMaskPosition;
        }
        if (initialMaskInteractions != null)
            for (int i = 0; i < initialMaskInteractions.Length; i++)
                if (maskOffSprites[i] != null) maskOffSprites[i].maskInteraction = initialMaskInteractions[i];
        if (maskLine != null) maskLine.maskInteraction = initialLineMaskInteraction;
        SetRevealIsolation(false);
        presentation?.ResetCustomSpawn();
    }

    private void SetMaskInteraction(SpriteMaskInteraction interaction)
    {
        if (maskOffSprites != null)
            foreach (var sprite in maskOffSprites)
                if (sprite != null) sprite.maskInteraction = interaction;
        if (maskLine != null) maskLine.maskInteraction = interaction;
    }

    private void OnDisable()
    {
        ResetSpawnSequence();
    }

    /// <summary>연출을 건너뛰어도 마스크 등 표시 상태를 정상 등장 직후와 같게 맞춥니다.</summary>
    public void CompleteRevealInstantly()
    {
        presentation.CompleteCustomSpawnInstantly();
    }

    public IEnumerator PlaySpawnSequence()
    {
        StopBossMusic();
        if (SoundManager.Instance != null && HasDedicatedBossMusic)
            bossBgmPlaybackId = SoundManager.Instance.PlayBGMWithPrelude(bossBgmPrelude, bossBgmLoop, bossBgmLoopStart, bossBgmVolume, bossBgmLoopOffset);

        yield return presentation.PlayCustomSpawn();
    }

    // EnterFreeze에서 이미 Animator의 Spawn 트리거를 보냈으므로 여기서는 종료 시각만 관리한다.
    private sealed class AnimatorSpawn : IEnemyCustomSpawn
    {
        private readonly EnemySpawnController owner;

        public AnimatorSpawn(EnemySpawnController owner) => this.owner = owner;

        public IEnumerator PlayCustomSpawn()
        {
            yield return new WaitForSeconds(owner.spareTime);
        }

        public void ResetCustomSpawn() { }
        public void CompleteCustomSpawnInstantly() { }
    }

    // 풀의 재생·중단·즉시 완료, 본체 노출, 정렬 복구는 세 연출에 공통이다.
    private abstract class DeviceSpawn : IEnemyCustomSpawn
    {
        protected readonly EnemySpawnController owner;
        protected EnemySpawnDevice Device => owner.device;
        protected float width, height, top, floor;
        protected bool airborne;
        private readonly List<Renderer> hiddenEffects = new();
        private EnemyUI hiddenHud;
        protected abstract float Duration { get; }
        protected abstract float RevealTime { get; }
        private float previousTime, elapsed;
        protected abstract void PlayCues(EnemySpawnSoundsSO sounds);
        protected abstract void Draw(float time);
        protected virtual void EndEffect() { }
        protected DeviceSpawn(EnemySpawnController owner) => this.owner = owner;

        // 프레임이 해당 시각을 지나친 경우에도 한 번만 처리하고, 일시 정지 중에는 반복하지 않는다.
        protected bool Reached(float at) => previousTime < at && elapsed >= at;

        protected void PlayAt(float at, SoundOptions sound)
        {
            if (Reached(at) && sound != null && SoundManager.Instance != null)
                SoundManager.Instance.PlaySound(sound, owner.transform.position);
        }

        protected virtual Bounds BodyBounds()
        {
            Bounds bounds = default;
            if (owner.maskOffSprites != null)
                foreach (var r in owner.maskOffSprites)
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || !r.sprite || r.color.a <= 0) continue;
                    if (bounds.size == Vector3.zero) bounds = r.bounds;
                    else bounds.Encapsulate(r.bounds);
                }
            return bounds.size != Vector3.zero ? bounds : new Bounds(owner.transform.position, Vector3.one);
        }

        // 톱날 잔상과 분사 입자는 마스크를 쓰지 않는다. 기존에 보이던 것만 다시 켠다.
        private void HideAccessories()
        {
            var ui = owner.GetComponentInChildren<EnemyUI>(true);
            if (ui && ui.TryGetComponent<Canvas>(out var canvas) && canvas.enabled)
            {
                hiddenHud = ui;
                ui.SetWorldHudVisible(false);
            }
            owner.enemy.model.GetComponentsInChildren(true, hiddenEffects);
            int count = 0;
            for (int i = 0; i < hiddenEffects.Count; i++)
            {
                var effect = hiddenEffects[i];
                if (effect.forceRenderingOff) continue;
                if (effect is not ParticleSystemRenderer && effect is not TrailRenderer &&
                    !(effect is SpriteRenderer sprite && sprite.maskInteraction == SpriteMaskInteraction.None
                        && sprite.sprite && sprite.color.a > 0)) continue;
                effect.forceRenderingOff = true;
                hiddenEffects[count++] = effect;
            }
            hiddenEffects.RemoveRange(count, hiddenEffects.Count - count);
        }

        private void RestoreAccessories()
        {
            foreach (var effect in hiddenEffects)
                if (effect != null) effect.forceRenderingOff = false;
            hiddenEffects.Clear();
            if (hiddenHud != null)
            {
                hiddenHud.SetWorldHudVisible(!owner.enemy.Health.IsBossEnemy);
                hiddenHud = null;
            }
        }

        private Vector3 PrepareDevice()
        {
            var body = BodyBounds();
            Vector3 foot = new(body.center.x, body.min.y, owner.transform.position.z);
            const float units = EnemySpawnDevice.Units;
            width = body.size.x * units;
            height = body.size.y * units;
            var camera = Camera.main;
            float ceiling = camera && camera.orthographic
                ? camera.transform.position.y + camera.orthographicSize - foot.y : 16f;
            // 화면 밖 먼 방에서 생성해도 케이블 길이는 한 화면 안팎으로 제한한다.
            if (camera && camera.orthographic) ceiling = Mathf.Min(ceiling, camera.orthographicSize * 2 + 1);
            top = Mathf.Max(height + 2 * units, ceiling * units);
            var motor = owner.enemy.Motor;
            var hit = motor.RaycastFloorBelow(foot, .25f, 32f);
            airborne = !hit || foot.y - hit.point.y > .5f;
            floor = hit ? (hit.point.y - foot.y) * units : -top;
            if (owner.device == null)
            {
                var group = owner.revealSortingGroup;
                int order = 0;
                if (owner.maskOffSprites != null)
                    foreach (var r in owner.maskOffSprites)
                        if (r != null) order = Mathf.Max(order, r.sortingOrder);
                owner.device = new EnemySpawnDevice(owner.transform, group ? group.sortingLayerID : 0, order + 2);
            }
            return foot - owner.transform.position;
        }

        public IEnumerator PlayCustomSpawn()
        {
            owner.SetRevealIsolation(true);
            Vector3 offset = PrepareDevice();
            owner.SetMaskInteraction(SpriteMaskInteraction.VisibleInsideMask);
            if (owner.revealMask != null) owner.revealMask.enabled = false;
            HideAccessories();
            var sounds = EnemySpawnSoundsSO.Instance;
            previousTime = -1f;
            for (elapsed = 0; elapsed < Duration; elapsed += Time.deltaTime)
            {
                PlayCues(sounds);
                if (Reached(RevealTime)) ShowBody();
                Device.Begin(owner.transform.position + offset);
                Draw(elapsed);
                Device.Upload();
                previousTime = elapsed;
                yield return null;
            }
            CompleteCustomSpawnInstantly();
        }

        private void ShowBody()
        {
            EndEffect();
            RestoreAccessories();
            owner.StopRevealLoopSound();
            if (owner.revealMask != null)
            {
                owner.revealMask.transform.localPosition = Vector3.zero;
                owner.revealMask.enabled = owner.maskOffSprites == null || owner.maskOffSprites.Length == 0;
            }
            owner.SetMaskInteraction(SpriteMaskInteraction.None);
        }

        public void CompleteCustomSpawnInstantly()
        {
            ShowBody();
            Device?.Hide();
            owner.SetRevealIsolation(false);
        }

        public void ResetCustomSpawn()
        {
            RestoreAccessories();
            Device?.Hide();
            owner.StopRevealLoopSound();
        }
    }

    private sealed class BeamSpawn : DeviceSpawn
    {
        public BeamSpawn(EnemySpawnController owner) : base(owner) { }
        protected override float Duration => .60f;
        protected override float RevealTime => .204f;

        protected override void PlayCues(EnemySpawnSoundsSO sounds)
        {
            PlayAt(0, sounds?.beamStart);
            PlayAt(RevealTime, sounds?.beamArrival);
        }

        protected override void Draw(float time) => Device.Beam(time, width, height, Mathf.Min(0, floor), top);
    }

    private sealed class CarrierSpawn : DeviceSpawn
    {
        public CarrierSpawn(EnemySpawnController owner) : base(owner) { }
        protected override float Duration => 1.34f;
        protected override float RevealTime => .565f;

        protected override void PlayCues(EnemySpawnSoundsSO sounds)
        {
            PlayAt(.01f, sounds?.carrierLower);
            PlayAt(.43f, sounds?.carrierLand);
            PlayAt(RevealTime, sounds?.shutterOpen);
            PlayAt(.91f, sounds?.carrierLift);
        }

        protected override void Draw(float time)
        {
            // 펜서처럼 지면보다 떠 있는 본체도 셔터 하단은 가까운 바닥에 닿게 한다.
            float landing = Mathf.Abs(floor) <= EnemySpawnDevice.Units ? floor : 0;
            Device.Carrier(time, width, height - landing, top, landing);
        }
    }

    private sealed class RisingSpawn : DeviceSpawn
    {
        public RisingSpawn(EnemySpawnController owner) : base(owner) { }
        private const float ScanStart = .55f;
        protected override float RevealTime => ScanStart + owner.revelDuration;
        protected override float Duration => RevealTime + .45f;

        protected override Bounds BodyBounds()
        {
            var mask = owner.revealMask;
            float edge = mask.transform.TransformVector(Vector3.up * mask.sprite.bounds.max.y).y;
            float width = Mathf.Abs(mask.transform.lossyScale.x) * mask.sprite.bounds.size.x;
            Vector3 start = owner.maskStart.position + Vector3.up * edge;
            Vector3 end = owner.maskEnd.position + Vector3.up * edge;
            return new Bounds((start + end) * .5f, new Vector3(width, end.y - start.y, 0));
        }

        protected override void PlayCues(EnemySpawnSoundsSO sounds)
        {
            if (airborne)
            {
                PlayAt(0, sounds?.nozzleApproach);
                PlayAt(.41f, sounds?.nozzleBrake);
                PlayAt(RevealTime + .12f, sounds?.nozzleRelease);
            }
            else PlayAt(.095f, sounds?.mastDeploy);
            PlayAt(RevealTime, sounds?.assemblyLock);

            // 스캔하는 동안에만 Prefab의 기존 생성음을 마스크에 붙여 반복한다.
            if (!Reached(ScanStart)) return;
            owner.revealMask.transform.position = owner.maskStart.position;
            owner.revealMask.enabled = true;
            owner.laserLine.transform.position = owner.maskStart.position;
            owner.laserLine.SetActive(true);
            owner.laserParticle.SetActive(true);
            owner.StartRevealLoopSound();
        }

        protected override void Draw(float time)
        {
            float scan = Mathf.InverseLerp(ScanStart, RevealTime, time);
            if (time >= ScanStart && time < RevealTime)
            {
                var point = Vector3.Lerp(owner.maskStart.position, owner.maskEnd.position, scan);
                owner.revealMask.transform.position = point;
                owner.laserLine.transform.position = point;
            }
            // 본체별 스캔 시간은 유지하고 장치의 전개와 회수는 각각 0.55초, 0.45초로 맞춘다.
            float t = time < ScanStart ? time : time < RevealTime ? .55f + 2 * scan : 2.55f + time - RevealTime;
            Device.Fabricate(t, width, height, floor, top, airborne, height * scan);
        }

        protected override void EndEffect()
        {
            if (owner.laserLine != null) owner.laserLine.SetActive(false);
            if (owner.laserParticle != null) owner.laserParticle.SetActive(false);
        }
    }

    // 다른 음악이 시작된 뒤에는 이전 보스의 정리 요청으로 그 곡을 멈추지 않는다.
    public void StopBossMusic()
    {
        if (SoundManager.Instance != null && bossBgmPlaybackId != 0)
            SoundManager.Instance.StopBGM(bossBgmPlaybackId);
        bossBgmPlaybackId = 0;
    }

    private void StartRevealLoopSound()
    {
        StopRevealLoopSound();

        if (revealLoopSound == null || revealLoopSound.clip == null)
            return;

        if (SoundManager.Instance == null)
            return;

        var source = revealMask != null && revealMask.enabled ? revealMask.transform : transform;
        revealLoopHandle = SoundManager.Instance.PlayLoop(revealLoopSound, source.position, source);
    }

    private void StopRevealLoopSound()
    {
        revealLoopHandle?.Stop();
        revealLoopHandle = null;
    }
}
