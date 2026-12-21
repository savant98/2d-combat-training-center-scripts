using UnityEngine;

/// <summary>목표 슬롯에 세우는 수행판. 상호작용 키·범위는 레버와 같은 원본을 쓴다.</summary>
public sealed class MissionBeacon : MonoBehaviour, IFacilityInteractTarget
{
    private MissionChecklistView board;
    private RecoveryPadView pad;
    private DungeonManager owner;
    private FacilityInteractPoint point;
    private float born;
    private bool spent;

    internal static MissionBeacon Create(DungeonManager manager, LeverObjectiveSO rules, Vector3 feet, bool gate, bool returning = false)
    {
        var view = new GameObject(gate ? "SupervisorPortal" : "MissionBoard").AddComponent<MissionBeacon>();
        view.transform.SetParent(manager.transform, false);
        view.transform.position = feet;
        view.owner = manager;
        view.born = Time.time;
        var source = rules.leverPrefab.GetComponentInChildren<FacilityInteractPoint>(true);
        view.point = Instantiate(source, view.transform);
        view.point.transform.localPosition = Vector3.up * .75f;
        if (gate) view.pad = RecoveryPadView.Create(view.transform, Vector3.zero, !returning, true);
        else view.board = view.gameObject.AddComponent<MissionChecklistView>();
        return view;
    }

    public bool ShowFacilityHint(PlayerController player, FacilityInteractPoint at) =>
        !spent && owner != null && player.IsGrounded && FacilityAccess.CanUse(player)
        && Time.time - born > .55f && owner.MissionReady(this);

    public void FacilityInteract(PlayerController player, FacilityInteractPoint at)
    {
        if (at == point && point.InRange(player) && ShowFacilityHint(player, at)) owner.ActivateMission(this, player);
    }

    internal void Close(bool complete = false)
    {
        spent = true;
        point.gameObject.SetActive(false);
        if (board != null) board.Mark(complete);
    }

    internal void Charge()
    {
        if (pad != null) pad.Charge();
    }

    private void Update()
    {
        if (pad != null) pad.Focus(point.Highlighted);
    }

    // 이미 확보한 드롭의 획득 연출. 방 교체·사망으로 애니메이션이 끊겨도 정산은 유실되지 않는다.
    internal static System.Collections.IEnumerator MedalBurst(Vector3 from, Transform target)
    {
        Transform[] coins = new Transform[5];
        for (int i = 0; i < coins.Length; i++)
        {
            var coin = coins[i] = RecoveryPadView.Layer(null, "TrainingMedal",
                ExpeditionArtSO.Shared.medal, 0, 0, 46, Color.white).transform;
            coin.position = from;
            coin.localScale = Vector3.one * (.65f / ExpeditionArtSO.Shared.medal.bounds.size.y);
            Destroy(coin.gameObject, 1.25f);
        }
        for (float t = 0; t < 1.15f && target != null; t += Time.deltaTime)
        {
            for (int i = 0; i < coins.Length; i++)
            {
                float p = Mathf.Clamp01((t - i * .06f) / .86f);
                var coin = coins[i];
                if (coin == null) continue;
                coin.position = Vector3.Lerp(from, target.position + Vector3.up * .7f, p * p)
                    + new Vector3((i - 2) * .64f, 1.4f + (i % 2) * .6f) * Mathf.Sin(p * Mathf.PI);
                coin.localRotation = Quaternion.Euler(0, 0, p * 360);
                if (p >= 1) Destroy(coin.gameObject);
            }
            yield return null;
        }
    }
}
