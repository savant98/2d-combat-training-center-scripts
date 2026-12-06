using System;
using System.Collections.Generic;
using UnityEngine;

// 파이오니어 스크랩 파편 중 크레인 높이까지 솟는 파편(2026-12-06 13차).
// 사용자 요청: "스크랩이 부서지면서 튀는 파편 중 맵의 Crane 위치까지 튀는 파편이 2개는 있도록. 그중 하나는 Player를 향해 날아가게 해서,
//   Crane 위에 있더라도 안심하지 못하게. 3단 돌진 파편도 마찬가지."
// 첫 발은 쏘는 순간의 Player 자리(몸 중심)를 지나게 쏘고, 다음 발부터는 Player에게서 가까운 순서의 크레인 매달림 자리
// (Player가 매달린 크레인은 첫 발이 맡으므로 뺀다)를 지나게 쏜다. 크레인이 모자라면 Player 옆으로 비켜 크레인 높이를 지난다.
// 꼭대기 = 목표와 근처에서 가장 높은 크레인 중 높은 쪽 + apexMargin(천장 아래). 크레인이 없는 방은 바닥 + fallbackHeight를 크레인 높이로 본다.
// 쏘는 순간 초기 속도만 정한다(유도 없음). 지형 질의는 모터(RaycastEnvironment)만 쓰고, 파편 이동은 PioneerSlagShell(모터)이 맡는다.
[Serializable]
public class PioneerCraneVolleySettings
{
    [Tooltip("크레인 높이까지 솟는 파편 수입니다(첫 발 = Player 조준, 나머지 = 크레인 자리). 0이면 쏘지 않는다.")]
    [Min(0)] public int count = 2;
    [Tooltip("꼭대기 = 목표·근처 크레인 중 가장 높은 곳 + 이 값(칸)입니다.")]
    [Min(0f)] public float apexMargin = 1.6f;
    [Tooltip("방에 크레인이 없을 때 크레인 높이로 보는 바닥 위 높이(칸)입니다.")]
    [Min(1f)] public float fallbackHeight = 9f;
    [Tooltip("크레인 자리 목표가 모자랄 때 Player 옆으로 비켜 쏘는 거리(칸)입니다.")]
    [Min(0f)] public float fallbackSideOffset = 3.5f;
    [Tooltip("파편을 쏘는 자리에서 이 가로 거리(칸) 안의 크레인만 목표로 본다(다른 방 크레인 제외).")]
    [Min(1f)] public float searchRange = 40f;
    [Tooltip("Player가 이 거리(칸) 안의 크레인 매달림 자리에 있으면 그 크레인에 매달린 것으로 본다.")]
    [Min(0f)] public float ridingRadius = 1.6f;
}

public static class PioneerCraneVolley
{
    public struct Shot
    {
        public Vector2 origin;
        public Vector2 target;
        public Vector2 velocity;
        public float apexY;
        public float flightTime;
        public bool atPlayer;
        public bool atCrane;
        public PioneerSlagShell shell;   // 검증용: 쏜 파편(풀에 돌아가면 다른 발사에 다시 쓰일 수 있다)
    }

    private static readonly List<ZipCraneBase> cranes = new();

    /// <summary>크레인 높이 파편을 쏜다. 쏜 파편은 fired에, 계획(출발·목표·꼭대기)은 shots에 더한다. 쏜 개수를 돌려준다.</summary>
    public static int Fire(PioneerCraneVolleySettings settings, EnemyController owner, Vector2 origin, float floorY,
        PioneerSlagShell[] prefabs, int indexBase, float gravity, WeaponBaseSO.DamageInfo damage, float radius, FeedbackDataSO explosion,
        List<PioneerSlagShell> fired, List<Shot> shots)
    {
        if (settings == null || settings.count <= 0 || owner == null || owner.Motor == null || prefabs == null || prefabs.Length == 0
            || WorldEntityPool.Instance == null || gravity <= 0f)
            return 0;
        var motor = owner.Motor;
        var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
        Vector2 playerPoint = player != null ? (Vector2)player.transform.position : origin + Vector2.right * (owner.Facing >= 0 ? 6f : -6f);

        // 근처 크레인(매달림 자리의 몸 중심). Player가 매달린 크레인은 첫 발(Player 조준)이 맡는다.
        cranes.Clear();
        float highestCrane = float.NegativeInfinity;
        foreach (var crane in UnityEngine.Object.FindObjectsByType<ZipCraneBase>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (crane == null || !crane.isActiveAndEnabled) continue;
            Vector2 body = HangCenter(crane);
            if (Mathf.Abs(body.x - origin.x) > settings.searchRange || body.y < floorY + 1f) continue;
            highestCrane = Mathf.Max(highestCrane, body.y);
            bool ridden = crane.IsRiding || (player != null && Vector2.Distance(body, playerPoint) <= settings.ridingRadius);
            if (!ridden) cranes.Add(crane);
        }
        cranes.Sort((a, b) => (HangCenter(a) - playerPoint).sqrMagnitude.CompareTo((HangCenter(b) - playerPoint).sqrMagnitude));
        float craneHeight = float.IsNegativeInfinity(highestCrane) ? floorY + settings.fallbackHeight : highestCrane;

        // 목표: 첫 발 Player, 나머지 크레인 자리(모자라면 Player 좌우로 번갈아 비켜 크레인 높이).
        int count = settings.count;
        var targets = new Vector2[count];
        var atCrane = new bool[count];
        float top = craneHeight;
        int side = playerPoint.x >= origin.x ? 1 : -1;
        for (int i = 0; i < count; i++)
        {
            if (i == 0) targets[i] = playerPoint;
            else if (i - 1 < cranes.Count) { targets[i] = HangCenter(cranes[i - 1]); atCrane[i] = true; }
            else
            {
                float sign = ((i - cranes.Count) % 2 == 1 ? 1 : -1) * side;
                targets[i] = new Vector2(playerPoint.x + sign * settings.fallbackSideOffset * Mathf.Ceil((i - cranes.Count) * .5f), craneHeight);
            }
            top = Mathf.Max(top, targets[i].y);
        }

        float apexY = Mathf.Max(top + settings.apexMargin, origin.y + 1.5f);
        var ceiling = motor.RaycastEnvironment(origin, Vector2.up, apexY - origin.y + 2f);
        if (ceiling.collider != null) apexY = Mathf.Max(origin.y + 1f, Mathf.Min(apexY, ceiling.point.y - .8f));

        var terrain = LayerMask.GetMask("Platform");
        float dt = Time.fixedDeltaTime > 0f ? Time.fixedDeltaTime : .02f;
        int launched = 0;
        for (int i = 0; i < count; i++)
        {
            // 출발 자리는 조금씩 벌린다(같은 자리에서 겹쳐 날지 않게). 전역 난수를 쓰지 않는다.
            Vector2 from = origin + new Vector2((i % 2 == 0 ? -.35f : .35f) * (1 + i / 2), .2f * (i % 2));
            Vector2 to = targets[i];
            float rise = Mathf.Max(.05f, apexY - from.y);
            float vy = Mathf.Sqrt(2f * gravity * rise);
            float fall = Mathf.Sqrt(2f * Mathf.Max(.05f, apexY - to.y) / gravity);
            float time = vy / gravity + fall;
            // 고정 단계 적분(속도에 중력을 먼저 빼고 옮긴다)은 해석해보다 g·dt·t/2만큼 낮게 지나므로 처음 속도에 g·dt/2를 더해 맞춘다.
            var velocity = new Vector2((to.x - from.x) / time, vy + .5f * gravity * dt);
            var prefab = prefabs[(indexBase + i) % prefabs.Length];
            if (prefab == null) continue;
            var shell = WorldEntityPool.Instance.Spawn(prefab, from, Quaternion.identity);
            if (shell == null) continue;
            shell.Initialize(owner, damage, 0f, indexBase + i, terrain);
            shell.Launch(velocity, gravity, to, time, radius, explosion);
            fired?.Add(shell);
            shots?.Add(new Shot { origin = from, target = to, velocity = velocity, apexY = apexY, flightTime = time, atPlayer = i == 0 && player != null, atCrane = atCrane[i], shell = shell });
            launched++;
        }
        return launched;
    }

    // 크레인에 매달린 몸 중심(매달림 발밑 + 몸 반 높이)
    private static Vector2 HangCenter(ZipCraneBase crane) => crane.ZipFeet + Vector2.up * ZipCraneBase.BodyHalfHeight;
}
