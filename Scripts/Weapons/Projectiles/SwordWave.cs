using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

// 도약 중에는 무적을, 회전 중에는 칼집 섬광과 소리를 관리한다.
// 처음 맞은 적이 검기의 경로를 벗어나도 같은 생명주기라면 남은 타격을 적용한다.
[DefaultExecutionOrder(110)]
public sealed class SwordWave : WorldEntityBase, ISignalSource6D
{
    private enum Mode { Idle, Leap, Armed, Flying, Fading, Linger }

    private static readonly int RectId = Shader.PropertyToID("_Rect");
    private static readonly int ArcId = Shader.PropertyToID("_Arc");
    private static readonly int ShapeId = Shader.PropertyToID("_Shape");
    private static readonly int AgeId = Shader.PropertyToID("_Age");
    private static readonly int FadeId = Shader.PropertyToID("_Fade");
    private static readonly int TrailId = Shader.PropertyToID("_Trail");
    private static readonly int RibbonId = Shader.PropertyToID("_Ribbon");
    private static readonly int ChargeId = Shader.PropertyToID("_Charge");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int AuraGainId = Shader.PropertyToID("_AuraGain");

    private const string SheathPath = "WeaponModel/SwordModel";

    [Header("Look")]
    [Tooltip("광폭 초승달 검기를 그리는 사각형(Player/SwordWave 셰이더).")]
    [SerializeField] private SpriteRenderer blade;
    [Tooltip("검집 입구를 따라가는 발도 섬광.")]
    [SerializeField] private SpriteRenderer bladeAura;
    [SerializeField] private TrailRenderer drawTrail;
    [Tooltip("검집과 검기에서 흩어지는 빛 조각.")]
    [SerializeField] private ParticleSystem motes;
    [Tooltip("초승달 판정 반높이(칸).")]
    [SerializeField, Min(0.5f)] private float halfHeight = 3.1f;
    [Tooltip("판정 기준 두 끝 뒤 처짐 거리(칸).")]
    [SerializeField, Min(0.1f)] private float tipBack = 1.55f;
    [Tooltip("판정 기준 가운데 두께(칸).")]
    [SerializeField, Min(0.05f)] private float thickness = 1.08f;
    [Tooltip("시각 광폭 초승달 두께 배율(판정 범위는 그대로 유지하고 검기 본체 두께만 확장).")]
    [SerializeField, Min(1f)] private float visualThicknessMultiplier = 2.20f;
    [Tooltip("광폭 초승달 뒤쪽 오목 패임(bite) 비율.")]
    [SerializeField, Range(0.2f, 0.8f)] private float visualBackBiteRatio = 0.42f;
    [Tooltip("발도 섬광과 검기 광원의 강도 배율.")]
    [SerializeField, Range(0.4f, 1.8f)] private float auraGain = 1.05f;
    [Tooltip("초승달의 빛 번짐 여유(칸).")]
    [SerializeField, Min(0f)] private float glowPad = 0.95f;
    [Tooltip("초승달 뒤로 끌리는 빛줄의 길이(칸).")]
    [SerializeField, Min(0f)] private float trailLength = 8.4f;

    [Header("Flight")]
    [Tooltip("비스듬히 날아가는 속도(칸/초).")]
    [SerializeField, Min(1f)] private float airSpeed = 36f;
    [Tooltip("발사부터 옅어지기까지 나아가는 거리(칸).")]
    [SerializeField, Min(1f)] private float maxTravel = 26f;
    [Tooltip("다 날아간 뒤 옅어지는 시간(초).")]
    [SerializeField, Min(0.02f)] private float fadeTime = 0.12f;

    [Header("Hit")]
    [Tooltip("초승달 띠를 따라 적을 모으는 판정 점 수.")]
    [SerializeField, Min(2)] private int hitSamples = 5;
    [SerializeField, Min(1)] private int hits = 6;
    [SerializeField, Min(0.01f)] private float hitInterval = 0.07f;

    [Header("Path Particles")]
    [SerializeField, Min(0.05f)] private float moteSpacing = 0.24f;
    [Tooltip("날기를 마친 뒤 잔여 입자가 사라질 때까지 남는 시간(초).")]
    [SerializeField, Min(0f)] private float lingerTime = 0.7f;

    private readonly Collider2D[] overlaps = new Collider2D[64];
    private readonly Dictionary<EnemyHealth, uint> targets = new();
    private readonly SwordSkillInvulnerability invulnerability = new();
    private MaterialPropertyBlock block;
    private MaterialPropertyBlock auraBlock;
    private PlayerController player;
    private FixedMotionBody playerBody;
    private Transform sheath;
    private PlayerWeaponTraits traits;
    private uint generation;
    private Action<CharacterController2D, Vector2> onHit;
    private LayerMask damageMask;
    private Mode mode;
    private int facing = 1, activeSequences, heartbeat;
    private float alpha;
    private float age, endStart, traveled, moteDue;
    private Vector2 pos, direction;
    private float arcR, arcPhi, arcW, arcH, arcBack;
    private float visualBodyThick, visualBite, visualBack;

    private float spinAge, spinCharge, spinRemaining, spinMoteTimer;
    private SoundHandle spinHandle;
    private const float RecoilTail = .085f;
    private CinemachineImpulseManager.ImpulseEvent recoil;
    private float recoilSustain, recoilStrength;

    public bool IsLeapInvulnerable => invulnerability.Active;
    internal override bool PreserveAfterBossDefeat => player != null;
    public bool IsFlying => mode == Mode.Flying;
    public bool IsDone => mode == Mode.Linger || mode == Mode.Idle;
    public bool IsBladeAuraVisible => bladeAura != null && bladeAura.enabled;
    public float Traveled => traveled;
    public float WaveHeight => arcH * 2f;
    public float VisualThickness => visualBodyThick;
    public float VisualThicknessMultiplier => visualThicknessMultiplier;
    public int TargetCount => targets.Count;
    public float HitInterval => hitInterval;
    public int HitsPerTarget => hits;
    public Vector2 Front => pos;

    private bool SameLife => player != null && player.Health != null && !player.Health.IsDead && traits != null && traits.Generation == generation;

    protected override void Awake()
    {
        base.Awake();
        block = new MaterialPropertyBlock();   // MonoBehaviour 필드 초기화 중에는 만들 수 없다
        auraBlock = new MaterialPropertyBlock();
        if (blade != null) blade.enabled = false;
        if (bladeAura != null) bladeAura.enabled = false;
    }

    public override void OnSpawnedFromPool()
    {
        base.OnSpawnedFromPool();
        invulnerability.End();
        targets.Clear();
        player = null;
        playerBody = null;
        sheath = null;
        traits = null;
        onHit = null;
        mode = Mode.Idle;
        activeSequences = 0;
        age = traveled = 0f;
        arcH = 0f;
        visualBodyThick = visualBite = visualBack = 0f;
        spinAge = spinCharge = spinRemaining = spinMoteTimer = 0f;
        if (blade != null) blade.enabled = false;
        StopSpin();
        if (motes != null)
        {
            motes.Clear(true);
            motes.Play(true);
        }
    }

    /// <summary>기술이 시작되는 순간 부른다. 숨긴 채 Player의 도약 무적을 쥔다.</summary>
    public void BeginLeap(PlayerController owner)
    {
        if (owner == null) return;
        SetOwner(owner);
        mode = Mode.Leap;
        heartbeat = Time.frameCount;
        invulnerability.Begin(owner);
    }

    /// <summary>도약·발사 대기 동안 기술 코루틴이 매 프레임 부른다(끊김 감지). 도약 중이면 무적을 다시 확인한다.</summary>
    public void Hold()
    {
        heartbeat = Time.frameCount;
        if (mode == Mode.Leap) invulnerability.Hold();
    }

    // 방출 96ms 전 칼날이 검집을 빠져나올 때 섬광이 가장 밝아진다.
    public void HoldSpin(float elapsed, float duration)
    {
        heartbeat = Time.frameCount;
        spinAge = Mathf.Max(0f, elapsed);
        spinRemaining = duration - spinAge;
        float u = Mathf.Clamp01(spinAge / Mathf.Max(.001f, duration));
        float charge = .12f + .48f * (.52f * u + .48f * Smooth01(u));
        float flash = Smooth01((.125f - spinRemaining) / .029f);
        spinCharge = Mathf.Lerp(charge, 1f, flash) * Smooth01((spinRemaining - .026f) / .058f);
    }

    public void EndLeap(SoundOptions spinSound)
    {
        if (mode != Mode.Leap) return;
        invulnerability.End();
        mode = Mode.Armed;
        spinAge = 0f;
        spinCharge = 0f;
        spinMoteTimer = 0f;
        heartbeat = Time.frameCount;
        // 한 번만 재생하되 풀 반환이나 피격으로 중단되면 즉시 소리를 회수한다.
        spinHandle = SoundManager.Instance?.PlayLoop(spinSound, player.transform.position, player.transform);
        if (spinHandle != null && spinHandle.IsValid) spinHandle.GetSource().loop = false;
    }

    private void SetOwner(PlayerController owner)
    {
        player = owner;
        playerBody = owner.GetComponent<FixedMotionBody>();
        sheath = owner.model != null ? owner.model.transform.Find(SheathPath) : null;
        traits = owner.AbilityManager != null && owner.AbilityManager.AttackAbility != null ? owner.AbilityManager.AttackAbility.Traits : null;
        generation = traits != null ? traits.Generation : 0;
    }

    /// <summary>검기 앞점을 기준으로 정해진 각도에서 지형을 통과해 날아간다.</summary>
    public void Launch(Vector2 front, int facing, float downAngle, WeaponBaseSO.DamageInfo info,
        LayerMask damageMask, Action<CharacterController2D, Vector2> onHitEnemy)
    {
        if (player == null && info.sourceOwner is PlayerController owner) SetOwner(owner);
        invulnerability.End();
        StopSpin();
        if (player == null) { mode = Mode.Idle; ForceReturnToPool(); return; }
        this.facing = facing >= 0 ? 1 : -1;
        this.damageMask = damageMask;
        damageInfo = info;
        onHit = onHitEnemy;
        arcH = halfHeight;
        arcBack = tipBack;
        arcW = thickness;
        arcR = (arcH * arcH + arcBack * arcBack) / (2f * arcBack);
        arcPhi = Mathf.Asin(Mathf.Clamp(arcH / arcR, 0f, 1f));
        // 시각 두께만 넓히고 양 끝과 실제 판정은 유지한다.
        visualBodyThick = arcW * Mathf.Max(1f, visualThicknessMultiplier);
        visualBite = Mathf.Max(0.62f, visualBodyThick * visualBackBiteRatio);
        visualBack = visualBodyThick + visualBite;

        alpha = -Mathf.Abs(downAngle);
        float radians = alpha * Mathf.Deg2Rad;
        direction = new Vector2(this.facing * Mathf.Cos(radians), Mathf.Sin(radians));
        pos = front;
        age = traveled = moteDue = 0f;
        targets.Clear();
        mode = Mode.Flying;
        Collect(pos);
        Render();
    }

    // 발사 반동은 적중 진동을 모으는 창을 거치지 않고 발도음과 같은 프레임에 시작한다.
    internal void BeginLaunchRecoil(FeedbackDataSO impact)
    {
        StopRecoil();
        if (!IsFlying || impact.shakeIntensity <= 0f || impact.shakeDuration <= 0f
            || FeedbackPlayer.Instance == null || SoundManager.IsWorldMuted(pos)) return;
        recoil = FeedbackPlayer.Instance.BeginHeldShake(1f, pos);
        if (recoil == null) return;

        recoilSustain = impact.shakeDuration;
        // V11 시안에서 진동 강도 1에 해당하는 5.054픽셀을 기준 화면의 월드 단위로 환산한다.
        recoilStrength = impact.shakeIntensity * (5.054f / 40f);
        recoil.PropagationSpeed = float.PositiveInfinity;
        recoil.Envelope.DecayTime = 0f;
        recoil.SignalSource = this;
    }

    float ISignalSource6D.SignalDuration => recoilSustain + RecoilTail;

    void ISignalSource6D.GetSignal(float t, out Vector3 offset, out Quaternion rotation)
    {
        offset = Vector3.zero;
        rotation = Quaternion.identity;
        if (recoil == null || t < 0f || t >= recoilSustain + RecoilTail) return;

        // 카메라는 검기의 반대 방향으로 밀렸다가 짧게 되돌아오며 잔진동이 사라진다.
        float u = t / recoilSustain;
        float kick = Mathf.Cos(2f * Mathf.PI * u) * Mathf.Exp(-2.55f * u);
        float shake = (.55f + .45f * Mathf.Exp(-2f * u)) * Mathf.Sin(143f * t);
        float along = 1.28f * kick + .87f * shake;
        float across = .37f * Mathf.Sin(167f * t + .35f) + .18f * Mathf.Sin(73f * t);
        float tail = 1f - Mathf.Clamp01((t - recoilSustain) / RecoilTail);
        offset = (-direction * along + Vector2.Perpendicular(direction) * (across * facing))
            * (recoilStrength * Mathf.Pow(tail, 1.35f));
    }

    private void StopRecoil()
    {
        if (recoil == null) return;
        if (ReferenceEquals(recoil.SignalSource, this))
        {
            if (FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.EndHeldShake(recoil);
            else recoil.Cancel(CinemachineImpulseManager.Instance.CurrentTime, true);
        }
        recoil = null;
    }

    private void Update()
    {
        if (recoil != null && CinemachineImpulseManager.Instance.CurrentTime - recoil.StartTime >= recoilSustain + RecoilTail)
            StopRecoil();
        float dt = Time.deltaTime;
        switch (mode)
        {
            case Mode.Flying:
                Fly(dt);
                break;
            case Mode.Fading:
                age += dt;
                if (age - endStart >= fadeTime) StartLinger();
                break;
            case Mode.Linger:
                age += dt;
                if (age - endStart >= lingerTime && activeSequences == 0)
                {
                    mode = Mode.Idle;
                    ForceReturnToPool();
                }
                break;
        }
    }

    private void FixedUpdate()
    {
        if (mode == Mode.Leap) invulnerability.Hold();   // 물리 틱 사이에 반격 무적이 끝났어도 판정 전에 다시 켠다
    }

    private void LateUpdate()
    {
        if (isReturning) return;
        // 코루틴이 중단되면 무적과 소리, 발도 잔상을 함께 정리한다.
        if ((mode == Mode.Leap || mode == Mode.Armed) && heartbeat != Time.frameCount)
        {
            invulnerability.End();
            StopSpin();
            mode = Mode.Idle;
            ForceReturnToPool();
            return;
        }
        if (mode == Mode.Leap) invulnerability.Hold();
        Render();
    }

    private void OnDisable()
    {
        StopRecoil();
        invulnerability.End();
        StopSpin();
    }

    private void Fly(float dt)
    {
        if (!SameLife) { BeginFade(); return; }
        if (dt <= 0f) return;

        // 각 판정점의 직선 이동을 상자로 덮으므로 프레임 이동거리가 길어도 그 사이의 적을 검사한다.
        Vector2 previous = pos;
        float distance = Mathf.Min(airSpeed * dt, maxTravel - traveled);
        age += dt;
        traveled += distance;
        pos += direction * distance;
        RaycastMotor2D.InvalidateAttackQuerySync();
        Collect(previous);
        EmitPath(previous, distance);
        if (traveled >= maxTravel) BeginFade();
    }

    private void BeginFade()
    {
        if (!IsFlying) return;
        mode = Mode.Fading;
        endStart = age;
    }

    private void StartLinger()
    {
        mode = Mode.Linger;
        endStart = age;
        if (blade != null) blade.enabled = false;
        if (bladeAura != null) bladeAura.enabled = false;
    }

    // 초승달 띠를 따라 각 점의 이번 프레임 이동 경로를 덮는 상자로 판정한다(기존 판정 범위 100% 보존).
    private void Collect(Vector2 previous)
    {
        if (!SameLife || player.Motor == null) return;
        int n = Mathf.Max(2, hitSamples);
        float spacing = 2f * arcR * arcPhi * 0.85f / (n - 1);
        float distance = Vector2.Distance(previous, pos);
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        Vector2 center = (previous + pos) * 0.5f;
        for (int i = 0; i < n && SameLife; i++)
        {
            float theta = arcPhi * Mathf.Lerp(-0.85f, 0.85f, i / (n - 1f));
            float w = Width(theta);
            float r = arcR - w * 0.5f;
            var local = new Vector2(-arcR + r * Mathf.Cos(theta), r * Mathf.Sin(theta));
            var size = new Vector2(distance + w + 0.3f, spacing * 1.2f);
            Vector2 sliceCenter = center + ToWorld(local);
            int count = player.Motor.OverlapAttackBox(sliceCenter, size, angle, overlaps, damageMask);
            for (int c = 0; c < count; c++)
            {
                var collider = overlaps[c];
                overlaps[c] = null;
                if (!SameLife || collider == null) continue;
                var enemy = collider.GetComponentInParent<EnemyHealth>();
                if (enemy != null && (!targets.TryGetValue(enemy, out uint previousLife) || previousLife != enemy.LifeVersion))
                    StartCoroutine(Strike(enemy, collider, enemy.LifeVersion, collider.ClosestPoint(sliceCenter)));
            }
        }
    }

    private IEnumerator Strike(EnemyHealth enemy, Collider2D body, uint targetLife, Vector2 popupContact)
    {
        Vector2 point = HitPoint(enemy, body);
        var first = damageInfo;
        first.popupPathPoint = popupContact;
        first.knockbackFacing = facing;
        first.knockbackOrigin = point - new Vector2(facing * 2f, 0f);
        if (!WeaponTraitEffects.ApplyEnemyHit(enemy, first, point) || !SameLife) yield break;

        targets[enemy] = targetLife;
        onHit?.Invoke(player, point);
        const WeaponTraitCue cue = WeaponTraitCue.SwordWaveHit;
        PlayStackedHit(cue, popupContact, enemy, targetLife);

        // 거리·겹침을 다시 검사하지 않는다. 풀에서 재사용된 적은 이전 타격을 이어받지 않는다.
        activeSequences++;
        var followUp = first;
        followUp.knockbackFacing = 0;
        var delay = new WaitForSeconds(hitInterval);
        int total = HitsPerTarget;
        for (int i = 1; i < total; i++)
        {
            yield return delay;
            if (!SameLife || enemy == null || !enemy.isActiveAndEnabled || enemy.LifeVersion != targetLife || enemy.currentHP <= 0f)
                break;
            point = HitPoint(enemy, body);
            if (WeaponTraitEffects.ApplyEnemyHit(enemy, followUp, point))
                PlayStackedHit(cue, popupContact, enemy, targetLife);
        }
        activeSequences--;
    }

    private void PlayStackedHit(WeaponTraitCue cue, Vector2 contact, EnemyHealth enemy, uint targetLife)
    {
        float rise = FloatingTextManager.Instance?.GetStackRise(damageInfo.popupGroup, enemy, targetLife) ?? 0f;
        WeaponTraitFeedbackSO.Play(cue, contact + Vector2.up * rise, direction);
    }

    // 맞은 자리: 적의 몸에서 검기 앞점에 가장 가까운 점(적이 밀려나도 몸을 따라간다)
    private Vector2 HitPoint(EnemyHealth enemy, Collider2D body)
    {
        if (body != null && body.enabled && body.gameObject.activeInHierarchy) return body.ClosestPoint(pos);
        return enemy != null ? (Vector2)enemy.transform.position : pos;
    }


    private void EmitPath(Vector2 from, float distance)
    {
        if (motes == null || distance <= 0f) return;
        float spacing = moteSpacing;
        for (; moteDue <= distance; moteDue += spacing)
        {
            // 광폭 초승달 본체(±arcH 내부)에서 100% 직선 평행하게 뒤로 흐르는 고속 오오라 파편
            float u = UnityEngine.Random.Range(-0.94f, 0.94f);
            float baseU = Mathf.Clamp01(1f - u * u);
            float ox = -visualBack * (1f - Mathf.Pow(baseU, 0.58f));
            float ix = -visualBack + visualBite * Mathf.Pow(baseU, 0.74f);
            var local = new Vector2(UnityEngine.Random.Range(ix, ox), u * arcH);
            Color c = UnityEngine.Random.value < 0.34f
                ? new Color(1f, 0.90f, 0.28f, 1f)
                : (UnityEngine.Random.value < 0.5f ? new Color(1f, 0.32f, 0.88f, 1f) : new Color(0.24f, 0.92f, 1f, 1f));
            var particle = new ParticleSystem.EmitParams
            {
                position = World3(from + direction * moteDue + ToWorld(local)),
                velocity = -direction * UnityEngine.Random.Range(4.8f, 12.0f),
                startColor = c,
            };
            motes.Emit(particle, 1);
        }
        moteDue -= distance;
    }

    // ================================================================= 그리기
    private void Render()
    {
        if (mode == Mode.Armed)
        {
            if (blade != null && blade.enabled) blade.enabled = false;
            RenderSpinBladeAura();
            return;
        }
        if (bladeAura != null && bladeAura.enabled) bladeAura.enabled = false;

        if (mode == Mode.Idle || mode == Mode.Leap || mode == Mode.Linger)
        {
            if (blade != null && blade.enabled) blade.enabled = false;
            return;
        }
        transform.SetPositionAndRotation(World3(pos), Quaternion.Euler(0f, 0f, facing * alpha));
        transform.localScale = new Vector3(facing, 1f, 1f);
        if (blade == null) return;
        float fade = mode == Mode.Fading ? 1f - Smooth01((age - endStart) / fadeTime) : 1f;
        // 광폭 초승달 둘레의 오오라·핑크/골드 성광·뒤쪽 직선 레일까지 넉넉히 사각형 안에 담는다.
        float front = glowPad + 0.65f;
        float wakeLength = trailLength;
        float back = visualBack + wakeLength + glowPad;
        float half = arcH + glowPad + 0.50f;
        var rect = new Vector4(-back, -half, back + front, half * 2f);
        if (blade.sprite != null)
        {
            Vector2 size = blade.sprite.bounds.size;
            blade.transform.localPosition = new Vector3(rect.x + rect.z * 0.5f, 0f, 0f);
            blade.transform.localRotation = Quaternion.identity;
            blade.transform.localScale = new Vector3(rect.z / size.x, rect.w / size.y, 1f);
        }
        if (!blade.enabled) blade.enabled = true;
        blade.GetPropertyBlock(block);
        block.SetVector(RectId, rect);
        block.SetVector(ArcId, new Vector4(arcR, arcPhi, arcW, arcH));
        block.SetVector(ShapeId, new Vector4(visualBodyThick, visualBack, visualBite, auraGain));
        block.SetFloat(AgeId, age);
        block.SetFloat(FadeId, fade);
        block.SetVector(TrailId, new Vector4(wakeLength, Mathf.Min(wakeLength, traveled), 0f, 0f));
        blade.SetPropertyBlock(block);
    }

    private void StopSpin()
    {
        spinHandle?.Stop();
        spinHandle = null;
        if (bladeAura != null) bladeAura.enabled = false;
        if (drawTrail != null) drawTrail.Clear();
    }

    private void RenderSpinBladeAura()
    {
        if (bladeAura == null || bladeAura.sprite == null || player == null || sheath == null) return;

        // 검집 메시의 입구가 로컬 y = 0.405다. 흔들리는 모델과 좌우 반전, 물리 보간을 함께 반영한다.
        Vector3 offset = playerBody != null && playerBody.isActiveAndEnabled
            ? playerBody.PresentationPosition - player.transform.position : Vector3.zero;
        Vector3 at = sheath.TransformPoint(new Vector3(0f, .405f, 0f)) + offset;
        Vector3 axis = sheath.TransformVector(Vector3.up);
        transform.SetPositionAndRotation(at, Quaternion.Euler(0f, 0f, Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg));
        transform.localScale = Vector3.one;

        float size = Mathf.Lerp(.90f, 3.90f, spinCharge);
        Vector2 bounds = bladeAura.sprite.bounds.size;
        bladeAura.transform.localPosition = Vector3.zero;
        bladeAura.transform.localRotation = Quaternion.identity;
        bladeAura.transform.localScale = new Vector3(size / bounds.x, size / bounds.y, 1f);
        bladeAura.enabled = spinCharge > .001f;
        auraBlock.SetFloat(AgeId, spinAge);
        auraBlock.SetFloat(ChargeId, spinCharge);
        auraBlock.SetFloat(AlphaId, spinCharge);
        auraBlock.SetFloat(AuraGainId, auraGain);
        bladeAura.SetPropertyBlock(auraBlock);

        // 칼집을 떠난 뒤에는 섬광 궤적을 닫는다. 발사 위치로 순간이동하는 선을 남기지 않는다.
        if (drawTrail != null)
        {
            if (spinRemaining > .082f && Time.deltaTime > 0f) drawTrail.AddPosition(at);
            auraBlock.SetFloat(RibbonId, 1f);
            auraBlock.SetFloat(AlphaId, Smooth01(spinAge / .055f) * Smooth01((spinRemaining - .025f) / .071f));
            drawTrail.SetPropertyBlock(auraBlock);
            auraBlock.Clear();
        }

        if (motes == null || spinCharge <= .01f) return;
        spinMoteTimer += Time.deltaTime;
        float interval = Mathf.Lerp(.04f, .005f, spinCharge);
        if (spinMoteTimer < interval) return;
        int count = Mathf.Min(8, Mathf.FloorToInt(spinMoteTimer / interval));
        spinMoteTimer = Mathf.Repeat(spinMoteTimer, interval);
        for (int i = 0; i < count; i++)
        {
            motes.Emit(new ParticleSystem.EmitParams
            {
                position = at,
                velocity = UnityEngine.Random.insideUnitCircle * (1f + 4f * spinCharge),
                startColor = i % 2 == 0 ? new Color(1f, .84f, .33f) : new Color(1f, .35f, .74f),
                startLifetime = UnityEngine.Random.Range(.08f, .16f),
                startSize = .04f + .055f * spinCharge
            }, 1);
        }
    }

    // ================================================================= 모양 계산
    // 초승달 판정 폭: 앞점에서 arcR 뒤의 중심을 도는 원호. 각도 theta(0 = 앞, ±arcPhi = 두 끝)에서 두께 Width(theta).
    private float Width(float theta)
    {
        float u = theta / Mathf.Max(arcPhi, 1e-3f);
        return arcW * Mathf.Pow(Mathf.Max(0f, 1f - u * u), 0.7f);
    }

    // 오른쪽을 보는 틀의 로컬 점을 발사 각도로 돌리고 보는 방향으로 뒤집은 월드 변위
    private Vector2 ToWorld(Vector2 local)
    {
        float c = Mathf.Abs(direction.x), s = direction.y;
        return new Vector2(facing * (local.x * c - local.y * s), local.x * s + local.y * c);
    }

    private Vector3 World3(Vector2 at) => new Vector3(at.x, at.y, transform.position.z);

    private static float Smooth01(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }
}
