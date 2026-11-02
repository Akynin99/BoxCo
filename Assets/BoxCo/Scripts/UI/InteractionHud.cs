using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Gameplay;
using BoxCo.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace BoxCo.UI
{
    /// <summary>
    /// Everything the game says while it is being played: the crosshair, the prompt, the day banner, the
    /// card describing whatever is under the crosshair, the corner meters and the svodka.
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
        private Camera _camera;
        private SpeechBubbles _speech;
        private DebugHud _debug;
        private GameObject _uiHost;

        private VisualElement _root;
        private VisualElement _gameplayHud;
        private VisualElement _stampEditorControls;
        private StampEditor _stampEditor;
        private VisualElement _crosshair;
        private VisualElement _throwGauge;
        private VisualElement _throwFill;
        private Label _banner;
        private Label _fps;
        private Label _prompt;
        private Label _notice;
        private VisualElement _newsCard;
        private Label _newsHeadline;
        private Label _newsBody;
        private VisualElement _addressCard;
        private Label _parcelTitle;
        private Label _parcelShape;
        private Label _parcelStatus;
        private VisualElement _reportPanel;
        private Label _reportTitle;
        private VisualElement _reportLines;
        private Label _reportBlameTitle;
        private VisualElement _reportBlame;
        private Button _reportContinue;

        private string _noticeText;
        private float _noticeUntil;
        private int _framesThisSample;
        private float _secondsThisSample;
        private int _reportDayShown = -1;

        /// <summary>
        /// A short message that is not about what the player is looking at - the host refusing something this
        /// player had already been shown doing, or a client saying the box is not theirs. Without it a
        /// refused action just snaps back and reads as a glitch.
        /// </summary>
        public void ShowNotice(string message)
        {
            _noticeText = message;
            _noticeUntil = Time.unscaledTime + NoticeSeconds;
        }

        public void SetStampEditor(StampEditor editor)
        {
            _stampEditor = editor;
            MenuScreens.SetVisible(_gameplayHud, editor == null);
            MenuScreens.SetVisible(_stampEditorControls, editor != null);
        }

        public bool StampEditorContainsPointer(Vector2 screenPoint)
        {
            if (_stampEditor == null || _stampEditorControls?.panel == null)
            {
                return false;
            }
            Vector2 point = RuntimePanelUtils.ScreenToPanel(_stampEditorControls.panel,
                new Vector2(screenPoint.x, Screen.height - screenPoint.y));
            return _stampEditorControls.worldBound.Contains(point);
        }

        private void Awake()
        {
            _interactor = GetComponent<PlayerInteractor>();
            _camera = GetComponentInChildren<Camera>(true);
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

            _gameplayHud = _root.Q<VisualElement>("hud-root");
            _stampEditorControls = _root.Q<VisualElement>("stamp-editor-controls");
            _root.Q<Button>("stamp-clear").clicked += () => _stampEditor?.ClearSelectedDrawing();
            SetStampEditor(_stampEditor);

            _speech = new SpeechBubbles(_root.Q<VisualElement>("speech-layer"));
            _crosshair = _root.Q<VisualElement>("crosshair");
            _throwGauge = _root.Q<VisualElement>("throw-gauge");
            _throwFill = _root.Q<VisualElement>("throw-fill");
            _banner = _root.Q<Label>("shift-banner");
            _fps = _root.Q<Label>("fps");
            _prompt = _root.Q<Label>("prompt");
            _notice = _root.Q<Label>("notice");
            _newsCard = _root.Q<VisualElement>("news-card");
            _newsHeadline = _root.Q<Label>("news-headline");
            _newsBody = _root.Q<Label>("news-body");
            _addressCard = _root.Q<VisualElement>("address-card");
            _debug = new DebugHud(_root.Q<VisualElement>("debug-panel"), _interactor);
            MenuScreens.SetVisible(_root.Q<VisualElement>("sector-chip"), false);
            _parcelTitle = _root.Q<Label>("parcel-title");
            _parcelShape = _root.Q<Label>("parcel-shape");
            _parcelStatus = _root.Q<Label>("parcel-status");
            _reportPanel = _root.Q<VisualElement>("report-panel");
            _reportTitle = _root.Q<Label>("report-title");
            _reportLines = _root.Q<VisualElement>("report-lines");
            _reportBlameTitle = _root.Q<Label>("report-blame-title");
            _reportBlame = _root.Q<VisualElement>("report-blame");
            _reportContinue = _root.Q<Button>("report-continue");

            if (_reportContinue != null)
            {
                _reportContinue.clicked += () =>
                {
                    GameSession session = GameSession.Instance;
                    if (session != null && session.Phase == ShiftPhase.Summary)
                    {
                        session.RequestPhaseChange(ShiftPhase.Summary);
                    }
                };
            }
        }

        private void Update()
        {
            SampleFrameRate();

            if (_root == null)
            {
                return;
            }

            if (_stampEditor != null)
            {
                return;
            }

            UpdateBanner();
            UpdatePrompt();
            UpdateAddressCard();
            _debug?.Update();
            UpdateReport();
            UpdateNews();

            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            _speech?.Update(_camera, registry != null ? registry.Greybox : null);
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
                ShiftPhase.Morning => "утро",
                ShiftPhase.Day => $"день  ·  клиентов ещё {session.ClientsLeftToday}",
                ShiftPhase.TruckArriving => "машина подъезжает",
                ShiftPhase.Evening => "вечер  ·  погрузка исходящего",
                ShiftPhase.TruckLeaving => "машина уезжает",
                ShiftPhase.Night => "ночь  ·  закупки — ноутбук в комнате персонала  ·  «Открыться» — кнопка в комнате ожидания",
                ShiftPhase.Summary => "сводка",
                _ => ""
            };

            _banner.text = $"День {session.DayNumber}  ·  {state}  ·  ${session.Money}"
                           + $"  ·  наборов {session.KitsLeft}"
                           + $"  ·  прогресс {session.Progress}  ·  репутация {session.Reputation}";
        }

        private void UpdatePrompt()
        {
            string prompt = _interactor.Prompt;

            // The dot is the whole of the cursor (§10): it says there is something here by changing,
            // not by growing a label. Driven off the prompt because the prompt is exactly the question
            // "is there anything to do with what I am looking at".
            bool charging = _interactor.Carrier.IsCharging;
            MenuScreens.SetVisible(_throwGauge, charging);
            if (charging) _throwFill.style.width = Length.Percent(100f * _interactor.Carrier.Charge);
            if (_crosshair != null)
            {
                _crosshair.EnableInClassList("crosshair--active", !string.IsNullOrEmpty(prompt));

                // Gone while the item is held up for a close look: the mouse is turning it, not aiming (§10).
                MenuScreens.SetVisible(_crosshair, !_interactor.Carrier.IsInspecting);
            }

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
        /// The card for the parcel under the crosshair, and failing that the one in the player's hands.
        /// Carrying it is the moment the question is actually asked - the box is in the way of the view and
        /// the answer decides which rack the player walks to.
        /// </summary>
        /// <summary>
        /// The day's news: up on its own for the morning, which is the phase that exists to look around,
        /// and whenever the board is aimed at after that. No countdown takes it down - the phase does.
        /// </summary>
        private void UpdateNews()
        {
            GameSession session = GameSession.Instance;
            WorldEventDefinition news = session != null ? session.TodayNews : null;
            bool show = news != null
                        && (session.Phase == ShiftPhase.Morning || _interactor.Target is NewsBoard);

            MenuScreens.SetVisible(_newsCard, show);
            if (show)
            {
                _newsHeadline.text = news.Headline;
                _newsBody.text = news.Body;
            }
        }

        private void UpdateAddressCard()
        {
            Parcel parcel = _interactor.Focus;
            bool carried = false;
            if (parcel == null)
            {
                parcel = _interactor.Carrier.Carried;
                carried = parcel != null;
            }

            MenuScreens.SetVisible(_addressCard, parcel != null);
            if (parcel == null)
            {
                return;
            }

            _parcelTitle.text = carried ? parcel.DisplayName + "  (в руках)" : parcel.DisplayName;
            _parcelShape.text = Shape(parcel);
            _parcelStatus.text = Status(parcel);
        }

        /// <summary>
        /// What this box needs from the player right now. Damage comes first because it changes every
        /// other answer: a broken box has no shelf to go to and no client who will be pleased.
        /// </summary>
        private static string Status(Parcel parcel)
        {
            if (parcel.Wet || parcel.Crushed)
            {
                string state = parcel.Wet
                    ? parcel.Crushed ? "промокла и помята" : "промокла"
                    : "помята";
                if (parcel.Opened)
                {
                    state += " и вскрыта";
                }

                return state + " — почините на столе упаковки или выбросьте в контейнер";
            }

            if (parcel.Opened)
            {
                return "вскрыта — только на отправку";
            }

            if (parcel.IsOutbound)
            {
                return "к отправке — грузить в машину вечером";
            }

            // Deliberately the same line for every whole box. What is in it and how it must be kept
            // are for the scanner and the scales to say (§02.1); a card that quietly knew would retire
            // both instruments before they were built.
            return "ждёт своего клиента";
        }

        /// <summary>
        /// Size, and nothing else. Cold, fragile and heavy are hidden properties now: the card shows
        /// what anybody standing in front of the box can see, which is how big it is - in centimetres,
        /// width by depth by height. The internal class is never named (§02).
        /// </summary>
        private static string Shape(Parcel parcel)
        {
            Vector3 cm = parcel.Dimensions * 100f;
            return $"{Mathf.RoundToInt(cm.x)} × {Mathf.RoundToInt(cm.z)} × {Mathf.RoundToInt(cm.y)} см";
        }

        // -------------------------------------------------------------------------------------------------
        // The svodka.
        // -------------------------------------------------------------------------------------------------

        private void UpdateReport()
        {
            GameSession session = GameSession.Instance;
            bool showing = session != null && session.Phase == ShiftPhase.Summary;
            MenuScreens.SetVisible(_reportPanel, showing);

            if (!showing)
            {
                _reportDayShown = -1;
                return;
            }

            // Built once per day rather than every frame: the numbers stop moving the moment the night
            // ends, and rebuilding a dozen elements sixty times a second to say the same thing is waste.
            ShiftReport report = session.Report;
            if (_reportDayShown == report.DayNumber)
            {
                return;
            }

            _reportDayShown = report.DayNumber;
            _reportTitle.text = $"Сводка дня {report.DayNumber}";

            _reportLines.Clear();
            AddLine("Выдано клиентам", report.DeliveredCount, report.DeliveredPay);
            AddLine("Принято возвратов", report.TakenInCount, 0);
            AddLine("Отгружено машиной", report.ShippedCount, report.ShippedPay);

            VisualElement refused = AddLine("Отказано клиентам", report.RefusedCount, 0);
            if (report.RefusedCount > 0)
            {
                refused.AddToClassList("report-row--bad");
            }

            VisualElement spoiled = AddLine("Испорчено (выкуп)", report.SpoiledCount, -report.SpoiledPenalty);
            if (report.SpoiledCount > 0)
            {
                spoiled.AddToClassList("report-row--bad");
            }

            AddLine("Восстановлено", report.RestoredCount, 0);
            AddLine("Утилизировано", report.UtilisedCount, report.UtilisedPay);
            AddLine("Закуплено", report.PurchaseCount, -report.PurchaseSpend);

            VisualElement handed = AddLine("Выдано испорченным", report.HandedOverSpoiledCount, 0);
            if (report.HandedOverSpoiledCount > 0)
            {
                handed.AddToClassList("report-row--bad");
            }

            AddMeterLine("Прогресс", report.ProgressGained);
            AddMeterLine("Репутация", report.ReputationDelta);

            AddLine("За день", -1, report.Net).AddToClassList("report-total");
            AddLine("В кассе", -1, report.MoneyAfter, neutral: true);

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

        /// <summary>A meter movement: signed, and about standing rather than money.</summary>
        private void AddMeterLine(string name, int delta)
        {
            var row = new VisualElement();
            row.AddToClassList("report-row");

            var label = new Label(name);
            label.AddToClassList("report-name");
            row.Add(label);

            var value = new Label(delta > 0 ? $"+{delta}" : delta.ToString());
            value.AddToClassList("report-value");
            if (delta > 0)
            {
                value.AddToClassList("report-value--good");
            }
            else if (delta < 0)
            {
                value.AddToClassList("report-value--bad");
            }

            row.Add(value);
            _reportLines.Add(row);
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
            var refusals = new Dictionary<int, int>();

            foreach (ShiftEvent entry in session.Events)
            {
                if (entry.Amount > 0)
                {
                    earned.TryGetValue(entry.ClientId, out int running);
                    earned[entry.ClientId] = running + entry.Amount;
                }

                if (entry.Kind == (byte)ShiftEventKind.Refused)
                {
                    refusals.TryGetValue(entry.ClientId, out int count);
                    refusals[entry.ClientId] = count + 1;
                }
            }

            var everyone = new HashSet<int>(earned.Keys);
            everyone.UnionWith(refusals.Keys);

            _reportBlame.Clear();
            MenuScreens.SetVisible(_reportBlameTitle, everyone.Count > 0);
            _reportBlameTitle.text = "Кто что сделал";

            foreach (int clientId in everyone)
            {
                earned.TryGetValue(clientId, out int plus);
                refusals.TryGetValue(clientId, out int refused);

                var row = new VisualElement();
                row.AddToClassList("report-row");

                var name = new Label(NetworkPlayer.NameFor(clientId));
                name.AddToClassList("report-name");
                row.Add(name);

                string refusedPart = refused > 0 ? $"   отказов: {refused}" : "";
                var value = new Label($"+${plus}{refusedPart}");
                value.AddToClassList("report-value");
                row.Add(value);

                _reportBlame.Add(row);
            }
        }

        private static string Money(int amount) => amount < 0 ? $"−${Mathf.Abs(amount)}" : $"+${amount}";
    }
}
