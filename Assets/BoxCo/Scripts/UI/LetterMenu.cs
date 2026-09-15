using System;
using BoxCo.Data;
using BoxCo.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>
    /// The letter, read full screen: the greeting, the code, a button that copies it, and a folded-away
    /// guide to spending it.
    ///
    /// Owns Escape, the cursor and the controls while it is up, the same way the pause menu does and for
    /// the same reason - one owner at a time. The pause menu itself is switched off for the duration, so
    /// a single Escape closes the letter rather than the letter and then the depot.
    ///
    /// Reads nothing but the config. What is said, to whom, and which code, all live there.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LetterMenu : MonoBehaviour
    {
        private const string ShownClass = "letter-overlay--shown";
        private const string CopyLabel = "Скопировать";
        private const float FadeMilliseconds = 380f;

        private PlayerController _controller;
        private PlayerInteractor _interactor;
        private InteractionHud _hud;
        private PauseMenu _pause;
        private ShowcaseController _visitor;

        private GameObject _uiHost;
        private VisualElement _overlay;
        private VisualElement _sheetFade;
        private VisualElement _guide;
        private VisualElement _guideSteps;
        private Label _title;
        private Label _body;
        private Label _code;
        private Label _signature;
        private Button _copy;
        private Button _guideToggle;
        private Button _steam;

        private string _codeValue = string.Empty;
        private string _guideToggleText = string.Empty;
        private string _url = string.Empty;
        private Action _onClosed;
        private bool _open;
        private IVisualElementScheduledItem _copyReset;
        private IVisualElementScheduledItem _hideAfterFade;

        public bool IsOpen => _open;

        public static LetterMenu Ensure(GameObject player)
        {
            var menu = player.GetComponent<LetterMenu>();
            return menu != null ? menu : player.AddComponent<LetterMenu>();
        }

        private void Awake()
        {
            _controller = GetComponent<PlayerController>();
            _interactor = GetComponent<PlayerInteractor>();
            _hud = GetComponent<InteractionHud>();
            _pause = GetComponent<PauseMenu>();

            // The gallery's camera-person, when the letter is read there. It owns the cursor the same way
            // the player controller does, so it is put down the same way.
            _visitor = GetComponent<ShowcaseController>();
        }

        private void OnDisable()
        {
            if (_open)
            {
                Close();
            }
        }

        private void OnDestroy()
        {
            if (_uiHost != null)
            {
                Destroy(_uiHost);
            }
        }

        private void Update()
        {
            if (_open && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                Close();
            }
        }

        public void Open(GiftSceneConfig config, string signature, Action onClosed)
        {
            if (_open || config == null)
            {
                return;
            }

            if (_uiHost == null && !BuildUi())
            {
                return;
            }

            _onClosed = onClosed;
            _codeValue = config.steamCode ?? string.Empty;
            _url = config.steamRedeemUrl ?? string.Empty;

            _title.text = config.LetterTitle;
            _body.text = config.LetterBody;
            _code.text = _codeValue;
            _signature.text = signature ?? string.Empty;
            MenuScreens.SetVisible(_signature, !string.IsNullOrEmpty(signature));

            _copy.text = CopyLabel;
            _copyReset?.Pause();

            // Folded away on every opening. The guide is for the moment somebody wants it, and a letter
            // that opens on instructions reads like a form.
            _guideToggleText = string.IsNullOrEmpty(config.guideToggleText) ? "?" : config.guideToggleText;
            _guideToggle.text = _guideToggleText;
            _steam.text = string.IsNullOrEmpty(config.guideButtonText) ? "Steam" : config.guideButtonText;
            MenuScreens.SetVisible(_guide, false);
            FillGuide(config.guideSteps);

            SetPlayerEnabled(false);

            _hideAfterFade?.Pause();
            _overlay.pickingMode = PickingMode.Position;
            _sheetFade.pickingMode = PickingMode.Position;
            MenuScreens.SetVisible(_overlay, true);

            // The class goes on a beat after the display change, or the transition never sees a change
            // to animate and the sheet simply appears. It goes on the element that carries the fade -
            // the overlay inside the template, not the template's own wrapper, which has no styling.
            _sheetFade.RemoveFromClassList(ShownClass);
            _sheetFade.schedule.Execute(() => _sheetFade.AddToClassList(ShownClass)).StartingIn(20);

            _open = true;
        }

        public void Close()
        {
            if (!_open)
            {
                return;
            }

            _open = false;
            SetPlayerEnabled(true);

            if (_overlay != null)
            {
                // Fading out under a re-locked cursor: nothing on it may catch a click on the way.
                _overlay.pickingMode = PickingMode.Ignore;
                _sheetFade.pickingMode = PickingMode.Ignore;
                _sheetFade.RemoveFromClassList(ShownClass);
                _hideAfterFade = _overlay.schedule
                    .Execute(() => MenuScreens.SetVisible(_overlay, false))
                    .StartingIn((long)FadeMilliseconds);
            }

            Action closed = _onClosed;
            _onClosed = null;
            closed?.Invoke();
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

            if (_visitor != null)
            {
                _visitor.enabled = value;
            }
        }

        // -------------------------------------------------------------------------------------------------
        // Construction.
        // -------------------------------------------------------------------------------------------------

        private bool BuildUi()
        {
            UiCatalog catalog = UiCatalog.Load();
            if (catalog == null || !catalog.IsComplete || catalog.LetterScreen == null)
            {
                Debug.LogError(
                    "[BOXCO] UI catalog is missing the letter screen. In the editor: BOXCO > Rebuild UI Catalog.", this);
                return false;
            }

            _uiHost = new GameObject("[Letter]");
            var document = _uiHost.AddComponent<UIDocument>();
            document.panelSettings = catalog.PanelSettings;

            // Above the hud and the menus, both of which are switched off while this is up anyway.
            document.sortingOrder = 5;

            VisualElement root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;

            _overlay = MenuScreens.Mount(root, catalog.LetterScreen);
            _sheetFade = _overlay.Q<VisualElement>("letter-overlay");
            _title = _overlay.Q<Label>("letter-title");
            _body = _overlay.Q<Label>("letter-body");
            _code = _overlay.Q<Label>("letter-code");
            _signature = _overlay.Q<Label>("letter-signature");
            _guide = _overlay.Q<VisualElement>("letter-guide");
            _guideSteps = _overlay.Q<VisualElement>("letter-guide-steps");
            _copy = _overlay.Q<Button>("letter-copy");
            _guideToggle = _overlay.Q<Button>("letter-guide-toggle");
            _steam = _overlay.Q<Button>("letter-open-steam");

            if (_sheetFade == null || _title == null || _body == null || _code == null || _signature == null
                || _guide == null || _guideSteps == null || _copy == null || _guideToggle == null || _steam == null)
            {
                Debug.LogError("[BOXCO] The letter screen is missing an element it needs; check LetterScreen.uxml.", this);
                Destroy(_uiHost);
                _uiHost = null;
                return false;
            }

            _copy.clicked += CopyCode;
            _guideToggle.clicked += ToggleGuide;
            _steam.clicked += OpenSteam;
            _overlay.Q<Button>("letter-close").clicked += Close;

            MenuScreens.SetVisible(_overlay, false);
            return true;
        }

        /// <summary>
        /// The code and nothing else goes to the clipboard - no label, no dashes of decoration - because
        /// it is going to be pasted into a field that wants exactly the code.
        /// </summary>
        private void CopyCode()
        {
            GUIUtility.systemCopyBuffer = _codeValue;
            bool copied = GUIUtility.systemCopyBuffer == _codeValue;

            _copy.text = copied ? "Скопировано ✓" : "Не удалось скопировать";
            _copyReset?.Pause();
            _copyReset = _copy.schedule.Execute(() => _copy.text = CopyLabel).StartingIn(1600);
        }

        /// <summary>The guide's lines, one label each, rebuilt from the config on every opening.</summary>
        private void FillGuide(string[] steps)
        {
            _guideSteps.Clear();
            if (steps == null)
            {
                return;
            }

            foreach (string step in steps)
            {
                if (string.IsNullOrWhiteSpace(step))
                {
                    continue;
                }

                var line = new Label(step);
                line.AddToClassList("letter-guide-step");
                _guideSteps.Add(line);
            }
        }

        private void ToggleGuide()
        {
            bool shown = _guide.resolvedStyle.display == DisplayStyle.None;
            MenuScreens.SetVisible(_guide, shown);
            _guideToggle.text = shown ? "Свернуть" : _guideToggleText;
        }

        /// <summary>The one place a browser is opened, and only ever from this button.</summary>
        private void OpenSteam()
        {
            if (!string.IsNullOrEmpty(_url))
            {
                Application.OpenURL(_url);
            }
        }
    }
}
