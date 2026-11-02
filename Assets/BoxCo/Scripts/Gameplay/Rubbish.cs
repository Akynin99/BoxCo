using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// One piece of rubbish, as the network sees it: the film off a pallet, and where it is - in
    /// somebody's hands or at its spawn/drop point. A released heap reads its physics pose from the session.
    /// </summary>
    public struct RubbishRecord
    {
        public ushort Number;

        /// <summary>Client id of whoever is carrying it, or -1.</summary>
        public int Carrier;

        public float X;
        public float Z;
        public float Yaw;

        public bool IsCarried => Carrier >= 0;
    }

    /// <summary>The mobile bin's pose and contents, kept by the host for every machine and late joins.</summary>
    public struct RubbishBinRecord
    {
        public byte Placed;
        public float X;
        public float Z;
        public float Yaw;
        public byte Fill;
    }

    /// <summary>
    /// The film off a pallet, lying about: the first thing the crew carry that is not a parcel.
    ///
    /// GDD v2.2 §04 makes the cut film a physical object on purpose - it goes to the bin or it stays
    /// on the floor, and left on the floor it is clutter that takes room a pallet could have used. So
    /// it is solid enough for the "is there floor here" test to bump into, and low enough to walk
    /// over, which is exactly what a heap of plastic on a warehouse floor is.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Rubbish : MonoBehaviour, IInteractable
    {
        public ushort Number { get; private set; }
        internal DroppedItemBody Body { get; private set; }

        public void Configure(ushort number)
        {
            Number = number;
            Body = gameObject.AddComponent<DroppedItemBody>();
        }

        public RubbishRecord Record
        {
            get
            {
                GameSession session = GameSession.Instance;
                if (session != null)
                {
                    foreach (RubbishRecord record in session.RubbishRecords)
                    {
                        if (record.Number == Number)
                        {
                            return record;
                        }
                    }
                }

                return default;
            }
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            RubbishRecord record = Record;
            if (record.IsCarried)
            {
                prompt = null;
                return false;
            }

            if (interactor.Carrier.IsCarrying || interactor.HandsBusy)
            {
                prompt = "Плёнка — нужны свободные руки";
                return true;
            }

            prompt = "[ЛКМ] Поднять плёнку";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (!Record.IsCarried && !interactor.Carrier.IsCarrying && !interactor.HandsBusy)
            {
                GameSession.Instance?.RequestTakeRubbish(Number);
            }
        }
    }

    /// <summary>
    /// The mobile bin holds waste, including spoiled parcels, until emptied at the outdoor skip.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RubbishBin : MonoBehaviour, IInteractable
    {
        public static RubbishBin Instance { get; private set; }

        private Transform _home;
        private Transform[] _contents;
        private Transform[] _marks;

        public void Configure(Transform home, Transform[] contents, Transform[] marks)
        {
            _home = home;
            _contents = contents;
            _marks = marks;
        }

        private void OnEnable() => Instance = this;

        private void OnDisable()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void LateUpdate()
        {
            GameSession session = GameSession.Instance;
            if (session == null || session.BinState.Placed == 0)
            {
                return;
            }

            RubbishBinRecord record = session.BinState;
            JackRecord jack = session.JackState;
            if (jack.Carries(JackLoadKind.RubbishBin, 0) && Jack.Instance != null)
            {
                if (transform.parent != Jack.Instance.Seat)
                {
                    transform.SetParent(Jack.Instance.Seat, false);
                }

                transform.SetLocalPositionAndRotation(jack.LocalSeat, Quaternion.Euler(0f, jack.LoadYaw, 0f));
            }
            else
            {
                if (transform.parent != _home)
                {
                    transform.SetParent(_home, false);
                }

                transform.localPosition = new Vector3(record.X, 0f, record.Z);
                transform.localRotation = Quaternion.Euler(0f, record.Yaw, 0f);
            }

            for (int i = 0; i < _contents.Length; i++)
            {
                bool visible = i < record.Fill;
                _contents[i].gameObject.SetActive(visible);
                _marks[i].gameObject.SetActive(visible);
            }
        }

        internal static bool DisposalPrompt(PlayerInteractor interactor, out string prompt)
        {
            Parcel parcel = interactor.Carrier.Carried;
            prompt = null;
            if (parcel == null) return false;
            prompt = !parcel.IsSpoiled ? "Целое выбрасывать незачем"
                : parcel.StackedCount > 0 ? "Сначала снять то, что сверху"
                : "[ЛКМ] Выбросить испорченную коробку";
            return true;
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            GameSession session = GameSession.Instance;
            bool full = session != null && session.Balance != null
                && session.BinState.Fill >= session.Balance.binCapacity;
            if (DisposalPrompt(interactor, out prompt))
            {
                if (full && interactor.Carrier.Carried.IsSpoiled && interactor.Carrier.Carried.StackedCount == 0)
                    prompt = "Бак полон — к уличному контейнеру";
                return true;
            }
            prompt = interactor.CarriedRubbish == null ? "Контейнер для мусора"
                : full ? "Бак полон — к уличному контейнеру"
                : "[ЛКМ] Бросить плёнку в бак";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            Parcel parcel = interactor.Carrier.Carried;
            if (parcel != null)
            {
                GameSession.Instance?.RequestUtilise(parcel, false);
                return;
            }
            Rubbish carried = interactor.CarriedRubbish;
            if (carried != null)
            {
                GameSession.Instance?.RequestBinRubbish(carried.Number, false);
            }
        }
    }

    /// <summary>
    /// The large skip outdoors by the unloading yard (prototype scene §6.1): the final point for rubbish.
    /// It accepts carried film and spoiled parcels, empties the mobile bin, and takes grounded empty pallets.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SkipBin : MonoBehaviour, IInteractable
    {
        public static SkipBin Instance { get; private set; }
        private void OnEnable() => Instance = this;
        private void OnDisable() { if (Instance == this) Instance = null; }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            if (RubbishBin.DisposalPrompt(interactor, out prompt)) return true;
            if (interactor.CarriedRubbish != null)
            {
                prompt = "[ЛКМ] Выбросить плёнку";
                return true;
            }

            GameSession session = GameSession.Instance;
            if (session != null && session.BinAtSkip(interactor.transform.position))
            {
                prompt = session.BinState.Fill > 0
                    ? "[ЛКМ] Опустошить бак"
                    : "Бак пуст";
                return true;
            }

            Pallet pallet = session?.GroundPalletAtSkip(interactor.transform.position);
            if (pallet != null)
            {
                prompt = pallet.IsEmpty
                    ? "[ЛКМ] Выбросить пустой паллет"
                    : "Паллет с коробками не выбросить";
                return true;
            }

            prompt = interactor.NearbyLiftedPallet != null
                ? "Сначала опустите паллет на землю"
                : "Большой контейнер для мусора";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            Parcel parcel = interactor.Carrier.Carried;
            if (parcel != null)
            {
                GameSession.Instance?.RequestUtilise(parcel, true);
                return;
            }
            Rubbish heap = interactor.CarriedRubbish;
            if (heap != null)
            {
                GameSession.Instance?.RequestBinRubbish(heap.Number, true);
                return;
            }

            GameSession session = GameSession.Instance;
            if (session != null && session.BinAtSkip(interactor.transform.position))
            {
                session.RequestEmptyBin();
                return;
            }

            Pallet pallet = session?.GroundPalletAtSkip(interactor.transform.position);
            if (pallet != null && pallet.IsEmpty)
            {
                session.RequestDisposePallet(pallet.Number);
            }
        }
    }

    /// <summary>
    /// Keeps the local rubbish matching the session's list, the same way the pallet and puddle
    /// keepers do: a reconcile every frame on every machine, no callbacks, nothing special for a
    /// late joiner. Carried rubbish rides the carrier's hand; the rest lies where the host said.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RubbishKeeper : MonoBehaviour
    {
        public static RubbishKeeper Instance { get; private set; }

        private readonly Dictionary<ushort, Rubbish> _built = new Dictionary<ushort, Rubbish>();
        private readonly List<ushort> _stale = new List<ushort>();

        private void OnEnable() => Instance = this;

        private void OnDisable()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public Rubbish Find(ushort number) => _built.TryGetValue(number, out Rubbish rubbish) ? rubbish : null;

        private void Update()
        {
            GameSession session = GameSession.Instance;
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            if (session == null || registry == null || registry.Greybox == null || registry.Theme == null)
            {
                return;
            }

            foreach (RubbishRecord record in session.RubbishRecords)
            {
                if (!_built.TryGetValue(record.Number, out Rubbish rubbish) || rubbish == null)
                {
                    rubbish = Build(record, registry);
                    _built[record.Number] = rubbish;
                }

                Place(rubbish, record, registry.Greybox, session);
            }

            _stale.Clear();
            foreach (KeyValuePair<ushort, Rubbish> entry in _built)
            {
                if (!session.HasRubbish(entry.Key))
                {
                    _stale.Add(entry.Key);
                }
            }

            foreach (ushort number in _stale)
            {
                Rubbish rubbish = _built[number];
                _built.Remove(number);
                if (rubbish != null)
                {
                    Destroy(rubbish.gameObject);
                }
            }
        }

        private void Place(Rubbish rubbish, RubbishRecord record, DepotGreyboxConfig greybox, GameSession session)
        {
            if (!record.IsCarried && session.TryGetDropped(record.Number, out DroppedPose pose))
            {
                rubbish.Body.ShowLoose(pose, session.IsServerStarted);
                return;
            }
            rubbish.Body.StopLoose();
            Collider probe = rubbish.GetComponent<Collider>();

            if (record.IsCarried)
            {
                NetworkPlayer carrier = NetworkPlayer.Find(record.Carrier);
                Transform hand = carrier != null && carrier.Carrier != null ? carrier.Carrier.Hand : null;
                if (hand != null)
                {
                    if (rubbish.transform.parent != hand)
                    {
                        rubbish.transform.SetParent(hand, false);
                    }

                    rubbish.transform.localPosition = greybox.rubbishHandOffset;
                    rubbish.transform.localRotation = Quaternion.identity;

                    // Not something to aim at while it is in somebody's arms - least of all their own.
                    if (probe != null)
                    {
                        probe.enabled = false;
                    }

                    return;
                }
            }

            if (rubbish.transform.parent != transform)
            {
                rubbish.transform.SetParent(transform, false);
            }

            rubbish.transform.localPosition = new Vector3(record.X, 0f, record.Z);
            rubbish.transform.localRotation = Quaternion.Euler(0f, record.Yaw, 0f);
            if (probe != null)
            {
                probe.enabled = true;
            }
        }

        private Rubbish Build(RubbishRecord record, DefinitionRegistry registry)
        {
            Transform heap = ToolKit.FilmHeap(transform, registry.Theme, registry.Greybox.palletFilmColor, record.Number);
            heap.name = $"Rubbish_{record.Number}";

            var rubbish = heap.gameObject.AddComponent<Rubbish>();
            rubbish.Configure(record.Number);
            return rubbish;
        }
    }

    /// <summary>Builds the bin, in the bay where the pallets come in.</summary>
    public static class RubbishBinBuilder
    {
        public static void Build(Transform root, DepotGreyboxConfig config, VisualTheme theme, Vector3 at)
        {
            var bin = new GameObject("RubbishBin").transform;
            bin.SetParent(root, false);
            bin.localPosition = at;

            Material body = MaterialKit.Matte(theme.paintGreen);
            Material rim = MaterialKit.Matte(theme.metalDark);

            float baseHeight = config.palletBaseHeight;
            PartKit.Box(bin, "PalletBase", new Vector3(0f, baseHeight * 0.5f, 0f),
                new Vector3(config.binPalletSize.x, baseHeight, config.binPalletSize.y),
                MaterialKit.Matte(config.palletBaseColor), 0.02f);
            var vessel = new GameObject("Vessel").transform;
            vessel.SetParent(bin, false);
            vessel.localPosition = Vector3.up * baseHeight;

            PartKit.Box(vessel, "Body", new Vector3(0f, 0.55f, 0f), new Vector3(0.9f, 1.1f, 0.7f), body, 0.03f);
            PartKit.Box(vessel, "Rim", new Vector3(0f, 1.12f, 0f), new Vector3(0.96f, 0.05f, 0.76f), rim);
            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Cylinder(vessel, "Wheel", new Vector3(s * 0.38f, 0.08f, -0.3f), 0.08f, 0.06f, rim, 8)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }

            BalanceConfig balance = GameContext.Instance != null ? GameContext.Instance.Registry?.Balance : null;
            int capacity = balance != null ? Mathf.Max(1, balance.binCapacity) : 5;
            var contents = new Transform[capacity];
            var marks = new Transform[capacity];
            Material mark = MaterialKit.Matte(theme.label);
            float step = 0.9f / capacity;
            for (int i = 0; i < contents.Length; i++)
            {
                Transform heap = ToolKit.FilmHeap(vessel, theme, config.palletFilmColor, i + 1);
                heap.localPosition = new Vector3(0f, 0.16f + i * step, 0f);
                heap.localScale = Vector3.one * 0.58f;
                heap.GetComponent<Collider>().enabled = false;
                heap.gameObject.SetActive(false);
                contents[i] = heap;

                GameObject stripe = PartKit.Box(vessel, "FillMark",
                    new Vector3(0f, 0.22f + i * step, -0.361f),
                    new Vector3(0.62f, 0.055f, 0.012f), mark);
                stripe.SetActive(false);
                marks[i] = stripe.transform;
            }

            var probe = bin.gameObject.AddComponent<BoxCollider>();
            probe.center = new Vector3(0f, baseHeight + 0.6f, 0f);
            probe.size = new Vector3(0.96f, 1.2f, 0.76f);

            bin.gameObject.AddComponent<RubbishBin>().Configure(root, contents, marks);
            bin.gameObject.AddComponent<JackLoad>().Configure(JackLoadKind.RubbishBin, 0,
                new Vector3(config.binPalletSize.x, baseHeight + 1.2f, config.binPalletSize.y));
        }
    }
}
