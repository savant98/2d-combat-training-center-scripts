using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public sealed partial class DungeonManager
{
    // 비밀방은 원래 방의 전투를 보존한 채 같은 지형에 열린다. 코스의 풀 대여와 복귀는 따로 거둔다.
    private DungeonRoomStage courseStage;
    private readonly WavePlayerReturn courseReturn = new();
    private Coroutine courseRoutine;
    private PlayerHealth courseHealth;
    private Action restoreCourse;
    private Vector2? courseCheckpoint;
    private Vector2Int checkpointSpan;
    private bool checkpointSaved;
    private int courseFacing;
    private bool courseHit;
    private PropRepairStation courseKit;
    private TextMeshPro courseLabel;

    private void EnterSecretCourse(DungeonSecretRoom secret, PlayerController player)
    {
        if (secret.Solved)
        {
            MoveSecretExitToArena(secret);
            return;
        }

        courseStage = new DungeonRoomStage(null, Origin, transform);
        courseStage.Enter(secret.Chamber, new DungeonRoomState(), false, secret.ToChamber, null);
        for (int i = 0; i < secret.Chamber.props.Length; i++)
        {
            var target = courseStage.PropObject(i);
            if (target == null) continue;
            var info = secret.Chamber.props[i];
            // 복귀 위치는 비콘 아래이고, 저장 판정은 그 비콘이 놓인 발판 전체에 적용한다.
            if (target.TryGetComponent(out DungeonSpawnAnchor beacon) && beacon.Kind == DungeonSpawnAnchor.Style.Transmit)
            {
                courseCheckpoint = info.spawnPosition - Vector2.up * 1.5f;
                checkpointSpan = CheckpointSpan(secret.Chamber.cells, courseCheckpoint.Value);
                PlaceCourseLabel(info.spawnPosition + Vector2.up * 2f, "중간 저장");
            }
            var station = target.GetComponentInChildren<PropRepairStation>(true);
            if (station == null) continue;
            if (secret.RepairTaken) target.GetComponent<DungeonProp>()?.SetVisualVisible(false);
            else
            {
                courseKit = station;
                PlaceCourseLabel(info.spawnPosition + Vector2.up * 1.8f, "수리 키트");
            }
        }

        if (!courseCheckpoint.HasValue) return;
        CaptureCourse(true);
        courseHealth = player.Health;
        courseHealth.OnDamageApplied += OnCourseDamage;
        courseHealth.OnPlayerDeath += CancelCourseReturn;
    }

    private static Vector2Int CheckpointSpan(WaveMapCell[] cells, Vector2 point)
    {
        int y = Mathf.RoundToInt(point.y);
        var support = new HashSet<int>();
        var blocked = new HashSet<int>();
        foreach (var cell in cells)
        {
            if (cell.position.y == y - 1) support.Add(cell.position.x);
            if (cell.position.y == y || cell.position.y == y + 1) blocked.Add(cell.position.x);
        }
        support.ExceptWith(blocked);
        int left = Mathf.FloorToInt(point.x), right = left + 1;
        while (support.Contains(left - 1)) left--;
        while (support.Contains(right)) right++;
        return new Vector2Int(left, right);
    }

    private void PlaceCourseLabel(Vector2 local, string caption)
    {
        if (secretProjection == null || secretProjection.DigitText == null) return;
        var digit = secretProjection.DigitText;
        courseLabel = new GameObject("SecretCourseLabel").AddComponent<TextMeshPro>();
        courseLabel.transform.SetParent(transform, false);
        courseLabel.transform.position = Origin() + (Vector3)local;
        courseLabel.font = digit.font;
        courseLabel.fontSize = 5f;
        courseLabel.alignment = TextAlignmentOptions.Center;
        courseLabel.sortingLayerID = digit.GetComponent<Renderer>().sortingLayerID;
        courseLabel.sortingOrder = 48;
        courseLabel.text = caption;
    }

    private void CaptureCourse(bool initial)
    {
        restoreCourse = null;
        foreach (var hazard in courseStage.Hazards)
        {
            switch (hazard)
            {
                case WaveRotatingSaw saw: restoreCourse += saw.CaptureCoursePhase(initial); break;
                case WavePistonTrap press: restoreCourse += press.CaptureCoursePhase(initial); break;
                case PropHazard steam: restoreCourse += steam.CaptureCoursePhase(initial); break;
                // 이미 떨어진 낙석은 그대로 두고 저장 뒤에 발동한 낙석만 다시 매단다.
                case PropRockfall rock when !rock.IsBroken: restoreCourse += rock.ResetToArmed; break;
            }
        }
    }

    private void OnCourseDamage(WeaponBaseSO.DamageInfo info, float damage)
    {
        // 실제 피격 이벤트만 받으므로 무적·반격·단말기 전투 피해로는 돌아가지 않는다.
        if (damage > 0f && WaveTrapDamage.IsApplying && !courseReturn.IsRunning && !secretAmbushActive
            && insideSecret != null && !insideSecret.Solved && !secretPassage)
            courseHit = true;
    }

    private bool TickSecretCourse(DungeonSecretRoom secret, PlayerController player)
    {
        if (courseReturn.IsRunning) return true;
        if (secret.Solved || courseStage == null) return false;
        if (courseHit)
        {
            courseHit = false;
            if (!player.Health.IsDeathPending)
            {
                var body = checkpointSaved ? courseCheckpoint.Value + Vector2.up * .755f : secret.ToChamber;
                var offset = BodyCenter(player) - (Vector2)player.transform.position;
                var destination = Origin() + (Vector3)(body - offset);
                destination.z = player.transform.position.z;
                courseRoutine = StartCoroutine(ReturnToCourse(player, destination));
            }
            return true;
        }

        var bodyRect = FacilityAccess.BodyRect(player);
        var feet = new Vector2(bodyRect.center.x, bodyRect.yMin);
        if (!checkpointSaved && courseCheckpoint.HasValue && player.IsGrounded)
        {
            var origin = Origin();
            if (Mathf.Abs(feet.y - origin.y - courseCheckpoint.Value.y) < .15f
                && bodyRect.xMax > origin.x + checkpointSpan.x && bodyRect.xMin < origin.x + checkpointSpan.y)
            {
                checkpointSaved = true;
                courseFacing = player.Facing;
                CaptureCourse(false);
                if (courseLabel != null)
                {
                    courseLabel.text = "저장 완료";
                    courseLabel.color = new Color(.32f, 1f, .78f);
                }
            }
        }

        // 설비실 키트는 일반 방의 수리 기회를 쓰지 않는다. 체력이 가득 차면 남겨 둔다.
        if (courseKit != null && player.Health.currentHP < player.Health.maxHP - .01f)
        {
            var kit = courseKit.GetComponentInParent<DungeonProp>();
            var delta = feet - (Vector2)kit.transform.position;
            if (Mathf.Abs(delta.x) <= 1.25f && Mathf.Abs(delta.y + 1f) <= .95f)
            {
                player.Health.Heal(new WeaponBaseSO.DamageInfo
                {
                    damage = Mathf.Max(1f, player.Health.maxHP * courseKit.HealFraction),
                    damageType = DamageType.Normal,
                });
                secret.RepairTaken = true;
                kit.SetVisualVisible(false);
                if (courseLabel != null) courseLabel.enabled = false;
                courseKit = null;
            }
        }
        return false;
    }

    private IEnumerator ReturnToCourse(PlayerController player, Vector3 destination)
    {
        yield return courseReturn.Run(player, destination, false, .15f, .15f, .3f);
        player.FacingUpdate(checkpointSaved ? courseFacing : 1);
        restoreCourse?.Invoke();
        courseRoutine = null;
    }

    private void CancelCourseReturn()
    {
        if (courseRoutine != null) StopCoroutine(courseRoutine);
        courseRoutine = null;
        if (courseReturn.IsRunning) courseReturn.Recover(.15f);
        courseHit = false;
    }

    private void LeaveSecretCourse()
    {
        if (courseHealth != null)
        {
            courseHealth.OnDamageApplied -= OnCourseDamage;
            courseHealth.OnPlayerDeath -= CancelCourseReturn;
        }
        courseHealth = null;
        CancelCourseReturn();
        restoreCourse = null;
        courseStage?.Leave(true);
        courseStage = null;
        courseCheckpoint = null;
        checkpointSaved = false;
        courseKit = null;
        if (courseLabel != null) Destroy(courseLabel.gameObject);
        courseLabel = null;
    }

    private void MoveSecretExitToArena(DungeonSecretRoom secret)
    {
        if (secretExitLeak != null)
            secretExitLeak.transform.position = Origin() + (Vector3)(secret.ArenaEntrance + new Vector2(.04f, 1.5f));
    }
}
