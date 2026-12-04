using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>낡은 케이지의 정지·파손과 지하 승강기의 이동을 보여 주는 갱도.</summary>
public sealed class CombatSecretShaft : MonoBehaviour
{
    public const float DescentSeconds = 2f;
    public const float FallSeconds = 3f;

    [SerializeField] private CinemachineCamera rideCamera;
    [SerializeField] private Transform scenery;
    [SerializeField] private DestructibleProp stalledFloor;
    [SerializeField] private GameObject stallHint;
    [SerializeField] private SoundOptions motorLoop;
    [SerializeField] private SoundOptions railStop;

    private CombatSecretEventSO settings;
    private PlayerController player;
    private RaycastMotor2D motor;
    private UIManager ui;
    private FieldElevatorCar car;
    private DestructibleProp floorTarget;
    private SoundHandle loop;
    private Room trainingRoom;
    private Vector3 start;
    private float distance;
    private bool ownsInput, ownsPause, previousPause, stalled, released;

    public bool Stalled => stalled;

    internal void BeginWornDescent(CombatSecretEventSO asset, Room room, PlayerController rider)
    {
        settings = asset;
        trainingRoom = room;
        player = rider;
        StartCoroutine(WornDescent());
    }

    private IEnumerator WornDescent()
    {
        BlockInteraction();
        yield return Fade(1f, .24f);
        Board(settings.wornCar, trainingRoom.WaveManager.SpawnRoot.position);
        yield return Fade(0f, .26f);
        yield return Travel(-15f, DescentSeconds, false);
        StopMotor();
        car.SetBeacons(false);
        car.SetPanel(FieldElevatorCar.PanelMode.Hold, .18f);
        if (railStop != null) SoundManager.Instance?.PlaySound(railStop, player.transform.position);
        PlayLanding(player.transform.position);
        stalled = true;
        floorTarget = Instantiate(stalledFloor, car.transform.position, Quaternion.identity, car.transform);
        floorTarget.Prop.BeginStandalone();
        floorTarget.Broken += BreakFloor;
        if (stallHint != null)
        {
            stallHint.transform.position = car.transform.position + Vector3.up * 7.15f;
            stallHint.SetActive(true);
        }
        ReleaseInteraction();
    }

    private void BreakFloor(IDungeonBreakable part)
    {
        if (!stalled || !ReferenceEquals(floorTarget, part)) return;
        stalled = false;
        floorTarget.Broken -= BreakFloor;
        if (stallHint != null) stallHint.SetActive(false);
        StartCoroutine(Fall());
    }

    private IEnumerator Fall()
    {
        BlockInteraction();
        yield return null;
        player.AbilityManager?.InterruptAllAbilities();
        motor.ConfineAroundBody(.04f, .14f);
        if (car != null)
        {
            car.SetCableTop(null);
            car.SetBeacons(false);
            car.SetPanel(FieldElevatorCar.PanelMode.Idle);
        }
        yield return Travel(-42f, FallSeconds, true);
        yield return Fade(1f, .2f);

        var transition = RoomTransitionManager.Instance;
        if (transition == null || transition.IsTransitioning || player == null || player.Health.IsDead)
        {
            RecoverAtGate();
            yield break;
        }
        var effect = ScriptableObject.CreateInstance<CombatSecretTransitSO>();
        effect.Configure(settings, CombatSecretTransitSO.Destination.PioneerFight, true);
        var host = trainingRoom.GetComponent<TrainingRoomHost>();
        ReleaseRide();
        transition.RequestTransition(new RoomTransitionRequest
        {
            targetRoom = trainingRoom,
            teleportPoint = host.entryPoint,
            waveData = settings.pioneerArena,
            transitionEffect = effect,
        });
        Destroy(gameObject);
    }

    private void RecoverAtGate()
    {
        ReleaseRide();
        if (player != null && player.Health != null && !player.Health.IsDead && transform.parent != null)
            player.ResetPlayerPosition(transform.parent.position);
        UIManager.Instance?.StartScreenFade(0f, .2f);
        Destroy(gameObject);
    }

    internal IEnumerator RideService(CombatSecretEventSO asset, PlayerController rider, bool upward)
    {
        settings = asset;
        player = rider;
        if (player == null) yield break;
        Board(settings.returnCar, rider.transform.position);
        yield return Fade(0f, .2f);
        yield return Travel(upward ? 20f : -20f, 1.65f, false);
        StopMotor();
        yield return Fade(1f, .2f);
        ReleaseRide();
    }

    private void Board(FieldElevatorCar prefab, Vector3 reference)
    {
        // 갱도는 현재 방의 셀과 적이 닿지 않는 좌표에 두고 기존 모터의 운반 상자로 Player를 이동한다.
        transform.position = reference + new Vector3(0f, -180f, 0f);
        start = transform.position;
        car = Instantiate(prefab, start, Quaternion.identity, transform);
        car.SetDoors(false, true);
        car.SetBeacons(true);
        car.SetCableTop(start + Vector3.up * 18f);
        player.ResetPlayerPosition(start);
        motor = player.Motor;
        motor.ConfineAroundBody(.85f, .24f);
        rideCamera.transform.position = start + new Vector3(0f, 4.6f, -20f);
        rideCamera.PreviousStateIsValid = false;
        rideCamera.gameObject.SetActive(true);
        if (motorLoop != null && SoundManager.Instance != null)
            loop = SoundManager.Instance.PlayLoop(motorLoop, start, car.transform);
    }

    private IEnumerator Travel(float verticalDistance, float seconds, bool fall)
    {
        float from = distance;
        if (!fall) car.SetPanel(verticalDistance > 0f ? FieldElevatorCar.PanelMode.Up : FieldElevatorCar.PanelMode.Down);
        float elapsed = 0f;
        while (elapsed < seconds)
        {
            elapsed = Mathf.Min(seconds, elapsed + Time.deltaTime);
            float time = elapsed / seconds;
            float travel = fall ? time * (.2f + .8f * time) : Mathf.SmoothStep(0f, 1f, time);
            Advance(from + verticalDistance * travel, fall, time);
            yield return null;
        }
    }

    private void Advance(float next, bool fall, float progress)
    {
        float delta = next - distance;
        distance = next;
        motor.ShiftConfinement(Vector2.up * delta);
        rideCamera.transform.position = start + new Vector3(0f, 4.6f + next - (fall ? 2.4f * progress : 0f), -20f);
        var carPosition = start + Vector3.up * next;
        if (fall)
        {
            // 짐칸이 뒤집혀 Player의 시야 아래로 먼저 떨어진다.
            carPosition += new Vector3(progress * 2.6f, -progress * progress * 15f);
            car.transform.rotation = Quaternion.Euler(0f, 0f, 63f * progress);
        }
        car.transform.position = carPosition;
        car.AddTravel(delta);
        if (!fall) car.SetCableTop(carPosition + Vector3.up * 18f);
        if (scenery != null) scenery.localPosition = Vector3.up * (Mathf.Floor(next / 8f) * 8f);
    }

    private void BlockInteraction()
    {
        ui = UIManager.Instance;
        if (ui == null) return;
        previousPause = ui.PauseInputBlocked;
        ui.PauseInputBlocked = true;
        ownsPause = true;
        ui.PushGameplayBlock();
        ownsInput = true;
        ui.HUDVisible(false);
    }

    private void ReleaseInteraction()
    {
        if (ui != null)
        {
            if (ownsPause) ui.PauseInputBlocked = previousPause;
            if (ownsInput)
            {
                ui.PopGameplayBlock();
                ui.HUDVisible(true);
            }
        }
        ownsPause = ownsInput = false;
        ui = null;
    }

    private void StopMotor()
    {
        if (loop != null && loop.IsValid) loop.Stop();
        loop = default;
    }

    private void PlayLanding(Vector3 at)
    {
        car?.PlayLandingDust();
        if (settings.landingFeedback != null && FeedbackPlayer.Instance != null)
            FeedbackPlayer.Instance.Play(settings.landingFeedback, at);
    }

    private void ReleaseRide()
    {
        if (released) return;
        released = true;
        if (floorTarget != null) floorTarget.Broken -= BreakFloor;
        if (motor != null) motor.ClearConfinement();
        if (rideCamera != null) rideCamera.enabled = false;
        ReleaseInteraction();
        StopMotor();
    }

    private void OnDisable() => ReleaseRide();

    internal static IEnumerator Fade(float alpha, float seconds)
    {
        UIManager.Instance?.StartScreenFade(alpha, seconds);
        yield return new WaitForSecondsRealtime(seconds);
    }
}
