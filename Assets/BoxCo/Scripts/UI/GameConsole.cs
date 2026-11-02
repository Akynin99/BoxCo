using System;
using System.Collections.Generic;
using System.Text;
using BoxCo.Core;
using BoxCo.Gameplay;
using BoxCo.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>Local, selectable session log and a small command entry point.</summary>
    [DisallowMultipleComponent]
    public sealed class GameConsole : MonoBehaviour
    {
        private readonly struct ConsoleEntry
        {
            public readonly string Text;
            public readonly LogType? Type;

            public ConsoleEntry(string text, LogType? type)
            {
                Text = text;
                Type = type;
            }
        }

        private static readonly StringBuilder Lines = new StringBuilder();
        private static readonly List<ConsoleEntry> Entries = new List<ConsoleEntry>();
        private static event Action LogChanged;
        private static int _logCount;
        private static int _warningCount;
        private static int _errorCount;

        public static GameConsole Local { get; private set; }
        public static int ClosedFrame { get; private set; } = -1;
        public bool IsOpen { get; private set; }

        private PlayerController _controller;
        private PlayerInteractor _interactor;
        private JackDriver _driver;
        private bool _controllerWasEnabled;
        private bool _interactorWasEnabled;
        private bool _driverWasEnabled;
        private CursorLockMode _cursorLockBeforeOpen;
        private bool _cursorVisibleBeforeOpen;
        private GameObject _uiHost;
        private VisualElement _screen;
        private ScrollView _scroll;
        private TextField _log;
        private TextField _input;
        private Button _logsFilter;
        private Button _warningsFilter;
        private Button _errorsFilter;
        private bool _showLogs = true;
        private bool _showWarnings = true;
        private bool _showErrors = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void BeginSession()
        {
            Application.logMessageReceived -= Capture;
            Application.logMessageReceived += Capture;
            Lines.Clear();
            Entries.Clear();
            _logCount = 0;
            _warningCount = 0;
            _errorCount = 0;
            LogChanged = null;
            ClosedFrame = -1;
        }

        private static void Capture(string message, string trace, LogType type)
        {
            var entry = new StringBuilder();
            entry.Append('[').Append(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ")).Append("] ")
                .Append(type).Append(": ").AppendLine(message);
            if ((type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                && !string.IsNullOrWhiteSpace(trace))
            {
                entry.AppendLine(trace);
            }

            AddEntry(entry.ToString(), type);
        }

        private static void AddEntry(string text, LogType? type)
        {
            Entries.Add(new ConsoleEntry(text, type));
            Lines.Append(text);
            if (type == LogType.Warning)
            {
                _warningCount++;
            }
            else if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                _errorCount++;
            }
            else if (type.HasValue)
            {
                _logCount++;
            }

            LogChanged?.Invoke();
        }

        private void Awake()
        {
            Local = this;
        }

        private void OnEnable()
        {
            SceneManager.activeSceneChanged += OnSceneChanged;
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
            _uiHost.transform.SetParent(transform, false);
            var document = _uiHost.AddComponent<UIDocument>();
            document.panelSettings = catalog.PanelSettings;
            document.sortingOrder = 2;
            _screen = MenuScreens.Mount(document.rootVisualElement, catalog.ConsoleScreen);
            _scroll = _screen.Q<ScrollView>("console-scroll");
            _log = _screen.Q<TextField>("console-log");
            _log.multiline = true;
            _log.isReadOnly = true;
            _input = _screen.Q<TextField>("console-input");
            // TextField consumes Enter before a bubbling callback can submit a command.
            _input.RegisterCallback<KeyDownEvent>(OnInputKeyDown, TrickleDown.TrickleDown);
            _logsFilter = _screen.Q<Button>("console-filter-logs");
            _warningsFilter = _screen.Q<Button>("console-filter-warnings");
            _errorsFilter = _screen.Q<Button>("console-filter-errors");
            _logsFilter.clicked += () => { _showLogs = !_showLogs; RefreshLog(); };
            _warningsFilter.clicked += () => { _showWarnings = !_showWarnings; RefreshLog(); };
            _errorsFilter.clicked += () => { _showErrors = !_showErrors; RefreshLog(); };
            _screen.Q<Button>("console-copy").clicked += () => GUIUtility.systemCopyBuffer = Lines.ToString();
            _screen.Q<Button>("console-close").clicked += Close;
            LogChanged += RefreshLog;
            MenuScreens.SetVisible(_screen, false);
        }

        private void OnDisable()
        {
            SceneManager.activeSceneChanged -= OnSceneChanged;
            Close();
        }

        private void OnSceneChanged(Scene previous, Scene next)
        {
            if (!IsOpen)
            {
                return;
            }

            Close();
            if (next.name == SceneNames.Boot || next.name == SceneNames.Showcase)
            {
                bool showcase = next.name == SceneNames.Showcase;
                UnityEngine.Cursor.lockState = showcase ? CursorLockMode.Locked : CursorLockMode.None;
                UnityEngine.Cursor.visible = !showcase;
            }
        }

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
                else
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
            SuspendPlayer();
            MenuScreens.SetVisible(_screen, true);
            RefreshLog();
            _input.SetValueWithoutNotify(string.Empty);
            _input.Focus();
        }

        public void OnPlayerReady()
        {
            // Relay may finish connecting while the console is already open with no avatar to suspend.
            if (IsOpen)
            {
                SuspendPlayer();
            }
        }

        private void SuspendPlayer()
        {
            NetworkPlayer player = NetworkPlayer.Local;
            _controller = player != null ? player.GetComponent<PlayerController>() : null;
            _interactor = player != null ? player.GetComponent<PlayerInteractor>() : null;
            _driver = player != null ? player.GetComponent<JackDriver>() : null;
            _controllerWasEnabled = _controller != null && _controller.enabled;
            _interactorWasEnabled = _interactor != null && _interactor.enabled;
            _driverWasEnabled = _driver != null && _driver.enabled;
            _cursorLockBeforeOpen = UnityEngine.Cursor.lockState;
            _cursorVisibleBeforeOpen = UnityEngine.Cursor.visible;
            if (_controllerWasEnabled)
            {
                _controller.enabled = false;
            }

            if (_interactorWasEnabled)
            {
                _interactor.enabled = false;
            }

            if (_driverWasEnabled)
            {
                _driver.enabled = false;
            }

            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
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
            if (_controllerWasEnabled && _controller != null)
            {
                _controller.enabled = true;
            }

            if (_interactorWasEnabled && _interactor != null)
            {
                _interactor.enabled = true;
            }

            if (_driverWasEnabled && _driver != null)
            {
                _driver.enabled = true;
            }

            UnityEngine.Cursor.lockState = _cursorLockBeforeOpen;
            UnityEngine.Cursor.visible = _cursorVisibleBeforeOpen;
            _controller = null;
            _interactor = null;
            _driver = null;
        }

        private void RefreshLog()
        {
            if (!IsOpen || _log == null)
            {
                return;
            }

            _logsFilter.text = $"Логи {_logCount}";
            _warningsFilter.text = $"Предупреждения {_warningCount}";
            _errorsFilter.text = $"Ошибки {_errorCount}";
            _logsFilter.EnableInClassList("console-filter-button--off", !_showLogs);
            _warningsFilter.EnableInClassList("console-filter-button--off", !_showWarnings);
            _errorsFilter.EnableInClassList("console-filter-button--off", !_showErrors);

            var visible = new StringBuilder();
            foreach (ConsoleEntry entry in Entries)
            {
                if (!entry.Type.HasValue || ShouldShow(entry.Type.Value))
                {
                    visible.Append(entry.Text);
                }
            }

            _log.SetValueWithoutNotify(visible.ToString());
            _scroll?.schedule.Execute(() => _scroll.scrollOffset = new Vector2(0f, float.MaxValue));
        }

        private bool ShouldShow(LogType type)
        {
            if (type == LogType.Warning)
            {
                return _showWarnings;
            }

            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                return _showErrors;
            }

            return _showLogs;
        }

        private void OnInputKeyDown(KeyDownEvent evt)
        {
            if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter
                && evt.character != '\n' && evt.character != '\r')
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
                Entries.Clear();
                _logCount = 0;
                _warningCount = 0;
                _errorCount = 0;
                RefreshLog();
                return;
            }

            string response = string.Equals(command, "help", StringComparison.OrdinalIgnoreCase)
                ? "Команды: help — справка, clear — очистить журнал."
                : "Неизвестная команда. Введите help.";
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (string.Equals(command, "help", StringComparison.OrdinalIgnoreCase))
                response += " fit-return — проверить один возврат после примерки (хост, днём).";
            if (string.Equals(command, "fit-return", StringComparison.OrdinalIgnoreCase))
                response = GameSession.Instance != null && GameSession.Instance.QueueFittingReturn()
                    ? "Следующая примерка закончится возвратом. Выдайте заказ клиенту."
                    : "Команду вводит хост во время дневного обслуживания.";
#endif
            AddEntry($"> {command}{Environment.NewLine}{response}{Environment.NewLine}", null);
        }
    }
}
