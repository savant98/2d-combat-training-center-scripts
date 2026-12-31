/// <summary>추격전 그림의 앞뒤 순서. 모두 Default 정렬 레이어라 Player(Player 레이어)는 늘 보스와 지형 앞에 보인다.</summary>
public static class DestroyerChaseSorting
{
    public const int Backdrop = -300, Sky = -299, Hollow = -290, Behind = -280;
    /// <summary>지형 속을 지나가는 몸. 지형에 가려 뚫린 자리로만 보인다.</summary>
    public const int BossBuried = -270;
    /// <summary>바닥에 묻어 놓는 장치(컨베이어 0~2)보다 뒤.</summary>
    public const int Terrain = -5;
    /// <summary>바닥에 놓인 레버와 신호선.</summary>
    public const int Switch = 4;
    /// <summary>움직이는 지형과 위험: 떨어지는 바위, 무너지는 바닥, 접히는 셔터.</summary>
    public const int Hazard = 10;
    public const int BossFront = 20;
    /// <summary>예고 띠·앞 파편(Particle 정렬 레이어). 레이저는 화면에 바로 그린다(DestroyerChaseBeamPass).</summary>
    public const int Front = 10;
    public const int ParticleLayer = -148243861;
}
