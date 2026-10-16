using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Holds at most one parcel and turns intent into a request.
    ///
    /// It no longer changes anything itself. Each <c>RequestX</c> asks the host, the host runs the very same
    /// <c>CanX</c> as its validation, and the parcel's replicated placement is what moves the box on every
    /// machine including this one. The local check stays only to avoid asking for something obviously
    /// impossible - it is a prediction of the answer, never the answer.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ParcelCarrier : MonoBehaviour
    {
        [Tooltip("Transform the carried parcel hangs off. The player root, never the camera: the camera " +
                 "pitches when the player looks up or down, and a carried box would tilt with it.")]
        [SerializeField] private Transform handParent;

        [SerializeField] private Vector3 handLocalPosition = new Vector3(0.35f, 0.8f, 0.8f);

        [Tooltip("Where the box goes while a throw is being wound up: centred in front of the player, " +
                 "where the power bar across it can be read (GDD v2.1 §10.1).")]
        [SerializeField] private Vector3 chargeLocalPosition = new Vector3(0f, 1.2f, 0.95f);

        [Tooltip("Degrees of turn per pixel of mouse movement while inspecting. Independent of the look " +
                 "sensitivity: turning a box over and turning your head are different gestures.")]
        [SerializeField] private float inspectSensitivity = 0.4f;

        private Transform _hand;
        private Transform _eye;
        private Transform _arm;
        private ToolBelt _tools;
        private ThrowGauge _gauge;
        private BalanceConfig _balance;
        private float _chargeStartedAt = -1f;

        public Parcel Carried { get; private set; }
        public bool IsCarrying => Carried != null;

        /// <summary>Where a carried parcel hangs. Other machines need it to show what this player holds.</summary>
        public Transform Hand => _hand;

        /// <summary>
        /// Shorter than this and the drop key is a release, not a throw (§10). Read off the balance so it
        /// can be tuned after the tests the GDD asks for.
        /// </summary>
        private float TapSeconds => _balance != null ? Mathf.Max(0.05f, _balance.dropTapSeconds) : 0.25f;

        /// <summary>
        /// True while a throw is being wound up: the key has been held past a tap. Until then nothing is
        /// shown, so a tap never flashes the box across the screen and back.
        /// </summary>
        public bool IsCharging =>
            _chargeStartedAt >= 0f && IsCarrying && Time.unscaledTime - _chargeStartedAt >= TapSeconds;

        /// <summary>How far the wind-up has got, 0 to 1. It starts filling once the tap is over.</summary>
        public float Charge
        {
            get
            {
                if (_chargeStartedAt < 0f)
                {
                    return 0f;
                }

                float full = _balance != null ? Mathf.Max(0.05f, _balance.throwChargeSeconds) : 0.85f;
                return Mathf.Clamp01((Time.unscaledTime - _chargeStartedAt - TapSeconds) / full);
            }
        }

        /// <summary>
        /// True while the player is turning the box over.
        ///
        /// The controller reads it to leave the camera alone: the same mouse cannot be aiming the head and
        /// rolling a box at once, and a box that could only be inspected while the room spun would be no
        /// use for reading a label.
        /// </summary>
        public bool IsInspecting { get; private set; }

        /// <summary>
        /// How the carried box is turned, relative to the hand.
        ///
        /// Local to this machine on purpose. Nobody else needs to watch you turn a box over - what the
        /// depot has to agree on is which way round it ends up on the shelf, and that travels with the
        /// placement. Replicating the turning itself would be a quaternion on the wire every frame
        /// somebody is fiddling, to show a gesture that ends in a value everyone gets anyway.
        /// </summary>
        private Quaternion _handRotation = Quaternion.identity;

        /// <summary>Called from replicated state rather than from input; the host has already decided.</summary>
        internal void SetCarried(Parcel parcel)
        {
            Carried = parcel;

            // A box arrives in the hand facing front, however it was sitting on the shelf. Carrying over
            // its old rotation would look tidier and would be a lie: this rotation is local, so every
            // other machine would keep showing the box the way it was, and no two screens would agree.
            _handRotation = Quaternion.identity;
            IsInspecting = false;
            CancelCharge();

        }

        // -------------------------------------------------------------------------------------------------
        // The drop key: a tap lets go, a hold winds up a throw (§10).
        // -------------------------------------------------------------------------------------------------

        /// <summary>The drop key went down. What it means is only known once it comes up, or is held long enough.</summary>
        public void BeginPress()
        {
            if (IsCarrying && _chargeStartedAt < 0f)
            {
                _chargeStartedAt = Time.unscaledTime;
            }
        }

        /// <summary>Forgets a press with nothing done. Escape, a menu, a change of mind.</summary>
        public void CancelCharge()
        {
            _chargeStartedAt = -1f;
            _gauge?.Hide();
        }

        /// <summary>
        /// The drop key came up. Short: the box leaves the hands and falls, nothing more - the stack with
        /// it, and a fragile box unharmed. Long: it is thrown, at a speed that comes from how long the key
        /// was held and from what the box weighs, so a heavy box lands short of a light one thrown just as
        /// hard - which is how weight is read at all before the scales exist.
        /// </summary>
        public void EndPress(Vector3 direction)
        {
            if (_chargeStartedAt < 0f || !IsCarrying)
            {
                CancelCharge();
                return;
            }

            bool thrown = IsCharging;
            float charge = Charge;
            CancelCharge();

            if (!thrown)
            {
                RequestDrop();
                return;
            }

            float speed = _balance != null
                ? _balance.ThrowSpeed(charge, Carried.Mass)
                : Mathf.Lerp(2.5f, 9f, charge);
            RequestThrow(direction, speed);
        }

        private void LateUpdate()
        {
            // After the hand's parent has moved for the frame, so the box does not lag a frame behind
            // the player while it is being wound up.
            if (_hand == null)
            {
                return;
            }

            bool charging = IsCharging;
            _hand.localPosition = Vector3.Lerp(
                _hand.localPosition,
                charging ? chargeLocalPosition : handLocalPosition,
                1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));

            // Nothing in the hands, nothing on screen (§10): the arm exists only while it is holding
            // something - a box or a tool - and it goes out of the way of the power bar.
            if (_arm != null)
            {
                _arm.gameObject.SetActive((IsCarrying || HoldingTool) && !charging);
            }

            if (charging && _gauge != null)
            {
                _gauge.Show(Carried, Charge);
            }
        }

        /// <summary>
        /// Turns the box in the hands: sideways by the horizontal drag, over by the vertical one.
        ///
        /// The turn is composed in world axes and then expressed back in the hand's frame, so dragging
        /// right always rolls the box to the right whatever the box has already been turned to - the
        /// alternative accumulates in the box's own axes and stops matching the mouse after two turns.
        /// </summary>
        public void Inspect(Vector2 delta)
        {
            IsInspecting = true;
            if (Carried == null || _hand == null || delta.sqrMagnitude <= 0f)
            {
                return;
            }

            Vector3 right = _eye != null ? _eye.right : transform.right;
            Quaternion world = _hand.rotation * _handRotation;

            world = Quaternion.AngleAxis(delta.x * inspectSensitivity, Vector3.up)
                    * Quaternion.AngleAxis(-delta.y * inspectSensitivity, right)
                    * world;

            _handRotation = Quaternion.Inverse(_hand.rotation) * world;
            Carried.SetHandRotation(_handRotation);
        }

        public void StopInspecting() => IsInspecting = false;

        /// <summary>
        /// The four quarter turns, nearest to how the box is turned in the hands first (§10, §06).
        ///
        /// Worked out from the box's actual world rotation rather than from the stored hand rotation, so
        /// the answer is the one the player can see. Both it and the direction they are standing in are
        /// handed over in the surface's own frame, because square means square to the shelf. The turn
        /// itself is local to this machine; what crosses the network is the one that was chosen.
        /// </summary>
        public void RankOrientations(StorageSurface surface, byte[] into)
        {
            if (Carried == null || surface == null)
            {
                for (byte i = 0; i < into.Length; i++)
                {
                    into[i] = i;
                }

                return;
            }

            Quaternion intoSurface = Quaternion.Inverse(surface.transform.rotation);
            Quaternion held = intoSurface * Carried.transform.rotation;

            // Back down the line of sight is where the player is standing, near enough: they are looking
            // at the shelf they are about to put this on.
            Vector3 toPlayer = intoSurface * -(_eye != null ? _eye.forward : transform.forward);

            ParcelOrientation.Rank(held, toPlayer, into);
        }

        private void Awake()
        {
            if (handParent == null)
            {
                Debug.LogError("[BOXCO] Parcel carrier has no hand parent assigned; falling back to itself.", this);
                handParent = transform;
            }

            _balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;

            _hand = new GameObject("Hand").transform;
            _hand.SetParent(handParent, false);
            _hand.localPosition = handLocalPosition;
            _hand.localRotation = Quaternion.identity;

            VisualTheme theme = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Theme
                : null;
            if (theme != null)
            {
                _arm = HandKit.Build(_hand, theme, handLocalPosition.z);
                _arm.gameObject.SetActive(false);
                _gauge = ThrowGauge.Create(_hand, theme);
            }

            // The camera, for the axis a vertical drag turns the box about. Found rather than wired,
            // because a reference that has to be re-dragged after every restructure is one that will be
            // missing one day.
            Camera view = GetComponentInChildren<Camera>(true);
            _eye = view != null ? view.transform : null;
        }

        /// <summary>
        /// Whatever is stacked on the parcel comes with it - a tower is lifted as one, not unstacked box by
        /// box. Everything above is already parented to it, so the tower follows for free.
        /// </summary>
        /// <summary>
        /// Hands hold one thing (§10): not a box while a tool is in them, and never two boxes. A tower
        /// is one thing - everything stacked on it comes along, which is the point of a tower.
        /// </summary>
        public bool CanPickUp(Parcel parcel)
        {
            return !IsCarrying && !HoldingTool && parcel != null && parcel.CanBeTaken(out string _);
        }

        /// <summary>True while a tool or a heap of rubbish is occupying these hands.</summary>
        public bool HoldingTool
        {
            get
            {
                _tools ??= GetComponent<ToolBelt>();
                return _tools != null && (_tools.HasTool || _tools.HasRubbish);
            }
        }

        /// <summary>Client id of the person at this machine, or -1 before their avatar exists.</summary>
        private static int LocalClientId => NetworkPlayer.Local != null ? NetworkPlayer.Local.OwnerId : -1;

        public void RequestPickUp(Parcel parcel)
        {
            // The local check is a courtesy that saves a pointless round trip; the host runs the same one and
            // its answer is the only one that counts. Showing the result immediately is not a shortcut past
            // that - it is a prediction the host can and will overturn.
            if (!CanPickUp(parcel))
            {
                return;
            }

            parcel.PredictPlacement(ParcelPlacement.HeldBy(LocalClientId));
            parcel.ServerRequestPickUp();
        }

        /// <summary>
        /// Asks to put the carried stack where <see cref="StorageSurface.FindPlacement"/> said. Returns false
        /// without asking anyone when the client already knows it does not fit - the caller shows the refusal.
        /// Otherwise the placement is predicted at once, and the host runs the same check on what is sent:
        /// if it disagrees the box snaps back into the hands and the owner is told the same way.
        /// </summary>
        public bool RequestPlace(StorageSurface surface, StorageSurface.Placement placement)
        {
            if (!IsCarrying || surface == null || !placement.Fits
                || !SurfaceRegistry.Describe(surface, out SurfaceKind kind, out int surfaceId))
            {
                return false;
            }

            Parcel parcel = Carried;
            parcel.PredictPlacement(new ParcelPlacement
            {
                State = ParcelState.Parked,
                CarrierId = -1,
                SurfaceKind = kind,
                SurfaceId = surfaceId,
                CellX = placement.Origin.x,
                CellY = placement.Origin.y,
                Orientation = placement.Orientation
            });

            parcel.ServerRequestPlace(kind, surfaceId, placement.Origin.x, placement.Origin.y, placement.Orientation);
            return true;
        }

        /// <summary>
        /// Lets go (§10): the box, and everything stacked on it, leaves the hands where it is and falls
        /// under physics. No impulse, so a fragile box is not spoiled, and the tower is not broken apart.
        /// </summary>
        public void RequestDrop()
        {
            if (IsCarrying)
            {
                Parcel parcel = Carried;
                parcel.PredictPlacement(ParcelPlacement.Loose);
                parcel.ServerRequestRelease(Vector3.zero, breakStack: false);
            }
        }

        public void RequestThrow(Vector3 direction, float speed)
        {
            if (IsCarrying)
            {
                // Only the leaving-the-hands part is predicted. The flight itself belongs to the host, and a
                // second simulation guessing at it would only have to be corrected.
                Parcel parcel = Carried;
                parcel.PredictPlacement(ParcelPlacement.Loose);
                parcel.ServerRequestRelease(direction.normalized * speed, breakStack: true);
            }
        }
    }
}
