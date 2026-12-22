using UnityEngine;
using System;
using DG.Tweening;
using System.Collections;
using System.Collections.Generic;

public class EnemyTeleporter : MonoBehaviour
{
    [Header("Targets")]
    [SerializeField] private Renderer[] targetRenderers;
    [SerializeField] private GameObject[] targetObjects;

    [Header("Optional")]
    [SerializeField] private EnemyController controller;

    [Header("Teleport Visual")]
    [SerializeField] private Color teleportEmissionColor = Color.white;
    [SerializeField] private float fadeToTeleportColorDuration = 0.08f;
    [SerializeField] private float fadeToOriginalColorDuration = 0.08f;

    [Header("Style")]
    [Tooltip("비우면 기존 연출(빛나며 사라졌다가 목표에서 나타남). 넣으면 그 연출 모듈이 순간이동을 맡는다.")]
    [SerializeField] private EnemyTeleportStyleSO style;
    [Tooltip("연출 모듈이 쓰는 자리(고속 이동 Trail 등). 비우면 이 오브젝트 하나.")]
    [SerializeField] private Transform[] styleAnchors;

    private static readonly int EmissionColorID = Shader.PropertyToID("_EmissionColor");

    private Material[][] cachedMaterials;
    private Color[][] originalEmissionColors;

    private Sequence teleportSequence;
    // 연출 모듈(style)로 도는 순간이동. 끝나거나 취소되면 비운다.
    private EnemyTeleportContext styleContext;
    private Coroutine styleRoutine;
    private List<Renderer> styleRenderers;
    internal bool IsTeleporting => teleportSequence != null || styleContext != null;
    public EnemyTeleportStyleSO Style => style;
    /// <summary>연출 모듈로 도는 지금 순간이동(없으면 null). 검증·연출 확인용.</summary>
    public EnemyTeleportContext StyleContext => styleContext;
    private Tween emissionRestoreTween;

    private void Awake()
    {
        if (controller == null)
            controller = GetComponent<EnemyController>();

        if (targetRenderers == null || targetRenderers.Length == 0)
            targetRenderers = GetComponentsInChildren<Renderer>(true);

        // 연출 모듈은 MaterialPropertyBlock을 쓰므로 Material 사본을 만들지 않는다(기존 연출만 사본의 발광색을 바꾼다).
        if (style == null)
            CacheMaterials();
    }

    private void OnDisable()
    {
        StopStyle();
    }

    private void OnDestroy()
    {
        teleportSequence?.Kill();
        RestoreOriginalEmission();
    }

    private void CacheMaterials()
    {
        cachedMaterials = new Material[targetRenderers.Length][];
        originalEmissionColors = new Color[targetRenderers.Length][];

        for (int i = 0; i < targetRenderers.Length; i++)
        {
            Renderer renderer = targetRenderers[i];
            if (renderer == null)
                continue;

            Material[] mats = renderer.materials;
            cachedMaterials[i] = mats;
            originalEmissionColors[i] = new Color[mats.Length];

            for (int j = 0; j < mats.Length; j++)
            {
                Material mat = mats[j];

                if (mat != null && mat.HasProperty(EmissionColorID))
                    originalEmissionColors[i][j] = mat.GetColor(EmissionColorID);
                else
                    originalEmissionColors[i][j] = Color.black;
            }
        }
    }

    public void Cancel()
    {
        StopStyle();
        teleportSequence?.Kill();
        teleportSequence = null;

        emissionRestoreTween?.Kill();
        emissionRestoreTween = null;

        RestoreOriginalEmission();
    }

    /// <summary>
    /// startFx -> emission을 텔포 색으로 변경 -> disappearDelay -> 위치 이동 -> appearDelay -> endFx -> 원래 emission으로 복구
    /// </summary>
    public void TeleportSequence(
    Vector2 targetPos,
    FeedbackPlayer feedbackPlayer,
    FeedbackDataSO startFx,
    FeedbackDataSO endFx,
    float disappearDelay,
    float appearDelay,
    Action onDone = null)
    {
        if (style != null)
        {
            PlayStyle(targetPos, feedbackPlayer, startFx, endFx, disappearDelay, appearDelay, onDone);
            return;
        }

        // 기존 텔레포트 시퀀스가 실행 중이면 중단
        teleportSequence?.Kill();
        teleportSequence = null;

        // 혹시 남아있을 수 있는 emission 상태를 원래 색으로 복구
        RestoreOriginalEmission();

        // 텔레포트 시작 시 이동 관성을 제거
        if (controller != null)
            controller.Velocity = Vector2.zero;

        // DOTween 시퀀스 생성 (이 아래부터 순서대로 실행됨)
        teleportSequence = DOTween.Sequence().SetUpdate(UpdateType.Fixed);

        // -------------------------------------------------------
        // 1. 텔레포트 시작 피드백 실행 (사라지기 전 연출)
        // -------------------------------------------------------
        teleportSequence.AppendCallback(() =>
        {
            controller.CanTouchDamageActive(false);

            if (feedbackPlayer != null && startFx != null)
                feedbackPlayer.PlayExact(startFx, transform.position, Quaternion.identity);
        });

        // -------------------------------------------------------
        // 2. 적의 EmissionColor를 텔레포트 색으로 변화
        //    (예: 하얗게 번쩍이는 효과)
        // -------------------------------------------------------
        teleportSequence.Append(
            TweenAllEmissionTo(teleportEmissionColor, fadeToTeleportColorDuration)
        );

        // -------------------------------------------------------
        // 3. 실제로 사라짐
        // -------------------------------------------------------
        teleportSequence.AppendCallback(() =>
        {
            controller.Health.IsInvincible = true;
            SetRenderersVisible(false);
        });

        // -------------------------------------------------------
        // 4. 사라진 상태에서 대기
        //    (연출 타이밍을 맞추기 위한 시간)
        // -------------------------------------------------------
        if (disappearDelay > 0f)
            teleportSequence.AppendInterval(disappearDelay);


        // -------------------------------------------------------
        // 5. 다음 프레임에 목표 좌표 도달 Velocity 설정
        // -------------------------------------------------------
        teleportSequence.AppendCallback(() =>
        {
            Vector2 currentPos = controller.transform.position;
            Vector2 delta = targetPos - currentPos;

            controller.Velocity = delta / Time.fixedDeltaTime;
        });

        // -------------------------------------------------------
        // 6. FixedUpdate 시간 대기
        // -------------------------------------------------------
        teleportSequence.AppendInterval(Time.fixedDeltaTime);

        // -------------------------------------------------------
        // 7. 이동 종료 후 속도 제거
        // -------------------------------------------------------
        teleportSequence.AppendCallback(() =>
        {
            controller.Velocity = Vector2.zero;
        });

        // -------------------------------------------------------
        // 8. 등장 전 딜레이
        //    (새 위치에서 나타나기 전 잠깐의 텀)
        // -------------------------------------------------------
        if (appearDelay > 0f)
            teleportSequence.AppendInterval(appearDelay);


        // -------------------------------------------------------
        // 9. 다시 보이게
        // -------------------------------------------------------
        teleportSequence.AppendCallback(() =>
        {
            controller.Health.IsInvincible = false;
            SetRenderersVisible(true);
        });

        // -------------------------------------------------------
        // 10. 텔레포트 완료 피드백 실행 (등장 연출)
        // -------------------------------------------------------
        teleportSequence.AppendCallback(() =>
        {
            if (feedbackPlayer != null && endFx != null)
                feedbackPlayer.PlayExact(endFx, transform.position, Quaternion.identity);
        });

        // -------------------------------------------------------
        // 11. 텔레포트 시퀀스 종료 처리
        // -------------------------------------------------------
        teleportSequence.OnComplete(() =>
        {
            if (!controller.Brain.IsPaused)
            {
                controller.CanTouchDamageActive(true);
            }

            // 시퀀스 참조 정리
            teleportSequence = null;

            PlayRestoreEmission();

            // 외부에서 넘겨준 완료 콜백 실행
            onDone?.Invoke();
        });
    }
    private void PlayStyle(Vector2 targetPos, FeedbackPlayer feedbackPlayer, FeedbackDataSO startFx, FeedbackDataSO endFx,
        float disappearDelay, float appearDelay, Action onDone)
    {
        StopStyle();
        teleportSequence?.Kill();
        teleportSequence = null;
        if (!isActiveAndEnabled)
        {
            onDone?.Invoke();
            return;
        }

        var context = new EnemyTeleportContext(style, this, controller, targetPos, feedbackPlayer, startFx, endFx,
            disappearDelay, appearDelay, StyleRenderers(), StyleAnchors(), onDone);
        styleContext = context;
        styleRoutine = StartCoroutine(RunStyle(context));
    }

    // 연출 모듈의 IEnumerator를 직접 돌린다(중첩 코루틴이 아니라서 StopStyle 한 번에 모두 멈춘다).
    private IEnumerator RunStyle(EnemyTeleportContext context)
    {
        IEnumerator body = context.Style.Play(context);
        while (styleContext == context && body.MoveNext())
            yield return body.Current;
        if (styleContext != context)
            yield break;
        styleContext = null;
        styleRoutine = null;
        context.Complete();
    }

    private void StopStyle()
    {
        EnemyTeleportContext context = styleContext;
        if (context == null)
            return;
        styleContext = null;
        if (styleRoutine != null)
            StopCoroutine(styleRoutine);
        styleRoutine = null;
        context.Cancelled = true;
        context.Style.Cancel(context);
    }

    // 연출 대상: targetRenderers + targetObjects 아래 Renderer(기존 연출이 숨기던 것 전부).
    private IReadOnlyList<Renderer> StyleRenderers()
    {
        if (styleRenderers != null)
            return styleRenderers;
        var seen = new HashSet<Renderer>();
        styleRenderers = new List<Renderer>();
        for (int i = 0; i < targetRenderers.Length; i++)
            if (targetRenderers[i] != null && seen.Add(targetRenderers[i]))
                styleRenderers.Add(targetRenderers[i]);
        for (int i = 0; i < targetObjects.Length; i++)
        {
            if (targetObjects[i] == null)
                continue;
            foreach (Renderer renderer in targetObjects[i].GetComponentsInChildren<Renderer>(true))
                if (seen.Add(renderer))
                    styleRenderers.Add(renderer);
        }
        return styleRenderers;
    }

    private IReadOnlyList<Transform> StyleAnchors()
    {
        if (styleAnchors != null && styleAnchors.Length > 0)
            return styleAnchors;
        return new[] { transform };
    }

    private Tween TweenAllEmissionTo(Color targetColor, float duration)
    {
        Sequence seq = DOTween.Sequence();

        for (int i = 0; i < cachedMaterials.Length; i++)
        {
            Material[] mats = cachedMaterials[i];
            if (mats == null)
                continue;

            for (int j = 0; j < mats.Length; j++)
            {
                Material mat = mats[j];
                if (mat == null || !mat.HasProperty(EmissionColorID))
                    continue;

                seq.Join(DOTween.To(
                    () => mat.GetColor(EmissionColorID),
                    value => mat.SetColor(EmissionColorID, value),
                    targetColor,
                    duration
                ));
            }
        }

        return seq;
    }

    private void PlayRestoreEmission()
    {
        emissionRestoreTween?.Kill();
        emissionRestoreTween = TweenRestoreEmission(fadeToOriginalColorDuration);

        emissionRestoreTween.OnComplete(() =>
        {
            RestoreOriginalEmission();
            emissionRestoreTween = null;
        });
    }
    private Tween TweenRestoreEmission(float duration)
    {
        Sequence seq = DOTween.Sequence();

        for (int i = 0; i < cachedMaterials.Length; i++)
        {
            Material[] mats = cachedMaterials[i];
            if (mats == null)
                continue;

            for (int j = 0; j < mats.Length; j++)
            {
                Material mat = mats[j];
                if (mat == null || !mat.HasProperty(EmissionColorID))
                    continue;

                Color originalColor = originalEmissionColors[i][j];

                seq.Join(DOTween.To(
                    () => mat.GetColor(EmissionColorID),
                    value => mat.SetColor(EmissionColorID, value),
                    originalColor,
                    duration
                ));
            }
        }

        return seq;
    }

    private void RestoreOriginalEmission()
    {
        if (cachedMaterials == null || originalEmissionColors == null)
            return;

        for (int i = 0; i < cachedMaterials.Length; i++)
        {
            Material[] mats = cachedMaterials[i];
            if (mats == null)
                continue;

            for (int j = 0; j < mats.Length; j++)
            {
                Material mat = mats[j];
                if (mat == null || !mat.HasProperty(EmissionColorID))
                    continue;

                mat.SetColor(EmissionColorID, originalEmissionColors[i][j]);
            }
        }
    }

    private void SetRenderersVisible(bool visible)
    {
        for (int i = 0; i < targetRenderers.Length; i++)
        {
            if (targetRenderers[i] != null)
                targetRenderers[i].enabled = visible;
        }

        for (int j = 0; j < targetObjects.Length; j++)
        {
            if (targetObjects[j] != null)
                targetObjects[j].SetActive(visible);
        }
    }
}