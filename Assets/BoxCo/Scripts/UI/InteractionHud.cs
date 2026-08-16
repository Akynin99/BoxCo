using System.Collections.Generic;
using BoxCo.Data;
using BoxCo.Gameplay;
using BoxCo.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>
    /// Everything the game says while it is being played: the crosshair, the prompt, the shift banner, the
    /// card describing whatever is under the crosshair, the corner meters and the end of day report.
    ///
    /// The layout is UXML and the colours are USS; this file only decides what the text says. That split is
    /// the point of moving off IMGUI - the interface can be restyled without a programmer, it scales with the
    /// screen, and it allocates nothing per frame.
    ///
    /// It shares one panel with the menus and sorts underneath them, so a menu is readable over it without
    /// anything being switched off - though the pause menu disables this component anyway, because a
    /// crosshair over a settings screen is nonsense whichever draws on top.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerInteractor))]
    public sealed class InteractionHud : MonoBehaviour
    {
        private const float NoticeSeconds = 2f;

        /// <summary>
        /// How long the frame counter watches before it says anything.
        ///
        /// Long enough to be readable and to average out the frame limiter, short enough that a stall still
        /// shows up while it is happening.
        /// </summary>
        private const float FpsSampleSeconds = 0.5f;

        private PlayerInteractor _interactor;
        private GameObject _uiHost;

        private VisualElement _root;
        private Label _banner;
        private Label _fps;
        private Label _prompt;
        private Label _notice;
        private VisualElement _addressCard;
        private VisualElement _sectorChip;
        private Label _sectorLetter;
        private Label _parcelTitle;
        private Label _parcelDestination;
        private Label _parcelStatus;
        private Label _defectLine;
        private VisualElement _reportPanel;
        private Label _reportTitle;
        private VisualElement _reportLines;
        private Label _reportBlameTitle;
        private VisualElement _reportBlame;

        private string _noticeText;
        private float _noticeUntil;
        private int _framesThisSample;
        private float _secondsThisSample;
        private int _reportShiftShown = -1;

        /// <summary>
        /// A short message that is not about what the player is looking at - the host refusing something this
        /// player had already been shown doing, or a customer saying the box is not theirs. Without it a
        /// refused action just snaps back and reads as a glitch.
        /// </summary>
        public void ShowNotice(string message)
        {
            _noticeText = message;
            _noticeUntil = Time.unscaledTime + NoticeSeconds;
        }

        private void Awake()
        {
            _interactor = GetComponent<PlayerInteractor>();
        }

        private void Start()
        {
            BuildUi();
        }

        private void OnEnable()
        {
            Show(true);
        }

        private void OnDisable()
        {
            Show(false);
        }

        private void OnDestroy()
        {
            if (_uiHost != null)
            {
                Destroy(_uiHost);
            }
        }

        private void Show(bool visible)
        {
            if (_root != null)
            {
                _root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void BuildUi()
        {
            UiCatalog catalog = UiCatalog.Load();
            if (catalog == null || !catalog.IsComplete)
            {
                Debug.LogError(
                    "[BOXCO] UI catalog is missing or incomplete, so there is no hud. "
                    + "In the editor: BOXCO > Rebuild UI Catalog.", this);
                enabled = false;
                return;
            }

            _uiHost = new GameObject("[Hud]");
            var document = _uiHost.AddComponent<UIDocument>();
            document.panelSettings = catalog.PanelSettings;

            // Below the menus, which share this panel and sort above it.
            document.sortingOrder = 0;

            VisualElement root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            _root = MenuScreens.Mount(root, catalog.HudScreen);
            _root.pickingMode = PickingMode.Ignore;

            _banner = _root.Q<Label>("shift-banner");
            _fps = _root.Q<Label>("fps");
            _prompt = _root.Q<Label>("prompt");
            _notice = _root.Q<Label>("notice");
            _addressCard = _root.Q<VisualElement>("address-card");
            _sectorChip = _root.Q<VisualElement>("sector-chip");
            _sectorLetter = _root.Q<Label>("sector-letter");
            _parcelTitle = _root.Q<Label>("parcel-title");
            _parcelDestination = _root.Q<Label>("parcel-destination");
            _parcelStatus = _root.Q<Label>("parcel-status");
            _defectLine = _root.Q<Label>("defect-line");
            _reportPanel = _root.Q<VisualElement>("report-panel");
            _reportTitle = _root.Q<Label>("report-title");
            _reportLines = _root.Q<VisualElement>("report-lines");
            _reportBlameTitle = _root.Q<Label>("report-blame-title");
            _reportBlame = _root.Q<VisualElement>("report-blame");
        }

        private void Update()
        {
            SampleFrameRate();

            if (_root == null)
            {
                return;
            }

            UpdateBanner();
            UpdatePrompt();
            UpdateAddressCard();
            UpdateReport();
        }

        /// <summary>
        /// Counts frames over a window instead of converting one frame's delta into a rate.
        ///
        /// Per-frame conversion made the number flicker, and made a 165 cap read 170: the frame limiter is a
        /// target reached by sleeping, the operating system does not wake on the exact microsecond, and Unity
        /// makes up the difference on the following frame. Only the average is the truth.
        /// </summary>
        private void SampleFrameRate()
        {
            _framesThisSample++;
            _secondsThisSample += Time.unscaledDeltaTime;

            if (_secondsThisSample < FpsSampleSeconds || _fps == null)
            {
                return;
            }

            int frames = Mathf.RoundToInt(_framesThisSample / _secondsThisSample);
            _framesThisSample = 0;
            _secondsThisSample = 0f;

            _fps.text = $"{frames} FPS";

            // Amber and red are for looking at during a performance pass, not for the player to worry about.
            _fps.EnableInClassList("hud-chip--warn", frames >= 20 && frames < 30);
            _fps.EnableInClassList("hud-chip--bad", frames < 20);
        }

        private void UpdateBanner()
        {
            GameSession session = GameSession.Instance;
            bool running = session != null
                           && session.Phase != ShiftPhase.Idle
                           && session.Phase != ShiftPhase.Waiting;

            MenuScreens.SetVisible(_banner, running);
            if (!running)
            {
                return;
            }

            string state = session.Phase switch
            {
                ShiftPhase.TrainArriving => "поезд прибывает",
                ShiftPhase.TruckArriving => "грузовик заезжает",
                ShiftPhase.TruckLeaving => "грузовик уезжает",
                ShiftPhase.Unloading => $"разгрузка  ·  осталось {Clock(session.SecondsRemaining)}",
                ShiftPhase.Loading =>
                    $"погрузка в {session.RouteLabel()}  ·  осталось {Clock(session.SecondsRemaining)}",
                _ => "грузовик ушёл"
            };

            _banner.text = $"Смена {session.ShiftNumber}  ·  {state}  ·  ${session.Money}";
        }

        private void UpdatePrompt()
        {
            string prompt = _interactor.Prompt;
            MenuScreens.SetVisible(_prompt, !string.IsNullOrEmpty(prompt));
            if (!string.IsNullOrEmpty(prompt))
            {
                _prompt.text = prompt;
            }

            bool showNotice = !string.IsNullOrEmpty(_noticeText) && Time.unscaledTime < _noticeUntil;
            MenuScreens.SetVisible(_notice, showNotice);
            if (showNotice)
            {
                _notice.text = _noticeText;
            }
        }

        /// <summary>
        /// Where the parcel under the crosshair is going, and failing that the one in the player's hands.
        /// Carrying it is the moment the question is actually asked - the box is in the way of the view and
        /// the answer decides which rack the player walks to.
        ///
        /// It names the defect too, and that is deliberately a confirmation rather than a search: this only
        /// ever describes a parcel somebody is aiming at from arm's length or already holding. Ears find the
        /// shelf, this says which box on it.
        /// </summary>
        private void UpdateAddressCard()
        {
            Parcel parcel = _interactor.Focus;
            bool carried = false;
            if (parcel == null)
            {
                parcel = _interactor.Carrier.Carried;
                carried = parcel != null;
            }

            ParcelDefinition definition = parcel != null ? parcel.Definition : null;
            MenuScreens.SetVisible(_addressCard, definition != null);
            if (definition == null)
            {
                return;
            }

            DestinationDefinition destination = definition.Destination;

            // The chip repeats the sector sign above the rack, so matching a box to a rack is one colour
            // comparison rather than reading two words.
            _sectorChip.style.backgroundColor = destination != null ? destination.SignColor : Color.grey;
            _sectorLetter.text = destination != null ? destination.Letter : "?";

            // The code first, because at the window it is the only thing that matters: a customer reads one
            // out and the player has to match it against the box in their hands.
            string title = $"{parcel.PickupCode}   {Prettify(definition.Id)}";
            _parcelTitle.text = carried ? title + "  (в руках)" : title;

            _parcelDestination.text = destination != null ? destination.DisplayName : "без адреса";
            _parcelStatus.text = Status(destination);

            DefectDefinition defect = parcel.ActiveDefect;
            MenuScreens.SetVisible(_defectLine, defect != null);
            if (defect == null)
            {
                return;
            }

            bool contained = parcel.IsContained;
            _defectLine.EnableInClassList("defect-line--contained", contained);
            _defectLine.text = contained
                ? $"{defect.DisplayName} — обезврежено"
                : $"{defect.DisplayName} — нести в изолятор";
        }

        private static string Status(DestinationDefinition destination)
        {
            if (destination == null)
            {
                return "этого никто не ждёт";
            }

            if (destination.IsLocal)
            {
                return "заберут здесь, через окно";
            }

            GameSession session = GameSession.Instance;
            return session != null && session.IsOnRoute(destination)
                ? "уедет сегодняшним грузовиком"
                : "ждёт грузовик в эту сторону";
        }

        // -------------------------------------------------------------------------------------------------
        // Report.
        // -------------------------------------------------------------------------------------------------

        private void UpdateReport()
        {
            GameSession session = GameSession.Instance;
            bool showing = session != null && session.Phase == ShiftPhase.Report;
            MenuScreens.SetVisible(_reportPanel, showing);

            if (!showing)
            {
                _reportShiftShown = -1;
                return;
            }

            // Built once per shift rather than every frame: the numbers stop moving the moment the truck
            // leaves, and rebuilding a dozen elements sixty times a second to say the same thing is waste.
            ShiftReport report = session.Report;
            if (_reportShiftShown == report.ShiftNumber)
            {
                return;
            }

            _reportShiftShown = report.ShiftNumber;
            _reportTitle.text = $"Смена {report.ShiftNumber} закончена";

            _reportLines.Clear();
            AddLine("Выдано клиентам", report.DeliveredCount, report.DeliveredPay);
            AddLine("Отправлено", report.ShippedCount, report.ShippedPay);
            AddLine("Принято на отправку", report.TakenInCount, 0);
            AddLine("Не в тот город", report.MisroutedCount, -report.MisroutePenalty);
            AddLine("Не дождались", report.CustomersLeftCount, -report.CustomersLeftPenalty);
            AddLine("Сработало на складе", report.MissedDefectCount, -report.MissedDefectPenalty);
            AddLine("Обезврежено за ночь", report.NeutralisedCount, 0);
            AddLine("Отправлено домой", report.TurnedAwayCount, -report.TurnedAwayPenalty);
            AddLine("Выдано дефектных", report.DeliveredDefectiveCount, 0);

            AddLine("За день", -1, report.Net).AddToClassList("report-total");
            AddLine("В кассе депо", -1, report.MoneyAfter, neutral: true);

            BuildBlame(session);
        }

        private VisualElement AddLine(string name, int count, int money, bool neutral = false)
        {
            var row = new VisualElement();
            row.AddToClassList("report-row");

            var label = new Label(count >= 0 ? $"{name}   {count}" : name);
            label.AddToClassList("report-name");
            row.Add(label);

            var value = new Label(money == 0 && !neutral ? "—" : Money(money));
            value.AddToClassList("report-value");
            if (!neutral && money > 0)
            {
                value.AddToClassList("report-value--good");
            }
            else if (money < 0)
            {
                value.AddToClassList("report-value--bad");
            }

            row.Add(value);
            _reportLines.Add(row);
            return row;
        }

        /// <summary>
        /// Who did what.
        ///
        /// The whole co-op premise is that the day ends with an argument about this list, so it names people
        /// rather than summing the depot - a mistake with nobody's name on it is just weather.
        /// </summary>
        private void BuildBlame(GameSession session)
        {
            var earned = new Dictionary<int, int>();
            var lost = new Dictionary<int, int>();

            foreach (ShiftEvent entry in session.Events)
            {
                if (entry.Amount == 0)
                {
                    continue;
                }

                Dictionary<int, int> bucket = entry.Amount < 0 ? lost : earned;
                bucket.TryGetValue(entry.ClientId, out int running);
                bucket[entry.ClientId] = running + Mathf.Abs(entry.Amount);
            }

            var everyone = new HashSet<int>(earned.Keys);
            everyone.UnionWith(lost.Keys);

            _reportBlame.Clear();
            MenuScreens.SetVisible(_reportBlameTitle, everyone.Count > 0);
            _reportBlameTitle.text = "Кто что сделал";

            foreach (int clientId in everyone)
            {
                earned.TryGetValue(clientId, out int plus);
                lost.TryGetValue(clientId, out int minus);

                var row = new VisualElement();
                row.AddToClassList("report-row");

                var name = new Label(NetworkPlayer.NameFor(clientId));
                name.AddToClassList("report-name");
                row.Add(name);

                var value = new Label($"+${plus}   −${minus}");
                value.AddToClassList("report-value");
                row.Add(value);

                _reportBlame.Add(row);
            }
        }

        private static string Money(int amount) => amount < 0 ? $"−${Mathf.Abs(amount)}" : $"+${amount}";

        private static string Clock(float seconds)
        {
            int whole = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{whole / 60:00}:{whole % 60:00}";
        }

        /// <summary>
        /// Turns a content id into something readable. Stands in for the sticker: once a parcel carries
        /// authored label art, that is what the player reads and this goes away.
        /// </summary>
        private static string Prettify(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return "посылка";
            }

            string trimmed = id.StartsWith("parcel_") ? id.Substring("parcel_".Length) : id;
            trimmed = trimmed.Replace('_', ' ').Trim();
            return trimmed.Length == 0 ? id : char.ToUpperInvariant(trimmed[0]) + trimmed.Substring(1);
        }
    }
}
