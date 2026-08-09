using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The button on the bay wall that sends the truck away, and afterwards starts the next day.
    ///
    /// One control with two verbs rather than two controls: what it does is decided by the phase, and the
    /// phase is decided by the host, so there is nothing here for two players to press into a contradiction.
    /// It also keeps the report where the day ends - on the wall next to the truck, not in a menu.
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
                    prompt = "The truck is pulling in";
                    return true;

                case ShiftPhase.Unloading:
                    prompt = "The truck is still loaded";
                    return true;

                case ShiftPhase.TruckLeaving:
                    prompt = "The truck is pulling away";
                    return true;

                case ShiftPhase.Loading:
                    prompt = $"[LMB] Send the truck to {session.RouteLabel()}";
                    return true;

                case ShiftPhase.Report:
                    prompt = $"[LMB] Start shift {session.ShiftNumber + 1}";
                    return true;

                default:
                    return false;
            }
        }

        public void Interact(PlayerInteractor interactor)
        {
            GameSession session = GameSession.Instance;
            if (session == null)
            {
                return;
            }

            switch (session.Phase)
            {
                case ShiftPhase.Loading:
                    session.ServerRequestDispatch();
                    break;

                case ShiftPhase.Report:
                    session.ServerRequestNextShift();
                    break;
            }
        }
    }
}
