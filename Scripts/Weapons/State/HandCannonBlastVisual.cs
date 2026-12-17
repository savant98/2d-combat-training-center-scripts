using UnityEngine;

// 폭발·잔연과 불티 85개의 시간축을 하나로 묶는다. 위치와 속도는 공유 메시, 시간만 발사별로 둔다.
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshRenderer), typeof(MeshFilter))]
public sealed class HandCannonBlastVisual : MonoBehaviour
{
    public const float Duration = 1.55f;
    private static readonly int Playback = Shader.PropertyToID("_Playback");

    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock properties;
    private double started;
    private float floor;

    // 바닥 위치는 발사 시점의 플레이어 기준이다. 공중과 아래로 겨눈 발사는 발밑에서 자르지 않는다.
    public void Play(Vector2 apex, Quaternion rotation, float floorY)
    {
        transform.SetPositionAndRotation(apex, rotation);
        transform.localScale = transform.right.x < 0f ? new Vector3(1f, -1f, 1f) : Vector3.one;
        if (meshRenderer == null)
        {
            meshRenderer = GetComponent<MeshRenderer>();
            properties = new MaterialPropertyBlock();
        }

        started = Time.timeAsDouble;
        floor = floorY - apex.y;
        SetTime(0f);
        gameObject.SetActive(true);
    }

    // BakeUnity.cjs의 프레임 간격. 빠른 폭발은 120Hz, 느려지는 연기는 80·48·30Hz로 보간한다.
    public static float FrameAt(float t)
    {
        if (t < .2f) return t * 120f;
        if (t < .65f) return 24f + (t - .2f) * 80f;
        if (t < 16f / 15f) return 60f + (t - .65f) * 48f;
        return 80f + (t - 16f / 15f) * 30f;
    }

    private void SetTime(float elapsed)
    {
        properties.SetVector(Playback, new Vector4(elapsed, FrameAt(elapsed), floor, 0f));
        meshRenderer.SetPropertyBlock(properties);
    }

    private void LateUpdate()
    {
        float elapsed = (float)(Time.timeAsDouble - started);
        if (elapsed >= Duration || meshRenderer == null)
        {
            gameObject.SetActive(false);
            return;
        }
        SetTime(elapsed);
    }
}
