using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// What can ride the jack's forks. A kind rather than "a pallet" because the scales and the mobile bin
    /// stand on bases the same jack moves (T10); each kind keeps its own records and numbers.
    /// </summary>
    public enum JackLoadKind : byte
    {
        None = 0,
        Pallet = 1,
        Scales = 2,
        RubbishBin = 3
    }

    /// <summary>
    /// The jack's whole state, as the host last wrote it (§10.1, §10.2). One jack in the prototype, so one
    /// record on the session; a late joiner reads it like anyone else.
    ///
    /// The pose is the caster's contact point under the handle base, the frame's heading and the handle's
    /// angle to the frame. The driver's machine moves it and the host writes down what it was told, so on
    /// the wire it is a handful of floats a tick and only while somebody is pushing.
    /// </summary>
    public struct JackRecord
    {
        /// <summary>Non-zero once the host has put it somewhere. A record that was never written is not a pose.</summary>
        public byte Placed;

        /// <summary>The caster's contact point on the floor plan.</summary>
        public float X;

        public float Z;

        /// <summary>Heading of the frame, degrees: the forks point along it.</summary>
        public float Yaw;

        /// <summary>Handle angle relative to the frame, degrees; positive turns the caster to the right.</summary>
        public float Steer;

        /// <summary>Pumps done, 0 (down) to the pumps it takes to reach transport height.</summary>
        public byte Forks;

        /// <summary>Non-zero while the forks sink; they reach the bottom at LowerTick plus the lowering time.</summary>
        public byte Lowering;

        public uint LowerTick;

        /// <summary>Client id of whoever holds the handle, or -1.</summary>
        public int Driver;

        /// <summary>What rides the forks, if anything, by kind and number within that kind.</summary>
        public JackLoadKind LoadKind;

        public ushort Load;

        /// <summary>Quarter turns of the frame relative to the load: the jack can go under any side of it.</summary>
        public byte LoadTurn;

        public bool IsPlaced => Placed != 0;
        public bool IsLowering => Lowering != 0;
        public bool IsDriven => Driver >= 0;
        public bool HasLoad => LoadKind != JackLoadKind.None;
        public Vector3 Origin => new Vector3(X, 0f, Z);

        public bool Carries(JackLoadKind kind, ushort number) => kind != JackLoadKind.None && LoadKind == kind && Load == number;

        /// <summary>Standing empty where the depot keeps it, nobody at the handle.</summary>
        public static JackRecord Parked(Vector2 at, float yaw) =>
            new JackRecord { Placed = 1, X = at.x, Z = at.y, Yaw = yaw, Driver = -1 };

        /// <summary>Before the host has said anything: nobody is driving, which is what matters.</summary>
        public static JackRecord Unplaced => new JackRecord { Driver = -1 };
    }

    /// <summary>
    /// The jack's geometry and its one equation of motion, the same on every machine. The host uses it to
    /// check claims and to set a load down; the driver uses it to move; every machine uses it to tell
    /// whether the forks are properly under something.
    /// </summary>
    public static class JackGeometry
    {
        public static Vector3 Forward(float yaw)
        {
            float r = yaw * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r));
        }

        public static Vector3 Right(float yaw)
        {
            float r = yaw * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(r), 0f, -Mathf.Sin(r));
        }

        /// <summary>
        /// One step of the pivot model (§10.2), a kinematic bicycle: the steered axle is the caster under the
        /// handle base, the fixed one the rollers near the fork tips. The caster rolls the way the handle
        /// points and the rollers only along the frame, so the frame turns by whatever keeps both true - and
        /// at zero speed it does not turn at all.
        /// </summary>
        public static void Step(ref Vector3 origin, ref float yaw, float steer, float speed, float dt, BalanceConfig balance)
        {
            float wheelbase = Mathf.Max(0.1f, balance.jackWheelbase);
            Vector3 caster = Forward(yaw + steer);
            yaw -= speed * Mathf.Sin(steer * Mathf.Deg2Rad) / wheelbase * Mathf.Rad2Deg * dt;
            origin += caster * (speed * dt);
        }

        /// <summary>How far along the forks the middle of a load sits: its near edge against the carriage.</summary>
        public static float SeatDistance(BalanceConfig balance, float halfDepth) => balance.jackForkStart + halfDepth;

        /// <summary>Where the ground under the jack is read: halfway along the wheelbase.</summary>
        public static Vector3 Middle(Vector3 origin, float yaw, BalanceConfig balance) =>
            origin + Forward(yaw) * (balance.jackWheelbase * 0.5f);

        /// <summary>Where the driver stands: behind the grip, along the handle, facing the caster (§10.2).</summary>
        public static Vector3 Stand(Vector3 origin, float yaw, float steer, BalanceConfig balance) =>
            origin - Forward(yaw + steer) * (balance.jackHandleReach + balance.jackStandDistance);

        /// <summary>The fork height for this many pumps.</summary>
        public static float LiftFor(int forks, BalanceConfig balance) => Mathf.Max(0, forks) * balance.jackForkStep;

        /// <summary>How long the forks take to sink from where they are: the full lowering time from the top.</summary>
        public static float LowerSeconds(JackRecord record, BalanceConfig balance) =>
            balance.jackLowerSeconds * record.Forks / Mathf.Max(1, balance.jackPumpsToLift);

        /// <summary>
        /// How far this jack pose is from being fully under a load. Angle: degrees the frame would have to
        /// turn to line up with the load's nearest side. Lateral: metres the seat is off that side's middle
        /// line, along it's right. Depth: metres the forks still have to go in; below zero they are past it.
        /// Turn: quarter turns of the frame relative to the load. False when the load is not in front of the
        /// forks at all, or not at the jack's level.
        /// </summary>
        public static bool Measure(
            JackLoad load, Vector3 origin, float yaw, float ground, BalanceConfig balance,
            out float angle, out float lateral, out float depth, out int turn)
        {
            float loadYaw = load.transform.eulerAngles.y;
            turn = Mathf.RoundToInt(Mathf.DeltaAngle(loadYaw, yaw) / 90f);
            float axis = loadYaw + turn * 90f;
            turn = ((turn % 4) + 4) % 4;

            angle = Mathf.DeltaAngle(yaw, axis);
            float half = load.HalfDepth(turn);
            Vector3 seat = origin + Forward(yaw) * SeatDistance(balance, half);
            Vector3 centre = load.transform.position;
            Vector3 gap = centre - seat;
            gap.y = 0f;
            lateral = -Vector3.Dot(gap, Right(axis));
            depth = Vector3.Dot(gap, Forward(axis));

            return Mathf.Abs(centre.y - ground) < 0.2f
                   && depth > -half
                   && depth < balance.jackForkLength + balance.jackAssistReach;
        }

        /// <summary>
        /// The load the forks are properly under at this pose - deep enough, straight enough, centred enough
        /// (§10.2) - or null. What lights the up arrow, and what the host asks on the last pump.
        /// </summary>
        public static JackLoad FindSeated(Vector3 origin, float yaw, float ground, BalanceConfig balance, out int turn)
        {
            foreach (JackLoad load in JackLoad.All)
            {
                if (load == null || load.Kind == JackLoadKind.None || load.IsOnJack)
                {
                    continue;
                }

                if (Measure(load, origin, yaw, ground, balance, out float angle, out float lateral, out float depth, out turn)
                    && Mathf.Abs(angle) <= balance.jackAttachAngle
                    && Mathf.Abs(lateral) <= balance.jackAttachLateral
                    && Mathf.Abs(depth) <= balance.jackAttachDepth)
                {
                    return load;
                }
            }

            turn = 0;
            return null;
        }

        private static readonly RaycastHit[] GroundHits = new RaycastHit[16];

        /// <summary>
        /// The height of whatever this point stands on: the floor, or the vehicle's bed. Things that move
        /// about - boxes, pallets, people, the jack, film, puddles - are not ground.
        /// </summary>
        public static float GroundAt(Vector3 point)
        {
            Vector3 from = new Vector3(point.x, point.y + 0.6f, point.z);
            int count = Physics.RaycastNonAlloc(from, Vector3.down, GroundHits, 1.6f, ~HeldItemView.Mask,
                QueryTriggerInteraction.Ignore);

            float best = float.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                Collider hit = GroundHits[i].collider;
                if (hit == null || GroundHits[i].point.y <= best || !IsGround(hit))
                {
                    continue;
                }

                best = GroundHits[i].point.y;
            }

            return float.IsNegativeInfinity(best) ? 0f : best;
        }

        private static bool IsGround(Collider hit) =>
            hit.GetComponentInParent<Jack>() == null
            && hit.GetComponentInParent<JackLoad>() == null
            && hit.GetComponentInParent<Parcel>() == null
            && hit.GetComponentInParent<NetworkPlayer>() == null
            && hit.GetComponentInParent<Rubbish>() == null
            && hit.GetComponentInParent<Puddle>() == null;
    }

    /// <summary>
    /// Something the jack can lift: a pallet or the bases of the scales and the bin. Sits on
    /// the root of the thing; its footprint is what the forks have to get under and what the jack carries.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class JackLoad : MonoBehaviour
    {
        private static readonly List<JackLoad> Loads = new List<JackLoad>();

        public static IReadOnlyList<JackLoad> All => Loads;

        public JackLoadKind Kind { get; private set; }
        public ushort Number { get; private set; }

        private Vector3 _size;

        /// <summary>Across, up and along its own forward, in metres; cut pallets use their remaining cargo.</summary>
        public Vector3 Size
        {
            get
            {
                Pallet pallet = Kind == JackLoadKind.Pallet ? GetComponent<Pallet>() : null;
                if (pallet == null || !pallet.IsCut || pallet.Base == null)
                {
                    return _size;
                }

                float baseTop = transform.InverseTransformPoint(pallet.Base.transform.position).y;
                float height = baseTop + 0.014f; // Include the pallet's surface plate.
                foreach (Parcel parcel in pallet.Base.Grid.Occupants)
                {
                    if (parcel != null)
                    {
                        float cell = parcel.Dimensions.y / Mathf.Max(1, parcel.Footprint.y);
                        height = Mathf.Max(height, baseTop + parcel.StackHeightCells * cell);
                    }
                }

                // Keep seating dimensions stable; only the now-absent cargo height disappears.
                return new Vector3(_size.x, height, _size.z);
            }
        }

        public void Configure(JackLoadKind kind, ushort number, Vector3 size)
        {
            Kind = kind;
            Number = number;
            _size = size;
        }

        /// <summary>Half its depth along the jack's forks, for a jack this many quarter turns round from it.</summary>
        public float HalfDepth(int turn) => (turn % 2 == 0 ? _size.z : _size.x) * 0.5f;

        /// <summary>Its width across the jack's forks.</summary>
        public float Width(int turn) => turn % 2 == 0 ? _size.x : _size.z;

        public bool IsOnJack => GameSession.Instance != null && GameSession.Instance.JackState.Carries(Kind, Number);

        public static JackLoad Find(JackLoadKind kind, ushort number)
        {
            foreach (JackLoad load in Loads)
            {
                if (load != null && load.Kind == kind && load.Number == number)
                {
                    return load;
                }
            }

            return null;
        }

        private void OnEnable()
        {
            Loads.Add(this);
        }

        private void OnDisable()
        {
            Loads.Remove(this);
        }
    }

    /// <summary>
    /// The pallet jack in the world (§10.1, §10.2): scenery every machine builds, put where the session's
    /// record says. It is not an item in anybody's hands - it is driven, and whoever drives it moves it here
    /// through <see cref="SetLocalPose"/> while everyone else eases towards the record.
    ///
    /// Everything about how it looks is read off the record: the forks, the lever, the two arrows on the
    /// handle (the jack's only interface), the click when the forks are properly under something. So
    /// nothing presentational is ever sent, and every machine agrees about it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Jack : MonoBehaviour, IInteractable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        // How long the lever's kick and an arrow's flash last, and how long the soft pulse is before the glow
        // settles. Presentation only.
        private const float KickSeconds = 0.25f;
        private const float PulseSeconds = 0.6f;

        public static Jack Instance { get; private set; }

        private JackParts _parts;
        private BalanceConfig _balance;
        private AudioConfig _audio;
        private MaterialPropertyBlock _block;
        private AudioSource _roll;

        private Color _upLit;
        private Color _downLit;
        private Color _outlineOn;
        private Color _outlineOff;
        private Color _dark;

        private bool _hasLocalPose;
        private Vector3 _localOrigin;
        private float _localYaw;
        private float _localSteer;

        private bool _shown;
        private Vector3 _origin;
        private float _yaw;
        private float _steer;
        private float _ground;
        private float _lift;
        private float _speed;

        private int _lastForks = -1;
        private bool _lastLowering;
        private float _kick;
        private float _upFlash;
        private float _refused;
        private bool _seated;
        private float _pulse;

        /// <summary>Where a load rides: the forks' own frame, so it rises and sinks with them.</summary>
        public Transform Seat => _parts.Seat;

        /// <summary>The pose as this machine shows it.</summary>
        public Vector3 Origin => _origin;

        public float Yaw => _yaw;
        public float Steer => _steer;
        public float Ground => _ground;
        public float LiftHeight => _lift;

        public void Configure(JackParts parts, VisualTheme theme)
        {
            _parts = parts;
            _upLit = theme.paintGreen;
            _downLit = theme.hazard;
            _outlineOn = theme.label;
            _outlineOff = theme.metalDark;
            _dark = theme.rubber;
        }

        /// <summary>The driver's machine: this is where the jack is, whatever the record says yet.</summary>
        public void SetLocalPose(Vector3 origin, float yaw, float steer)
        {
            _hasLocalPose = true;
            _localOrigin = origin;
            _localYaw = yaw;
            _localSteer = steer;
        }

        public void ClearLocalPose()
        {
            _hasLocalPose = false;
        }

        /// <summary>The forks would not go down: the lever does not move, the down arrow flickers, one dull sound.</summary>
        public void ShowRefused()
        {
            _refused = 1f;
            if (_audio != null)
            {
                Sfx.PlayAt(_audio.placeRefused, transform.position, _audio.placeRefusedVolume,
                    _audio.placeRefusedMinDistance, _audio.placeRefusedMaxDistance);
            }
        }

        private void OnEnable()
        {
            Instance = this;
        }

        private void OnDisable()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Start()
        {
            DefinitionRegistry registry = GameContext.Instance != null ? GameContext.Instance.Registry : null;
            _balance = registry != null ? registry.Balance : null;
            _audio = registry != null ? registry.Audio : null;
            _block = new MaterialPropertyBlock();

            if (_audio != null)
            {
                _roll = Sfx.CreateLoop(transform, "Wheels", _audio.jackRollLoop,
                    _audio.jackMinDistance, _audio.jackMaxDistance);
            }
        }

        // After the driver's Update, so the jack and the person pushing it are in the same frame.
        private void LateUpdate()
        {
            GameSession session = GameSession.Instance;
            if (session == null || _balance == null)
            {
                return;
            }

            JackRecord record = session.JackState;
            if (!record.IsPlaced)
            {
                return;
            }

            Vector3 previous = _origin;
            UpdatePose(record);
            _ground = JackGeometry.GroundAt(JackGeometry.Middle(_origin, _yaw, _balance) + Vector3.up * _ground);

            transform.SetPositionAndRotation(_origin + Vector3.up * _ground, Quaternion.Euler(0f, _yaw, 0f));
            if (_parts.Steer != null)
            {
                _parts.Steer.localRotation = Quaternion.Euler(0f, _steer, 0f);
            }

            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 moved = _origin - previous;
            moved.y = 0f;
            _speed = Mathf.Lerp(_speed, moved.magnitude / dt, 1f - Mathf.Exp(-dt / 0.1f));

            UpdateForks(session, record, dt);
            UpdateSeated(record);
            UpdateArrows(record, dt);
            UpdateSound();
        }

        private void UpdatePose(JackRecord record)
        {
            if (_hasLocalPose)
            {
                _origin = _localOrigin;
                _yaw = _localYaw;
                _steer = _localSteer;
                _shown = true;
                return;
            }

            // Everyone but the driver eases towards the last pose the host wrote, the way a remote head
            // does; a jack that has jumped (a late join, a refused pose) is simply put there.
            Vector3 target = record.Origin;
            if (!_shown || (target - _origin).sqrMagnitude > 9f)
            {
                _origin = target;
                _yaw = record.Yaw;
                _steer = record.Steer;
                _shown = true;
                return;
            }

            float smooth = Mathf.Max(0.01f, _balance.jackRemoteSmoothSeconds);
            float blend = 1f - Mathf.Exp(-Time.deltaTime / smooth);
            _origin = Vector3.Lerp(_origin, target, blend);
            _yaw = Mathf.LerpAngle(_yaw, record.Yaw, blend);
            _steer = Mathf.Lerp(_steer, record.Steer, blend);
        }

        private void UpdateForks(GameSession session, JackRecord record, float dt)
        {
            // A pump: the lever kicks, the up arrow flashes, one stroke of the pump is heard. Read off the
            // record, so whoever is looking sees and hears it.
            if (_lastForks >= 0 && record.Forks > _lastForks && !record.IsLowering)
            {
                _kick = 1f;
                _upFlash = 1f;
                PlayAtJack(_audio != null ? _audio.jackPump : null, _audio != null ? _audio.jackPumpVolume : 0f);
            }

            if (record.IsLowering && !_lastLowering)
            {
                PlayAtJack(_audio != null ? _audio.jackLower : null, _audio != null ? _audio.jackLowerVolume : 0f);
            }

            _lastForks = record.Forks;
            _lastLowering = record.IsLowering;

            float target;
            if (record.IsLowering)
            {
                float seconds = Mathf.Max(0.01f, JackGeometry.LowerSeconds(record, _balance));
                float t = Mathf.Clamp01(session.SecondsSinceTick(record.LowerTick) / seconds);
                target = JackGeometry.LiftFor(record.Forks, _balance) * (1f - t);
                _lift = Mathf.Min(_lift, target);
            }
            else
            {
                // A pump is quick and the rise immediate (§10.2); a little easing keeps it from being a jump.
                target = JackGeometry.LiftFor(record.Forks, _balance);
                _lift = Mathf.MoveTowards(_lift, target, _balance.jackForkStep / 0.12f * dt);
            }

            if (_parts.Lift != null)
            {
                _parts.Lift.localPosition = new Vector3(0f, _lift, 0f);
            }

            // The lever: kicked up by a pump, held down while the forks sink, at rest otherwise.
            _kick = Mathf.MoveTowards(_kick, 0f, dt / KickSeconds);
            if (_parts.Lever != null)
            {
                float angle = record.IsLowering ? 28f : -34f * Mathf.Sin(_kick * Mathf.PI);
                _parts.Lever.localRotation = Quaternion.Euler(angle, 0f, 0f);
            }
        }

        /// <summary>
        /// Whether the lowered forks are properly under something, on this machine's pose. The moment they
        /// get there: a quiet click and the up arrow's soft pulse (§10.2).
        /// </summary>
        private void UpdateSeated(JackRecord record)
        {
            bool seated = !record.HasLoad
                          && record.Forks < _balance.jackPumpsToLift
                          && JackGeometry.FindSeated(_origin, _yaw, _ground, _balance, out int _) != null;

            if (seated && !_seated && record.Forks == 0 && !record.IsLowering)
            {
                _pulse = 1f;
                PlayAtJack(_audio != null ? _audio.jackClick : null, _audio != null ? _audio.jackClickVolume : 0f);
            }

            _seated = seated;
        }

        private void UpdateArrows(JackRecord record, float dt)
        {
            _upFlash = Mathf.MoveTowards(_upFlash, 0f, dt / KickSeconds);
            _refused = Mathf.MoveTowards(_refused, 0f, dt / (KickSeconds * 2f));
            _pulse = Mathf.MoveTowards(_pulse, 0f, dt / PulseSeconds);

            // Below transport height the up arrow is the one lit; at the top it goes dark and the down arrow
            // lights - the confirmation that the load can be moved. The unavailable arrow keeps a dimmed
            // outline, so both are always there to read.
            bool top = record.Forks >= _balance.jackPumpsToLift && !record.IsLowering;
            float glow = _seated ? 1.8f + Mathf.Sin(_pulse * Mathf.PI) * 1.5f : 0.9f;
            float up = top ? 0f : glow + _upFlash * 2.5f;
            float flicker = _refused > 0f ? Mathf.Abs(Mathf.Sin(_refused * Mathf.PI * 3f)) : 1f;
            float down = top ? 1.2f * flicker : 0f;

            Paint(_parts.UpFill, top ? _dark : _upLit, up);
            Paint(_parts.UpOutline, top ? _outlineOff : _outlineOn, top ? 0f : 0.4f);
            Paint(_parts.DownFill, top ? _downLit : _dark, down);
            Paint(_parts.DownOutline, top ? _outlineOn : _outlineOff, top ? 0.4f : 0f);
        }

        private void Paint(Renderer[] renderers, Color color, float glow)
        {
            if (renderers == null)
            {
                return;
            }

            foreach (Renderer renderer in renderers)
            {
                if (renderer == null)
                {
                    continue;
                }

                renderer.GetPropertyBlock(_block);
                _block.SetColor(BaseColorId, color);
                _block.SetColor(EmissionColorId, color * glow);
                renderer.SetPropertyBlock(_block);
            }
        }

        private void UpdateSound()
        {
            if (_roll == null || _audio == null)
            {
                return;
            }

            float full = Mathf.Max(0.1f, _balance.jackPushSpeed);
            _roll.volume = Mathf.Clamp01(_speed / full) * _audio.jackRollVolume * GameSettings.VolumeOf(AudioBus.Effects);
        }

        private void PlayAtJack(AudioClip clip, float volume)
        {
            if (_audio != null)
            {
                Sfx.PlayAt(clip, transform.position + Vector3.up * 0.8f, volume,
                    _audio.jackMinDistance, _audio.jackMaxDistance);
            }
        }

        // -------------------------------------------------------------------------------------------------
        // Taking the handle. The whole collider answers (§10.2): nobody has to aim at the grip.
        // -------------------------------------------------------------------------------------------------

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            GameSession session = GameSession.Instance;
            if (session == null)
            {
                prompt = null;
                return false;
            }

            JackRecord record = session.JackState;
            if (record.IsDriven)
            {
                prompt = $"Рохля — ведёт {NetworkPlayer.NameFor(record.Driver)}";
                return true;
            }

            if (interactor.Carrier.IsCarrying || interactor.HandsBusy)
            {
                prompt = "Рохля — сначала освободить руки";
                return true;
            }

            prompt = "[ЛКМ] Взяться за рохлю";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            GameSession session = GameSession.Instance;
            if (session != null && !session.JackState.IsDriven && !interactor.Carrier.IsCarrying && !interactor.HandsBusy)
            {
                session.RequestDriveJack();
            }
        }
    }

    /// <summary>Builds the jack where the depot keeps it. Scenery, like the tool panel.</summary>
    public static class JackBuilder
    {
        public static Jack Build(Transform root, DepotGreyboxConfig config, BalanceConfig balance, VisualTheme theme, Vector3 at)
        {
            JackParts parts = ToolKit.Jack(root, theme, balance.jackForkStart, balance.jackForkLength,
                balance.jackWheelbase, balance.jackHandleReach, balance.jackHandleHeight);
            Transform jack = parts.Root;
            jack.localPosition = at;
            jack.localRotation = Quaternion.Euler(0f, config.jackHomeYaw, 0f);

            // What is aimed at, and what people bump into: the carriage, the forks, and the handle on its
            // own turning part. The carriage stops at the fork root and the forks stay under a pallet's
            // boards, so with the jack under a pallet the aim still finds the pallet and what is on it.
            var body = jack.gameObject.AddComponent<BoxCollider>();
            body.center = new Vector3(0f, 0.45f, (balance.jackForkStart - 0.1f) * 0.5f);
            body.size = new Vector3(0.7f, 0.9f, balance.jackForkStart + 0.1f);

            var forks = jack.gameObject.AddComponent<BoxCollider>();
            forks.center = new Vector3(0f, 0.05f, balance.jackForkStart + balance.jackForkLength * 0.5f);
            forks.size = new Vector3(0.72f, 0.1f, balance.jackForkLength);

            if (parts.Steer != null)
            {
                var handle = parts.Steer.gameObject.AddComponent<BoxCollider>();
                handle.center = new Vector3(0f, balance.jackHandleHeight * 0.6f, -balance.jackHandleReach * 0.5f);
                handle.size = new Vector3(0.45f, balance.jackHandleHeight * 0.8f, balance.jackHandleReach);
            }

            // Added last: it reads the parts it is handed, all of which exist by now.
            Jack component = jack.gameObject.AddComponent<Jack>();
            component.Configure(parts, theme);
            return component;
        }
    }
}
