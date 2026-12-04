using DG.Tweening;
using UnityEngine;

/// <summary>
/// Lobby의 '훈련전 점검표' 매달린 장치 아래에 놓이는 상호작용 입구(UpgradeTrigger와 같은 구조).
/// Player가 범위 안에 들어오면 상호작용 키캡(WorldInteractionBindingHint)을 띄우고, 상호작용 시 점검표 메뉴를 연다.
/// LobbyInteractionLock으로 잠긴 동안(첫 입소 안내 등)에는 표시와 상호작용을 모두 막는다.
/// </summary>
[DisallowMultipleComponent]
public sealed class ChecklistTrigger : MonoBehaviour, IInteractable
{
    [Header("Checklist Menu")]
    [SerializeField] private PreTrainingChecklistMenu menu;

    [Header("UI")]
    [SerializeField] private CanvasGroup interactUI;

    private bool playerInside;
    private bool blocked;
    private bool promptVisible;

    private void Awake()
    {
        WorldInteractionBindingHint.Bind(interactUI);
        if (interactUI != null)
            interactUI.alpha = 0f;
    }

    private void OnDisable()
    {
        playerInside = false;
        promptVisible = false;
        if (interactUI != null)
        {
            interactUI.DOKill();
            interactUI.alpha = 0f;
        }
    }

    private void Update()
    {
        bool nowBlocked = LobbyInteractionLock.IsBlocked(this);
        bool menuOpen = menu != null && menu.IsActive;
        bool shouldShow = playerInside && !nowBlocked && !menuOpen;
        blocked = nowBlocked;

        if (shouldShow != promptVisible)
        {
            promptVisible = shouldShow;
            FadePrompt(promptVisible);
        }
    }

    private void OnTriggerEnter2D(Collider2D col)
    {
        if (!col.TryGetComponent<PlayerController>(out _))
            return;

        playerInside = true;
        blocked = LobbyInteractionLock.IsBlocked(this);
        bool menuOpen = menu != null && menu.IsActive;
        promptVisible = !blocked && !menuOpen;
        if (promptVisible)
            FadePrompt(true);
    }

    private void OnTriggerExit2D(Collider2D col)
    {
        if (!col.TryGetComponent<PlayerController>(out _))
            return;

        playerInside = false;
        promptVisible = false;
        FadePrompt(false);
    }

    public bool CanInteract(PlayerController player)
    {
        if (!playerInside)
            return false;

        if (menu != null && menu.IsActive)
            return false;

        if (LobbyInteractionLock.IsBlocked(this))
        {
            LobbyInteractionLock.NotifyRejected(this);
            return false;
        }

        return true;
    }

    public void Interact(PlayerController player)
    {
        promptVisible = false;
        FadePrompt(false);

        if (menu != null)
        {
            player?.ResetCombatState();
            menu.OpenMenu();
        }
    }

    public void CancelInteract(PlayerController player)
    {
    }

    private void FadePrompt(bool visible)
    {
        if (interactUI == null) return;
        interactUI.DOKill();
        interactUI.DOFade(visible ? 1f : 0f, 0.25f).SetUpdate(true);
    }
}
