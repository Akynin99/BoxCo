using System;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using BoxCo.Core;
using BoxCo.Gameplay;
using BoxCo.UI;
using FishNet;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BoxCo.Net
{
    /// <summary>
    /// Menu sessions use Relay. Entering Depot directly keeps the local host-or-join development loop.
    /// The transport is on the scene's NetworkManager before Awake: FishNet binds its callbacks there.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SessionLauncher : MonoBehaviour
    {
        [SerializeField] private bool autoStartSession = true;
        [SerializeField] private ushort localPort = 7770;
        [Tooltip("Connection deadline only; never ends or advances a gameplay phase.")]
        [SerializeField] private float connectionTimeoutSeconds = 60f;

        private static readonly SemaphoreSlim ServicesGate = new SemaphoreSlim(1, 1);
        // Separate processes may share PlayerPrefs, but must not join Relay as the same anonymous player.
        private static readonly string AuthProfile = "boxco-" + Guid.NewGuid().ToString("N").Substring(0, 16);

        public static SessionLauncher Local { get; private set; }
        public static string RoomCode { get; private set; } = "";
        public bool IsReady { get; private set; }
        public string Status { get; private set; } = "Подготовка подключения…";
        public bool IsRelay => _mode != SessionMode.None;
        public bool IsHost => _manager != null && _manager.IsServerStarted;

        private NetworkManager _manager;
        private UnityTransport _transport;
        private CancellationTokenSource _lifetime;
        private SessionMode _mode;
        private string _joinCode;
        private string _attempt;
        private string _stage = "setup";
        private double _startedAt;
        private double _stageStartedAt;
        private bool _awaitingHostStart;
        private bool _joiningLocalFallback;
        private bool _leaving;
        private bool _returnToMenu;
        private string _failure;

        private async void Start()
        {
            Local = this;
            RoomCode = "";
            _mode = SessionIntent.Mode;
            _joinCode = SessionIntent.JoinCode;
            _attempt = Guid.NewGuid().ToString("N").Substring(0, 8);
            _startedAt = _stageStartedAt = Time.realtimeSinceStartupAsDouble;
            _lifetime = new CancellationTokenSource();
            Application.quitting -= ClearAnonymousSession;
            Application.quitting += ClearAnonymousSession;
            CancellationToken token = _lifetime.Token;
            _manager = InstanceFinder.NetworkManager;
            Log($"Begin: version={Application.version}, build={Application.buildGUID}, " +
                $"fishnet={NetworkManager.FISHNET_VERSION}, unity={Application.unityVersion}, " +
                $"platform={Application.platform}, project={Application.cloudProjectId}, auto={autoStartSession}.");

            if (_manager == null)
            {
                Fail("В сцене нет сетевого менеджера.", "NetworkManager missing.");
                return;
            }
            _transport = _manager.TransportManager.Transport as UnityTransport;
            if (_transport == null)
            {
                Fail("Не настроен сетевой транспорт. Проверьте установку пакетов проекта.",
                    "Expected UnityTransport on NetworkManager before Awake.");
                return;
            }

            GameSettings.ApplyFrameRate();
            _manager.ServerManager.OnServerConnectionState += OnServerConnectionState;
            _manager.ServerManager.OnRemoteConnectionState += OnServerRemoteConnectionState;
            _manager.ServerManager.OnAuthenticationResult += OnServerAuthenticationResult;
            _manager.ClientManager.OnClientConnectionState += OnClientConnectionState;
            _manager.ClientManager.OnRemoteConnectionState += OnClientRemoteConnectionState;
            _manager.ClientManager.OnAuthenticated += OnClientAuthenticated;
            _manager.SceneManager.OnClientLoadedStartScenes += OnClientLoadedStartScenes;
            gameObject.AddComponent<ConnectionScreen>();
            if (!autoStartSession)
            {
                Status = "Автоподключение выключено.";
                return;
            }

            try
            {
                int maxPlayers = Mathf.Clamp(GameContext.Instance.Registry.Balance.maxPlayers, 2, 16);
                _transport.SetMaximumClients(maxPlayers);
                _transport.UseWebSockets = false;
                _transport.UseEncryption = false;
                if (IsRelay)
                {
                    await PrepareRelay(maxPlayers, token);
                    token.ThrowIfCancellationRequested();
                    if (_mode == SessionMode.Host) StartHost();
                    else Join();
                }
                else
                {
                    _transport.SetConnectionData("127.0.0.1", localPort, "127.0.0.1");
                    Log($"Local development transport configured: loopback UDP port={localPort}.");
                    if (IsSessionPortTaken()) Join();
                    else StartHost();
                }
            }
            catch (OperationCanceledException)
            {
                Log("Pending connection work cancelled; late results discarded.");
            }
            catch (Exception exception)
            {
                if (!token.IsCancellationRequested)
                {
                    string code = exception is RequestFailedException request ? request.ErrorCode.ToString() : "none";
                    string reason = exception is RelayServiceException relay ? relay.Reason.ToString() : "none";
                    string message = exception.Message;
                    if (!string.IsNullOrEmpty(_joinCode)) message = message.Replace(_joinCode, "[room code]");
                    Fail(ErrorMessage(exception), $"{exception.GetType().Name}: code={code}, reason={reason}, " +
                        $"message={message}\n{exception.StackTrace}");
                }
            }
        }

        private async Task PrepareRelay(int maxPlayers, CancellationToken token)
        {
            if (_mode == SessionMode.Join && !SessionIntent.IsValidCode(_joinCode))
                throw new ArgumentException("Room code must contain 6-12 ASCII letters or digits.");

            SetStage("services", "Подключение к онлайн-сервисам…");
            // SDK requests are not cancellable. Serialising initialization also protects an immediate retry
            // while the previous scene's request is still finishing. Every result is checked before use.
            await ServicesGate.WaitAsync(token);
            try
            {
                token.ThrowIfCancellationRequested();
                if (UnityServices.State != ServicesInitializationState.Initialized)
                    await UnityServices.InitializeAsync(new InitializationOptions().SetProfile(AuthProfile));
                token.ThrowIfCancellationRequested();
                SetStage("authentication", "Вход в онлайн-сервисы…");
                if (!AuthenticationService.Instance.IsAuthorized)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                token.ThrowIfCancellationRequested();
            }
            finally
            {
                ServicesGate.Release();
            }

            if (_mode == SessionMode.Host)
            {
                SetStage("allocation-create", "Создание комнаты…");
                Allocation allocation = await RelayService.Instance.CreateAllocationAsync(maxPlayers - 1);
                token.ThrowIfCancellationRequested();
                Log($"Allocation created: id={allocation.AllocationId}, region={allocation.Region}, " +
                    $"remoteCapacity={maxPlayers - 1}, protocol=dtls.");
                SetStage("join-code", "Получение кода комнаты…");
                string code = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                token.ThrowIfCancellationRequested();
                _transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "dtls"));
                RoomCode = code;
                Log("Room code obtained; Relay transport configured.");
            }
            else
            {
                SetStage("allocation-join", "Поиск комнаты…");
                JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(_joinCode);
                token.ThrowIfCancellationRequested();
                _transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "dtls"));
                RoomCode = _joinCode;
                Log($"Allocation joined: id={allocation.AllocationId}, region={allocation.Region}, protocol=dtls.");
            }
        }

        private void Update()
        {
            if (_returnToMenu)
            {
                // FishNet may still be dispatching the event that failed. Tear down on the next Update.
                _returnToMenu = false;
                Leave();
                if (string.IsNullOrEmpty(_failure)) SessionIntent.Clear();
                else SessionIntent.Fail(_failure);
                SceneManager.LoadScene(SceneNames.Boot, LoadSceneMode.Single);
                return;
            }
            if (!IsReady && !_leaving)
            {
                NetworkPlayer player = NetworkPlayer.Local;
                GameSession session = GameSession.Instance;
                if (player != null && player.IsClientInitialized && player.IsOwner
                    && session != null && session.IsClientInitialized && session.WorldReady)
                {
                    player.EnableLocalGameplay();
                    IsReady = true;
                    SetStage("ready", "Подключено.");
                    Log($"role={(IsHost ? "host" : "guest")} client={player.OwnerId} player={player.ObjectId} " +
                        $"session={session.ObjectId} scene={session.gameObject.scene.name} phase={session.Phase}.");
                }
            }

            if (autoStartSession && !IsReady && !_leaving
                && Time.realtimeSinceStartupAsDouble - _startedAt > Mathf.Max(10f, connectionTimeoutSeconds))
            {
                Fail("Подключение заняло слишком много времени. Попробуйте ещё раз. Подробности — в консоли (~).",
                    $"Gameplay readiness timeout: player={NetworkPlayer.Local != null}, session={GameSession.Instance != null}, " +
                    $"phase={GameSession.Instance?.Phase}, jackPlaced={GameSession.Instance?.JackState.IsPlaced}.");
            }
        }

        public void Cancel()
        {
            if (_returnToMenu || _leaving) return;
            Log("Player cancelled connection.");
            _lifetime?.Cancel();
            _returnToMenu = true;
        }

        private void StartHost()
        {
            SetStage("server-start", "Запуск комнаты…");
            _awaitingHostStart = true;
            bool accepted = _manager.ServerManager.StartConnection();
            Log($"Server start request accepted={accepted}.");
            if (!accepted && !_joiningLocalFallback)
                Fail("Не удалось запустить комнату. Подробности — в консоли (~).", "Server start rejected.");
        }

        private void Join()
        {
            _awaitingHostStart = false;
            SetStage("client-connect", "Соединение с комнатой…");
            bool accepted = _manager.ClientManager.StartConnection();
            Log($"Client start request accepted={accepted}.");
            if (!accepted)
                Fail("Не удалось подключиться к комнате. Подробности — в консоли (~).", "Client start rejected.");
        }

        private bool IsSessionPortTaken()
        {
            try
            {
                foreach (var endpoint in IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners())
                    if (endpoint.Port == localPort) return true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"{Prefix} Cannot inspect local UDP listeners: {exception.Message}");
            }
            return false;
        }

        private void OnServerConnectionState(ServerConnectionStateArgs args)
        {
            Log($"Server state={args.ConnectionState}, transport={args.TransportIndex}.");
            if (_leaving || _returnToMenu) return;
            if (args.ConnectionState == LocalConnectionState.Started && _awaitingHostStart)
            {
                Join();
            }
            else if (args.ConnectionState == LocalConnectionState.Stopped)
            {
                if (!IsRelay && _awaitingHostStart)
                {
                    // Covers two local instances racing for the port; Relay failures never join a local game.
                    _awaitingHostStart = false;
                    _joiningLocalFallback = true;
                }
                else
                {
                    Fail("Комната закрыта из-за потери соединения. Подробности — в консоли (~).",
                        "Server transport stopped unexpectedly.");
                }
            }
        }

        private void LateUpdate()
        {
            if (_joiningLocalFallback && !_leaving && !_returnToMenu)
            {
                _joiningLocalFallback = false;
                Log("Local port race lost; joining the existing local host.");
                Join();
            }
        }

        private void OnClientConnectionState(ClientConnectionStateArgs args)
        {
            Log($"Client state={args.ConnectionState}, transport={args.TransportIndex}.");
            if (_leaving || _returnToMenu) return;
            if (args.ConnectionState == LocalConnectionState.Started)
                SetStage("fishnet-authentication", "Проверка подключения…");
            else if (args.ConnectionState == LocalConnectionState.Stopped)
                Fail("Соединение с комнатой прервано. Хост мог выйти или связь недоступна. Подробности — в консоли (~).",
                    "Client transport stopped unexpectedly.");
        }

        private void OnServerRemoteConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
        {
            Log($"Server peer state={args.ConnectionState}, connection={args.ConnectionId}, transport={args.TransportIndex}.");
        }

        private void OnClientRemoteConnectionState(RemoteConnectionStateArgs args)
        {
            Log($"Client peer state={args.ConnectionState}, connection={args.ConnectionId}, transport={args.TransportIndex}.");
        }

        private void OnServerAuthenticationResult(NetworkConnection connection, bool authenticated)
        {
            Log($"Server authentication: connection={connection.ClientId}, accepted={authenticated}.");
        }

        private void OnClientAuthenticated()
        {
            if (!_leaving && !_returnToMenu) SetStage("scene-sync", "Загрузка игроков и склада…");
        }

        private void OnClientLoadedStartScenes(NetworkConnection connection, bool asServer)
        {
            if (asServer)
            {
                // Both entry points load Depot with Unity. FishNet's scene condition tests this
                // exact server scene, while the player spawner registers the avatar's scene.
                _manager.SceneManager.AddConnectionToScene(connection, gameObject.scene);
            }
            Log($"Start scenes loaded: connection={connection.ClientId}, asServer={asServer}, scene={gameObject.scene.name}.");
        }

        public void Leave()
        {
            if (_leaving) return;
            _leaving = true;
            _awaitingHostStart = false;
            _lifetime?.Cancel();
            RoomCode = "";
            Log("Leaving; stopping active or pending transport connections.");
            if (_manager != null && _transport != null)
            {
                _manager.ClientManager.StopConnection();
                _manager.ServerManager.StopConnection(true);
            }
        }

        private void OnDestroy()
        {
            Leave();
            if (_manager != null)
            {
                _manager.ServerManager.OnServerConnectionState -= OnServerConnectionState;
                _manager.ServerManager.OnRemoteConnectionState -= OnServerRemoteConnectionState;
                _manager.ServerManager.OnAuthenticationResult -= OnServerAuthenticationResult;
                _manager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
                _manager.ClientManager.OnRemoteConnectionState -= OnClientRemoteConnectionState;
                _manager.ClientManager.OnAuthenticated -= OnClientAuthenticated;
                _manager.SceneManager.OnClientLoadedStartScenes -= OnClientLoadedStartScenes;
            }
            _lifetime?.Dispose();
            if (Local == this) Local = null;
        }

        private void OnApplicationQuit()
        {
            Leave();
        }

        private static void ClearAnonymousSession()
        {
            if (UnityServices.State == ServicesInitializationState.Initialized)
                AuthenticationService.Instance.SignOut(true);
        }

        private void Fail(string message, string detail)
        {
            if (_leaving || _returnToMenu) return;
            Debug.LogError($"{Prefix} Failed after {Time.realtimeSinceStartupAsDouble - _stageStartedAt:F2}s: {detail}");
            _failure = message;
            _returnToMenu = true;
            _lifetime?.Cancel();
        }

        private void SetStage(string stage, string status)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            Log($"Stage complete after {now - _stageStartedAt:F2}s; next={stage}.");
            _stage = stage;
            _stageStartedAt = now;
            Status = status;
            Log("Stage started.");
        }

        private string Prefix => $"[BOXCO/NET] attempt={_attempt} mode={_mode} stage={_stage}";
        private void Log(string message) => Debug.Log($"{Prefix} {message}");

        private static string ErrorMessage(Exception exception)
        {
            if (exception is RelayServiceException relay)
            {
                switch (relay.Reason)
                {
                    case RelayExceptionReason.JoinCodeNotFound:
                    case RelayExceptionReason.AllocationNotFound:
                    case RelayExceptionReason.EntityNotFound:
                        return "Комната не найдена. Проверьте код и убедитесь, что хост ещё в игре.";
                    case RelayExceptionReason.InactiveProject:
                    case RelayExceptionReason.Forbidden:
                    case RelayExceptionReason.PaymentRequired:
                        return "Онлайн-сервис проекта недоступен. Разработчику нужно проверить Unity Cloud. Подробности — в консоли (~).";
                    case RelayExceptionReason.RateLimited:
                        return "Слишком много попыток. Подождите немного и попробуйте снова.";
                }
            }
            return "Не удалось подключиться к онлайн-сервисам. Проверьте интернет и повторите попытку. Подробности — в консоли (~).";
        }
    }
}
