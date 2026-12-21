using System.Collections;
using UnityEngine;

/// <summary>수료 포탈과 동시에 열리는 다음 과정 탑승구. 두 선택 중 하나만 확정한다.</summary>
public sealed class TrainingAscent : MonoBehaviour, IFacilityInteractTarget
{
    private TrainingRoomHost host;
    private TrainingCatalogSO.Entry course, next;
    private FieldElevatorCar car;
    private FacilityInteractPoint point;
    private bool skipped, committed, blocked;
    private PlayerController passenger;

    internal static bool CanCreate(TrainingCatalogSO catalog) =>
        catalog != null && catalog.ascentCar != null && catalog.boardingPoint != null;

    internal void Setup(TrainingRoomHost target, TrainingCatalogSO.Entry entry, bool express)
    {
        host = target;
        course = entry;
        skipped = express;
        committed = false;
        var catalog = TrainingCatalogSO.Load();
        next = catalog.NextCourse(course.TrainingId);
        car = Instantiate(catalog.ascentCar, transform);
        car.transform.position = transform.position + new Vector3(6, -1, 0);
        car.SetPanel(FieldElevatorCar.PanelMode.Up);
        car.SetCableTop(car.transform.position + Vector3.up * 18);
        car.SetDoors(true, true);
        car.SetBeacons(true);
        RecoveryPadView.MarkAscent(car, next.Title);
        point = Instantiate(catalog.boardingPoint, car.transform);
        point.transform.localPosition = Vector3.up * .75f;
        enabled = true;
    }

    private bool Available => !committed && !RoomTransitionManager.Instance.IsTransitioning && host != null;

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint at) =>
        at == point && Available && player.IsGrounded && !player.Motor.IsConfined;

    public void FacilityInteract(PlayerController player, FacilityInteractPoint at)
    {
        if (ShowFacilityHint(player, at) && point.InRange(player)) StartCoroutine(Depart(player, true));
    }

    internal void RequestReturn(PlayerController player)
    {
        if (Available) StartCoroutine(Depart(player, false));
        player.AbilityManager?.InteractAbility?.Interrupt();
    }

    private IEnumerator Depart(PlayerController player, bool ascend)
    {
        committed = true;
        var ui = UIManager.Instance;
        ui.PushGameplayBlock();
        blocked = true;
        if (!skipped && TrainingRunTracker.Instance != null)
        {
            var result = TrainingRunTracker.Instance.LastRunResult;
            if (result.cleared && result.trainingId == course.TrainingId)
            {
                if (!ascend && course.TrainingId == "CombatBasic")
                {
                    DataManager.Instance.AwardCombatPass();
                    result.earnedCombatPass = true;
                }
                ui.ShowCompleteScoreBoard(true, result);
                yield return new WaitUntil(() => !ui.IsCompleteBoardOpen);
            }
        }

        if (!ascend)
        {
            Release();
            GetComponent<RoomTrigger>().EnterRoom();
            yield break;
        }

        passenger = player;
        var motor = player.Motor;
        motor.ConfineAroundBody(.05f, .05f);
        Vector2 start = motor.Confinement.center;
        Vector2 dock = (Vector2)car.transform.position + Vector2.up * .755f;
        var tick = new WaitForFixedUpdate();
        for (float time = 0; time < .36f; time += Time.fixedDeltaTime)
        {
            yield return tick;
            motor.ShiftConfinement(Vector2.Lerp(start, dock, Mathf.SmoothStep(0, 1, time / .32f)) - motor.Confinement.center);
        }
        car.SetDoors(false);
        yield return new WaitForSeconds(.45f);
        ui.StartScreenFade(1, .65f);
        for (float t = 0; t < .72f; t += Time.fixedDeltaTime)
        {
            yield return tick;
            float rise = 10 * t * Time.fixedDeltaTime;
            motor.ShiftConfinement(Vector2.up * rise);
            car.transform.position += Vector3.up * rise;
            car.AddTravel(rise);
        }
        Release();
        var transition = RoomTransitionManager.Instance;
        transition.StartCoroutine(RevealDestination(transition));
        transition.RequestTransition(new RoomTransitionRequest
        {
            targetRoom = host.GetComponent<Room>(), waveData = next.waveData, teleportPoint = host.entryPoint
        });
    }

    private static IEnumerator RevealDestination(RoomTransitionManager transition)
    {
        yield return null;
        while (transition.IsTransitioning) yield return null;
        UIManager.Instance.StartScreenFade(0, .28f);
    }

    private void Release()
    {
        if (blocked && UIManager.Instance != null) UIManager.Instance.PopGameplayBlock();
        blocked = false;
        if (passenger != null) passenger.Motor.ClearConfinement();
        passenger = null;
    }

    private void OnDisable()
    {
        Release();
        if (car != null) Destroy(car.gameObject);
        enabled = false;
    }
}
