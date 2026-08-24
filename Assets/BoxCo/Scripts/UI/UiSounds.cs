using BoxCo.Core;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>
    /// Gives every menu its click and its hover, once, for all of them.
    ///
    /// Bound to a screen's root rather than to each control, and listening to events on their way *down*
    /// the tree. That is what makes it total: the settings screen builds a rebind button per action long
    /// after its screen was mounted, and anything that walked the tree at mount time would leave exactly
    /// those buttons silent. A root that hears everything cannot miss a control that did not exist yet.
    /// </summary>
    internal static class UiSounds
    {
        public static void Bind(VisualElement root)
        {
            if (root == null)
            {
                return;
            }

            // Trickling down rather than bubbling up, so a control that swallows its own click - a
            // dropdown opening its list - is heard anyway.
            root.RegisterCallback<ClickEvent>(OnClick, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerOverEvent>(OnPointerOver, TrickleDown.TrickleDown);
        }

        private static void OnClick(ClickEvent evt)
        {
            if (IsLiveControl(evt.target as VisualElement))
            {
                Sfx.PlayUiClick();
            }
        }

        private static void OnPointerOver(PointerOverEvent evt)
        {
            // Only buttons hover. A slider answers to being dragged, not to being passed over, and a
            // chirp every time the cursor crosses a panel would be the loudest thing in the game.
            if (evt.target is Button button && button.enabledInHierarchy)
            {
                Sfx.PlayUiHover();
            }
        }

        /// <summary>
        /// Something a click actually does something to. A disabled control is deliberately silent: the
        /// click did nothing, and saying otherwise is the interface lying about whether it heard you.
        /// </summary>
        private static bool IsLiveControl(VisualElement element)
        {
            if (element == null || !element.enabledInHierarchy)
            {
                return false;
            }

            return element is Button || element is Toggle || element is DropdownField;
        }
    }
}
