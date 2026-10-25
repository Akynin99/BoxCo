using UnityEngine;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>
    /// What every menu host does with a UXML template, and the one way out of the game, in one place.
    ///
    /// Mounting is not obvious and getting it wrong is silent: a cloned template arrives wrapped in a
    /// container that has no layout of its own, so an overlay styled to fill the screen collapses into a
    /// small box in the top-left corner instead. Stretching the wrapper is what makes the styling apply.
    /// </summary>
    internal static class MenuScreens
    {
        public static VisualElement Mount(VisualElement root, VisualTreeAsset asset)
        {
            TemplateContainer clone = asset.Instantiate();
            clone.style.position = Position.Absolute;
            clone.style.top = 0;
            clone.style.left = 0;
            clone.style.right = 0;
            clone.style.bottom = 0;
            root.Add(clone);

            // Every screen in the game comes through here, which is the whole reason interface sound is
            // wired here and nowhere else: no screen can be added later and forget to be audible.
            UiSounds.Bind(clone);
            return clone;
        }

        public static void SetVisible(VisualElement element, bool visible)
        {
            if (element != null)
            {
                element.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        /// <summary>
        /// Both the main menu and the pause menu have a quit button; one of them once lost its handler when
        /// the other was added, so they share this.
        /// </summary>
        public static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
