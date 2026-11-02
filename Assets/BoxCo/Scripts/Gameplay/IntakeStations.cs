using System.Collections.Generic;
using BoxCo.Core;
using BoxCo.Data;
using FishNet;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The X-ray scanner: the only place in the game that says a box is cold or fragile.
    ///
    /// The host starts and finishes a pass; every machine derives belt position and screen content from
    /// the entry tick carried by the parked parcel. No parcel physics or per-frame network transform.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Scanner : MonoBehaviour
    {
        private StorageSurface _surface;
        private Transform _cold;
        private Transform _fragile;
        private Transform _sweep;
        private Renderer _name;
        private Renderer _screen;
        private Color _idleColor;
        private Color _liveColor;
        private Color _nameInk;
        private float _travelDistance;
        private float _beltSpeed;
        private float _resultSeconds;
        private AudioConfig _audio;
        private AudioSource _belt;
        private Transform _carrier;
        private Parcel _reading;
        private bool _beeped;
        private bool _lastCold;
        private bool _lastFragile;
        private string _lastName;
        private uint _lastExitTick;

        public void Configure(
            StorageSurface surface, Renderer screen, Renderer name, Transform cold, Transform fragile,
            Transform sweep, Color idleColor, Color liveColor, float travelDistance,
            BalanceConfig balance)
        {
            _surface = surface;
            _carrier = new GameObject("BeltCarrier").transform;
            _carrier.SetParent(surface.transform, false);
            _screen = screen;
            _name = name;
            _cold = cold;
            _fragile = fragile;
            _sweep = sweep;
            _idleColor = idleColor;
            _liveColor = liveColor;
            _nameInk = GameContext.Instance != null && GameContext.Instance.Registry != null
                       && GameContext.Instance.Registry.Theme != null
                ? GameContext.Instance.Registry.Theme.printInk : Color.black;
            _travelDistance = travelDistance;
            _beltSpeed = Mathf.Max(0.01f, balance.scannerBeltSpeed);
            _resultSeconds = balance.scannerResultSeconds;
            _audio = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Audio : null;
            _belt = gameObject.AddComponent<AudioSource>();
            _belt.playOnAwake = false;
            _belt.spatialBlend = 1f;
            _belt.loop = true;
            if (_audio != null)
            {
                _belt.clip = _audio.scannerBeltLoop;
                _belt.volume = _audio.scannerVolume;
                _belt.minDistance = _audio.buttonMinDistance;
                _belt.maxDistance = _audio.buttonMaxDistance;
            }
            Clear();
        }

        private void Update()
        {
            if (_surface == null)
            {
                return;
            }

            Parcel on = null;
            foreach (Parcel parcel in _surface.Grid.Occupants)
            {
                if (parcel != null)
                {
                    on = parcel;
                    break;
                }
            }

            if (on != _reading)
            {
                _reading = on;
                _beeped = false;
                if (on != null)
                {
                    _carrier.position = _surface.GetPlacementPosition(on, on.OriginCell, on.Orientation);
                    _carrier.rotation = _surface.transform.rotation;
                    on.transform.SetParent(_carrier, true);
                    on.transform.localPosition = Vector3.zero;
                    on.transform.localRotation = ParcelOrientation.Get(on.Orientation);
                }

                if (on != null && InstanceFinder.IsServerStarted)
                {
                    on.ServerStartScan(InstanceFinder.TimeManager.Tick);
                }
            }

            if (_reading == null)
            {
                bool lingering = _lastExitTick != 0
                    && Elapsed(_lastExitTick) < _resultSeconds;
                ShowResult(lingering && _lastCold, lingering && _lastFragile,
                    lingering ? _lastName : null);
                SetScreen(lingering);
                SetBelt(false);
                if (_sweep != null)
                {
                    _sweep.gameObject.SetActive(false);
                }
                return;
            }

            uint entry = _reading.ScannerEntryTick;
            float duration = _travelDistance / _beltSpeed;
            // The parcel encodes tick + 1 so tick zero remains a valid start time.
            float elapsed = entry == 0 ? 0f : Elapsed(entry - 1);
            float t = _reading.ScannerFinished ? 1f : Mathf.Clamp01(elapsed / duration);
            float progress = t * t;
            Vector3 input = _surface.GetPlacementPosition(
                _reading, _reading.OriginCell, _reading.Orientation);
            _carrier.position = input + transform.forward * (_travelDistance * progress);
            bool travelling = !_reading.ScannerFinished;
            SetBelt(travelling);

            if (_sweep != null)
            {
                _sweep.gameObject.SetActive(travelling);
                Vector3 at = _sweep.localPosition;
                _sweep.localPosition = new Vector3(Mathf.Lerp(-0.13f, 0.13f, progress), at.y, at.z);
            }

            if (entry != 0 && progress >= 0.5f && !_beeped)
            {
                _beeped = true;
                if (_audio != null)
                {
                    Sfx.PlayAt(_audio.scannerBeep, transform.position, _audio.scannerVolume,
                        _audio.buttonMinDistance, _audio.buttonMaxDistance);
                }
            }

            if (InstanceFinder.IsServerStarted && entry != 0)
            {
                if (progress >= 0.5f && !_reading.NamePrinted)
                {
                    _reading.ServerPrintName(ScreenFacingFace(_reading));
                }

                if (t >= 1f && !_reading.ScannerFinished)
                {
                    _reading.ServerFinishScan();
                }
            }

            if (entry != 0 && t >= 1f)
            {
                _lastExitTick = entry - 1 + (uint)Mathf.CeilToInt(duration
                    / (float)InstanceFinder.TimeManager.TickDelta);
                _lastCold = _reading.Storage == StorageKind.Cold;
                _lastFragile = _reading.Fragile;
                _lastName = _reading.RecipientName;
            }

            bool showing = entry != 0 && progress >= 0.5f
                && (t < 1f || Elapsed(_lastExitTick) < _resultSeconds);
            ShowResult(showing && _reading.Storage == StorageKind.Cold,
                showing && _reading.Fragile, showing ? _reading.RecipientName : null);
            SetScreen(showing);
        }

        private static float Elapsed(uint startTick)
        {
            uint now = InstanceFinder.TimeManager.Tick;
            return now < startTick ? 0f
                : (float)((now - startTick) * InstanceFinder.TimeManager.TickDelta);
        }

        private void SetBelt(bool moving)
        {
            if (_belt == null || _belt.clip == null)
            {
                return;
            }

            if (moving && !_belt.isPlaying)
            {
                _belt.Play();
            }
            else if (!moving && _belt.isPlaying)
            {
                _belt.Stop();
            }
        }

        private byte ScreenFacingFace(Parcel parcel)
        {
            Vector3 towardScreen = parcel.transform.InverseTransformDirection(-transform.right);
            byte face = 0;
            float best = float.NegativeInfinity;
            foreach (byte side in new byte[] { 0, 1, 4, 5 })
            {
                float facing = Vector3.Dot(StampPrint.NormalOf(side), towardScreen);
                if (facing > best)
                {
                    best = facing;
                    face = side;
                }
            }

            return face;
        }

        private void Clear()
        {
            ShowResult(false, false, null);
            SetScreen(false);

            if (_sweep != null)
            {
                _sweep.gameObject.SetActive(false);
            }
        }

        private void ShowResult(bool cold, bool fragile, string name)
        {
            SetSymbol(_cold, cold);
            SetSymbol(_fragile, fragile);
            if (_name != null)
            {
                _name.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(name));
                if (!string.IsNullOrEmpty(name))
                {
                    _name.sharedMaterial = Visual.ParcelPrintKit.Name(name, _nameInk);
                }
            }
        }

        private static void SetSymbol(Transform symbol, bool shown)
        {
            if (symbol != null)
            {
                symbol.gameObject.SetActive(shown);
            }
        }

        private void SetScreen(bool live)
        {
            if (_screen != null)
            {
                _screen.material.color = live ? _liveColor : _idleColor;
            }
        }
    }

    /// <summary>
    /// The mechanical scales: the only place that says a box is heavy.
    ///
    /// A dial rather than a number, because §02.1 asks for the reading and not the weight - white
    /// means ordinary, red means heavy, and there is nothing in between to write down. Local like the
    /// scanner, and for the same reason.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Scales : MonoBehaviour
    {
        private const float LightAngle = 150f;
        private const float HeavyAngle = 10f;
        private const float RestAngle = 200f;

        private StorageSurface _surface;
        private Transform _needle;
        private AudioConfig _audio;

        private Parcel _weighing;
        private float _angle = RestAngle;
        private float _wobble;

        public void Configure(StorageSurface surface, Transform needle)
        {
            _surface = surface;
            _needle = needle;
            _audio = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Audio
                : null;
        }

        private void Update()
        {
            if (_surface == null || _needle == null)
            {
                return;
            }

            Parcel on = null;
            foreach (Parcel parcel in _surface.Grid.Occupants)
            {
                if (parcel != null)
                {
                    on = parcel;
                    break;
                }
            }

            if (on != _weighing)
            {
                _weighing = on;
                if (on != null)
                {
                    // The spring's own answer: one click for an ordinary box, a bell and a shudder for
                    // a heavy one. The sound is half the reading - it carries across the hall.
                    _wobble = on.Heavy ? 14f : 4f;
                    PlayAt(on.Heavy);
                }
            }

            float target = _weighing == null ? RestAngle : (_weighing.Heavy ? HeavyAngle : LightAngle);

            // Springs settle rather than snap, and a needle that overshoots and comes back is the
            // whole reason this is a dial and not a label.
            _wobble = Mathf.MoveTowards(_wobble, 0f, 22f * Time.deltaTime);
            _angle = Mathf.Lerp(_angle, target, 1f - Mathf.Exp(-9f * Time.deltaTime));
            float shown = _angle + Mathf.Sin(Time.time * 26f) * _wobble;

            _needle.localRotation = Quaternion.Euler(0f, 0f, shown);
        }

        private void PlayAt(bool heavy)
        {
            if (_audio == null)
            {
                return;
            }

            AudioClip clip = heavy ? _audio.scalesHeavy : _audio.scalesLight;
            Sfx.PlayAt(clip, transform.position, _audio.scalesVolume,
                _audio.buttonMinDistance, _audio.buttonMaxDistance);
        }
    }

    /// <summary>
    /// Builds the intake corner: the scanner and the scales, side by side on the way in from the bay.
    /// Scenery, like the packing bench - every machine makes its own, and nothing about it replicates.
    /// </summary>
    public static class IntakeBuilder
    {
        public static void Build(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, Vector3 at)
        {
            float cell = balance.cellSize;

            // The scanner alone: the scales are equipment, bought and stood by the keeper.
            BuildScanner(root, config, balance, at, cell);
        }

        private static void BuildScanner(
            Transform root, DepotGreyboxConfig config, BalanceConfig balance, Vector3 at, float cell)
        {
            int cells = Mathf.Max(1, config.scannerCells);
            float width = cells * cell;
            float length = Mathf.Max(width * 3f, config.scannerBeltLength);
            float height = config.scannerHeight;

            var station = new GameObject("Scanner").transform;
            station.SetParent(root, false);
            station.localPosition = at;
            station.localRotation = Quaternion.Euler(0f, -90f, 0f);

            Material shell = GreyboxMaterials.Shared(config.scannerColor);
            const float beltThickness = 0.04f;
            float bodyHeight = height - beltThickness;

            var solids = new List<Transform>
            {
                // Body meets the underside of the belt; coincident top faces cause Z-fighting.
                CreateBox(station, "Body", new Vector3(0f, bodyHeight * 0.5f, 0f),
                    new Vector3(width + 0.2f, bodyHeight, length + 0.2f), shell),
                CreateBox(station, "Belt", new Vector3(0f, height - beltThickness * 0.5f, 0f),
                    new Vector3(width, beltThickness, length), GreyboxMaterials.Shared(config.scannerScreenIdle))
            };

            float tunnelHeight = Mathf.Max(config.scannerHeadroomCells * cell, 0.75f);
            foreach (int s in new[] { -1, 1 })
            {
                solids.Add(CreateBox(station, "TunnelWall",
                    new Vector3(s * (width * 0.5f + 0.06f), height + tunnelHeight * 0.5f, 0f),
                    new Vector3(0.1f, tunnelHeight, width * 0.85f), shell));
            }

            CreateBox(station, "TunnelRoof", new Vector3(0f, height + tunnelHeight + 0.06f, 0f),
                new Vector3(width + 0.24f, 0.12f, width * 0.85f), shell);

            var anchor = new GameObject("Surface").transform;
            anchor.SetParent(station, false);
            anchor.localPosition = new Vector3(-width * 0.5f, height, -length * 0.5f);

            var surface = anchor.gameObject.AddComponent<StorageSurface>();
            surface.Configure(new Vector2Int(cells, cells), Mathf.Max(1, config.scannerHeadroomCells),
                cell, "сканер");
            surface.SingleItemOnly = true;
            surface.AssignShelfId(SurfaceIds.Scanner);

            // The machine is the surface as far as the aim goes: the belt and its body are siblings of the anchor,
            // and the tunnel walls are what a player at the input end is looking at.
            SurfaceProxy.Mark(surface, solids.ToArray());

            // The screen faces the player along the long side of the tunnel.
            var panel = new GameObject("Screen").transform;
            panel.SetParent(station, false);
            panel.localPosition = new Vector3(-(width * 0.5f + 0.18f), height + 0.52f, 0f);
            panel.localRotation = Quaternion.Euler(-18f, -90f, 0f);

            GameObject glassPane = Visual.PartKit.Box(panel, "Pane", Vector3.zero,
                new Vector3(0.54f, 0.36f, 0.02f), GreyboxMaterials.Shared(config.scannerScreenIdle));

            Material inkM = GreyboxMaterials.Shared(config.scannerInkColor);
            Transform cold = Visual.StationKit.Snowflake(panel, inkM, 0.15f);
            cold.localPosition = new Vector3(-0.1f, 0.055f, 0.018f);

            Transform fragile = Visual.StationKit.Glass(panel, inkM, 0.2f);
            fragile.localPosition = new Vector3(0.1f, 0.055f, 0.018f);

            Renderer name = Visual.StationKit.NamePlate(panel, inkM);

            GameObject sweep = Visual.PartKit.Box(panel, "Sweep", new Vector3(0f, 0f, 0.016f),
                new Vector3(0.02f, 0.28f, 0.006f), GreyboxMaterials.Shared(config.scannerInkColor));

            // Added last, when the surface and the screen it reads already exist.
            station.gameObject.AddComponent<Scanner>().Configure(
                surface, glassPane.GetComponent<Renderer>(), name, cold, fragile, sweep.transform,
                config.scannerScreenIdle, config.scannerScreenLive, length - width, balance);
        }

        /// <summary>Builds the scales at the root's origin; the equipment keeper stands them.</summary>
        public static Transform BuildScales(Transform root, DepotGreyboxConfig config, BalanceConfig balance)
        {
            float cell = balance.cellSize;
            int cells = Mathf.Max(1, config.scalesCells);
            float width = cells * cell;
            float height = config.scalesHeight;

            var station = new GameObject("Scales").transform;
            station.SetParent(root, false);

            Material shell = GreyboxMaterials.Shared(config.scalesColor);

            float baseHeight = config.palletBaseHeight;
            var solids = new List<Transform>
            {
                CreateBox(station, "PalletBase", new Vector3(0f, baseHeight * 0.5f, 0f),
                    new Vector3(config.scalesPalletSize.x, baseHeight, config.scalesPalletSize.y),
                    GreyboxMaterials.Shared(config.palletBaseColor))
            };
            var machine = new GameObject("ScalesMachine").transform;
            machine.SetParent(station, false);
            machine.localPosition = Vector3.up * baseHeight;

            solids.Add(CreateBox(machine, "Column", new Vector3(0f, height * 0.5f, 0f),
                new Vector3(0.22f, height, 0.22f), shell));

            solids.Add(CreateBox(machine, "Foot", new Vector3(0f, 0.04f, 0f), new Vector3(0.5f, 0.08f, 0.5f), shell));

            solids.Add(CreateBox(machine, "Pan", new Vector3(0f, height - 0.03f, 0f),
                new Vector3(width + 0.14f, 0.06f, width + 0.14f), shell));

            var anchor = new GameObject("Surface").transform;
            anchor.SetParent(machine, false);
            anchor.localPosition = new Vector3(-width * 0.5f, height, -width * 0.5f);

            var surface = anchor.gameObject.AddComponent<StorageSurface>();
            surface.Configure(new Vector2Int(cells, cells), Mathf.Max(1, config.scalesHeadroomCells),
                cell, "весы");
            surface.SingleItemOnly = true;
            surface.AssignShelfId(SurfaceIds.Scales);

            var panTarget = new GameObject("PanTarget").transform;
            panTarget.SetParent(anchor, false);
            panTarget.localPosition = new Vector3(width * 0.5f, 0.005f, width * 0.5f);
            var panCollider = panTarget.gameObject.AddComponent<BoxCollider>();
            panCollider.size = new Vector3(width, 0.01f, width);

            // The dial on a post beside the pan, off-centre, so the widest box the pan takes (all of it, the
            // pan being its footprint) never stands between it and the person at the scales. The working side
            // is +Z: the dial looks that way and is tipped up towards the eyes, not down at the floor. Its
            // centre is a radius and a hand's breadth clear of the pan's edge; it is part of the machine, so it
            // goes wherever the jack takes the scales.
            float postX = -(width * 0.5f + config.scalesDialRadius + 0.06f);
            float dialY = height + config.scalesDialHeight;
            solids.Add(CreateBox(machine, "Arm", new Vector3(postX * 0.5f, 0.04f, 0f),
                new Vector3(Mathf.Abs(postX), 0.08f, 0.12f), shell));
            solids.Add(CreateBox(machine, "Post", new Vector3(postX, (0.08f + dialY) * 0.5f, 0f),
                new Vector3(0.05f, dialY - 0.08f, 0.05f), shell));

            var face = new GameObject("Face").transform;
            face.SetParent(machine, false);
            face.localPosition = new Vector3(postX, dialY, 0.03f);
            face.localRotation = Quaternion.Euler(DialTiltUp, 180f, 0f);

            Transform needle = Visual.StationKit.Dial(
                face, config.scalesDialRadius,
                GreyboxMaterials.Shared(config.scalesDialColor),
                GreyboxMaterials.Shared(config.scalesLightColor),
                GreyboxMaterials.Shared(config.scalesHeavyColor),
                GreyboxMaterials.Shared(config.scalesNeedleColor));

            // Every solid of the machine stands for its pan while a box is in the hands; with empty hands the
            // piece answers as before («Весы переставляют рохлей»).
            SurfaceProxy.Mark(surface, solids.ToArray());

            station.gameObject.AddComponent<Scales>().Configure(surface, needle);
            return station;
        }

        // How far the scales' dial is tipped up from upright, degrees: from a dial at about 1.25 m to eyes at 1.7 m
        // a metre or so away, which is where somebody putting a box on the pan stands.
        private const float DialTiltUp = 20f;

        private static Transform CreateBox(Transform parent, string name, Vector3 centre, Vector3 size, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = centre;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
            return box.transform;
        }
    }
}
