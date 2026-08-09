using BoxCo.Gameplay;
using UnityEngine;

namespace BoxCo.UI
{
    /// <summary>
    /// Crosshair and interaction prompt, drawn with IMGUI.
    ///
    /// This is scaffolding, not the HUD. A real canvas arrives with the shift timer and money readout in
    /// milestone M3; until then IMGUI costs no prefabs, no fonts and no scene wiring, and deleting it later
    /// costs one file.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerInteractor))]
    public sealed class InteractionHud : MonoBehaviour
    {
        private const float PromptHeight = 28f;
        private const float CrosshairSize = 4f;

        private const float NoticeSeconds = 2f;

        private PlayerInteractor _interactor;
        private GUIStyle _promptStyle;
        private string _notice;
        private float _noticeUntil;

        /// <summary>
        /// A short message that is not about what the player is looking at - so far, the host refusing
        /// something this player had already been shown doing. Without it a refused action just snaps back
        /// and reads as a glitch.
        /// </summary>
        public void ShowNotice(string message)
        {
            _notice = message;
            _noticeUntil = Time.unscaledTime + NoticeSeconds;
        }

        private void Awake()
        {
            _interactor = GetComponent<PlayerInteractor>();
        }

        private void OnGUI()
        {
            _promptStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 16
            };

            float centerX = Screen.width * 0.5f;
            float centerY = Screen.height * 0.5f;

            GUI.color = new Color(1f, 1f, 1f, 0.65f);
            GUI.DrawTexture(
                new Rect(centerX - CrosshairSize * 0.5f, centerY - CrosshairSize * 0.5f, CrosshairSize, CrosshairSize),
                Texture2D.whiteTexture);
            GUI.color = Color.white;

            if (!string.IsNullOrEmpty(_notice) && Time.unscaledTime < _noticeUntil)
            {
                var noticeArea = new Rect(centerX - 300f, centerY + 84f, 600f, PromptHeight);
                GUI.color = new Color(0.5f, 0.1f, 0.08f, 0.8f);
                GUI.DrawTexture(noticeArea, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(noticeArea, _notice, _promptStyle);
            }

            string prompt = _interactor.Prompt;
            if (string.IsNullOrEmpty(prompt))
            {
                return;
            }

            var area = new Rect(centerX - 300f, centerY + 48f, 600f, PromptHeight);

            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(area, prompt, _promptStyle);
        }
    }
}
