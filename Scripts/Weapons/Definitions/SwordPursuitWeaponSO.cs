using System;
using System.Collections;
using UnityEngine;

[CreateAssetMenu(menuName = "Weapon/SwordPursuit")]
public sealed class SwordPursuitWeaponSO : ContextGearWeaponSO
{
    [Header("추적섬멸")]
    public bool charged;
    public override int ResolveCost => charged ? 3 : 0;
    [SerializeField] private SwordDashWeaponSO returnDash;
    public float ReturnDistance => returnDash.DashDistance;
    [Min(.1f)] public float targetRange = 12f;
    [Min(.1f)] public float stormRadius = 6f;
    [Min(0f)] public float stormDamage = 80f;
    public LayerMask damageMask;
    public Material arcMaterial;
    public FeedbackDataSO cutFeedback;
    public FeedbackDataSO explosionFeedback;
    public FeedbackDataSO slashFeedback;

    [Header("시안 음원 · 진입, 8연타, 발도와 폭발, 복귀, 도착")]
    public AudioClip approachSound;
    public AudioClip stormSound;
    public AudioClip finishHit;
    public AudioClip returnCut;
    public AudioClip arrivalDraw;

    public override string PresentationWeaponName => "Sword";
    public override bool ControlsSkillMovement => true;
    public override bool RecoverEndsAtIdle => true;

    public override bool FindTarget(PlayerController player, bool commit)
    {
        if (!player.TryGetComponent<SwordPursuit>(out var pursuit))
            pursuit = player.gameObject.AddComponent<SwordPursuit>();
        return pursuit.FindTarget(this, commit);
    }

    public override void HideTarget(PlayerController player)
    {
        if (player != null && player.TryGetComponent<SwordPursuit>(out var pursuit)) pursuit.HideMarker();
    }

    public override void Cancel(PlayerController player)
    {
        if (player != null && player.TryGetComponent<SwordPursuit>(out var pursuit)) pursuit.Cancel();
    }

    public override IEnumerator WeaponUseSequence(CharacterController2D controller, Action forceRecover = null)
    {
        var pursuit = controller.GetComponent<SwordPursuit>();
        if (pursuit != null && pursuit.Running) yield return pursuit.Execute();
        forceRecover?.Invoke();
    }
}
