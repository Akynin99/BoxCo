using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>Which way the cargo is meant to move at the window.</summary>
    public enum CustomerErrand : byte
    {
        /// <summary>Here to collect the parcel that was born theirs.</summary>
        Collect = 0,

        /// <summary>Here to hand in returns, which leave on the evening vehicle.</summary>
        Bring = 1
    }

    /// <summary>
    /// One person at a service window.
    ///
    /// A client is planned, never rolled: they exist because a parcel on some pallet is theirs, so asking
    /// for something the depot never had is impossible by construction (GDD v2 §05). They never come
    /// inside, they never walk anywhere but their queue slot, and they have no patience meter - the day
    /// is a finite list, not a race.
    ///
    /// Neither errand needs a keypress. A collector reads the code off whatever lands on the counter and
    /// takes their parcel or does not; a bringer puts theirs down and waits for the counter to be
    /// cleared. The one button is E - the player's own refusal, which is a decision, not a transaction.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Customer : NetworkBehaviour, IInteractable
    {
        private readonly SyncVar<byte> _errand = new SyncVar<byte>((byte)CustomerErrand.Collect);
        private readonly SyncVar<int> _windowIndex = new SyncVar<int>(0);
        private readonly SyncVar<int> _queueSlot = new SyncVar<int>(0);

        /// <summary>Collect: the parcel they are owed. Bring: nothing, theirs do not exist yet.</summary>
        private readonly SyncVar<int> _parcelObjectId = new SyncVar<int>(-1);

        /// <summary>
        /// Collect: the code off their slip, carried by the client themself. Read from here rather than
        /// from the parcel, because the prompt must work on a machine the parcel has not reached yet.
        /// </summary>
        private readonly SyncVar<short> _zone = new SyncVar<short>(0);
        private readonly SyncVar<short> _number = new SyncVar<short>(0);

        /// <summary>Bring: how many boxes they turned up with, for the prompt.</summary>
        private readonly SyncVar<byte> _bringCount = new SyncVar<byte>(0);

        /// <summary>
        /// Here to hand over the wrapped parcel, and not to be turned away.
        ///
        /// Replicated because the prompt has to know: a client who cannot be refused must not be offered
        /// the key that refuses them, and the prompt is drawn on the machine that is looking at them.
        /// </summary>
        private readonly SyncVar<bool> _special = new SyncVar<bool>(false);

        /// <summary>
        /// Their parcel no longer exists - binned, most likely. Replicated rather than worked out on
        /// each machine, because a client that has not been told about the despawn yet would otherwise
        /// show a person waiting patiently for a box the host knows is gone.
        /// </summary>
        private readonly SyncVar<bool> _parcelGone = new SyncVar<bool>(false);

        private bool _placed;
        private Vector3 _approachFrom;

        // Host only. What is still in their arms, and what they have put down and not seen collected yet.
        private readonly List<ParcelSpec> _undropped = new List<ParcelSpec>();
        private readonly List<int> _dropped = new List<int>();

        public CustomerErrand Errand => (CustomerErrand)_errand.Value;
        public int WindowIndex => _windowIndex.Value;
        public int QueueSlot => _queueSlot.Value;

        /// <summary>Host side: which parcel this client is owed, or null once it has gone.</summary>
        public Parcel Wanted => SurfaceRegistry.FindParcel(_parcelObjectId.Value);

        /// <summary>
        /// Standing in their place rather than still walking to it.
        ///
        /// This is what paces the queue. The next person sets off when the one in front of them has
        /// arrived, so the stream of clients is spaced by how long it takes to walk in - never by a
        /// countdown, which is the one thing GDD v2 forbids outright.
        ///
        /// Derived from the position every machine already computes for itself rather than replicated:
        /// only the host reads it, to decide when to send the next person out.
        /// </summary>
        public bool HasArrived
        {
            get
            {
                DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
                if (registry == null || registry.Greybox == null || !_placed)
                {
                    return false;
                }

                Vector3 stand = DepotGreyboxBuilder.CustomerStand(
                    registry.Greybox, _windowIndex.Value, _queueSlot.Value);

                // Flat distance: the stand is on the floor and the customer's own origin is too, but a
                // height difference would otherwise keep somebody "walking" forever.
                Vector3 here = transform.position;
                return (new Vector2(here.x - stand.x, here.z - stand.z)).sqrMagnitude < 0.04f;
            }
        }

        /// <summary>Host side: the returns they have not managed to put on the counter yet.</summary>
        internal List<ParcelSpec> Undropped => _undropped;

        /// <summary>Host side: ids of the parcels they put down that are still sitting there.</summary>
        internal List<int> Dropped => _dropped;

        /// <summary>Called on the server before spawning, so the errand arrives with the person.</summary>
        public void ServerInitialize(
            CustomerErrand errand, int windowIndex, int queueSlot,
            int parcelObjectId, short zone, short number, int bringCount, bool special = false)
        {
            _special.Value = special;
            _errand.Value = (byte)errand;
            _windowIndex.Value = windowIndex;
            _queueSlot.Value = queueSlot;
            _parcelObjectId.Value = parcelObjectId;
            _zone.Value = zone;
            _number.Value = number;
            _bringCount.Value = (byte)Mathf.Clamp(bringCount, 0, 255);
        }

        /// <summary>Whether the host has already worked out that their parcel is not coming.</summary>
        public bool ToldParcelGone => _parcelGone.Value;

        /// <summary>Host side: there is nothing left in the depot for this person.</summary>
        public void ServerMarkParcelGone()
        {
            _parcelGone.Value = true;
        }

        /// <summary>Host side: someone ahead in the queue left, so shuffle up.</summary>
        public void ServerSetQueueSlot(int slot)
        {
            _queueSlot.Value = slot;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            PlaceAtWindow();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            PlaceAtWindow();
        }

        private void Update()
        {
            // Cheap enough to just follow the value: the queue moves a handful of times a day, and watching
            // for the change would cost more code than reading it.
            PlaceAtWindow();
        }

        private static Vector3 StepTowards(Vector3 current, Vector3 target, float speed)
        {
            var flatCurrent = new Vector3(current.x, target.y, current.z);
            return Vector3.MoveTowards(flatCurrent, target, speed * Time.deltaTime);
        }

        /// <summary>
        /// Stands the client where the queue says, computed from the same config the window was built from.
        /// Nothing about the position replicates - only the slot does - so a machine cannot be looking at a
        /// person standing somewhere the host does not think they are.
        /// </summary>
        private void PlaceAtWindow()
        {
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            if (registry == null || registry.Greybox == null)
            {
                return;
            }

            Vector3 stand = DepotGreyboxBuilder.CustomerStand(registry.Greybox, _windowIndex.Value, _queueSlot.Value);
            transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            if (!_placed)
            {
                _placed = true;
                CustomerBodyBuilder.Build(transform, Errand);
                gameObject.name = $"Customer_{Errand}";

                // Appears out on the street and walks in, rather than blinking into the queue.
                _approachFrom = stand + Vector3.forward * registry.Greybox.customerApproachDistance;
                transform.position = _approachFrom;
                return;
            }

            float speed = registry.Balance != null ? registry.Balance.customerWalkSpeed : 1.6f;
            transform.position = StepTowards(transform.position, stand, speed);
        }

        // -------------------------------------------------------------------------------------------------
        // Interaction. The client is the thing you act on; the counter is only where the parcel sits.
        // -------------------------------------------------------------------------------------------------

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            if (_queueSlot.Value != 0)
            {
                prompt = "Ждёт своей очереди";
                return true;
            }

            if (_special.Value)
            {
                // No [E] offered, because there is none to press. Sending this one away would take the
                // parcel with them - a dismissed client leaves with whatever of theirs is still on the
                // counter - and that is a thing the crew must not be able to do by reflex.
                prompt = "Оставляет что-то на стойке";
                return true;
            }

            if (Errand == CustomerErrand.Bring)
            {
                prompt = $"Сдаёт возвраты: {_bringCount.Value} шт.     [E] Выпроводить";
                return true;
            }

            if (_parcelGone.Value)
            {
                prompt = $"Ждёт {WantedCode()} — этой посылки в депо нет     [E] Отказать (репутация)";
                return true;
            }

            // The only thing to press is the one that admits defeat. Collecting is settled by what lands on
            // the counter; all this can do is name what would settle it, or refuse them.
            prompt = $"Ждёт {WantedCode()}     [E] Отказать (репутация)";
            return true;
        }

        /// <summary>
        /// Nothing to do. A client is something to read rather than something to press: what settles either
        /// errand is what is on the counter, and the prompt above is the whole interaction.
        /// </summary>
        public void Interact(PlayerInteractor interactor)
        {
        }

        /// <summary>The code as the client says it, read off their own slip.</summary>
        public string WantedCode()
        {
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            string zone = registry != null && registry.Greybox != null
                ? registry.Greybox.ZoneLabel(_zone.Value)
                : "??";

            return $"{zone}-{_number.Value:0000}";
        }

        /// <summary>
        /// The player's refusal. Costs reputation for a collector; a bringer is simply seen out. Cannot
        /// be taken back, which is why it is its own key and not the interact button.
        /// </summary>
        public bool CanBeRefused => !_special.Value;

        public void RequestRefuse()
        {
            if (_queueSlot.Value == 0 && CanBeRefused)
            {
                ServerRequestRefuse();
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestRefuse(NetworkConnection sender = null)
        {
            GameSession.Instance?.ServerRefuseCustomer(this, sender != null ? sender.ClientId : -1);
        }
    }
}
