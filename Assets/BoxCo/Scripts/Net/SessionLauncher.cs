using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using BoxCo.Core;
using FishNet;
using FishNet.Connection;
using FishNet.Transporting;
using UnityEngine;

namespace BoxCo.Net
{
    /// <summary>
    /// Starts or joins the session the player asked for.
    ///
    /// There are two doors into the depot and this serves both. Through the main menu, SessionIntent says
    /// host or join and this obeys it. Straight into the depot scene - which is how the game is developed,
    /// and the only way Multiplayer Play Mode can work, since virtual players cannot click through a menu -
    /// there is no intent, and it falls back to "host if you can, join if you cannot".
    ///
    /// That fallback exists because every instance runs the same scene asset, so per-instance inspector
    /// settings cannot exist: a virtual player reads the same serialized flags as the editor that spawned
    /// it. Racing for the port and letting the loser join is the only arrangement that needs no
    /// configuration to stay in sync.
    ///
    /// Everything still runs over Tugboat; Steam replaces the transport later, not this flow.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SessionLauncher : MonoBehaviour
    {
        [Tooltip("Take part in a session as soon as the depot loads: host if the port is free, otherwise " +
                 "join whoever already holds it.")]
        [SerializeField] private bool autoStartSession = true;

        [SerializeField] private string joinAddress = "localhost";

        private bool _awaitingHostStart;

        private void Start()
        {
            if (InstanceFinder.NetworkManager == null)
            {
                Debug.LogError(
                    "[BOXCO] No FishNet NetworkManager in the scene, so no session can start. " +
                    "Drag Assets/FishNet/Demos/Prefabs/NetworkManager.prefab into the Depot scene.", this);
                enabled = false;
                return;
            }

            // FishNet overwrites the frame cap whenever a connection starts, and it exists now where it did
            // not when the settings loaded. Handing it the player's number here is what stops it clobbering.
            GameSettings.ApplyFrameRate();

            InstanceFinder.ServerManager.OnServerConnectionState += OnServerConnectionState;
            InstanceFinder.ServerManager.OnRemoteConnectionState += OnServerRemoteConnectionState;
            InstanceFinder.ServerManager.OnAuthenticationResult += OnServerAuthenticationResult;
            InstanceFinder.ClientManager.OnClientConnectionState += OnClientConnectionState;
            InstanceFinder.ClientManager.OnRemoteConnectionState += OnClientRemoteConnectionState;
            InstanceFinder.ClientManager.OnAuthenticated += OnClientAuthenticated;
            InstanceFinder.SceneManager.OnClientLoadedStartScenes += OnClientLoadedStartScenes;

            Transport transport = InstanceFinder.TransportManager != null
                ? InstanceFinder.TransportManager.Transport
                : null;
            Debug.Log($"[BOXCO/NET] Session launcher ready: mode={SessionIntent.Mode}, auto={autoStartSession}, " +
                $"transport={(transport != null ? transport.GetType().Name : "missing")}, " +
                $"port={(transport != null ? transport.GetPort().ToString() : "unknown")}, " +
                $"version={Application.version}, unity={Application.unityVersion}, platform={Application.platform}.");

            if (!autoStartSession)
            {
                return;
            }

            switch (SessionIntent.Mode)
            {
                case SessionMode.Host:
                    StartHost();
                    return;

                case SessionMode.Join:
                    joinAddress = SessionIntent.Address;
                    Join();
                    return;
            }

            // No intent, so the depot was entered directly. Asking the operating system first, rather than
            // trying and failing. FishNet logs a red error the
            // moment a bind fails, before anything of ours can react, and a scary log line on every second
            // instance would train us to ignore exactly the message that matters when the port really is the
            // problem. The state based fallback below still covers two instances starting at the same moment.
            if (IsSessionPortTaken())
            {
                Debug.Log("[BOXCO] Session port already in use, so another instance is hosting. Joining it.");
                Join();
            }
            else
            {
                StartHost();
            }
        }

        /// <summary>
        /// What to hand a friend so they can join.
        ///
        /// The machine's own address on the local network, which is as far as this goes before Steam: the
        /// invite panel shows it and the main menu takes it. Steam replaces what is behind this property,
        /// not the panel that displays it.
        /// </summary>
        public static string RoomAddress
        {
            get
            {
                try
                {
                    foreach (IPAddress address in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                    {
                        if (address.AddressFamily == AddressFamily.InterNetwork
                            && !IPAddress.IsLoopback(address))
                        {
                            return address.ToString();
                        }
                    }
                }
                catch (Exception exception)
                {
                    Debug.LogWarning($"[BOXCO] Could not read this machine's address ({exception.Message}).");
                }

                // Still useful: two instances on one machine is how this gets tested most days.
                return "localhost";
            }
        }

        /// <summary>Is something already listening on the transport's port on this machine.</summary>
        private static bool IsSessionPortTaken()
        {
            Transport transport = InstanceFinder.TransportManager != null
                ? InstanceFinder.TransportManager.Transport
                : null;

            if (transport == null)
            {
                return false;
            }

            ushort port = transport.GetPort();

            try
            {
                foreach (IPEndPoint endPoint in IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners())
                {
                    if (endPoint.Port == port)
                    {
                        return true;
                    }
                }
            }
            catch (Exception exception)
            {
                // Not available on every platform. Falling through means we try to host and let the
                // connection state tell us how it went.
                Debug.LogWarning($"[BOXCO] Could not inspect UDP listeners ({exception.Message}).");
            }

            return false;
        }

        private void OnDestroy()
        {
            // Guarded per step rather than with one early return: an earlier version bailed out here when the
            // network manager had already been destroyed, which is exactly when the socket most needed
            // closing. In the editor the reliable hook is EditorSessionShutdown; this covers builds.
            if (InstanceFinder.NetworkManager == null)
            {
                return;
            }

            InstanceFinder.ServerManager.OnServerConnectionState -= OnServerConnectionState;
            InstanceFinder.ServerManager.OnRemoteConnectionState -= OnServerRemoteConnectionState;
            InstanceFinder.ServerManager.OnAuthenticationResult -= OnServerAuthenticationResult;
            InstanceFinder.ClientManager.OnClientConnectionState -= OnClientConnectionState;
            InstanceFinder.ClientManager.OnRemoteConnectionState -= OnClientRemoteConnectionState;
            InstanceFinder.ClientManager.OnAuthenticated -= OnClientAuthenticated;
            InstanceFinder.SceneManager.OnClientLoadedStartScenes -= OnClientLoadedStartScenes;
            Leave();
        }

        private void OnApplicationQuit()
        {
            Leave();
        }

        public void StartHost()
        {
            if (InstanceFinder.IsServerStarted)
            {
                Debug.Log("[BOXCO/NET] Host request ignored: server already started.");
                return;
            }

            // The local client is not started here. StartConnection reports success even when the socket
            // failed to bind - the real outcome only arrives as a connection state - so connecting a client
            // now would point it at a server that may never come up.
            _awaitingHostStart = true;
            Debug.Log($"[BOXCO/NET] Starting server transport: advertisedAddress={RoomAddress}.");
            bool accepted = InstanceFinder.ServerManager.StartConnection();
            Debug.Log($"[BOXCO/NET] Server start request accepted={accepted}.");
            if (!accepted)
            {
                _awaitingHostStart = false;
                Debug.LogError("[BOXCO/NET] Server start request was rejected before a connection state event.");
            }
        }

        public void Join()
        {
            if (InstanceFinder.IsClientStarted)
            {
                Debug.Log("[BOXCO/NET] Join request ignored: client already started.");
                return;
            }

            _awaitingHostStart = false;
            Debug.Log($"[BOXCO/NET] Joining address={joinAddress}.");
            bool accepted = InstanceFinder.ClientManager.StartConnection(joinAddress);
            Debug.Log($"[BOXCO/NET] Client start request accepted={accepted}.");
            if (!accepted)
            {
                Debug.LogError("[BOXCO/NET] Client start request was rejected before a connection state event.");
            }
        }

        public void Leave()
        {
            _awaitingHostStart = false;

            if (InstanceFinder.IsClientStarted)
            {
                Debug.Log("[BOXCO/NET] Stopping local client.");
                InstanceFinder.ClientManager.StopConnection();
            }

            if (InstanceFinder.IsServerStarted)
            {
                Debug.Log("[BOXCO/NET] Stopping local server and remote connections.");
                InstanceFinder.ServerManager.StopConnection(true);
            }

        }

        private void OnServerConnectionState(ServerConnectionStateArgs args)
        {
            Debug.Log($"[BOXCO/NET] Server transport state={args.ConnectionState}, " +
                $"transport={args.TransportIndex}, awaitingHost={_awaitingHostStart}.");
            if (!_awaitingHostStart)
            {
                return;
            }

            switch (args.ConnectionState)
            {
                case LocalConnectionState.Started:
                    _awaitingHostStart = false;
                    Debug.Log("[BOXCO] Hosting a session.");
                    bool accepted = InstanceFinder.ClientManager.StartConnection();
                    Debug.Log($"[BOXCO/NET] Host local client start request accepted={accepted}.");
                    if (!accepted)
                    {
                        Debug.LogError("[BOXCO/NET] Host local client start request was rejected.");
                    }
                    break;

                case LocalConnectionState.Stopped:
                    // Almost always another instance already holding the port. That instance is the session
                    // this one wanted to be in anyway.
                    _awaitingHostStart = false;
                    Debug.Log("[BOXCO] Could not host, so joining the session that already exists.");
                    Join();
                    break;
            }
        }

        /// <summary>
        /// Says out loud what happened to the client. A silent failure here reads as a black screen, and a
        /// black screen is the one symptom that could mean anything.
        /// </summary>
        private void OnClientConnectionState(ClientConnectionStateArgs args)
        {
            Debug.Log($"[BOXCO/NET] Client transport state={args.ConnectionState}, " +
                $"transport={args.TransportIndex}, address={joinAddress}.");
            switch (args.ConnectionState)
            {
                case LocalConnectionState.Started:
                    Debug.Log("[BOXCO] Connected to the session.");
                    break;

                case LocalConnectionState.Stopped:
                    Debug.LogWarning(
                        $"[BOXCO] Client connection to {joinAddress} stopped. If nothing is hosting, the port " +
                        "may still be held by an editor that left play mode without closing its socket.");
                    break;
            }
        }

        private void OnServerRemoteConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
        {
            Debug.Log($"[BOXCO/NET] Server peer state={args.ConnectionState}, " +
                $"connection={args.ConnectionId}, transport={args.TransportIndex}.");
        }

        private void OnClientRemoteConnectionState(RemoteConnectionStateArgs args)
        {
            Debug.Log($"[BOXCO/NET] Client peer state={args.ConnectionState}, " +
                $"connection={args.ConnectionId}, transport={args.TransportIndex}.");
        }

        private void OnServerAuthenticationResult(NetworkConnection connection, bool authenticated)
        {
            Debug.Log($"[BOXCO/NET] Server authentication: connection={connection.ClientId}, " +
                $"accepted={authenticated}.");
        }

        private void OnClientAuthenticated()
        {
            Debug.Log("[BOXCO/NET] Local client authenticated.");
        }

        private void OnClientLoadedStartScenes(NetworkConnection connection, bool asServer)
        {
            Debug.Log($"[BOXCO/NET] Start scenes loaded: connection={connection.ClientId}, " +
                $"asServer={asServer}.");
        }
    }
}
