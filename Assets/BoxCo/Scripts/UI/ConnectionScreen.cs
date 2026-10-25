using BoxCo.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>The same connection panel covers service requests and FishNet's scene synchronization.</summary>
    public sealed class ConnectionScreen : MonoBehaviour
    {
        private SessionLauncher _launcher;
        private VisualElement _screen;
        private Label _status;

        private void Start()
        {
            _launcher = GetComponent<SessionLauncher>();
            UiCatalog catalog = UiCatalog.Load();
            if (catalog == null || !catalog.IsComplete)
            {
                Debug.LogError("[BOXCO/NET] Cannot display connection progress: UI catalog is incomplete.");
                return;
            }

            var document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = catalog.PanelSettings;
            document.sortingOrder = 1;
            document.rootVisualElement.pickingMode = PickingMode.Ignore;
            _screen = MenuScreens.Mount(document.rootVisualElement, catalog.MultiplayerScreen);
            _status = _screen.Q<Label>("connection-status");
            MenuScreens.SetVisible(_screen.Q<VisualElement>("connection-form"), false);
            _screen.Q<Button>("connection-cancel").clicked += _launcher.Cancel;
            Refresh();
        }

        private void Update()
        {
            if (_launcher == null) return;
            Refresh();
            if (!_launcher.IsReady && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame
                && (GameConsole.Local == null || !GameConsole.Local.IsOpen)
                && Time.frameCount != GameConsole.ClosedFrame)
            {
                _launcher.Cancel();
            }
        }

        private void Refresh()
        {
            MenuScreens.SetVisible(_screen, !_launcher.IsReady);
            if (_status != null) _status.text = _launcher.Status;
            if (!_launcher.IsReady)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
            }
        }
    }
}
