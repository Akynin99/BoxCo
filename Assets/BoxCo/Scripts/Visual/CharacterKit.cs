using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Visual
{
    /// <summary>
    /// A small low-poly person: legs, torso, arms, head, hair and a cap when asked. Ten chamfered boxes
    /// and a faceted sphere, which is exactly enough to read pose, facing and dress from across a hall -
    /// and nothing more, because these people are read at a glance, never studied.
    ///
    /// The seed dresses them: skin, hair and trousers come off the theme's arrays deterministically, so
    /// the same person looks the same on every machine and after every rejoin. The jacket colour is the
    /// caller's, because it is gameplay - it says collector, bringer, or which player this is.
    /// </summary>
    public static class CharacterKit
    {
        /// <summary>Proportions as fractions of full height, so one number scales a whole person.</summary>
        public static Transform Build(
            Transform parent, VisualTheme theme, float height, Color jacket, int seed, bool cap)
        {
            Transform root = PartKit.VisualRoot(parent, "VisualRoot");

            Color skin = VisualTheme.Pick(theme.skin, seed, new Color(0.85f, 0.65f, 0.5f));
            Color hair = VisualTheme.Pick(theme.hair, seed / 3 + 1, new Color(0.3f, 0.22f, 0.16f));
            Color legs = VisualTheme.Pick(theme.legs, seed / 7 + 2, new Color(0.3f, 0.34f, 0.4f));

            Material skinM = MaterialKit.Matte(skin);
            Material jacketM = MaterialKit.Matte(jacket);
            Material legsM = MaterialKit.Matte(legs);
            float b = theme.bevelSmall;

            float legH = height * 0.42f;
            float torsoH = height * 0.34f;
            float headR = height * 0.115f;
            float shoulder = height * 0.16f;
            float legW = height * 0.075f;

            PartKit.Box(root, "Leg_L", new Vector3(-legW * 0.7f, legH * 0.5f, 0f),
                new Vector3(legW, legH, legW * 1.15f), legsM, b);
            PartKit.Box(root, "Leg_R", new Vector3(legW * 0.7f, legH * 0.5f, 0f),
                new Vector3(legW, legH, legW * 1.15f), legsM, b);

            PartKit.Box(root, "Torso", new Vector3(0f, legH + torsoH * 0.5f, 0f),
                new Vector3(shoulder * 2f, torsoH, height * 0.11f), jacketM, b * 1.6f);

            // Each arm hangs from a pivot at the shoulder, so a player who holds something up can raise it
            // (§10 «Отображение для других игроков»). At rest the pivot changes nothing about how it looks.
            float armH = torsoH * 0.92f;
            float armX = shoulder + legW * 0.55f;
            foreach (int side in new[] { -1, 1 })
            {
                string suffix = side < 0 ? "L" : "R";
                Transform pivot = PartKit.VisualRoot(root, $"ArmPivot_{suffix}");
                pivot.localPosition = new Vector3(side * armX, legH + torsoH, 0f);

                PartKit.Box(pivot, $"Arm_{suffix}", new Vector3(0f, -armH * 0.5f, 0f),
                    new Vector3(legW * 0.85f, armH, legW * 0.85f), jacketM, b);
                PartKit.Box(pivot, $"Hand_{suffix}", new Vector3(0f, -armH - legW * 0.3f, 0f),
                    new Vector3(legW * 0.8f, legW * 0.7f, legW * 0.8f), skinM, b);
            }

            float headY = legH + torsoH + headR * 1.05f;
            Transform head = PartKit.VisualRoot(root, "HeadPivot");
            head.localPosition = new Vector3(0f, headY, 0f);
            PartKit.Sphere(head, "Head", Vector3.zero, headR, skinM);

            if (cap)
            {
                // A worker's cap: a shallow dome slice and a short peak pointing forward, which also
                // solves "which way is he looking" without a snout.
                PartKit.Frustum(head, "Cap", new Vector3(0f, headR * 0.62f, 0f),
                    headR * 1.04f, headR * 0.72f, headR * 0.62f, jacketM, 8);
                PartKit.Box(head, "Cap_Peak", new Vector3(0f, headR * 0.42f, headR * 0.95f),
                    new Vector3(headR * 1.15f, headR * 0.14f, headR * 0.8f), jacketM, 0f);
            }
            else
            {
                PartKit.Frustum(head, "Hair", new Vector3(0f, headR * 0.58f, -headR * 0.12f),
                    headR * 1.02f, headR * 0.66f, headR * 0.72f, MaterialKit.Matte(hair), 8);
            }

            return root;
        }
    }
}
