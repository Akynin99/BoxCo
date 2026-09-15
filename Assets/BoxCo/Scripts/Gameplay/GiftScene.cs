using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using BoxCo.UI;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// What happens after the wrapped parcel is opened: a small choir of cats turns up behind the
    /// player, waits to be noticed, sings, and one of them brings a letter.
    ///
    /// Entirely local presentation. Nothing about the cats is game state - they are not parcels, they
    /// are not clients, and nobody else in the depot is asked to agree about them. The one thing the
    /// scene asks of the session is to hold the queue while it plays, so the day does not carry on
    /// underneath a song. Nothing is written down: the cats live as long as the depot does.
    ///
    /// The song is driven by one clock that both the audio and the motion read. Notes are scheduled a
    /// fraction of a second ahead on the audio clock, which is what makes the rhythm exact, and the
    /// cats move off the same note list at the same moments, which is what makes them look like they
    /// are singing it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GiftScene : MonoBehaviour
    {
        private enum Stage
        {
            Idle,
            Opening,
            Summoned,
            Calling,
            Concert,
            Coda,
            Courier,
            Calm
        }

        private struct NoteEvent
        {
            public int Midi;
            public float Onset;
            public float Seconds;
            public bool BarStart;
            public int Phrase;
            public bool Showpiece;
            public bool Last;

            public bool IsRest => Midi <= 0;
        }

        /// <summary>One singing cat's audio: two sources, so the next note can be queued while one plays.</summary>
        private sealed class Voice
        {
            public GiftCat Cat;
            public GiftVoice Spec;
            public AudioClip Clip;
            public int BaseMidi;
            public readonly AudioSource[] Pair = new AudioSource[2];
            public int Next;
            public int Flip;
        }

        /// <summary>How far ahead a note is handed to the audio clock. Short enough to stay pause-safe.</summary>
        private const float LookAheadSeconds = 0.25f;

        public static GiftScene Instance { get; private set; }

        private readonly List<GiftCat> _cats = new List<GiftCat>();
        private readonly List<Voice> _voices = new List<Voice>();
        private readonly List<NoteEvent> _notes = new List<NoteEvent>();

        private DefinitionRegistry _registry;
        private GiftSceneConfig _config;
        private Transform _choirRoot;
        private Stage _stage = Stage.Idle;
        private float _stageStart;
        private Parcel _parcel;
        private float _openedAt = -1f;
        private float _clock;
        private float _songEnd;
        private int _motionNote = -1;
        private int _phrase = -1;
        private bool _hintShown;
        private bool _hintSpent;
        private bool _holding;
        private bool _ducking;
        private bool _firstReadingPending;
        private int _courierStep;
        private float _courierStepAt;
        private GiftCat _lead;
        private GiftCat _courier;

        // Whoever is watching. In the depot that is the local player, found when needed; the gallery
        // has no player and hands in its own camera-person instead.
        private Transform _viewer;
        private Camera _viewerCamera;
        private LetterMenu _letter;

        /// <summary>True from the parcel opening until the cats have settled with the envelope.</summary>
        public bool InProgress => _stage != Stage.Idle && _stage != Stage.Calm;

        public bool CanPet => _stage == Stage.Calm;

        /// <summary>One per depot, created with the scenery.</summary>
        public static GiftScene Ensure(DefinitionRegistry registry)
        {
            if (Instance != null)
            {
                return Instance;
            }

            var host = new GameObject("[GiftScene]");
            var scene = host.AddComponent<GiftScene>();
            scene._registry = registry;
            scene._config = registry != null ? registry.GiftScene : null;

            if (scene._config == null)
            {
                Debug.LogWarning("[BOXCO] No gift scene config in the registry, so opening the wrapped parcel does nothing.");
            }

            return scene;
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            // Leaving the depot mid-song, or the scene being torn down under us: everything borrowed is
            // handed back, in case whatever lent it outlives this object.
            Hold(false);
            Duck(false);
            ShowHint(false);

            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// Called by the player who opened the parcel. The scene starts once the lid has landed; anything
        /// that happens to the parcel after that is none of its business.
        /// </summary>
        public void BeginAfterOpening(Parcel parcel)
        {
            if (_config == null || InProgress)
            {
                return;
            }

            _parcel = parcel;
            _openedAt = -1f;
            SetStage(Stage.Opening);
        }

        /// <summary>
        /// Somebody other than the local player to stand the choir behind: the gallery's visitor. Left
        /// unset in the depot, where the player is found by asking the network.
        /// </summary>
        public void SetViewer(Transform viewer, Camera camera)
        {
            _viewer = viewer;
            _viewerCamera = camera;
        }

        /// <summary>
        /// Runs the whole thing again from the choir turning up, whatever state it is in. For the
        /// gallery, where there is no parcel and the point is to watch it several times in a row.
        /// </summary>
        public void Replay()
        {
            if (_config == null)
            {
                return;
            }

            _letter?.Close();
            _firstReadingPending = false;
            Hold(false);
            Duck(false);
            ShowHint(false);
            Summon();
        }

        private void Update()
        {
            if (_config == null)
            {
                return;
            }

            float now = Time.time;

            switch (_stage)
            {
                case Stage.Opening:
                    UpdateOpening(now);
                    break;

                case Stage.Summoned:
                    if (now - _stageStart >= _config.summonDelaySeconds)
                    {
                        Call();
                    }

                    break;

                case Stage.Calling:
                    UpdateCalling(now);
                    break;

                case Stage.Concert:
                    UpdateConcert();
                    break;

                case Stage.Coda:
                    if (now - _stageStart >= _config.codaSeconds)
                    {
                        LastWord();
                    }

                    break;

                case Stage.Courier:
                    UpdateCourier(now);
                    break;
            }
        }

        private void SetStage(Stage stage)
        {
            _stage = stage;
            _stageStart = Time.time;
        }

        // -------------------------------------------------------------------------------------------------
        // Arrival.
        // -------------------------------------------------------------------------------------------------

        private void UpdateOpening(float now)
        {
            if (_parcel != null && !_parcel.IsOpened)
            {
                return;
            }

            if (_openedAt < 0f)
            {
                _openedAt = now;
            }

            if (now - _openedAt >= GiftLid.FlightSeconds)
            {
                Summon();
            }
        }

        /// <summary>
        /// The choir appears where the player is not looking: in the depot, in the doorway of the
        /// customer room, at the back of somebody standing at the counter; anywhere else, behind
        /// whoever is watching. The doorway is a fixed spot on purpose - a spot worked out from the
        /// camera lands inside a wall the moment the camera is swung round as the lid comes off.
        /// </summary>
        private void Summon()
        {
            Transform viewer = Viewer();
            if (viewer == null)
            {
                SetStage(Stage.Idle);
                return;
            }

            Vector3 feet = ViewerFeet(viewer);
            Vector3 centre;
            float yaw;

            DepotGreyboxConfig greybox = _registry != null ? _registry.Greybox : null;
            if (_viewer == null && greybox != null)
            {
                // The door line runs along X; the room is on the +Z side of it, and so is the counter.
                centre = DepotGreyboxBuilder.CustomerRoomDoorway(greybox) + Vector3.forward * _config.choirDoorwayInset;
                centre.y = FloorHeight(centre, 0f);
                yaw = 0f;
            }
            else
            {
                Vector3 forward = Flat(viewer.forward);
                Vector3 eye = feet + Vector3.up * 0.9f;

                // Not through a wall. Whatever is behind the viewer within reach shortens the distance.
                float distance = _config.choirDistance;
                if (Physics.Raycast(eye, -forward, out RaycastHit wall, distance + 0.6f, ~0, QueryTriggerInteraction.Ignore)
                    && !IsOurs(wall.collider))
                {
                    distance = Mathf.Max(1.3f, wall.distance - 0.7f);
                }

                centre = feet - forward * distance;
                centre.y = FloorHeight(centre, feet.y);
                yaw = Quaternion.LookRotation(forward).eulerAngles.y;
            }

            if (!BuildChoir(centre, yaw, feet))
            {
                SetStage(Stage.Idle);
                return;
            }

            Hold(true);
            Duck(true);
            _hintShown = false;
            _hintSpent = false;
            SetStage(Stage.Summoned);
        }

        private ChoirSounds Sounds => _config != null ? _config.sounds : null;

        private void Call()
        {
            ChoirSounds sounds = Sounds;
            if (sounds != null && sounds.call != null && _lead != null)
            {
                Sfx.PlayAt(sounds.call, _lead.Centre, 1f, _config.voiceMinDistance, _config.voiceMaxDistance);
            }

            _lead?.Nod(1f, 0.5f);
            _lead?.Hop(_config.hopHeight * 0.7f);
            SetStage(Stage.Calling);
        }

        private void UpdateCalling(float now)
        {
            if (ChoirInView())
            {
                // Seen once is seen: the hint is spent for this playing whatever the camera does next.
                _hintSpent = true;
                ShowHint(false);
                StartConcert();
                return;
            }

            if (!_hintSpent && !_hintShown && now - _stageStart >= _config.hintSeconds)
            {
                ShowHint(true);
            }
        }

        /// <summary>
        /// Whether any of the cats is on screen. Deliberately loose - inside the frame with a margin,
        /// nothing about the crosshair - because the ask is "look round", not "aim".
        /// </summary>
        private bool ChoirInView()
        {
            Camera camera = ViewerCamera();
            if (camera == null)
            {
                return false;
            }

            foreach (GiftCat cat in _cats)
            {
                Vector3 v = camera.WorldToViewportPoint(cat.Centre);
                if (v.z > 0f && v.x > 0.08f && v.x < 0.92f && v.y > 0.05f && v.y < 0.95f)
                {
                    return true;
                }
            }

            return false;
        }

        // -------------------------------------------------------------------------------------------------
        // The song.
        // -------------------------------------------------------------------------------------------------

        private void StartConcert()
        {
            BuildNotes();
            BuildVoices();
            _clock = 0f;
            _motionNote = -1;
            _phrase = -1;

            for (int i = 0; i < _cats.Count; i++)
            {
                _cats[i].SetSway(i % 2 == 0 ? 1f : -1f);
            }

            SetStage(Stage.Concert);
        }

        /// <summary>
        /// Turns the tune into moments on the clock. Bars are counted from a pickup: the first two notes
        /// sit on the last beat of a bar that is otherwise silent, so the count starts two beats in.
        /// </summary>
        private void BuildNotes()
        {
            _notes.Clear();
            float beat = 60f / Mathf.Max(20f, _config.tempoBpm);
            float onset = 0f;
            float beatPosition = 2f;
            int phrase = 0;
            bool afterRest = false;

            GiftNote[] melody = _config.melody ?? new GiftNote[0];
            for (int i = 0; i < melody.Length; i++)
            {
                GiftNote note = melody[i];
                if (note.beats <= 0f)
                {
                    continue;
                }

                if (note.IsRest)
                {
                    afterRest = true;
                }
                else if (afterRest)
                {
                    phrase++;
                    afterRest = false;
                }

                float inBar = Mathf.Repeat(beatPosition, 3f);
                _notes.Add(new NoteEvent
                {
                    Midi = note.midi,
                    Onset = onset,
                    Seconds = note.beats * beat,
                    BarStart = inBar < 0.01f || inBar > 2.99f,
                    Phrase = phrase,
                    Showpiece = note.midi == _config.showpieceMidi
                });

                onset += note.beats * beat;
                beatPosition += note.beats;
            }

            for (int i = _notes.Count - 1; i >= 0; i--)
            {
                if (!_notes[i].IsRest)
                {
                    NoteEvent last = _notes[i];
                    last.Last = true;
                    _notes[i] = last;
                    _songEnd = last.Onset + last.Seconds;
                    break;
                }
            }
        }

        /// <summary>
        /// Every cat sings from the same recording unless the sounds asset offers others for the ones
        /// behind the lead. The lead recording is the one whose note is known; the others are taken to
        /// be at the same note, because a set of meows from one source usually is.
        /// </summary>
        private void BuildVoices()
        {
            ClearVoices();

            ChoirSounds sounds = Sounds;
            if (sounds == null || sounds.singing == null)
            {
                Debug.LogWarning("[BOXCO] No singing clip in the choir sounds, so the cats mime.", this);
                return;
            }

            int baseMidi = sounds.SingingMidi;

            for (int i = 0; i < _cats.Count; i++)
            {
                GiftCat cat = _cats[i];
                GiftVoice spec;
                AudioClip clip = sounds.singing;
                if (cat.IsLead)
                {
                    spec = _config.lead;
                }
                else if (_config.support != null && _config.support.Length > 0)
                {
                    int index = SupportIndex(cat);
                    spec = _config.support[index % _config.support.Length];
                    if (sounds.singingOthers != null && sounds.singingOthers.Length > 0)
                    {
                        AudioClip other = sounds.singingOthers[index % sounds.singingOthers.Length];
                        clip = other != null ? other : clip;
                    }
                }
                else
                {
                    continue;
                }

                var voice = new Voice { Cat = cat, Spec = spec, Clip = clip, BaseMidi = baseMidi };
                for (int p = 0; p < 2; p++)
                {
                    var host = new GameObject($"Voice{p}");
                    host.transform.SetParent(cat.transform, false);
                    host.transform.localPosition = new Vector3(0f, cat.Height * 0.5f, 0f);

                    var source = host.AddComponent<AudioSource>();
                    source.clip = clip;
                    source.playOnAwake = false;
                    source.loop = false;
                    source.spatialBlend = 1f;
                    source.rolloffMode = AudioRolloffMode.Linear;
                    source.minDistance = _config.voiceMinDistance;
                    source.maxDistance = _config.voiceMaxDistance;
                    source.dopplerLevel = 0f;
                    voice.Pair[p] = source;
                }

                _voices.Add(voice);
            }
        }

        private int SupportIndex(GiftCat cat)
        {
            int index = 0;
            foreach (GiftCat other in _cats)
            {
                if (other == cat)
                {
                    return index;
                }

                if (!other.IsLead)
                {
                    index++;
                }
            }

            return index;
        }

        private void ClearVoices()
        {
            foreach (Voice voice in _voices)
            {
                foreach (AudioSource source in voice.Pair)
                {
                    if (source != null)
                    {
                        Destroy(source.gameObject);
                    }
                }
            }

            _voices.Clear();
        }

        private void UpdateConcert()
        {
            _clock += Time.deltaTime;
            ScheduleNotes();
            DriveMotion();

            if (_clock >= _songEnd + 0.05f)
            {
                SetStage(Stage.Coda);
            }
        }

        /// <summary>
        /// Hands each voice its next notes as their onsets come within reach of the look-ahead.
        ///
        /// Every note is the voice's one clip shifted to pitch, and shifting stretches it - a note sung
        /// a fifth down lasts half as long again. So the note is cut at its own beat rather than left
        /// to run, which is also what keeps a real recording, dropped in later, in time.
        /// </summary>
        private void ScheduleNotes()
        {
            float slider = GameSettings.VolumeOf(AudioBus.Effects);

            foreach (Voice voice in _voices)
            {
                while (voice.Next < _notes.Count && _notes[voice.Next].Onset - _clock <= LookAheadSeconds)
                {
                    NoteEvent note = _notes[voice.Next];
                    voice.Next++;
                    if (note.IsRest)
                    {
                        continue;
                    }

                    AudioSource source = voice.Pair[voice.Flip];
                    voice.Flip ^= 1;

                    float semitones = note.Midi + voice.Spec.interval - voice.BaseMidi
                                      + voice.Spec.detuneCents / 100f;
                    float pitch = Mathf.Pow(2f, semitones / 12f);

                    double at = AudioSettings.dspTime + Mathf.Max(0.005f, note.Onset - _clock);
                    double sounding = source.clip.length / pitch;
                    double end = at + System.Math.Min(sounding, note.Seconds * 0.94f);

                    source.pitch = pitch;
                    source.volume = voice.Spec.volume * slider;
                    source.PlayScheduled(at);
                    source.SetScheduledEndTime(end);
                }
            }
        }

        private void DriveMotion()
        {
            while (_motionNote + 1 < _notes.Count && _notes[_motionNote + 1].Onset <= _clock)
            {
                _motionNote++;
                OnNote(_notes[_motionNote]);
            }
        }

        /// <summary>
        /// The choreography, note by note. Everyone nods on a note; the lead hops on the bar; the whole
        /// row leans the other way at each phrase; the high note gets a proper jump; and the last note
        /// gets everyone off the ground and the confetti out.
        /// </summary>
        private void OnNote(NoteEvent note)
        {
            if (note.IsRest)
            {
                return;
            }

            if (note.Phrase != _phrase)
            {
                _phrase = note.Phrase;
                for (int i = 0; i < _cats.Count; i++)
                {
                    float side = (i + _phrase) % 2 == 0 ? 1f : -1f;
                    _cats[i].SetSway(side);
                }
            }

            float nodSeconds = Mathf.Clamp(note.Seconds * 0.9f, 0.16f, 0.5f);
            foreach (GiftCat cat in _cats)
            {
                cat.Nod(cat.IsLead ? 1f : 0.55f, nodSeconds);
            }

            if (_lead != null)
            {
                if (note.Showpiece)
                {
                    _lead.Hop(_config.bigHopHeight, 0.46f);
                }
                else if (note.BarStart)
                {
                    _lead.Hop(_config.hopHeight, 0.3f);
                }
            }

            if (note.Last)
            {
                foreach (GiftCat cat in _cats)
                {
                    cat.Hop(_config.bigHopHeight * 0.8f, 0.42f);
                }

                if (_choirRoot != null && _registry != null && _registry.Theme != null)
                {
                    GiftChoirKit.ConfettiBurst(
                        _choirRoot.position + Vector3.up * _config.catHeight * 0.8f,
                        _registry.Theme, _config.choirRadius * 0.8f);
                }
            }
        }

        // -------------------------------------------------------------------------------------------------
        // After the last note.
        // -------------------------------------------------------------------------------------------------

        /// <summary>The cat with the letter speaks up, late, and then sets off with it.</summary>
        private void LastWord()
        {
            ChoirSounds sounds = Sounds;
            if (_courier != null)
            {
                if (sounds != null && sounds.final != null)
                {
                    Sfx.PlayAt(sounds.final, _courier.Centre, 1f, _config.voiceMinDistance, _config.voiceMaxDistance);
                }

                _courier.Nod(1.5f, 0.9f);
            }

            foreach (GiftCat cat in _cats)
            {
                cat.SetSway(0f);
            }

            _courierStep = 0;
            _courierStepAt = Time.time;
            SetStage(Stage.Courier);
        }

        /// <summary>Two short hops towards the player, and then the envelope is on offer.</summary>
        private void UpdateCourier(float now)
        {
            if (_courier == null)
            {
                Settle();
                return;
            }

            ChoirSounds sounds = Sounds;
            float bassWait = sounds != null && sounds.final != null ? sounds.final.length * 0.7f : 0.6f;
            float hop = _config.courierHopSeconds;

            switch (_courierStep)
            {
                case 0:
                    if (now - _courierStepAt >= bassWait)
                    {
                        HopCourier();
                        _courierStep = 1;
                        _courierStepAt = now;
                    }

                    break;

                case 1:
                    if (now - _courierStepAt >= hop + 0.22f)
                    {
                        HopCourier();
                        _courierStep = 2;
                        _courierStepAt = now;
                    }

                    break;

                default:
                    if (now - _courierStepAt >= hop + 0.1f)
                    {
                        Settle();
                    }

                    break;
            }
        }

        /// <summary>
        /// The first hop is the one off the box, so it has to clear the box's edge; the second is the
        /// short one on the floor. Both land on whatever the floor is there, never at box height.
        /// </summary>
        private void HopCourier()
        {
            Transform viewer = Viewer();
            Vector3 towards = viewer != null
                ? Flat(ViewerFeet(viewer) - _courier.transform.position)
                : _courier.transform.forward;

            float reach = _config.courierHopDistance;
            if (_courierStep == 0)
            {
                reach += _config.pedestalSize * (1f + _config.pedestalVariety) * 0.5f;
            }

            Vector3 target = _courier.transform.position + towards * reach;
            target.y = FloorHeight(target, _choirRoot != null ? _choirRoot.position.y : target.y);
            _courier.transform.rotation = Quaternion.LookRotation(towards);
            _courier.HopTo(target, _config.courierHopSeconds);
        }

        private void Settle()
        {
            _courier?.SetEnvelope(true);
            _firstReadingPending = true;
            SetStage(Stage.Calm);
        }

        // -------------------------------------------------------------------------------------------------
        // Afterwards: the letter, and the cats that stay.
        // -------------------------------------------------------------------------------------------------

        internal void OnCatInteract(GiftCat cat)
        {
            if (_stage != Stage.Calm)
            {
                return;
            }

            if (cat.IsCourier && cat.HasEnvelope)
            {
                OpenLetter();
                return;
            }

            if (cat.IsPettable)
            {
                cat.Pet();
                ChoirSounds sounds = Sounds;
                AudioClip clip = sounds != null ? (sounds.purr != null ? sounds.purr : sounds.singing) : null;
                if (clip != null)
                {
                    Sfx.PlayAt(clip, cat.Centre, 0.7f, _config.voiceMinDistance, _config.voiceMaxDistance, PetPitch(cat));
                }
            }
        }

        /// <summary>
        /// Each cat answers a stroke in its own key: the biggest lowest, the smallest highest, the rest
        /// spread between by size. Size rather than index, so the voice matches the body.
        /// </summary>
        private float PetPitch(GiftCat cat)
        {
            float smallest = float.MaxValue;
            float biggest = float.MinValue;
            foreach (GiftCat other in _cats)
            {
                smallest = Mathf.Min(smallest, other.Height);
                biggest = Mathf.Max(biggest, other.Height);
            }

            float rank = biggest - smallest > 0.001f ? (cat.Height - smallest) / (biggest - smallest) : 0.5f;
            float semitones = Mathf.Lerp(_config.petPitchSpreadSemitones * 0.5f, -_config.petPitchSpreadSemitones * 0.5f, rank);
            return Mathf.Pow(2f, semitones / 12f);
        }

        private void OpenLetter()
        {
            Transform viewer = Viewer();
            if (viewer == null)
            {
                return;
            }

            _letter = LetterMenu.Ensure(viewer.gameObject);
            _letter.Open(_config, Signature(), OnLetterClosed);
        }

        /// <summary>
        /// The first reading is part of the scene: the queue stays held until it is closed. Every reading
        /// after that is just a letter, and the day carries on around it.
        /// </summary>
        private void OnLetterClosed()
        {
            if (_firstReadingPending)
            {
                _firstReadingPending = false;
                Hold(false);
                Duck(false);
            }
        }

        private string Signature()
        {
            var names = new List<string>();
            if (_lead != null)
            {
                names.Add(_lead.Name);
            }

            foreach (GiftCat cat in _cats)
            {
                if (cat != _lead)
                {
                    names.Add(cat.Name);
                }
            }

            return names.Count > 0 ? "Хор: " + string.Join(", ", names) : string.Empty;
        }

        // -------------------------------------------------------------------------------------------------
        // Building the row.
        // -------------------------------------------------------------------------------------------------

        /// <summary>
        /// Stands the cats in a shallow arc at `centre`, open towards `yaw`, each on a box of its own -
        /// at floor level a cat this size is talking to the player's shins. Whoever is in the middle
        /// leads, whoever is on the right end carries the letter and gets the last word, and every
        /// one of the rest can be stroked.
        /// </summary>
        private bool BuildChoir(Vector3 centre, float yaw, Vector3? lookAt)
        {
            ClearChoir();

            GameObject[] models = _config.cats;
            if (models == null || models.Length == 0)
            {
                Debug.LogError("[BOXCO] The gift scene has no cat models assigned.", this);
                return false;
            }

            int count = Mathf.Clamp(_config.choirSize, 3, Mathf.Min(5, models.Length));
            VisualTheme theme = _registry != null ? _registry.Theme : null;
            if (theme == null)
            {
                return false;
            }

            _choirRoot = new GameObject("[Choir]").transform;
            _choirRoot.SetParent(transform, false);
            _choirRoot.SetPositionAndRotation(centre, Quaternion.Euler(0f, yaw, 0f));

            for (int i = 0; i < count; i++)
            {
                GameObject model = models[i % models.Length];
                if (model == null)
                {
                    continue;
                }

                // Sizes vary by a fixed pattern, not a roll: the same cat is the small one every time.
                float unit = ((i * 7919 + 104729) % 1000) / 999f;
                float scale = 1f + _config.sizeVariety * (unit - 0.5f) * 2f;

                float arc = _config.choirArcDegrees * Mathf.Deg2Rad;
                float angle = count > 1 ? arc * ((float)i / (count - 1) - 0.5f) : 0f;
                var local = new Vector3(
                    Mathf.Sin(angle) * _config.choirRadius,
                    0f,
                    -(1f - Mathf.Cos(angle)) * _config.choirRadius);

                // The box is the row's, not the cat's: a cat that hops off it leaves it standing.
                Transform pedestal = GiftChoirKit.Pedestal(
                    _choirRoot, theme, i, _config.pedestalSize, _config.pedestalVariety, out float standHeight);
                pedestal.localPosition = local;

                var host = new GameObject($"Cat {i}");
                host.transform.SetParent(_choirRoot, false);
                host.transform.localPosition = local + Vector3.up * standHeight;

                Vector3 face = lookAt.HasValue
                    ? Flat(lookAt.Value - host.transform.position)
                    : _choirRoot.forward;
                host.transform.rotation = Quaternion.LookRotation(face);

                var cat = host.AddComponent<GiftCat>();
                cat.Build(this, _config, theme, model, i, scale, i);
                cat.IsLead = i == count / 2;
                cat.IsCourier = i == count - 1;
                _cats.Add(cat);

                if (cat.IsLead)
                {
                    _lead = cat;
                }

                if (cat.IsCourier)
                {
                    _courier = cat;
                }
            }

            HangLamp(theme);
            HangGarland(theme);

            // Everyone can be stroked except the one holding the letter - its mouth is full.
            foreach (GiftCat cat in _cats)
            {
                cat.IsPettable = !cat.IsCourier;
            }

            return _cats.Count > 0;
        }

        /// <summary>The light over the middle of the row, pointing down. Just the light.</summary>
        private void HangLamp(VisualTheme theme)
        {
            Vector3 at = _choirRoot.position + Vector3.up * _config.lampHeight
                         + _choirRoot.forward * (-_config.choirRadius * 0.25f);

            Transform lamp = GiftChoirKit.Lamp(
                _choirRoot, _config.lampColor, _config.lampIntensity, _config.lampRange, _config.lampSpotAngle);
            lamp.position = at;
            lamp.rotation = Quaternion.identity;
        }

        /// <summary>The pennants, strung across the front of the row, a little below the lamp.</summary>
        private void HangGarland(VisualTheme theme)
        {
            if (string.IsNullOrEmpty(_config.garlandText))
            {
                return;
            }

            float width = _config.garlandWidth > 0.01f
                ? _config.garlandWidth
                : _config.choirRadius * 2f + 0.8f;

            Transform garland = GiftChoirKit.Garland(_choirRoot, theme, _config.garlandText, width, _config.garlandSag);
            garland.localPosition = new Vector3(0f, _config.garlandHeight, _config.garlandForward);

            // Turned to face the player: the pennants are laid out along +X, and from the counter side
            // +X is on the viewer's left, so unturned the word reads back to front.
            garland.localRotation = Quaternion.Euler(0f, 180f, 0f);
        }

        private void ClearChoir()
        {
            ClearVoices();
            _cats.Clear();
            _lead = null;
            _courier = null;

            if (_choirRoot != null)
            {
                Destroy(_choirRoot.gameObject);
                _choirRoot = null;
            }
        }

        // -------------------------------------------------------------------------------------------------
        // Borrowed things.
        // -------------------------------------------------------------------------------------------------

        private void Hold(bool held)
        {
            if (_holding == held)
            {
                return;
            }

            _holding = held;
            GameSession.Instance?.SetQueueHeld(held);
        }

        private void Duck(bool ducked)
        {
            if (_ducking == ducked)
            {
                return;
            }

            _ducking = ducked;
            AmbienceGate.Duck = ducked ? _config.ambienceDuck : 1f;
        }

        private void ShowHint(bool shown)
        {
            if (_hintShown == shown)
            {
                return;
            }

            _hintShown = shown;
            Transform viewer = Viewer();
            InteractionHud hud = viewer != null ? viewer.GetComponent<InteractionHud>() : null;
            if (hud != null)
            {
                hud.SetHint(shown ? _config.hintText : null);
            }
            else if (shown)
            {
                // No hud to put it on - the gallery - so the console gets it, which is enough to time it.
                Debug.Log($"[BOXCO] Hint: {_config.hintText}");
            }
        }

        // -------------------------------------------------------------------------------------------------
        // Whoever is watching.
        // -------------------------------------------------------------------------------------------------

        private Transform Viewer()
        {
            if (_viewer != null)
            {
                return _viewer;
            }

            NetworkPlayer player = NetworkPlayer.Local;
            return player != null ? player.transform : null;
        }

        private Camera ViewerCamera()
        {
            if (_viewerCamera != null)
            {
                return _viewerCamera;
            }

            Transform viewer = Viewer();
            Camera own = viewer != null ? viewer.GetComponentInChildren<Camera>() : null;
            return own != null ? own : Camera.main;
        }

        /// <summary>
        /// Where the viewer's feet are. A player's origin is on the floor; the gallery's visitor is a
        /// camera at eye height with nothing under it, so the floor is asked for.
        /// </summary>
        private static Vector3 ViewerFeet(Transform viewer)
        {
            if (viewer.GetComponent<NetworkPlayer>() != null)
            {
                return viewer.position;
            }

            Vector3 at = viewer.position;
            at.y = FloorHeight(at, at.y - 1.6f);
            return at;
        }

        private static bool IsOurs(Collider collider) =>
            collider.GetComponentInParent<NetworkPlayer>() != null
            || collider.GetComponentInParent<GiftCat>() != null;

        private static Vector3 Flat(Vector3 direction)
        {
            direction.y = 0f;
            return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
        }

        private static readonly RaycastHit[] FloorHits = new RaycastHit[8];

        /// <summary>
        /// The floor under a point: the nearest thing below that is not a cat or a player. Every hit
        /// is looked at rather than the first, because the first is quite often the cat's own hit box.
        /// </summary>
        private static float FloorHeight(Vector3 at, float fallback)
        {
            Vector3 from = at + Vector3.up * 1.5f;
            int count = Physics.RaycastNonAlloc(from, Vector3.down, FloorHits, 6f, ~0, QueryTriggerInteraction.Ignore);

            float best = float.MaxValue;
            float height = fallback;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = FloorHits[i];
                if (hit.distance < best && !IsOurs(hit.collider))
                {
                    best = hit.distance;
                    height = hit.point.y;
                }
            }

            return height;
        }
    }
}
