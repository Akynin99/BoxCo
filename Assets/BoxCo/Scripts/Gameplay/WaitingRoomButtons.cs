using BoxCo.Core;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The button that opens the invite panel.
    ///
    /// A thing on a wall rather than only a menu entry, because the lobby's whole job is to be a place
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

            prompt = "[ЛКМ] Начать смену";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            GameSession session = GameSession.Instance;
            if (session != null && session.Phase == ShiftPhase.Waiting)
            {
                Sfx.PlayButton(transform.position);
                session.RequestPhaseChange(ShiftPhase.Waiting);
            }
        }
    }

    /// <summary>
    /// The lobby's two buttons, side by side on the staff room's north wall: start on the left, invite on
    /// the right as you face them. `wallFace` is the wall's staff room face, at the pair's middle.
    /// </summary>
    public static class LobbyButtonsBuilder
    {
        public static void Build(Transform root, DepotGreyboxConfig config, Vector3 wallFace)
        {
            Build<InviteButton>(root, config, "InviteButton", wallFace + new Vector3(0.7f, 0f, 0f),
                config.inviteButtonColor);
            Build<StartShiftButton>(root, config, "StartShiftButton", wallFace + new Vector3(-0.7f, 0f, 0f),
                config.startButtonColor);
        }

        private static void Build<T>(
            Transform root, DepotGreyboxConfig config, string name, Vector3 wallFace, Color color)
            where T : Component
        {
            Vector3 size = config.waitingButtonSize;

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(root, false);
            box.transform.localPosition =
                new Vector3(wallFace.x, config.waitingButtonHeight, wallFace.z - size.z * 0.5f);
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = GreyboxMaterials.Shared(color);
            box.AddComponent<T>();
        }
    }
}
