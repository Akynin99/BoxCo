using System;
using System.Net;
using System.Net.NetworkInformation;
using BoxCo.Core;
using FishNet;
using FishNet.Transporting;
using UnityEngine;

namespace BoxCo.Net
{
    /// <summary>
    /// Starts and joins a local session, with a throwaway IMGUI panel for driving it by hand.
    ///
    /// This is the developer's door into the game, not the player's. Steam lobbies and invites arrive in
    /// milestone M4; until then everything runs over Tugboat on localhost, which is what makes it possible to
    /// test two clients on one machine in seconds.
    ///
    /// Starting is deliberately "host if you can, join if you cannot". Every instance runs the same scene
    /// asset, so per-instance inspector settings cannot exist - a Multiplayer Play Mode virtual player reads
    /// the same serialized flags as the editor that spawned it. Racing for the port and letting the loser
    /// join is the only arrangement that needs no configuration to keep in sync.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SessionLauncher : MonoBehaviour
    {
        [Tooltip("Take part in a session as soon as the depot loads: host if the port is free, otherwise " +
                 "join whoever already holds it.")]
        [SerializeField] private bool autoStartSession = true;

        [SerializeField] private string joinAddress = "localhost";
        [SerializeField] private bool showPanel = true;

        private bool _awaitingHostStart;
        private string _status = "offline";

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
            InstanceFinder.ClientManager.OnClientConnectionState += OnClientConnectionState;

            if (!autoStartSession)
            {
                return;
            }

            // Asking the operating system first, rather than trying and failing. FishNet logs a red error the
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
            InstanceFinder.ClientManager.OnClientConnectionState -= OnClientConnectionState;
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
                return;
            }

            // The local client is not started here. StartConnection reports success even when the socket
            // failed to bind - the real outcome only arrives as a connection state - so connecting a client
            // now would point it at a server that may never come up.
            _awaitingHostStart = true;
            _status = "starting";
            InstanceFinder.ServerManager.StartConnection();
        }

        public void Join()
        {
            if (InstanceFinder.IsClientStarted)
            {
                return;
            }

            _awaitingHostStart = false;
            InstanceFinder.ClientManager.StartConnection(joinAddress);
            _status = $"joining {joinAddress}";
            Debug.Log($"[BOXCO] Joining {joinAddress}.");
        }

        public void Leave()
        {
            _awaitingHostStart = false;

            if (InstanceFinder.IsClientStarted)
            {
                InstanceFinder.ClientManager.StopConnection();
            }

            if (InstanceFinder.IsServerStarted)
            {
                InstanceFinder.ServerManager.StopConnection(true);
            }

            _status = "offline";
        }

        private void OnServerConnectionState(ServerConnectionStateArgs args)
        {
            if (!_awaitingHostStart)
            {
                return;
            }

            switch (args.ConnectionState)
            {
                case LocalConnectionState.Started:
                    _awaitingHostStart = false;
                    _status = "hosting";
                    Debug.Log("[BOXCO] Hosting a session.");
                    InstanceFinder.ClientManager.StartConnection();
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
            switch (args.ConnectionState)
            {
                case LocalConnectionState.Started:
                    Debug.Log("[BOXCO] Connected to the session.");
                    break;

                case LocalConnectionState.Stopped:
                    _status = "offline";
                    Debug.LogWarning(
                        $"[BOXCO] Client connection to {joinAddress} stopped. If nothing is hosting, the port " +
                        "may still be held by an editor that left play mode without closing its socket.");
                    break;
            }
        }

        private void OnGUI()
        {
            if (!showPanel)
            {
                return;
            }

            GUILayout.BeginArea(new Rect(12f, 12f, 190f, 130f), GUI.skin.box);

            if (InstanceFinder.IsHostStarted)
            {
                _status = "hosting";
            }
            else if (InstanceFinder.IsClientStarted)
            {
                _status = "connected";
            }

            GUILayout.Label($"BOXCO — {_status}");

            if (!InstanceFinder.IsServerStarted && !InstanceFinder.IsClientStarted)
            {
                if (GUILayout.Button("Host"))
                {
                    StartHost();
                }

                joinAddress = GUILayout.TextField(joinAddress);
                if (GUILayout.Button("Join"))
                {
                    Join();
                }
            }
            else if (GUILayout.Button("Leave"))
            {
                Leave();
            }

            GUILayout.EndArea();
        }
    }
}
