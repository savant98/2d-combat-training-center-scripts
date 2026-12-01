using UnityEngine;

// 보스 결투 카메라 설정(WaveDataSO.bossDuelCamera, 2026-12-01 — 파이오니어 DEMO 결투장 사용자 요청).
// 켜면 TrainingRoomHost가 그 방의 VCam에 BossDuelFraming을 붙이고, 셀 지형(WaveCellTerrain)이 최대 줌에 맞춰 카메라 범위·반복 배경을 미리 넓힌다.
// 2026-12-01 2차 사용자 요청 "최대 줌을 조금 줄여 어지러움을 막고, 기본값이 지금보다 멀리 보도록(이 방에서만)":
//   baseOrthographicSize로 이 방의 기본 줌을 넓히고(보스 등장 연출의 확대 비율은 그대로), 줌 범위를 기본 ~ 최대로 좁힌다.
[System.Serializable]
public class BossDuelCameraSettings
{
    [Tooltip("켜면 보스가 나와 있는 동안 카메라가 보스와 Player의 가운데를 잡고, 멀어지면 줌 아웃해 둘을 한 화면에 담습니다.")]
    public bool enabled;
    [Tooltip("이 방의 기본 줌(직교 크기, 칸). VCam 렌즈를 이 크기에 맞춰 같은 비율로 키워 보여 줍니다(보스가 없을 때도, 연출의 확대·축소 비율은 그대로). 0이면 VCam 렌즈 그대로입니다.")]
    [Min(0f)] public float baseOrthographicSize;
    [Tooltip("가장 크게 줌 아웃할 때의 직교 크기(화면 세로의 절반, 칸). 0이면 방 너비 + 양옆 1칸이 한 화면에 들어오는 값을 화면 비율로 계산합니다. " +
        "둘이 이 크기로도 다 들어오지 않으면 Player를 화면 안에 두고 보스 쪽 끝을 잘라 보여 줍니다.")]
    [Min(0f)] public float maxOrthographicSize;
    [Tooltip("보스·Player 둘레에 남길 여백(칸, x = 가로·y = 세로).")]
    public Vector2 margin = new(2.5f, 1.5f);
    [Tooltip("줌이 따라가는 시간(초). 작을수록 빠르다.")]
    [Min(.01f)] public float zoomSmoothTime = .35f;
    [Tooltip("카메라 위치가 따라가는 시간(초). 작을수록 빠르다.")]
    [Min(.01f)] public float focusSmoothTime = .14f;
    [Tooltip("보스 등장 연출이 끝나거나 보스가 사라질 때 원래 카메라와 섞는 시간(초).")]
    [Min(.01f)] public float blendTime = .5f;

    /// <summary>최대 줌(직교 크기). maxOrthographicSize가 0이면 방 너비 + 2칸이 화면 너비에 들어오는 값이다. 기본 줌보다 작지 않다.</summary>
    public float MaxOrthographicSizeFor(float roomWidth, float aspect)
        => Mathf.Max(baseOrthographicSize, maxOrthographicSize > 0f ? maxOrthographicSize : (Mathf.Max(0f, roomWidth) + 2f) / (2f * Mathf.Max(.1f, aspect)));
}
