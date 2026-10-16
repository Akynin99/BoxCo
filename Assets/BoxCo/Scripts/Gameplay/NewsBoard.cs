using BoxCo.Data;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The board on the staff room wall where the day's news is pinned (GDD §01: the morning shows "новости
    /// мира, события и изменившиеся условия"). Aiming at it reads the headline; the hud opens the full
    /// item while it is aimed at, and on its own for the length of the morning.
    ///
    /// Nothing on it is state: the day's event is a number on the session, and the board only reads it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NewsBoard : MonoBehaviour, IInteractable
    {
        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            WorldEventDefinition news = GameSession.Instance != null ? GameSession.Instance.TodayNews : null;
            prompt = news != null ? $"Новости: {news.Headline}" : "Доска новостей — сегодня пусто";
            return true;
        }

        /// <summary>Reading is looking; there is nothing to press.</summary>
        public void Interact(PlayerInteractor interactor)
        {
        }
    }

    public static class NewsBoardBuilder
    {
        /// <summary>
        /// A cork board with a few sheets pinned to it, its back against a wall at `at`, facing local +Z
        /// turned by `yaw`. Flat on the wall, so it takes no floor (prototype scene §4.2).
        /// </summary>
        public static void Build(Transform root, VisualTheme theme, Vector3 at, float yaw)
        {
            var board = new GameObject("NewsBoard").transform;
            board.SetParent(root, false);
            board.localPosition = at;
            board.localRotation = Quaternion.Euler(0f, yaw, 0f);

            var size = new Vector3(1.3f, 0.9f, 0.04f);
            PartKit.Box(board, "Frame", Vector3.zero, size + new Vector3(0.08f, 0.08f, 0f),
                MaterialKit.Matte(theme.wood), 0.01f);
            PartKit.Box(board, "Cork", new Vector3(0f, 0f, 0.012f), size, MaterialKit.Matte(theme.cardboard));

            Material paper = MaterialKit.Matte(theme.label);
            Material pin = MaterialKit.Matte(theme.paintRed);
            Vector3[] sheets =
            {
                new Vector3(-0.32f, 0.12f, 0.036f),
                new Vector3(0.12f, 0.16f, 0.036f),
                new Vector3(0.38f, -0.18f, 0.036f),
                new Vector3(-0.1f, -0.2f, 0.036f)
            };

            for (int i = 0; i < sheets.Length; i++)
            {
                // The first sheet is the big one: today's.
                Vector3 sheetSize = i == 0 ? new Vector3(0.42f, 0.5f, 0.004f) : new Vector3(0.24f, 0.3f, 0.004f);
                GameObject sheet = PartKit.Box(board, "Sheet", sheets[i], sheetSize, paper);
                sheet.transform.localRotation = Quaternion.Euler(0f, 0f, (i * 37 % 9) - 4f);
                PartKit.Box(board, "Pin", sheets[i] + new Vector3(0f, sheetSize.y * 0.42f, 0.006f),
                    new Vector3(0.025f, 0.025f, 0.012f), pin);
            }

            var probe = board.gameObject.AddComponent<BoxCollider>();
            probe.center = new Vector3(0f, 0f, 0.03f);
            probe.size = size + new Vector3(0.08f, 0.08f, 0.06f);

            board.gameObject.AddComponent<NewsBoard>();
        }
    }
}
