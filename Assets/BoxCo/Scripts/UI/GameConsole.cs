using System;
using System.Text;
using BoxCo.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>Local, selectable session log and a small command entry point.</summary>
    [DisallowMultipleComponent]
    public sealed class GameConsole : MonoBehaviour
    {
        private static readonly StringBuilder Lines = new StringBuilder();
        private static event Action LogChanged;

        public static GameConsole Local { get; private set; }
        public static int ClosedFrame { get; private set; } = -1;
        public bool IsOpen { get; private set; }

        private PlayerController _controller;
        private PlayerInteractor _interactor;
        private JackDriver _driver;
        private GameObject _uiHost;
        private VisualElement _screen;
        private ScrollView _scroll;
        private TextField _log;
        private TextField _input;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void BeginSession()
        {
            Application.logMessageReceived -= Capture;
            Application.logMessageReceived += Capture;
            Lines.Clear();
            LogChanged = null;
            ClosedFrame = -1;
        }

        private static void Capture(string message, string trace, LogType type)
        {
            Lines.Append('[').Append(DateTime.Now.ToString("HH:mm:ss")).Append("] ")
                .Append(type).Append(": ").AppendLine(message);
            if ((type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                && !string.IsNullOrWhiteSpace(trace))
            {
                Lines.AppendLine(trace);
            }

            LogChanged?.Invoke();
        }

        private void Awake()
        {
            _controller = GetComponent<PlayerController>();
            _interactor = GetComponent<PlayerInteractor>();
            _driver = GetComponent<JackDriver>();
            Local = this;
        }

        private void Start()
        {
            UiCatalog catalog = UiCatalog.Load();
            if (catalog == null || !catalog.IsComplete)
            {
                Debug.LogError("[BOXCO] UI catalog is missing the console screen. Rebuild UI Catalog.", this);
                enabled = false;
                return;
            }

            _uiHost = new GameObject("[Console]");
            var document = _uiHost.AddComponent<UIDocument>();
            document.panelSettings = catalog.PanelSettings;
            document.sortingOrder = 2;
            _screen = MenuScreens.Mount(document.rootVisualElement, catalog.ConsoleScreen);
            _scroll = _screen.Q<ScrollView>("console-scroll");
            _log = _screen.Q<TextField>("console-log");
            _log.multiline = true;
            _log.isReadOnly = true;
            _input = _screen.Q<TextField>("console-input");
            _input.RegisterCallback<KeyDownEvent>(OnInputKeyDown);
            _screen.Q<Button>("console-copy").clicked += () => GUIUtility.systemCopyBuffer = Lines.ToString();
            _screen.Q<Button>("console-close").clicked += Close;
            LogChanged += RefreshLog;
            MenuScreens.SetVisible(_screen, false);
        }

        private void OnDisable() => Close();

        private void OnDestroy()
        {
            LogChanged -= RefreshLog;
            if (Local == this)
            {
                Local = null;
            }

            if (_uiHost != null)
            {
                Destroy(_uiHost);
            }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (_screen == null || keyboard == null)
            {
                return;
            }

            if (keyboard.backquoteKey.wasPressedThisFrame)
            {
                if (IsOpen)
                {
                    Close();
                }
                else if (UnityEngine.Cursor.lockState == CursorLockMode.Locked
                    && (PauseMenu.Local == null || !PauseMenu.Local.IsOpen))
                {
                    Open();
                }

                return;
            }

            if (IsOpen && keyboard.escapeKey.wasPressedThisFrame)
            {
                Close();
            }
        }

        private void Open()
        {
            IsOpen = true;
            _controller.enabled = false;
            _interactor.enabled = false;
            if (_driver != null)
            {
                _driver.enabled = false;
            }

            MenuScreens.SetVisible(_screen, true);
            RefreshLog();
            _input.SetValueWithoutNotify(string.Empty);
            _input.Focus();
        }

        private void Close()
        {
            if (!IsOpen)
            {
                return;
            }

            IsOpen = false;
            ClosedFrame = Time.frameCount;
            MenuScreens.SetVisible(_screen, false);
            _input?.SetValueWithoutNotify(string.Empty);
            if (_controller != null)
            {
                _controller.enabled = true;
            }

            if (_interactor != null)
            {
                _interactor.enabled = true;
            }

            if (_driver != null)
            {
                _driver.enabled = true;
            }
        }

        private void RefreshLog()
        {
            if (!IsOpen || _log == null)
            {
                return;
            }

            _log.SetValueWithoutNotify(Lines.ToString());
            _scroll?.schedule.Execute(() => _scroll.scrollOffset = new Vector2(0f, float.MaxValue));
        }

        private void OnInputKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter)
            {
                return;
            }

            string command = _input.value.Trim();
            _input.SetValueWithoutNotify(string.Empty);
            evt.StopPropagation();
            evt.PreventDefault();
            if (command.Length == 0)
            {
                return;
            }

            if (string.Equals(command, "clear", StringComparison.OrdinalIgnoreCase))
            {
                Lines.Clear();
                RefreshLog();
                return;
            }

            Lines.Append("> ").AppendLine(command);
            if (string.Equals(command, "help", StringComparison.OrdinalIgnoreCase))
            {
                Lines.AppendLine("Команды: help — справка, clear — очистить журнал.");
            }
            else
            {
                Lines.AppendLine("Неизвестная команда. Введите help.");
            }

            RefreshLog();
        }
    }
}
