using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The body of a player avatar: a low-poly crew member in a cap, jacket coloured by owner id -
    /// because the first thing anyone does in a two player test is ask which one they are.
    ///
    /// Returns the renderers so NetworkPlayer can hide the local player's own body from their own
    /// camera, which is the only piece of gameplay this file touches.
    /// </summary>
    public static class PlayerBodyBuilder
    {
        private static readonly Color[] OwnerColors =
        {
            new Color(0.85f, 0.62f, 0.25f),
            new Color(0.30f, 0.60f, 0.85f),
            new Color(0.45f, 0.75f, 0.40f),
            new Color(0.80f, 0.40f, 0.65f),
            new Color(0.70f, 0.70f, 0.35f),
            new Color(0.55f, 0.45f, 0.80f)
        };

        public static Renderer[] Build(Transform parent, int ownerId, float height, float radius)
        {
            Color jacket = OwnerColors[Mathf.Abs(ownerId) % OwnerColors.Length];

            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;

            if (theme == null)
            {
                return new Renderer[0];
            }

            // Seeded by owner id: player one's face is player one's face all session, on every screen.
            Transform visual = CharacterKit.Build(parent, theme, height, jacket, ownerId * 17 + 3, cap: true);

            var renderers = new List<Renderer>();
            visual.GetComponentsInChildren(renderers);
            return renderers.ToArray();
        }
    }
}
