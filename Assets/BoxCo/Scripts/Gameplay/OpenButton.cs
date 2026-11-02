using BoxCo.Core;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The green button beside the service window: ends the night with the svodka.
    ///
    /// GDD v2 calls the action «Открыться», and the sequencing around it is placeholder B1: pressing it
    /// puts the svodka on every screen, closing the svodka starts the morning, and the day opens itself
    /// after the morning beat. One press, host-arbitrated, so two players cannot end the same night twice.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OpenButton : MonoBehaviour, IInteractable
    {
        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            prompt = null;
            GameSession session = GameSession.Instance;
            if (session == null)
            {
                return false;
            }

            switch (session.Phase)
            {
                case ShiftPhase.Night:
                    prompt = "[ЛКМ] Открыться — сводка дня";
                    return true;

                case ShiftPhase.Summary:
                    prompt = "Сводка на экране";
                    return true;

                case ShiftPhase.Morning:
                    prompt = "Открываемся…";
                    return true;

                default:
                    return false;
            }
        }

        public void Interact(PlayerInteractor interactor)
        {
            GameSession session = GameSession.Instance;
            if (session != null && session.Phase == ShiftPhase.Night)
            {
                Sfx.PlayButton(transform.position);
                session.RequestPhaseChange(ShiftPhase.Night);
            }
        }
    }
}
