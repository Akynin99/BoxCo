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
        /// <summary>Here to collect a parcel that is somewhere in this depot.</summary>
        Collect = 0,

        /// <summary>Here to post one, addressed to a town the truck goes to.</summary>
        Post = 1
    }

    /// <summary>
    /// One person at a service window.
    ///
    /// They never come inside and they never walk anywhere: a customer stands at their place in the queue and
    /// is served through the hole in the wall. That is not a shortcut around pathfinding so much as what the
    /// window is for - the depot's outside wall is the boundary of the game, and a queue that shuffles is a
    /// problem for a milestone that has an animator.
    ///
    /// Neither errand needs a keypress. A collector reads the code off whatever lands on the counter and
    /// takes their parcel or does not; a poster puts theirs down and waits for the counter to be cleared.
    /// The window is a place where things are put and taken, and pressing a key at a person to make that
    /// happen was ceremony on top of an exchange that can see itself.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Customer : NetworkBehaviour, IInteractable
    {
        private readonly SyncVar<byte> _errand = new SyncVar<byte>((byte)CustomerErrand.Collect);
        private readonly SyncVar<int> _windowIndex = new SyncVar<int>(0);
        private readonly SyncVar<int> _queueSlot = new SyncVar<int>(0);
        private readonly SyncVar<uint> _patienceEndTick = new SyncVar<uint>(0);

        /// <summary>Collect: the parcel they are owed. Post: nothing, it does not exist yet.</summary>
        private readonly SyncVar<int> _parcelObjectId = new SyncVar<int>(-1);

        /// <summary>Collect: the type being asked for, which is what puts a sector letter on the slip.</summary>
        private readonly SyncVar<int> _definitionIndex = new SyncVar<int>(-1);

        /// <summary>Post: every type they are carrying, so a prompt can say what is about to appear.</summary>
        private readonly SyncList<int> _postedTypes = new SyncList<int>();

        /// <summary>Collect: the number on their slip. Post: unused, the parcel has no code yet.</summary>
        private readonly SyncVar<int> _pickupCode = new SyncVar<int>(0);

        private bool _placed;
        private Vector3 _approachFrom;

        // Host only. What is still in their arms, and what they have put down and not seen collected yet.
        private readonly List<int> _undropped = new List<int>();
        private readonly List<int> _dropped = new List<int>();

        public CustomerErrand Errand => (CustomerErrand)_errand.Value;
        public int WindowIndex => _windowIndex.Value;
        public int QueueSlot => _queueSlot.Value;

        /// <summary>Host side: which parcel this customer is owed, or null once it has gone.</summary>
        public Parcel Wanted => SurfaceRegistry.FindParcel(_parcelObjectId.Value);

        /// <summary>Host side: types they have not managed to put on the counter yet.</summary>
        internal List<int> Undropped => _undropped;

        /// <summary>Host side: ids of the parcels they put down that are still sitting there.</summary>
        internal List<int> Dropped => _dropped;

        /// <summary>How many parcels they turned up with. Zero for a collector.</summary>
        public int PostedCount => _postedTypes.Count;

        public float SecondsLeft
        {
            get
            {
                uint now = TimeManager.Tick;
                uint end = _patienceEndTick.Value;
                return now >= end ? 0f : (float)((end - now) * TimeManager.TickDelta);
            }
        }

        /// <summary>Called on the server before spawning, so the errand arrives with the customer.</summary>
        public void ServerInitialize(
            CustomerErrand errand, int windowIndex, int queueSlot, uint patienceEndTick,
            int parcelObjectId, int definitionIndex, int pickupCode, List<int> postedTypes)
        {
            _errand.Value = (byte)errand;
            _windowIndex.Value = windowIndex;
            _queueSlot.Value = queueSlot;
            _patienceEndTick.Value = patienceEndTick;
            _parcelObjectId.Value = parcelObjectId;
            _definitionIndex.Value = definitionIndex;
            _pickupCode.Value = pickupCode;

            _postedTypes.Clear();
            _undropped.Clear();
            if (postedTypes == null)
            {
                return;
            }

            foreach (int type in postedTypes)
            {
                _postedTypes.Add(type);
                _undropped.Add(type);
            }
        }

        /// <summary>
        /// Host side: gives back time that did not happen. A solo host can stop the world, and a customer
        /// who was patient before a pause has to be exactly as patient after it.
        /// </summary>
        internal void ServerAddPatience(uint ticks)
        {
            _patienceEndTick.Value += ticks;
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
            // Cheap enough to just follow the value: the queue moves a handful of times a shift, and watching
            // for the change would cost more code than reading it.
            PlaceAtWindow();
        }

        /// <summary>
        /// Walks towards whichever slot the queue says this customer belongs in.
        ///
        /// Pure presentation, run on every machine from a slot that already replicates. Nobody has to agree
        /// about a customer's exact position mid-stride - only about where they are queueing - so the walk
        /// costs nothing on the wire and a client that joins late simply sees them already standing there.
        /// </summary>
        private static Vector3 StepTowards(Vector3 current, Vector3 target, float speed)
        {
            var flatCurrent = new Vector3(current.x, target.y, current.z);
            return Vector3.MoveTowards(flatCurrent, target, speed * Time.deltaTime);
        }

        /// <summary>
        /// Stands the customer where the queue says, computed from the same config the window was built from.
        /// Nothing about the position replicates - only the slot does - so a client cannot be looking at a
        /// customer standing somewhere the host does not think they are.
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
        // Interaction. The customer is the thing you act on; the counter is only where the parcel sits.
        // -------------------------------------------------------------------------------------------------

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            if (_queueSlot.Value != 0)
            {
                prompt = "Waiting their turn";
                return true;
            }

            if (Errand == CustomerErrand.Post)
            {
                prompt = $"Posting {PostedCount} to {PostedTown()}     [E] Refuse it";
                return true;
            }

            // The only thing to press is the one that admits defeat. Collecting is settled by what lands on
            // the counter; all this can do is name what would settle it, or send them home.
            prompt = $"Waiting for {WantedCode()}     [E] Send them away";
            return true;
        }

        /// <summary>
        /// Nothing to do. A customer is something to read rather than something to press: what settles either
        /// errand is what is on the counter, and the prompt above is the whole interaction.
        /// </summary>
        public void Interact(PlayerInteractor interactor)
        {
        }

        /// <summary>
        /// The code as the customer says it: the sector letter and their number.
        ///
        /// Read off the slip rather than off the parcel. The customer knows their code whether or not the box
        /// exists on this machine, and a client that has not been told about the parcel yet must still be
        /// able to show what is being asked for.
        /// </summary>
        public string WantedCode()
        {
            ParcelDefinition definition = ErrandDefinition();
            string letter = definition != null && definition.Destination != null
                ? definition.Destination.Letter
                : "?";

            return $"{letter}-{_pickupCode.Value:00}";
        }

        /// <summary>
        /// Tells them there is nothing to be done for them today.
        ///
        /// Worth having because a parcel can genuinely be gone - sent to the wrong town, blown up in the
        /// depot, buried under a tower nobody has time to unpick - and a queue where the front of it can
        /// never be cleared is a queue that eats the whole shift behind it.
        /// </summary>
        public void RequestTurnAway()
        {
            if (_queueSlot.Value == 0)
            {
                ServerRequestTurnAway();
            }
        }

        [ServerRpc(RequireOwnership = false)]
        private void ServerRequestTurnAway(NetworkConnection sender = null)
        {
            GameSession.Instance?.ServerTurnAwayCustomer(this, sender != null ? sender.ClientId : -1);
        }

        /// <summary>The type a collector is asking for. Meaningless for a poster, who brought several.</summary>
        public ParcelDefinition ErrandDefinition()
        {
            return Lookup(_definitionIndex.Value);
        }

        /// <summary>The type at one place in a poster's armful.</summary>
        public ParcelDefinition PostedType(int index)
        {
            return index >= 0 && index < _postedTypes.Count ? Lookup(_postedTypes[index]) : null;
        }

        /// <summary>
        /// Where a poster's parcels are going. They are all rolled against the same truck route, so the first
        /// one names the errand well enough for a prompt.
        /// </summary>
        public string PostedTown()
        {
            ParcelDefinition first = PostedType(0);
            return first != null && first.Destination != null ? first.Destination.DisplayName : "away";
        }

        private static ParcelDefinition Lookup(int definitionIndex)
        {
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            return registry != null && definitionIndex >= 0 ? registry.GetParcel(definitionIndex) : null;
        }
    }
}
