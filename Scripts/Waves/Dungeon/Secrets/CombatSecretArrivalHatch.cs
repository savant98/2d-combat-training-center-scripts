using System.Collections;
using UnityEngine;

/// <summary>
/// Pioneer 보스방 천장의 도착 해치. 바닥 해치에서 이어진 파란 통로가 천장 지형을 지나 이 해치로 열린다.
/// Player가 떨어지는 동안 열려 있다가 착지하면 닫힌다. 승강기로 다시 들어왔을 때는 처음부터 닫혀 있다.
/// </summary>
public sealed class CombatSecretArrivalHatch : MonoBehaviour
{
    // 천장 외곽선까지 덮도록 통로 면을 천장보다 조금 아래에서 시작한다.
    private const float MouthOverlap = 0.12f;

    [SerializeField] private Transform leftLeaf;
    [SerializeField] private Transform rightLeaf;
    [SerializeField] private CombatSecretChute chute;
    [SerializeField, Min(0f)] private float leafTravel = 2.95f;
    [SerializeField, Min(0.1f)] private float closeDuration = 0.58f;
    [SerializeField, Min(0f), Tooltip("착지하고 이만큼 지난 뒤 문을 닫는다")] private float closeDelay = 0.45f;
    [SerializeField, Range(0f, 1f), Tooltip("닫힌 뒤 통로 불빛(1 = 낙하 중 밝기)")] private float idleGlow = 0.3f;

    private Vector3 leftHome, rightHome;
    private bool cached;

    public bool IsOpen { get; private set; }
    public bool IsClosing { get; private set; }
    public CombatSecretChute Chute => chute;
    internal CombatSecretPort Port { get; private set; }

    private void Cache()
    {
        if (cached) return;
        cached = true;
        if (leftLeaf != null) leftHome = leftLeaf.localPosition;
        if (rightLeaf != null) rightHome = rightLeaf.localPosition;
    }

    /// <summary>rockTopY: 이 해치 위 천장 지형의 윗면(월드). 통로를 그 높이까지 그려 둔다.</summary>
    internal void Configure(float rockTopY, bool open)
    {
        Cache();
        Port = CombatSecretPort.Above(transform.position.x, transform.position.y - MouthOverlap, rockTopY);
        if (chute != null)
        {
            chute.Draw(Port.Section(Port.mouthY, rockTopY + 1f, Port.patternY, false));
            chute.SetGlow(open ? 1f : idleGlow);
        }
        SetLeaves(open ? 1f : 0f);
        IsOpen = open;
    }

    /// <summary>착지 뒤 문을 닫고 통로 불빛을 대기 밝기로 낮춘다.</summary>
    internal void Seal(SoundOptions sound)
    {
        if (!IsOpen || IsClosing) return;
        if (!isActiveAndEnabled) { SetLeaves(0f); IsOpen = false; return; }
        StartCoroutine(Close(sound));
    }

    private IEnumerator Close(SoundOptions sound)
    {
        IsClosing = true;
        yield return new WaitForSeconds(closeDelay);
        if (sound != null && sound.clip != null && SoundManager.Instance != null)
            SoundManager.Instance.PlaySound(sound, transform.position);
        for (float t = 0f; t < closeDuration; t += Time.deltaTime)
        {
            float p = t / closeDuration;
            p = p * p * (3f - 2f * p);
            SetLeaves(1f - p);
            if (chute != null) chute.SetGlow(Mathf.Lerp(1f, idleGlow, p));
            yield return null;
        }
        SetLeaves(0f);
        if (chute != null) chute.SetGlow(idleGlow);
        IsOpen = false;
        IsClosing = false;
    }

    private void SetLeaves(float open)
    {
        if (leftLeaf != null) leftLeaf.localPosition = leftHome + Vector3.left * (leafTravel * open);
        if (rightLeaf != null) rightLeaf.localPosition = rightHome + Vector3.right * (leafTravel * open);
    }
}
