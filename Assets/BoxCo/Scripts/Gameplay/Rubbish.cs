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
    /// somebody's hands or on the floor. Nothing about what it looks like travels; the heap is built
    /// by every machine from these five numbers, the way a pallet or a puddle is.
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

        public void Configure(ushort number)
        {
            Number = number;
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
    /// The bin: the one place rubbish stops existing. Anything carried to it is gone; nothing is
    /// paid and nothing is counted, because tidiness is its own reward and the mess was its own cost.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RubbishBin : MonoBehaviour, IInteractable
    {
        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            prompt = interactor.CarriedRubbish != null
                ? "[ЛКМ] Выбросить плёнку"
                : "Контейнер для мусора";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            Rubbish carried = interactor.CarriedRubbish;
            if (carried != null)
            {
                GameSession.Instance?.RequestBinRubbish(carried.Number);
            }
        }
    }

    /// <summary>
    /// The large skip outdoors by the unloading yard (prototype scene §6.1): the final point for rubbish.
    /// A heap of film carried to it is gone, and so is an empty pallet wheeled up on the jack - the two
    /// things the depot has to get rid of that no bin inside will take.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SkipBin : MonoBehaviour, IInteractable
    {
        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            if (interactor.CarriedRubbish != null)
            {
                prompt = "[ЛКМ] Выбросить плёнку";
                return true;
            }

            Pallet pallet = interactor.CarriedPallet;
            if (pallet != null)
            {
                prompt = pallet.IsEmpty
                    ? "[ЛКМ] Выбросить пустой паллет"
                    : "Паллет с коробками не выбросить";
                return true;
            }

            prompt = "Большой контейнер для мусора";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            Rubbish heap = interactor.CarriedRubbish;
            if (heap != null)
            {
                GameSession.Instance?.RequestBinRubbish(heap.Number);
                return;
            }

            Pallet pallet = interactor.CarriedPallet;
            if (pallet != null && pallet.IsEmpty)
            {
                GameSession.Instance?.RequestDisposePallet(pallet.Number);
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

                Place(rubbish, record, registry.Greybox);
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

        private void Place(Rubbish rubbish, RubbishRecord record, DepotGreyboxConfig greybox)
        {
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

            PartKit.Box(bin, "Body", new Vector3(0f, 0.55f, 0f), new Vector3(0.9f, 1.1f, 0.7f), body, 0.03f);
            PartKit.Box(bin, "Rim", new Vector3(0f, 1.12f, 0f), new Vector3(0.96f, 0.05f, 0.76f), rim);
            foreach (int s in new[] { -1, 1 })
            {
                PartKit.Cylinder(bin, "Wheel", new Vector3(s * 0.38f, 0.08f, -0.3f), 0.08f, 0.06f, rim, 8)
                    .transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }

            var probe = bin.gameObject.AddComponent<BoxCollider>();
            probe.center = new Vector3(0f, 0.6f, 0f);
            probe.size = new Vector3(0.96f, 1.2f, 0.76f);

            bin.gameObject.AddComponent<RubbishBin>();
        }
    }
}
