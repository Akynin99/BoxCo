using BoxCo.UI;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The laptop on the player's desk in the staff room: where the depot's money is spent. Only at night, which is the one
    /// phase GDD v2.2 §01 allows buying and rebuilding in; the rest of the day it is a closed book,
    /// and the prompt says so rather than opening an empty page.
    ///
    /// This answers §99's "what does the base desk do from the start": it sells kits. The stamp
    /// tablet beside it is the other half of the desk.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopLedger : MonoBehaviour, IInteractable
    {
        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            GameSession session = GameSession.Instance;
            if (session == null)
            {
                prompt = "Ноутбук: закупки";
                return true;
            }

            if (session.Phase != ShiftPhase.Night)
            {
                prompt = "Закупки — только ночью";
                return true;
            }

            if (interactor.Carrier.IsCarrying || interactor.HandsBusy)
            {
                prompt = "Ноутбук — нужны свободные руки";
                return true;
            }

            prompt = "[ЛКМ] Закупки";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            GameSession session = GameSession.Instance;
            if (session == null || session.Phase != ShiftPhase.Night
                || interactor.Carrier.IsCarrying || interactor.HandsBusy)
            {
                return;
            }

            ShopScreen.Ensure(interactor.gameObject).Open();
        }
    }
}
