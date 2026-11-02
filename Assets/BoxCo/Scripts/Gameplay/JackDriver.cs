using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Driving the jack (§10.2), on the local player only: the mode, the keys, the motion and what it runs
    /// into. The host decides who drives and how high the forks are; this machine moves the jack, because a
    /// vehicle that answered the keys a round trip late would be no good for threading a pallet through a
    /// door. It tells the host the pose every tick, and the host checks the claim and writes it down.
    ///
    /// W pushes the handle and S pulls it; A and D swing it, and the person with it, even when stopped.
    /// The frame follows the caster by the pivot model in <see cref="JackGeometry"/>. The mouse only looks.
    /// </summary>
    // Place the body before PlayerController applies the frame-relative camera yaw.
    [DefaultExecutionOrder(-10)]
    [DisallowMultipleComponent]
    public sealed class JackDriver : MonoBehaviour
    {
        // What a person could step over: below this the capsule check does not look, so the lip of the
        // vehicle's bed and the boards of a pallet are not walls.
        private const float StepHeight = 0.3f;

        // How far inside its own outline each volume is tested, so standing flush against something is not
        // the same as being in it.
        private const float Skin = 0.03f;

        private static readonly Collider[] Overlaps = new Collider[128];
        private Collider _blockingCollider;
        private bool _refusingMotion;

        public bool LogMovementRefusals { get; set; }
        public string LastMovementRefusal { get; private set; }

        private NetworkPlayer _player;
        private CharacterController _body;
        private BalanceConfig _balance;
        private InputAction _moveAction;
        private InputAction _interactAction;

        private Vector3 _origin;
        private float _yaw;
        private float _steer;
        private float _speed;
        private float _scroll;

        // Easing into the working position: where the person stood when they took the handle.
        private float _blend;
        private Vector3 _blendFromPosition;
        private Quaternion _blendFromRotation;

        // Until the person has stood clear once, their own capsule does not stop the jack: a jack parked with
        // its handle to a wall would otherwise be one nobody could ever drive away.
        private bool _bodyClear;

        private bool _leaving;
        private int _beganFrame = -1;
        private int _endedFrame = -1;
        private float _beganAt;
        private float _nextSendTime;
        private bool _sentMotion;
        private uint _poseRevision;
        private Vector3 _sentOrigin;
        private float _sentYaw;
        private float _sentSteer;

        /// <summary>This player has the handle, as far as this machine is concerned.</summary>
        public bool IsDriving { get; private set; }

        public float FrameYaw { get; private set; }

        /// <summary>
        /// Driving, or the frame the mode began or ended in: the click that did it belongs to the jack, and
        /// nothing else may act on it.
        /// </summary>
        public bool OwnsInputThisFrame =>
            IsDriving || _beganFrame == Time.frameCount || _endedFrame == Time.frameCount;

        /// <summary>What the hud says while driving.</summary>
        public string Prompt { get; private set; }

        private void Awake()
        {
            _player = GetComponent<NetworkPlayer>();
            _body = GetComponent<CharacterController>();
            _balance = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Balance
                : null;
        }

        private void OnEnable()
        {
            InputActionAsset actions = InputSystem.actions;
            if (actions == null)
            {
                enabled = false;
                return;
            }

            _moveAction = actions.FindAction("Player/Move");
            _interactAction = actions.FindAction("Player/Interact");
        }

        private void OnDestroy()
        {
            if (IsDriving)
            {
                End(Jack.Instance);
            }
        }

        private void Update()
        {
            GameSession session = GameSession.Instance;
            Jack jack = Jack.Instance;
            if (session == null || jack == null || _player == null || _balance == null)
            {
                if (IsDriving)
                {
                    End(jack);
                }

                return;
            }

            JackRecord record = session.JackState;
            bool named = record.Driver == _player.OwnerId;
            if (!named)
            {
                _leaving = false;
            }

            if (named && !IsDriving && !_leaving)
            {
                Begin(record, jack);
            }
            else if (!named && IsDriving)
            {
                End(jack);
            }

            if (!IsDriving)
            {
                return;
            }

            float dt = Time.deltaTime;
            if (dt <= 0f)
            {
                return;
            }

            // The interact action lets go (§10.2); Q does nothing here. Immediate on this machine, with the host told -
            // the jack stays where it is either way, so there is nothing to wait for.
            if (_interactAction != null && _interactAction.WasPressedThisFrame() && _beganFrame != Time.frameCount)
            {
                _leaving = true;
                session.RequestLeaveJack();
                End(jack);
                return;
            }

            // A pose the host would not take - or one it moved on from - is the host's pose now. The record
            // trails this machine by a round trip at walking pace, well inside the threshold.
            if ((record.Origin - _origin).magnitude > _balance.jackSnapDistance && Time.time - _beganAt > 0.5f)
            {
                _origin = record.Origin;
                _yaw = record.Yaw;
                _steer = record.Steer;
                _speed = 0f;
            }

            Drive(record, jack, dt);
            PlaceBody(dt);
            SendPose(session);
            ReadWheel(session, record, jack);
            Prompt = PromptFor(record, jack);
        }

        private void Begin(JackRecord record, Jack jack)
        {
            IsDriving = true;
            _beganFrame = Time.frameCount;
            _beganAt = Time.time;
            _origin = record.Origin;
            _yaw = record.Yaw;
            _steer = record.Steer;
            _speed = 0f;
            _scroll = 0f;
            _blend = 0f;
            _blendFromPosition = transform.position;
            _blendFromRotation = transform.rotation;
            _sentOrigin = _origin;
            _sentYaw = _yaw;
            _sentSteer = _steer;
            _sentMotion = false;
            _poseRevision = 0;
            _bodyClear = false;
            _refusingMotion = false;

            // The body is placed by the handle from here on, not walked.
            if (_body != null)
            {
                _body.enabled = false;
            }

            jack.SetLocalPose(_origin, _yaw, _steer);
        }

        private void End(Jack jack)
        {
            IsDriving = false;
            _endedFrame = Time.frameCount;
            _speed = 0f;
            Prompt = null;

            if (jack != null)
            {
                jack.ClearLocalPose();
            }

            if (_body != null)
            {
                _body.enabled = true;
            }
        }

        /// <summary>
        /// The wheel works the pump (§10.2): a notch up is one pump, a notch down puts the lever to lowering.
        /// A notch is 120 on some platforms and 1 on others, so the reading is counted in notches either way.
        /// </summary>
        private void ReadWheel(GameSession session, JackRecord record, Jack jack)
        {
            Mouse mouse = Mouse.current;
            float y = mouse != null ? mouse.scroll.ReadValue().y : 0f;
            if (Mathf.Approximately(y, 0f))
            {
                return;
            }

            _scroll += y / (Mathf.Abs(y) >= 20f ? 120f : 1f);
            while (_scroll >= 1f)
            {
                _scroll -= 1f;
                if (jack.CanPump(record))
                {
                    session.RequestJackPump();
                }
            }

            while (_scroll <= -1f)
            {
                _scroll += 1f;
                if (record.CanLower)
                {
                    session.RequestJackLower();
                }
            }
        }

        private void Drive(JackRecord record, Jack jack, float dt)
        {
            Vector2 move = _moveAction != null ? _moveAction.ReadValue<Vector2>() : Vector2.zero;
            int push = move.y > 0.1f ? 1 : move.y < -0.1f ? -1 : 0;
            int side = move.x > 0.1f ? 1 : move.x < -0.1f ? -1 : 0;

            // Nothing moves until the hands are on the handle.
            if (_blend < 1f)
            {
                push = 0;
            }

            // Partial lift and descent keep the load at its authoritative seat until transport or release.
            if (record.HoldsChassis(_balance))
            {
                _origin = record.Origin;
                _yaw = record.Yaw;
                _speed = 0f;
                push = 0;
            }

            float target = push > 0 ? _balance.jackPushSpeed : push < 0 ? -_balance.jackPullSpeed : 0f;
            _speed = Mathf.MoveTowards(_speed, target, _balance.jackAcceleration * dt);

            float steer = _steer;
            if (_blend >= 1f && (side != 0 || push != 0))
            {
                steer = Mathf.MoveTowards(steer, -side * _balance.jackSteerMax, _balance.jackSteerRate * dt);
            }

            Vector3 origin = _origin;
            float yaw = _yaw;
            bool held = false;
            if (Mathf.Abs(_speed) > 0.0001f)
            {
                JackGeometry.Step(ref origin, ref yaw, steer, _speed, dt, _balance);
                if (_speed > 0f && !record.HasLoad && record.Forks == 0 && !record.IsLowering)
                {
                    held = Assist(ref origin, ref yaw, ref steer, jack.Ground, _speed * dt);
                }
            }

            _blockingCollider = null;
            if (Fits(origin, yaw, steer, record, jack))
            {
                _refusingMotion = false;
                _origin = origin;
                _yaw = Mathf.Repeat(yaw, 360f);
                _steer = steer;
                if (held)
                {
                    _speed = 0f;
                }
            }
            else
            {
                // Something is in the way: the motion stops, with no push back and no shake (§10.2). The handle
                // may still swing, where the person holding it has room.
                if (push != 0 && !_refusingMotion)
                {
                    _refusingMotion = true;
                    Transform blocked = _blockingCollider != null ? _blockingCollider.transform : null;
                    string path = blocked != null ? blocked.name : "unknown";
                    while (blocked != null && blocked.parent != null)
                    {
                        blocked = blocked.parent;
                        path = blocked.name + "/" + path;
                    }
                    LastMovementRefusal = _blockingCollider != null
                        ? _blockingCollider.name + "\n" + path : path;
                    if (LogMovementRefusals)
                    {
                        Debug.Log($"[BOXCO] Jack movement refused by {path}.", this);
                    }
                }
                if (push == 0)
                {
                    _refusingMotion = false;
                }
                _speed = 0f;
                if (Fits(_origin, _yaw, steer, record, jack))
                {
                    _steer = steer;
                }
            }

            jack.SetLocalPose(_origin, _yaw, _steer);
        }

        /// <summary>
        /// The hidden help on the last stretch under a load (§10.2): only forwards, only with the forks down,
        /// only within the approach corridor. Eases the angle and the sideways error in
        /// proportion to the distance covered, so it reads as the jack finding its way in rather than a snap.
        /// Once fully in, the jack is held there without snapping through the remaining angle. Returns
        /// whether it is being held.
        /// </summary>
        private bool Assist(ref Vector3 origin, ref float yaw, ref float steer, float ground, float travelled)
        {
            JackLoad best = null;
            float bestDepth = float.MaxValue;
            float angle = 0f;
            float lateral = 0f;

            foreach (JackLoad load in JackLoad.All)
            {
                if (load == null || load.Kind == JackLoadKind.None || load.IsOnJack)
                {
                    continue;
                }

                if (!JackGeometry.Measure(load, origin, yaw, ground, _balance,
                        out float a, out float l, out float d, out int turn))
                {
                    continue;
                }

                if (Mathf.Abs(a) > _balance.jackAssistAngle
                    || Mathf.Abs(l) > _balance.jackAssistLateral * load.Width(turn)
                    || d >= bestDepth)
                {
                    continue;
                }

                best = load;
                bestDepth = d;
                angle = a;
                lateral = l;
            }

            if (best == null)
            {
                return false;
            }

            float axis = yaw + angle;
            float k = 1f - Mathf.Exp(-_balance.jackAssistGain * travelled);
            yaw += angle * k;
            origin -= JackGeometry.Right(axis) * (lateral * k);
            steer *= 1f - k;

            JackGeometry.Measure(best, origin, yaw, ground, _balance,
                out _, out _, out float depthLeft, out _);
            if (depthLeft > 0f)
            {
                return false;
            }

            origin += JackGeometry.Forward(axis) * depthLeft;
            return true;
        }

        /// <summary>
        /// Whether the jack, what rides it and the person at its handle all fit at this pose. Checked over the
        /// whole of it (§10.2): the carriage, the forks or the load on them, and the person's capsule.
        /// </summary>
        private bool Fits(Vector3 origin, float yaw, float steer, JackRecord record, Jack jack)
        {
            float ground = JackGeometry.GroundAt(JackGeometry.Middle(origin, yaw, _balance) + Vector3.up * jack.Ground);
            float lift = jack.LiftHeight;
            Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
            Vector3 forward = JackGeometry.Forward(yaw);
            Vector3 floor = origin + Vector3.up * ground;
            float start = _balance.jackForkStart;
            float length = _balance.jackForkLength;

            // The carriage and the pump, from just off the floor: low enough to meet a pallet's boards.
            Vector3 centre = floor + forward * ((start - 0.1f) * 0.5f) + Vector3.up * 0.28f;
            var half = new Vector3(0.33f - Skin, 0.26f - Skin, (start + 0.1f) * 0.5f - Skin);
            if (Blocked(centre, half, rotation, jack, false))
            {
                return false;
            }

            // With an angled load the fork tips can project beyond the load's footprint.
            centre = floor + forward * (start + length * 0.5f) + Vector3.up * (lift + 0.05f);
            half = new Vector3(0.35f - Skin, 0.035f - Skin * 0.5f, length * 0.5f - Skin);
            if (Blocked(centre, half, rotation, jack, !record.HasLoad && record.Forks == 0))
            {
                return false;
            }

            if (record.HasLoad)
            {
                JackLoad load = JackLoad.Find(record.LoadKind, record.Load);
                if (load != null)
                {
                    Vector3 size = load.Size;
                    centre = floor + rotation * record.LocalSeat + Vector3.up * (lift + size.y * 0.5f);
                    half = size * 0.5f - Vector3.one * Skin;
                    if (Blocked(centre, half, rotation * Quaternion.Euler(0f, record.LoadYaw, 0f), jack, false))
                    {
                        return false;
                    }
                }
            }

            // The person, above what they could step over. Ignored until they have once stood clear.
            Vector3 stand = JackGeometry.Stand(origin, yaw, steer, _balance);
            float feet = JackGeometry.GroundAt(new Vector3(stand.x, transform.position.y, stand.z));
            float radius = _body != null ? _body.radius : 0.35f;
            float height = _body != null ? _body.height : _balance.playerHeight;
            Vector3 bottom = new Vector3(stand.x, feet + StepHeight + radius, stand.z);
            Vector3 top = new Vector3(stand.x, Mathf.Max(bottom.y, feet + height - radius), stand.z);
            int count = Physics.OverlapCapsuleNonAlloc(bottom, top, radius * 0.95f, Overlaps, ~HeldItemView.Mask,
                QueryTriggerInteraction.Ignore);

            Collider[] hits = Overlaps;
            if (count == Overlaps.Length)
            {
                hits = Physics.OverlapCapsule(bottom, top, radius * 0.95f, ~HeldItemView.Mask,
                    QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            bool clear = true;
            for (int i = 0; i < count; i++)
            {
                if (!Ignorable(hits[i], jack, false))
                {
                    clear = false;
                    if (_bodyClear)
                    {
                        _blockingCollider = hits[i];
                    }
                    break;
                }
            }

            if (clear)
            {
                _bodyClear = true;
            }

            return clear || !_bodyClear;
        }

        private bool Blocked(Vector3 centre, Vector3 half, Quaternion rotation, Jack jack, bool underLoads)
        {
            half = Vector3.Max(half, Vector3.one * 0.005f);
            int count = Physics.OverlapBoxNonAlloc(centre, half, Overlaps, rotation, ~HeldItemView.Mask,
                QueryTriggerInteraction.Ignore);
            // A loaded pallet can fill the reusable buffer with its own colliders. Never miss a wall.
            Collider[] hits = Overlaps;
            if (count == Overlaps.Length)
            {
                hits = Physics.OverlapBox(centre, half, rotation, ~HeldItemView.Mask,
                    QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }

            for (int i = 0; i < count; i++)
            {
                if (!Ignorable(hits[i], jack, underLoads))
                {
                    _blockingCollider = hits[i];
                    return true;
                }
            }

            return false;
        }

        private bool Ignorable(Collider hit, Jack jack, bool underLoads)
        {
            if (hit == null)
            {
                return true;
            }

            // Itself and whatever rides it; the person driving it.
            Transform t = hit.transform;
            if (t.IsChildOf(jack.transform) || t.IsChildOf(transform))
            {
                return true;
            }

            // Loose shrink film is stepped over, not a wall for the carriage or a raised pallet.
            if (hit.GetComponentInParent<Rubbish>() != null || hit.GetComponentInParent<Puddle>() != null)
            {
                return true;
            }

            // The vehicle's bed board: the jack rolls onto it rather than into it. Boxes standing on the bed
            // are still boxes.
            StorageSurface bed = SurfaceRegistry.Resolve(SurfaceKind.Shelf, SurfaceIds.TruckBed);
            if (bed != null && t.parent == bed.transform && hit.GetComponentInParent<Parcel>() == null)
            {
                return true;
            }

            return underLoads && hit.GetComponentInParent<JackLoad>() != null && hit.GetComponentInParent<Parcel>() == null;
        }

        /// <summary>
        /// The person at the handle: behind the grip, facing along the handle towards the caster (§10.2), on
        /// whatever floor is under their feet. Eased into that over the first moment.
        /// </summary>
        private void PlaceBody(float dt)
        {
            Vector3 stand = JackGeometry.Stand(_origin, _yaw, _steer, _balance);
            float feet = JackGeometry.GroundAt(new Vector3(stand.x, transform.position.y, stand.z));
            var target = new Vector3(stand.x, feet, stand.z);

            _blend = Mathf.MoveTowards(_blend, 1f, dt / Mathf.Max(0.01f, _balance.jackModeBlendSeconds));
            float t = _blend * _blend * (3f - 2f * _blend);
            FrameYaw = Mathf.LerpAngle(_blendFromRotation.eulerAngles.y, _yaw, t);
            transform.SetPositionAndRotation(
                Vector3.Lerp(_blendFromPosition, target, t),
                Quaternion.Euler(0f, FrameYaw + _steer * t, 0f));
        }

        internal void CorrectPose(JackRecord record, uint revision)
        {
            if (!IsDriving || record.Driver != _player.OwnerId) return;
            _poseRevision = revision;
            _sentOrigin = _origin = record.Origin;
            _sentYaw = _yaw = record.Yaw;
            _sentSteer = _steer = record.Steer;
            _speed = 0f;
            Jack.Instance?.SetLocalPose(_origin, _yaw, _steer);
        }

        /// <summary>The pose to the host, once a tick and only when it has changed.</summary>
        private void SendPose(GameSession session)
        {
            if (Time.unscaledTime < _nextSendTime)
            {
                return;
            }

            if ((_origin - _sentOrigin).sqrMagnitude < 0.000001f
                && Mathf.Abs(Mathf.DeltaAngle(_yaw, _sentYaw)) < 0.05f
                && Mathf.Abs(_steer - _sentSteer) < 0.05f)
            {
                return;
            }

            if (!_sentMotion && (_origin - _sentOrigin).sqrMagnitude >= 0.000001f)
            {
                _sentMotion = true;
                CoopTrace.Log(session, "jack", "send-motion", _player.OwnerId, $"at=({_origin.x:F2},{_origin.z:F2})");
            }
            _nextSendTime = Time.unscaledTime + (float)session.TimeManager.TickDelta;
            _sentOrigin = _origin;
            _sentYaw = _yaw;
            _sentSteer = _steer;
            session.RequestJackPose(_origin, _yaw, _steer, _poseRevision);
        }

        private string PromptFor(JackRecord record, Jack jack)
        {
            string leave = "[ЛКМ] Отпустить рохлю";
            if (record.IsLowering)
            {
                return $"{leave}     Вилы опускаются";
            }

            if (!jack.CanPump(record))
            {
                return record.HasLoad
                    ? $"{leave}     [колесо ↓] Опустить вилы"
                    : $"{leave}     Подведите вилы под груз";
            }

            return record.HasLoad
                ? $"{leave}     [колесо ↑] Качнуть     [колесо ↓] Опустить вилы"
                : $"{leave}     [колесо ↑] Качнуть";
        }
    }
}
