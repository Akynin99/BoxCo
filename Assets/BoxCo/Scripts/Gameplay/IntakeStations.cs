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
    /// Nothing about it is game state. The properties are already replicated on the parcel - what this
    /// adds is the one surface in the depot where they are *shown*, which is what makes them hidden
    /// everywhere else. So every machine runs its own scanner over its own copy of the cargo, and two
    /// players at the same scanner see the same screen because they are reading the same parcel.
    ///
    /// The result lives while the box does. Lift it off and the screen clears (tech plan C9): a reading
    /// that lingered would let the crew scan once and queue boxes behind it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Scanner : MonoBehaviour
    {
        /// <summary>How long the box takes to go through before the screen answers.</summary>
        private const float SweepSeconds = 0.8f;

        private StorageSurface _surface;
        private Transform _cold;
        private Transform _fragile;
        private Transform _sweep;
        private Renderer _screen;
        private Color _idleColor;
        private Color _liveColor;

        private Parcel _reading;
        private float _startedAt = -1f;

        public void Configure(
            StorageSurface surface, Renderer screen, Transform cold, Transform fragile, Transform sweep,
            Color idleColor, Color liveColor)
        {
            _surface = surface;
            _screen = screen;
            _cold = cold;
            _fragile = fragile;
            _sweep = sweep;
            _idleColor = idleColor;
            _liveColor = liveColor;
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
                _startedAt = on != null ? Time.time : -1f;
                Clear();
            }

            if (_reading == null)
            {
                return;
            }

            float t = Mathf.Clamp01((Time.time - _startedAt) / SweepSeconds);

            if (_sweep != null)
            {
                // A bar of light crossing the screen while it works, then parked out of the way.
                _sweep.gameObject.SetActive(t < 1f);
                Vector3 at = _sweep.localPosition;
                _sweep.localPosition = new Vector3(Mathf.Lerp(-0.13f, 0.13f, t), at.y, at.z);
            }

            if (t < 1f)
            {
                return;
            }

            if (InstanceFinder.IsServerStarted && !_reading.NamePrinted)
            {
                _reading.ServerPrintName(ScreenFacingFace(_reading));
            }

            // Both symbols at once when a box is both, which is the case the screen exists for.
            SetSymbol(_cold, _reading.Storage == StorageKind.Cold);
            SetSymbol(_fragile, _reading.Fragile);
            SetScreen(true);
        }

        private byte ScreenFacingFace(Parcel parcel)
        {
            Vector3 towardScreen = parcel.transform.InverseTransformDirection(-transform.forward);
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
            SetSymbol(_cold, false);
            SetSymbol(_fragile, false);
            SetScreen(false);

            if (_sweep != null)
            {
                _sweep.gameObject.SetActive(false);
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
            float height = config.scannerHeight;

            var station = new GameObject("Scanner").transform;
            station.SetParent(root, false);
            station.localPosition = at;

            Material shell = GreyboxMaterials.Shared(config.scannerColor);

            CreateBox(station, "Body", new Vector3(0f, height * 0.5f, 0f),
                new Vector3(width + 0.2f, height, width + 0.2f), shell);

            // The arch the box passes under - what makes it an X-ray cabinet rather than a table.
            foreach (int s in new[] { -1, 1 })
            {
                CreateBox(station, "Post", new Vector3(s * (width * 0.5f + 0.06f), height + 0.3f, 0f),
                    new Vector3(0.09f, 0.6f, width * 0.9f), shell);
            }

            CreateBox(station, "Hood", new Vector3(0f, height + 0.62f, 0f),
                new Vector3(width + 0.24f, 0.12f, width * 0.95f), shell);

            var anchor = new GameObject("Surface").transform;
            anchor.SetParent(station, false);
            anchor.localPosition = new Vector3(-width * 0.5f, height, -width * 0.5f);

            var surface = anchor.gameObject.AddComponent<StorageSurface>();
            surface.Configure(new Vector2Int(cells, cells), Mathf.Max(1, config.scannerHeadroomCells),
                cell, "сканер");
            surface.AssignShelfId(SurfaceIds.Scanner);

            // The screen: on the near side, angled up, where somebody standing at the machine reads it.
            var panel = new GameObject("Screen").transform;
            panel.SetParent(station, false);
            panel.localPosition = new Vector3(0f, height + 0.42f, -(width * 0.5f + 0.16f));
            panel.localRotation = Quaternion.Euler(-18f, 180f, 0f);

            GameObject glassPane = Visual.PartKit.Box(panel, "Pane", Vector3.zero,
                new Vector3(0.44f, 0.3f, 0.02f), GreyboxMaterials.Shared(config.scannerScreenIdle));

            Material inkM = GreyboxMaterials.Shared(config.scannerInkColor);
            Transform cold = Visual.StationKit.Snowflake(panel, inkM, 0.15f);
            cold.localPosition = new Vector3(-0.1f, 0f, -0.018f);

            Transform fragile = Visual.StationKit.Glass(panel, inkM, 0.2f);
            fragile.localPosition = new Vector3(0.1f, 0f, -0.018f);

            GameObject sweep = Visual.PartKit.Box(panel, "Sweep", new Vector3(0f, 0f, -0.016f),
                new Vector3(0.02f, 0.28f, 0.006f), GreyboxMaterials.Shared(config.scannerInkColor));

            // Added last, when the surface and the screen it reads already exist.
            station.gameObject.AddComponent<Scanner>().Configure(
                surface, glassPane.GetComponent<Renderer>(), cold, fragile, sweep.transform,
                config.scannerScreenIdle, config.scannerScreenLive);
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

            CreateBox(station, "Column", new Vector3(0f, height * 0.5f, 0f),
                new Vector3(0.22f, height, 0.22f), shell);

            CreateBox(station, "Foot", new Vector3(0f, 0.04f, 0f), new Vector3(0.5f, 0.08f, 0.5f), shell);

            CreateBox(station, "Pan", new Vector3(0f, height - 0.03f, 0f),
                new Vector3(width + 0.14f, 0.06f, width + 0.14f), shell);

            var anchor = new GameObject("Surface").transform;
            anchor.SetParent(station, false);
            anchor.localPosition = new Vector3(-width * 0.5f, height, -width * 0.5f);

            var surface = anchor.gameObject.AddComponent<StorageSurface>();
            surface.Configure(new Vector2Int(cells, cells), Mathf.Max(1, config.scalesHeadroomCells),
                cell, "весы");
            surface.AssignShelfId(SurfaceIds.Scales);

            // The dial on a stalk behind the pan, tilted towards whoever put the box on it.
            var face = new GameObject("Face").transform;
            face.SetParent(station, false);
            face.localPosition = new Vector3(0f, height + config.scalesDialHeight, -0.22f);
            face.localRotation = Quaternion.Euler(-20f, 180f, 0f);

            Transform needle = Visual.StationKit.Dial(
                face, config.scalesDialRadius,
                GreyboxMaterials.Shared(config.scalesDialColor),
                GreyboxMaterials.Shared(config.scalesLightColor),
                GreyboxMaterials.Shared(config.scalesHeavyColor),
                GreyboxMaterials.Shared(config.scalesNeedleColor));

            station.gameObject.AddComponent<Scales>().Configure(surface, needle);
            return station;
        }

        private static void CreateBox(Transform parent, string name, Vector3 centre, Vector3 size, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = centre;
            box.transform.localScale = size;
            box.GetComponent<MeshRenderer>().sharedMaterial = material;
        }
    }
}
