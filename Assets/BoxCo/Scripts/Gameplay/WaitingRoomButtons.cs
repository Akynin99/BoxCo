using BoxCo.Core;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The button that opens the invite panel.
    ///
    /// A thing on a wall rather than only a menu entry, because the waiting room's whole job is to be a place
    /// where you can see what there is to do. The same panel is reachable from the pause menu for anyone who
    /// would rather not walk to it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class InviteButton : MonoBehaviour, IInteractable
    {
        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            prompt = "[ЛКМ] Пригласить друзей";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            Sfx.PlayButton(transform.position);
            BoxCo.UI.PauseMenu.Local?.OpenInvite();
        }
    }

    /// <summary>
    /// The button that ends the waiting and starts the first shift.
    ///
    /// Anyone may press it. There are no roles in this game, and a lobby that waits for one particular person
    /// to notice a button is a worse problem than somebody starting a minute early.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StartShiftButton : MonoBehaviour, IInteractable
    {
        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            prompt = null;
            GameSession session = GameSession.Instance;
            if (session == null || session.Phase != ShiftPhase.Waiting)
            {
                return false;
            }

            prompt = "[ЛКМ] Прибыть на место";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            GameSession session = GameSession.Instance;
            if (session != null && session.Phase == ShiftPhase.Waiting)
            {
                Sfx.PlayButton(transform.position);
                session.ServerRequestStartShift();
            }
        }
    }
}
