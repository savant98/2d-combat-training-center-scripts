using UnityEngine;

/// <summary>
/// 보스 결투 카메라(BossDuelFraming)가 화면에 담을 보스 몸의 범위(월드). 보스 루트나 자식 컴포넌트가 구현한다.
/// 구현이 없으면 보스의 켜진 Collider2D 범위를 쓴다(드릴처럼 Collider 밖으로 나온 부분은 빠질 수 있다).
/// </summary>
public interface IBossCameraSubject
{
    bool TryGetCameraBounds(out Bounds bounds);
}
