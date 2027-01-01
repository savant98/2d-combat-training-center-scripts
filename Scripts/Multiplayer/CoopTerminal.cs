using UnityEngine;
using TMPro;

public sealed class CoopTerminal : MonoBehaviour, IInteractable
{
    public TextMeshPro prompt;
    void Update()
    {
        var gm = GameManager.Instance;
        prompt.enabled = gm != null && gm.Player != null && gm.Player.isActiveAndEnabled
            && (gm.Player.transform.position - transform.position).sqrMagnitude < 6.25f;
    }
    public bool CanInteract(PlayerController player) => !player.IsRemote && !LobbyInteractionLock.IsBlocked(this);
    public void Interact(PlayerController player)
    {
        if (CanInteract(player)) CoopSession.Instance.Open();
    }
    public void CancelInteract(PlayerController player) { }
}
