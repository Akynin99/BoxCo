#if UNITY_EDITOR
using FishNet;
using BoxCo.Net;
using UnityEditor;
using UnityEngine;

namespace BoxCo.EditorTools
{
    /// <summary>
    /// Closes the network sockets the moment play mode starts ending.
    ///
    /// A MonoBehaviour is the wrong place for this. Leaving play mode destroys objects in an undefined order
    /// and then reloads the domain, so by the time a component's OnDestroy runs the network manager may
    /// already be gone - and FishNet does not close the socket by itself.
    ///
    /// The socket then stays bound to the editor process, which survives play mode. The next run cannot host
    /// on a port that nothing is answering on, and cannot join it either. From inside the game that is
    /// indistinguishable from "another instance is already hosting", which is why this cost an afternoon.
    /// </summary>
    [InitializeOnLoad]
    public static class EditorSessionShutdown
    {
        static EditorSessionShutdown()
        {
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            // ExitingPlayMode fires while everything is still alive, which is the whole point of using it.
            if (change != PlayModeStateChange.ExitingPlayMode || InstanceFinder.NetworkManager == null)
            {
                return;
            }

            if (SessionLauncher.Local != null)
            {
                SessionLauncher.Local.Leave();
                return;
            }

            bool closedSomething = false;

            if (InstanceFinder.IsClientStarted)
            {
                InstanceFinder.ClientManager.StopConnection();
                closedSomething = true;
            }

            if (InstanceFinder.IsServerStarted)
            {
                InstanceFinder.ServerManager.StopConnection(true);
                closedSomething = true;
            }

            if (closedSomething)
            {
                Debug.Log("[BOXCO] Session closed and port released on leaving play mode.");
            }
        }
    }
}
#endif
