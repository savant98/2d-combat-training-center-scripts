using System;
using UnityEngine;

// 일반전의 왼쪽·오른쪽은 증원 한 기, 보스전에서는 해당 경로의 상대다.
[CreateAssetMenu(menuName = "Training/Solo Lift Course")]
public sealed class SoloLiftCourseSO : ScriptableObject
{
    [Serializable]
    public sealed class Stage
    {
        public bool boss;
        public EnemyController[] enemies = Array.Empty<EnemyController>();
        public EnemyController left, right;
        [Min(.1f)] public float interval = 1.15f;
        public EnemyController Route(int direction) => direction < 0 ? left : right;
        public EnemyController[] Lineup(int direction)
        {
            var extra = Route(direction);
            if (boss) return new[] { extra };
            if (extra == null) return enemies;
            int slot = Mathf.Min(3, enemies.Length);
            var result = new EnemyController[enemies.Length + 1];
            Array.Copy(enemies, result, slot);
            result[slot] = extra;
            Array.Copy(enemies, slot, result, slot + 1, enemies.Length - slot);
            return result;
        }
    }

    [Min(1)] public int concurrentLimit = 5;
    [Min(2f)] public float selectionSeconds = 5f;
    public Stage[] stages = Array.Empty<Stage>();
    public EnemyController[] airborne = Array.Empty<EnemyController>();
    public bool IsFlying(EnemyController enemy) => Array.IndexOf(airborne, enemy) >= 0;
}
