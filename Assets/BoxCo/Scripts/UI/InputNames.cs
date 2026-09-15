using UnityEngine.InputSystem;

namespace BoxCo.UI
{
    /// <summary>
    /// Turns input bindings into words a player can read.
    ///
    /// Key names are always read off the bindings rather than written down anywhere, because every one of
    /// them can be rebound in the settings - and a help sheet or a rebinding list still naming the defaults
    /// is worse than none at all.
    /// </summary>
    internal static class InputNames
    {
        public static bool IsKeyboardOrMouse(InputBinding binding)
        {
            string path = binding.effectivePath;
            return !string.IsNullOrEmpty(path)
                   && (path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>"));
        }

        public static string KeyLabel(InputBinding binding) =>
            InputControlPath.ToHumanReadableString(
                binding.effectivePath, InputControlPath.HumanReadableStringOptions.OmitDevice);

        /// <summary>The first keyboard or mouse key bound to an action, for a one-line hint.</summary>
        public static string KeyFor(string actionName)
        {
            InputAction action = Find(actionName);
            if (action == null)
            {
                return "?";
            }

            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding binding = action.bindings[i];
                if (!binding.isComposite && IsKeyboardOrMouse(binding))
                {
                    return KeyLabel(binding);
                }
            }

            return "?";
        }

        /// <summary>Every part of the movement composite run together, so WASD reads as one key cap.</summary>
        public static string MoveKeys()
        {
            InputAction move = Find("Move");
            if (move == null)
            {
                return "?";
            }

            var keys = new System.Text.StringBuilder();
            for (int i = 0; i < move.bindings.Count; i++)
            {
                InputBinding binding = move.bindings[i];
                if (binding.isComposite || !binding.isPartOfComposite || !IsKeyboardOrMouse(binding))
                {
                    continue;
                }

                keys.Append(KeyLabel(binding));
            }

            return keys.Length > 0 ? keys.ToString() : "?";
        }

        /// <summary>What a rebinding row calls itself, including which direction of a composite it is.</summary>
        public static string RowTitle(string actionName, InputBinding binding)
        {
            string title = ActionTitle(actionName);
            if (!binding.isPartOfComposite)
            {
                return title;
            }

            string part = binding.name switch
            {
                "up" => "вперёд",
                "down" => "назад",
                "left" => "влево",
                "right" => "вправо",
                _ => binding.name
            };

            return $"{title} — {part}";
        }

        public static string ActionTitle(string actionName) => actionName switch
        {
            "Move" => "Движение",
            "Sprint" => "Бег",
            "Jump" => "Прыжок",
            "Crouch" => "Присесть (удержать)",
            "CrouchToggle" => "Присесть (переключить)",
            "Interact" => "Действие",
            "Drop" => "Положить / бросить",
            "Refuse" => "Отказать клиенту",
            _ => actionName
        };

        private static InputAction Find(string actionName)
        {
            InputActionAsset actions = InputSystem.actions;
            return actions != null ? actions.FindAction($"Player/{actionName}") : null;
        }
    }
}
