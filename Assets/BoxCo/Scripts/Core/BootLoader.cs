using UnityEngine;

namespace BoxCo.Core
{
    /// <summary>
    /// Entry scene behaviour.
    ///
    /// It used to load the depot immediately, back when there was nothing to stop at. Now Boot holds the
    /// main menu, and the menu is what decides when a session begins - so this only makes sure the content
    /// registry is up before any menu asks it anything.
    ///
    /// GameContext builds itself before the first scene loads, so this is a guard rather than a step.
    /// </summary>
    public sealed class BootLoader : MonoBehaviour
    {
        private void Start()
        {
            if (GameContext.Instance == null || GameContext.Instance.Registry == null)
            {
                Debug.LogError("[BOXCO] No content registry, so the menu has nothing to start.", this);
            }
        }
    }
}
