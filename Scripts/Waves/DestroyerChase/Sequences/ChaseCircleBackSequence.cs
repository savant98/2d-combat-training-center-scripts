/// <summary>
/// Player가 보스보다 뒤로 떨어졌을 때: 옆 바위로 파고들었다가 Player 뒤에서 다시 나온다.
/// 단계: 0 길을 정함, 1 파고듦, 2 바위 속, 3 뒤에서 다시 나옴.
/// </summary>
public sealed class ChaseCircleBackSequence : DestroyerChaseSequence
{
    private const double HiddenSpeed = 22, RejoinGap = 15.5;

    public ChaseCircleBackSequence(DestroyerChaseSimulation simulation) : base(simulation) { }

    /// <summary>특수 구간이 아니라 추격의 일부라, 막혀 있는 시간을 그대로 센다.</summary>
    public override bool CountsStall => true;
    public override void Start() { }

    public override void Step()
    {
        switch (Stage)
        {
            case 0:
                ScriptDive(1, 9);
                Stage = 1;
                boss.openTarget = 0;
                return;
            case 1:
                sim.Follow(16, boss.pathPosition > 9);
                if (boss.PathDone) Enter(2);
                return;
            case 2:
                boss.Burrow(HiddenSpeed);
                if (Elapsed > boss.TotalLength / HiddenSpeed) EmergeBehind(RejoinGap, 3);
                return;
            default:
                StepRejoin();
                return;
        }
    }
}
