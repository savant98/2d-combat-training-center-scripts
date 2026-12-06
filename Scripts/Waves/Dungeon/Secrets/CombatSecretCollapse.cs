using System;
using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Pioneer를 처치하고 승강기 홀로 들어오면 보스방 쪽 입구가 무너져 돌아갈 수 없게 되는 컷씬(원점 = 문의 왼쪽 아래 모서리).
/// 문 안쪽으로 watchDistance만큼 들어오면 입력을 잠그고 입구를 비춘다 → 문 위 벽에 금이 가고 먼지가 떨어진다 → 지형과 같은 강판 조각이 차례로 떨어져 쌓인다
/// → 마지막 큰 조각이 문을 막는다 → 방 카메라와 조작을 돌려준다. 승강기로 다시 들어오면 처음부터 무너져 있다.
/// - 조각은 꺼 두었다가 문 위 벽(지형) 뒤에서 떨어지기 시작할 때 켠다. 이동과 회전만 하고 크기는 바꾸지 않는다.
/// - 길은 컷씬이 시작될 때 Platform 충돌체(blocker)로 막는다. 시작 조건상 Player는 이미 문 밖에 있다.
/// </summary>
public sealed class CombatSecretCollapse : MonoBehaviour
{
    public enum Impact { None, Drop, Slam }

    [Serializable]
    public struct Piece
    {
        public Transform body;
        [Tooltip("떨어지기 시작하는 자리(x, y)와 회전(z, 도). 문 위 벽 속에 완전히 숨는 자리여야 한다")] public Vector3 start;
        [Tooltip("바닥이나 먼저 떨어진 조각에 닿는 자리와 회전")] public Vector3 contact;
        [Tooltip("멈춘 자리와 회전")] public Vector3 rest;
        [Tooltip("닿을 때 먼지와 파편이 나는 자리")] public Vector2 strike;
        [Min(0f), Tooltip("컷씬이 시작된 뒤 떨어지기까지의 시간(초)")] public float delay;
        [Min(0.02f), Tooltip("닿은 뒤 멈출 때까지의 시간(초)")] public float settle;
        [Min(0f), Tooltip("닿은 뒤 튀는 높이(칸)")] public float hop;
        [Tooltip("닿은 뒤 점점 빨라지며 미끄러져 내려와 멈출 때 부딪힌다")] public bool slides;
        public Impact impact;
    }

    [Header("문과 시작 조건(칸)")]
    [SerializeField] private Vector2 doorSize = new(3f, 5f);
    [SerializeField, Min(0.5f), Tooltip("Player가 문을 지나 이만큼 들어오면 시작한다")] private float watchDistance = 2.5f;
    [SerializeField, Tooltip("막힌 뒤 길을 막는 Platform 충돌체")] private BoxCollider2D blocker;

    [Header("조각")]
    [SerializeField] private Piece[] pieces = Array.Empty<Piece>();
    [SerializeField, Min(1f)] private float gravity = 32f;
    [SerializeField, Tooltip("문 위 벽에 차례로 생기는 금")] private GameObject[] cracks = Array.Empty<GameObject>();
    [SerializeField, Min(0f)] private float crackInterval = 0.22f;

    [Header("카메라")]
    [SerializeField, Tooltip("입구를 비추는 카메라. 쓰지 않을 때는 꺼 둔다")] private CinemachineCamera view;
    [SerializeField, Tooltip("비추는 자리(원점 기준). 문과 Player가 함께 보여야 한다")] private Vector2 viewCenter = new(4.4f, 4.5f);
    [SerializeField, Tooltip("비추기 시작할 때와 무너진 뒤의 렌즈 크기")] private Vector2 viewLens = new(6.7f, 6.1f);
    [SerializeField, Min(0.05f)] private float viewBlend = 0.6f;
    [SerializeField] private int viewPriority = 60;
    [SerializeField, Min(0f), Tooltip("마지막 조각이 멈춘 뒤 비추는 시간(초)")] private float aftermath = 0.75f;

    [Header("먼지·소리·흔들림")]
    [SerializeField] private ParticleSystem lintelDust;
    [SerializeField] private ParticleSystem pebbles;
    [SerializeField] private ParticleSystem impactDust;
    [SerializeField] private ParticleSystem impactDebris;
    [SerializeField] private ParticleSystem impactSparks;
    [SerializeField] private ParticleSystem slamSmoke;
    [SerializeField, Min(0.02f)] private float dustInterval = 0.07f;
    [SerializeField] private SoundOptions creakSound;
    [SerializeField] private SoundOptions crackSound;
    [SerializeField] private SoundOptions slamLayerSound;
    [SerializeField] private FeedbackDataSO dropFeedback;
    [SerializeField] private FeedbackDataSO slamFeedback;
    [SerializeField, Min(0f)] private float rumbleShake = 0.1f;

    private const float LookBackDelay = 0.3f;
    // 방 카메라로 돌아가는 기본 블렌드(1초)가 끝날 때까지 비추던 카메라를 남겨 둔다.
    private const float BlendOutSeconds = 1.15f;

    private bool armed;
    private Coroutine routine;
    private UIManager heldUi;
    private bool previousPause;
    private CinematicLetterbox.Lease letterbox;
    private CinemachineImpulseManager.ImpulseEvent shake;
    private bool blending;
    private float viewOffAt = -1f;

    /// <summary>컷씬이 입력과 화면을 쥐고 있는지.</summary>
    public bool IsPlaying { get; private set; }
    /// <summary>입구가 무너져 길이 막혔는지.</summary>
    public bool IsCollapsed { get; private set; }
    public bool IsArmed => armed;
    public int PieceCount => pieces.Length;
    public int LandedCount { get; private set; }
    public float LastDuration { get; private set; }
    public BoxCollider2D Blocker => blocker;
    public CinemachineCamera View => view;

    private void Awake()
    {
        if (blocker != null) blocker.enabled = false;
        if (view != null) view.gameObject.SetActive(false);
        SetCracks(0);
        for (int i = 0; i < pieces.Length; i++) if (pieces[i].body != null) pieces[i].body.gameObject.SetActive(false);
    }

    /// <summary>문이 열린 상태로 두고, Player가 홀로 들어오면 무너뜨린다.</summary>
    internal void Arm() => armed = !IsCollapsed;

    /// <summary>이미 무너진 모습으로 바로 바꾼다(승강기로 다시 들어올 때).</summary>
    internal void ShowCollapsed()
    {
        armed = false;
        for (int i = 0; i < pieces.Length; i++) Place(pieces[i], pieces[i].rest);
        SetCracks(cracks.Length);
        LandedCount = pieces.Length;
        IsCollapsed = true;
        Block();
    }

    private void Update()
    {
        if (viewOffAt >= 0f && Time.time >= viewOffAt)
        {
            viewOffAt = -1f;
            if (view != null) view.gameObject.SetActive(false);
        }
        if (!armed || routine != null) return;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        if (player == null || player.Health == null || player.Health.IsDead) return;
        if (UIManager.Instance != null && UIManager.Instance.BlocksGameplayInput) return;
        if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsTransitioning) return;
        // 입력이 막히면 Player는 중력도 멈춰 그 자리에 선다. 공중에 뜨지 않도록 바닥을 디딘 뒤에 시작한다.
        if (!player.IsGrounded || player.transform.position.x < transform.position.x + doorSize.x + watchDistance) return;
        armed = false;
        routine = StartCoroutine(Play(player));
    }

    private IEnumerator Play(PlayerController player)
    {
        Hold(player);
        AimView();
        Block();
        Vector3 lintel = transform.position + new Vector3(doorSize.x * 0.5f, doorSize.y, 0f);
        PlaySound(creakSound, lintel);

        float end = 0f;
        for (int i = 0; i < pieces.Length; i++) end = Mathf.Max(end, pieces[i].delay + FallTime(pieces[i]) + pieces[i].settle);
        float dustStop = LastFallTime();
        var landed = new bool[pieces.Length];
        float nextDust = 0f;
        int shownCracks = 0;
        bool lookedBack = false;
        float time = 0f;
        for (; time < end + aftermath; time += Time.deltaTime)
        {
            // 벽에 금이 차례로 가고, 조각이 다 떨어질 때까지 문 위에서 먼지와 자갈이 흘러내린다.
            while (shownCracks < cracks.Length && time >= crackInterval * (shownCracks + 1))
            {
                SetCracks(++shownCracks);
                PlaySound(crackSound, lintel);
                PropHazardKit.Burst(pebbles, 5, lintel);
            }
            if (time >= nextDust && time < dustStop)
            {
                nextDust = time + dustInterval;
                PropHazardKit.Burst(lintelDust, 2, lintel);
                PropHazardKit.Burst(pebbles, 1, lintel);
            }
            for (int i = 0; i < pieces.Length; i++)
            {
                if (time < pieces[i].delay) continue;
                Place(pieces[i], PoseAt(pieces[i], time));
                if (landed[i] || time < StrikeTime(pieces[i])) continue;
                landed[i] = true;
                LandedCount++;
                Strike(pieces[i]);
            }
            if (!lookedBack && time >= LookBackDelay && player != null && Mathf.Abs(player.Velocity.x) < 0.2f)
            {
                lookedBack = true;
                player.FacingUpdate(-1);
            }
            if (view != null)
            {
                var lens = view.Lens;
                lens.OrthographicSize = Mathf.Lerp(viewLens.x, viewLens.y, PropHazardKit.Smooth(time / end));
                view.Lens = lens;
            }
            if (time >= end) EndShake();
            yield return null;
        }
        LastDuration = time;
        routine = null;
        Finish();
    }

    private float LastFallTime()
    {
        float last = 0f;
        for (int i = 0; i < pieces.Length; i++) last = Mathf.Max(last, pieces[i].delay);
        return last;
    }

    // 조각이 닿는 순간의 소리·흔들림과 먼지·파편. 작은 조각은 먼지만 낸다.
    private void Strike(in Piece piece)
    {
        Vector3 at = transform.position + (Vector3)piece.strike;
        if (piece.impact == Impact.None) { PropHazardKit.Burst(impactDust, 1, at); return; }
        bool slam = piece.impact == Impact.Slam;
        PropHazardKit.Burst(impactDust, slam ? 18 : 7, at);
        PropHazardKit.Burst(impactDebris, slam ? 34 : 12, at);
        PropHazardKit.Burst(impactSparks, slam ? 18 : 6, at);
        if (slam && slamSmoke != null) slamSmoke.Play(true);
        if (slam) PlaySound(slamLayerSound, at);
        FeedbackPlayer.Instance?.Play(slam ? slamFeedback : dropFeedback, at);
    }

    private float StrikeTime(in Piece piece) => piece.delay + FallTime(piece) + (piece.slides ? piece.settle : 0f);

    private float FallTime(in Piece piece) => Mathf.Sqrt(2f * Mathf.Max(0f, piece.start.y - piece.contact.y) / gravity);

    private Vector3 PoseAt(in Piece piece, float time)
    {
        float t = time - piece.delay;
        if (t <= 0f) return piece.start;
        float fall = FallTime(piece);
        if (t < fall)
        {
            // 높이와 같은 비율로 옆으로 움직여 곧게 떨어진다. 벽 속에 있는 동안에는 옆으로 거의 움직이지 않는다.
            float u = t / fall;
            var pose = Vector3.Lerp(piece.start, piece.contact, u * u);
            pose.z = Mathf.Lerp(piece.start.z, piece.contact.z, u);
            return pose;
        }
        // 닿은 뒤에는 미끄러지거나 굴러 멈춘다. 튀는 조각은 크게 한 번, 작게 한 번 튄다.
        float s = Mathf.Clamp01((t - fall) / piece.settle);
        float rest = piece.slides ? s * s : 1f - (1f - s) * (1f - s);
        var settled = Vector3.Lerp(piece.contact, piece.rest, rest);
        float bounce = s < 0.66f ? Arc(s / 0.66f) : 0.22f * Arc((s - 0.66f) / 0.34f);
        settled.y += piece.hop * bounce;
        return settled;
    }

    private static float Arc(float u) => 4f * u * (1f - u);

    private static void Place(in Piece piece, Vector3 pose)
    {
        if (piece.body == null) return;
        piece.body.SetLocalPositionAndRotation(new Vector3(pose.x, pose.y, piece.body.localPosition.z), Quaternion.Euler(0f, 0f, pose.z));
        if (!piece.body.gameObject.activeSelf) piece.body.gameObject.SetActive(true);
    }

    private void SetCracks(int count)
    {
        for (int i = 0; i < cracks.Length; i++) if (cracks[i] != null) cracks[i].SetActive(i < count);
    }

    private void Block()
    {
        if (blocker == null || blocker.enabled) return;
        blocker.enabled = true;
        RaycastMotor2D.InvalidateAttackQuerySync();
    }

    // ===== 입력·화면 쥐기와 돌려주기 =====

    private void Hold(PlayerController player)
    {
        IsPlaying = true;
        heldUi = UIManager.Instance;
        if (heldUi != null)
        {
            heldUi.PushGameplayBlock();
            previousPause = heldUi.PauseInputBlocked;
            heldUi.PauseInputBlocked = true;
            heldUi.HUDVisible(false);
        }
        if (player.AbilityManager != null) player.AbilityManager.InterruptAllAbilities();
        var rules = DungeonRulesSO.Default;
        if (rules != null && rules.letterboxPrefab != null) letterbox = CinematicLetterbox.Acquire(rules.letterboxPrefab, this);
        if (FeedbackPlayer.Instance != null && rumbleShake > 0f)
            shake = FeedbackPlayer.Instance.BeginHeldShake(rumbleShake, transform.position + (Vector3)viewCenter);
    }

    private void AimView()
    {
        if (view == null) return;
        var roomCamera = RoomManager.Instance != null && RoomManager.Instance.CurrentRoom != null ? RoomManager.Instance.CurrentRoom.VirtualCamera : null;
        if (roomCamera != null) view.Lens = roomCamera.Lens;
        var lens = view.Lens;
        lens.OrthographicSize = viewLens.x;
        view.Lens = lens;
        view.transform.position = transform.position + new Vector3(viewCenter.x, viewCenter.y, roomCamera != null ? roomCamera.transform.position.z : -20f);
        view.Priority = viewPriority;
        viewOffAt = -1f;
        if (!blending) CinemachineCore.GetBlendOverride += BlendIntoView;
        blending = true;
        view.gameObject.SetActive(true);
        view.PreviousStateIsValid = false;
    }

    private CinemachineBlendDefinition BlendIntoView(ICinemachineCamera from, ICinemachineCamera to, CinemachineBlendDefinition blend, UnityEngine.Object owner)
        => ReferenceEquals(to, view) ? new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, viewBlend) : blend;

    private void Finish()
    {
        if (!IsCollapsed) ShowCollapsed();
        Release();
        // 방 카메라로는 Brain의 기본 블렌드로 돌아간다.
        if (view != null && view.gameObject.activeSelf)
        {
            view.Priority = -1;
            viewOffAt = Time.time + BlendOutSeconds;
        }
    }

    private void Release()
    {
        EndShake();
        if (blending) CinemachineCore.GetBlendOverride -= BlendIntoView;
        blending = false;
        letterbox?.Dispose();
        letterbox = null;
        if (heldUi != null)
        {
            heldUi.PopGameplayBlock();
            heldUi.PauseInputBlocked = previousPause;
            heldUi.HUDVisible(true);
        }
        heldUi = null;
        IsPlaying = false;
    }

    private void EndShake()
    {
        if (shake != null && FeedbackPlayer.Instance != null) FeedbackPlayer.Instance.EndHeldShake(shake);
        shake = null;
    }

    // 컷씬 도중 방이 꺼지면 코루틴이 그대로 멈추므로 여기서 조작을 돌려준다.
    private void OnDisable()
    {
        if (routine != null) StopCoroutine(routine);
        routine = null;
        if (IsPlaying) Release();
        viewOffAt = -1f;
        if (view != null) view.gameObject.SetActive(false);
    }

    private static void PlaySound(SoundOptions sound, Vector3 at)
    {
        if (sound != null && sound.clip != null && SoundManager.Instance != null) SoundManager.Instance.PlaySound(sound, at);
    }
}
