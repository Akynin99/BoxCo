using System.Collections.Generic;
using BoxCo.Data;
using BoxCo.Gameplay;
using BoxCo.Net;
using UnityEngine;

namespace BoxCo.UI
{
    /// <summary>
    /// Crosshair, interaction prompt, shift banner and the end of day report, all drawn with IMGUI.
    ///
    /// This is scaffolding, not the HUD. A real canvas is worth building once the report has to name players
    /// and the numbers stop changing every day; until then IMGUI costs no prefabs, no fonts and no scene
    /// wiring, and deleting it later costs one file.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerInteractor))]
    public sealed class InteractionHud : MonoBehaviour
    {
        private const float PromptHeight = 28f;
        private const float CrosshairSize = 4f;

        private const float NoticeSeconds = 2f;

        /// <summary>
        /// How long the frame counter watches before it says anything.
        ///
        /// Long enough to be readable and to average out the frame limiter, short enough that a stall still
        /// shows up while it is happening.
        /// </summary>
        private const float FpsSampleSeconds = 0.5f;

        private PlayerInteractor _interactor;
        private GUIStyle _promptStyle;
        private GUIStyle _bannerStyle;
        private GUIStyle _reportStyle;
        private GUIStyle _addressStyle;
        private GUIStyle _letterStyle;
        private GUIStyle _cornerStyle;
        private string _notice;
        private float _noticeUntil;
        private int _fps;
        private int _framesThisSample;
        private float _secondsThisSample;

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

        /// <summary>
        /// Counts frames over a window instead of converting one frame's delta into a rate.
        ///
        /// Per-frame conversion is why the number used to flicker, and why a 165 cap could read 170: the
        /// frame limiter is a target reached by sleeping, the operating system does not wake on the exact
        /// microsecond, and Unity makes up the difference on the following frame. Individual frames therefore
        /// swing either side of the cap and only the average is the truth. Counting also stops the number
        /// changing faster than anybody can read it.
        ///
        /// Measured in Update rather than OnGUI, which runs more than once a frame - the layout pass and the
        /// repaint pass would count the same frame twice. Unscaled, so a solo host who paused the world still
        /// sees what the machine is actually doing.
        /// </summary>
        private void Update()
        {
            _framesThisSample++;
            _secondsThisSample += Time.unscaledDeltaTime;

            if (_secondsThisSample < FpsSampleSeconds)
            {
                return;
            }

            _fps = Mathf.RoundToInt(_framesThisSample / _secondsThisSample);
            _framesThisSample = 0;
            _secondsThisSample = 0f;
        }

        private void OnGUI()
        {
            _promptStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 16
            };

            _bannerStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 18
            };

            _reportStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 16,
                padding = new RectOffset(24, 24, 18, 18)
            };

            _addressStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 15
            };

            _letterStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 26,
                fontStyle = FontStyle.Bold
            };

            _cornerStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 14
            };

            float centerX = Screen.width * 0.5f;
            float centerY = Screen.height * 0.5f;

            DrawShift(centerX);
            DrawCorner();
            DrawAddress();
            DrawReport(centerX, centerY);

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

        /// <summary>
        /// The two things that belong in a corner: how the machine is coping, and the way out to the help
        /// sheet. Both faint enough to ignore, because neither is part of the job.
        /// </summary>
        private void DrawCorner()
        {
            const float width = 138f;
            const float rowHeight = 26f;
            float left = Screen.width - 20f - width;

            var meter = new Rect(left, 12f, width, rowHeight);
            GUI.color = new Color(0f, 0f, 0f, 0.42f);
            GUI.DrawTexture(meter, Texture2D.whiteTexture);

            // Amber and red are for looking at during a performance pass, not for the player to worry about.
            GUI.color = _fps < 20 ? new Color(0.92f, 0.42f, 0.36f)
                : _fps < 30 ? new Color(0.94f, 0.78f, 0.38f)
                : new Color(1f, 1f, 1f, 0.82f);
            GUI.Label(meter, $"{_fps} FPS", _cornerStyle);

            var hint = new Rect(left, 12f + rowHeight + 6f, width, rowHeight);
            GUI.color = new Color(0f, 0f, 0f, 0.42f);
            GUI.DrawTexture(hint, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, 0.82f);
            GUI.Label(hint, "F1 — обучение", _cornerStyle);
            GUI.color = Color.white;
        }

        private void DrawShift(float centerX)
        {
            GameSession session = GameSession.Instance;
            if (session == null || session.Phase == ShiftPhase.Idle || session.Phase == ShiftPhase.Waiting)
            {
                return;
            }

            string state = session.Phase switch
            {
                ShiftPhase.TruckArriving => "the truck is pulling in",
                ShiftPhase.TruckLeaving => "the truck is pulling away",
                ShiftPhase.Unloading => $"unloading  ·  {Clock(session.SecondsRemaining)} left",
                ShiftPhase.Loading => $"loading for {session.RouteLabel()}  ·  {Clock(session.SecondsRemaining)} left",
                _ => "the truck has gone"
            };

            var area = new Rect(centerX - 320f, 12f, 640f, 32f);
            GUI.color = new Color(0f, 0f, 0f, 0.5f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(area, $"Shift {session.ShiftNumber}  ·  {state}  ·  ${session.Money}", _bannerStyle);
        }

        /// <summary>
        /// Where the parcel under the crosshair is going, and failing that the one in the player's hands.
        /// Carrying it is the moment the question is actually asked - the box is in the way of the view and
        /// the answer decides which rack the player walks to.
        ///
        /// It names the defect too, and that is deliberately a confirmation rather than a search: the card
        /// only ever describes a parcel somebody is aiming at from arm's length or already holding. Ears find
        /// the shelf, this says which box on it - and a silent defect still costs a walk past every shelf.
        /// </summary>
        private void DrawAddress()
        {
            Parcel parcel = _interactor.Focus;
            bool carried = false;
            if (parcel == null)
            {
                parcel = _interactor.Carrier.Carried;
                carried = parcel != null;
            }

            ParcelDefinition definition = parcel != null ? parcel.Definition : null;
            if (definition == null)
            {
                return;
            }

            DestinationDefinition destination = definition.Destination;
            DefectDefinition defect = parcel.ActiveDefect;
            var area = new Rect(24f, Screen.height - 156f, 360f, 132f);

            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = Color.white;

            // The chip repeats the sector sign above the rack, so matching a box to a rack is one colour
            // comparison rather than reading two words.
            var chip = new Rect(area.x + 14f, area.y + 18f, 52f, 52f);
            GUI.color = destination != null ? destination.SignColor : Color.grey;
            GUI.DrawTexture(chip, Texture2D.whiteTexture);
            GUI.color = Color.black;
            GUI.Label(chip, destination != null ? destination.Letter : "?", _letterStyle);
            GUI.color = Color.white;

            var text = new Rect(chip.xMax + 14f, area.y + 14f, area.width - chip.width - 42f, area.height - 20f);
            string title = carried ? $"{Prettify(definition.Id)}  (in hand)" : Prettify(definition.Id);

            // The code first, because at the window it is the only thing that matters: a customer reads one
            // out and the player has to match it against the box in their hands.
            GUI.Label(text,
                $"{parcel.PickupCode}   {title}\n{(destination != null ? destination.DisplayName : "no address")}\n{Status(destination)}",
                _addressStyle);

            if (defect == null)
            {
                return;
            }

            // Its own line in its own colour, along the bottom. A defect outranks the address: a parcel that
            // is ticking is not going to a sector today whatever the label says.
            var alert = new Rect(area.x + 14f, area.yMax - 30f, area.width - 28f, 22f);
            bool contained = parcel.IsContained;

            GUI.color = contained
                ? new Color(0.35f, 0.55f, 0.35f, 0.9f)
                : new Color(0.65f, 0.18f, 0.15f, 0.9f);
            GUI.DrawTexture(alert, Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(alert,
                contained
                    ? $"  {defect.DisplayName} - contained"
                    : $"  {defect.DisplayName} - belongs in the {defect.DisplayName} pen",
                _addressStyle);
        }

        private static string Status(DestinationDefinition destination)
        {
            if (destination == null)
            {
                return "nobody is expecting this";
            }

            if (destination.IsLocal)
            {
                return "collected here at the window";
            }

            GameSession session = GameSession.Instance;
            return session != null && session.IsOnRoute(destination)
                ? "goes out on today's truck"
                : "waits for a truck going there";
        }

        /// <summary>
        /// Turns a content id into something readable. Stands in for the sticker: once a parcel carries
        /// authored label art, that is what the player reads and this goes away.
        /// </summary>
        private static string Prettify(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return "parcel";
            }

            string trimmed = id.StartsWith("parcel_") ? id.Substring("parcel_".Length) : id;
            trimmed = trimmed.Replace('_', ' ').Trim();
            return trimmed.Length == 0 ? id : char.ToUpperInvariant(trimmed[0]) + trimmed.Substring(1);
        }

        private void DrawReport(float centerX, float centerY)
        {
            GameSession session = GameSession.Instance;
            if (session == null || session.Phase != ShiftPhase.Report)
            {
                return;
            }

            ShiftReport report = session.Report;
            var area = new Rect(centerX - 280f, centerY - 230f, 560f, 440f);

            GUI.color = new Color(0f, 0f, 0f, 0.85f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = Color.white;

            string body =
                $"End of shift {report.ShiftNumber}\n\n"
                + $"Handed to customers      {report.DeliveredCount}      +${report.DeliveredPay}\n"
                + $"Shipped out              {report.ShippedCount}      +${report.ShippedPay}\n"
                + $"Taken in over the counter {report.TakenInCount}\n"
                + $"Sent to the wrong town   {report.MisroutedCount}      -${report.MisroutePenalty}\n"
                + $"Gave up waiting          {report.CustomersLeftCount}      -${report.CustomersLeftPenalty}\n"
                + $"Went off in the depot    {report.MissedDefectCount}      -${report.MissedDefectPenalty}\n"
                + $"Made safe overnight      {report.NeutralisedCount}\n"
                + $"Sent away                {report.TurnedAwayCount}      -${report.TurnedAwayPenalty}\n"
                + $"Handed over defective    {report.DeliveredDefectiveCount}\n\n"
                + $"Day                      {(report.Net >= 0 ? "+" : "-")}${Mathf.Abs(report.Net)}\n"
                + $"Depot                    ${report.MoneyAfter}\n\n"
                + Blame(session)
                + "\nMisrouted parcels come back on a later truck.";

            GUI.Label(area, body, _reportStyle);
        }

        /// <summary>
        /// Who did what. The whole co-op premise is that the day ends with an argument about this list, so it
        /// names people rather than summing the depot - a mistake with nobody's name on it is just weather.
        /// </summary>
        private static string Blame(GameSession session)
        {
            var lines = new System.Text.StringBuilder();
            var earned = new Dictionary<int, int>();
            var mistakes = new Dictionary<int, int>();

            foreach (ShiftEvent entry in session.Events)
            {
                Dictionary<int, int> bucket = entry.Amount < 0 ? mistakes : earned;
                bucket.TryGetValue(entry.ClientId, out int running);
                bucket[entry.ClientId] = running + Mathf.Abs(entry.Amount);
            }

            foreach (KeyValuePair<int, int> pair in earned)
            {
                mistakes.TryGetValue(pair.Key, out int lost);
                lines.Append($"{NetworkPlayer.NameFor(pair.Key),-12} +${pair.Value}   -${lost}\n");
            }

            foreach (KeyValuePair<int, int> pair in mistakes)
            {
                if (!earned.ContainsKey(pair.Key))
                {
                    lines.Append($"{NetworkPlayer.NameFor(pair.Key),-12} +$0   -${pair.Value}\n");
                }
            }

            return lines.Length == 0 ? "" : "By hand\n" + lines;
        }

        private static string Clock(float seconds)
        {
            int whole = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{whole / 60:00}:{whole % 60:00}";
        }
    }
}
