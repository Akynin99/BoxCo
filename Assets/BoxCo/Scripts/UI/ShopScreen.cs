using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>
    /// The ledger opened: one line per thing the shop sells, with what it costs, how many the depot
    /// has, and why it cannot be bought right now if it cannot. Every line is re-read from the
    /// session each frame, because the money and the stock are shared and somebody else at the same
    /// desk may have just spent them.
    ///
    /// Puts the player down the way the stamp editor does - no walking, no aiming, the pause menu
    /// off - and closes itself the moment the night ends under it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ShopScreen : MonoBehaviour
    {
        private PlayerController _controller;
        private PlayerInteractor _interactor;
        private InteractionHud _hud;
        private PauseMenu _pause;

        private GameObject _uiHost;
        private VisualElement _screen;
        private Label _wallet;
        private Label _note;
        private VisualElement _list;
        private readonly List<Row> _rows = new List<Row>();
        private bool _open;

        private sealed class Row
        {
            public int Index;
            public Label Status;
            public Button Buy;
        }

        public static ShopScreen Ensure(GameObject player)
        {
            var screen = player.GetComponent<ShopScreen>();
            return screen != null ? screen : player.AddComponent<ShopScreen>();
        }

        public bool IsOpen => _open;

        private void Awake()
        {
            _controller = GetComponent<PlayerController>();
            _interactor = GetComponent<PlayerInteractor>();
            _hud = GetComponent<InteractionHud>();
            _pause = GetComponent<PauseMenu>();
        }

        private void OnDisable() => Close();

        private void OnDestroy()
        {
            if (_uiHost != null)
            {
                Destroy(_uiHost);
            }
        }

        public void Open()
        {
            if (_open || (_uiHost == null && !BuildUi()))
            {
                return;
            }

            _open = true;
            SetPlayerEnabled(false);
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            MenuScreens.SetVisible(_screen, true);
            Refresh(GameSession.Instance);
        }

        public void Close()
        {
            if (!_open)
            {
                return;
            }

            _open = false;
            MenuScreens.SetVisible(_screen, false);

            // The controller takes the cursor back when it wakes; nothing here has to.
            SetPlayerEnabled(true);
        }

        private void Update()
        {
            if (!_open)
            {
                return;
            }

            if ((GameConsole.Local != null && GameConsole.Local.IsOpen)
                || Time.frameCount == GameConsole.ClosedFrame)
            {
                return;
            }

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Close();
                return;
            }

            // Somebody pressed «Открыться» while this was open: the shop shuts with the night.
            GameSession session = GameSession.Instance;
            if (session == null || session.Phase != ShiftPhase.Night)
            {
                Close();
                return;
            }

            Refresh(session);
        }

        private void Refresh(GameSession session)
        {
            if (session == null)
            {
                return;
            }

            BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;

            _wallet.text = $"В кассе ${session.Money}  ·  наборов на полке {session.KitsLeft}/{session.KitShelfCapacity}"
                           + $"  ·  прогресс {session.Progress}";

            foreach (Row row in _rows)
            {
                if (balance == null || row.Index >= balance.shop.Length)
                {
                    continue;
                }

                ShopEntry entry = balance.shop[row.Index];
                bool can = session.CanBuy(row.Index, out string reason);

                string owned = entry.kind == EquipmentKind.PackingKit
                    ? $"на полке {session.KitsLeft}"
                    : $"есть {session.Owned(entry.kind)}/{session.LimitOf(entry)}";

                row.Status.text = can ? owned : $"{reason}  ·  {owned}";
                row.Buy.SetEnabled(can);
            }
        }

        private bool BuildUi()
        {
            UiCatalog catalog = UiCatalog.Load();
            BalanceConfig balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;
            if (catalog == null || !catalog.IsComplete || balance == null)
            {
                Debug.LogError("[BOXCO] The shop needs the UI catalog and the balance config. "
                               + "In the editor: BOXCO > Rebuild UI Catalog.", this);
                return false;
            }

            _uiHost = new GameObject("[Shop]");
            var document = _uiHost.AddComponent<UIDocument>();
            document.panelSettings = catalog.PanelSettings;

            VisualElement root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;

            _screen = MenuScreens.Mount(root, catalog.ShopScreen);
            _wallet = _screen.Q<Label>("shop-wallet");
            _note = _screen.Q<Label>("shop-note");
            _list = _screen.Q<VisualElement>("shop-list");
            _screen.Q<Button>("shop-close").clicked += Close;

            _note.text = "Купленное встаёт на своё место; переставлять мебель можно будет ночью (M9.2).";

            _rows.Clear();
            _list.Clear();
            for (int i = 0; i < balance.shop.Length; i++)
            {
                ShopEntry entry = balance.shop[i];
                int index = i;

                var line = new VisualElement();
                line.AddToClassList("shop-row");

                var title = new Label(entry.title);
                title.AddToClassList("shop-name");

                var price = new Label($"${entry.price}");
                price.AddToClassList("shop-price");

                var status = new Label("");
                status.AddToClassList("shop-status");

                var buy = new Button(() => GameSession.Instance?.RequestBuy(index)) { text = "Купить" };
                buy.AddToClassList("menu-button");
                buy.AddToClassList("shop-buy");

                line.Add(title);
                line.Add(status);
                line.Add(price);
                line.Add(buy);
                _list.Add(line);

                _rows.Add(new Row { Index = index, Status = status, Buy = buy });
            }

            // Buttons made in code miss the sound the mounted tree got; bind once more over the rows.
            UiSounds.Bind(_list);

            MenuScreens.SetVisible(_screen, false);
            return true;
        }

        private void SetPlayerEnabled(bool value)
        {
            if (_controller != null)
            {
                _controller.enabled = value;
            }

            if (_interactor != null)
            {
                _interactor.enabled = value;
            }

            if (_hud != null)
            {
                _hud.enabled = value;
            }

            if (_pause != null)
            {
                _pause.enabled = value;
            }
        }
    }
}
