using BoxCo.Core;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The red button on the bay wall: sends the loaded vehicle away.
    ///
    /// One verb now - the day no longer restarts here, it flows through the night and the svodka. The
    /// phase decides whether the press means anything, and the phase is decided by the host, so there is
    /// nothing for two players to press into a contradiction.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DispatchButton : MonoBehaviour, IInteractable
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
                case ShiftPhase.TruckArriving:
                    prompt = "Машина подъезжает";
                    return true;

                case ShiftPhase.Evening:
                    prompt = session.PalletOnBed
                        ? "Сначала выгрузить паллет"
                        : "[ЛКМ] Отправить машину";
                    return true;

                case ShiftPhase.TruckLeaving:
                    prompt = "Машина уезжает";
                    return true;

                default:
                    return false;
            }
        }

        public void Interact(PlayerInteractor interactor)
        {
            GameSession session = GameSession.Instance;
            if (session != null && session.Phase == ShiftPhase.Evening && !session.PalletOnBed)
            {
                // Only when the press does something. A click on a button that refuses is the interface
                // telling the player it worked, which is worse than saying nothing.
                Sfx.PlayButton(transform.position);
                session.ServerRequestDispatch();
            }
        }
    }
}
