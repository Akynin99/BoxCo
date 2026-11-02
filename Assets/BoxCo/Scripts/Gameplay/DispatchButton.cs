using BoxCo.Core;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The red button inside the gates: sends the loaded vehicle away. The vehicle leaves by itself when its
    /// pallet is out and nothing is waiting to ship; this is for when something was.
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
                    // Once the pallet is out the vehicle leaves by itself unless something is waiting to be
                    // shipped; the button is for the crew who have loaded it and are done.
                    if (session.PalletOnBed)
                    {
                        prompt = "Сначала выгрузить паллет";
                    }
                    else
                    {
                        int waiting = session.OutboundWaiting;
                        prompt = waiting > 0
                            ? $"[ЛКМ] Отправить машину  ·  ещё не погружено: {waiting}"
                            : "[ЛКМ] Отправить машину";
                    }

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
                session.RequestPhaseChange(ShiftPhase.Evening);
            }
        }
    }
}
