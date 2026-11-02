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

    /// <summary>The waiting-room control for starting, dispatching and closing the night.</summary>
    [DisallowMultipleComponent]
    public sealed class StartShiftButton : MonoBehaviour, IInteractable
    {
        public static StartShiftButton Instance { get; private set; }
        private Renderer _label;
        private string _shown;
        private void OnEnable() => Instance = this;
        private void OnDisable() { if (Instance == this) Instance = null; }

        public static string LabelFor(ShiftPhase phase) => phase switch
        {
            ShiftPhase.Waiting => "Начать смену",
            ShiftPhase.Evening => "Отправить машину",
            ShiftPhase.Night => "Открыться",
            ShiftPhase.Summary => "Сводка на экране",
            ShiftPhase.TruckArriving => "Машина подъезжает",
            ShiftPhase.TruckLeaving => "Машина уезжает",
            ShiftPhase.Morning => "Подготовка к открытию",
            ShiftPhase.Idle => "Подключение",
            _ => "Идёт обслуживание"
        };

        private void Update()
        {
            GameSession session = GameSession.Instance;
            string text = LabelFor(session != null ? session.Phase : ShiftPhase.Idle);
            if (_shown == text) return;
            _shown = text;
            if (_label == null)
            {
                var theme = GameContext.Instance.Registry.Theme;
                Visual.PartKit.Box(transform, "LabelBacking", new Vector3(0f, 0f, -0.53f),
                    new Vector3(0.96f, 0.36f, 0.04f), Visual.MaterialKit.Matte(theme.label));
                GameObject label = Visual.PartKit.Place(transform, "PhaseLabel", new Vector3(0f, 0f, -0.56f),
                    Visual.MeshKit.Decal(), Visual.ParcelPrintKit.Name(text, Color.black));
                label.transform.localScale = new Vector3(0.9f, 0.29f, 1f);
                _label = label.GetComponent<Renderer>();
            }
            _label.sharedMaterial = Visual.ParcelPrintKit.Name(text, Color.black);
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            GameSession session = GameSession.Instance;
            if (session == null) { prompt = null; return false; }
            prompt = (CanPress(session) ? "[ЛКМ] " : "") + LabelFor(session.Phase);
            if (session.Phase == ShiftPhase.Evening)
            {
                if (session.PalletInVehicle) prompt = "Сначала выгрузить паллет из кузова";
                else if (session.OutboundWaiting > 0) prompt += $" · ещё не погружено: {session.OutboundWaiting}";
            }
            return true;
        }

        private static bool CanPress(GameSession session) =>
            session.Phase == ShiftPhase.Waiting || session.Phase == ShiftPhase.Night
            || (session.Phase == ShiftPhase.Evening && !session.PalletInVehicle);

        public void Interact(PlayerInteractor interactor)
        {
            GameSession session = GameSession.Instance;
            if (session == null) return;
            ShiftPhase expected = session.Phase;
            if (CanPress(session))
            {
                Sfx.PlayButton(transform.position);
                session.RequestPhaseChange(expected);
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
