using System.Collections.Generic;
using BoxCo.Data;
using BoxCo.Visual;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Presentation for one parcel: the boxed-up look under a VisualRoot, the highlight, and the face
    /// it pulls when it is broken. The three reading distances of GDD v2 §02 - size and silhouette from
    /// across the room, the QR on the lid nearby, and the printed name after scanning.
    ///
    /// A pure view. It owns no state, decides nothing and never talks to the network - the authoritative
    /// parcel state lives next to it on the same object and replicates separately.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ParcelView : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>How far towards white a parcel goes while the player is aiming at it.</summary>
        private const float HighlightBlend = 0.55f;

        private MaterialPropertyBlock _propertyBlock;
        private MeshRenderer _body;
        private Transform _visualRoot;
        private BalanceConfig _balance;
        private VisualTheme _theme;
        private Parcel _parcel;
        private Transform _prints;
        private readonly List<Mesh> _printMeshes = new List<Mesh>();
        private int _drawingVersion = -1;
        private bool _printsDirty;
        private Transform _flaps;
        private Transform _streaks;
        private Transform _shading;
        private Transform _qr;
        private Transform _name;
        private Color _baseColor = Color.grey;
        private bool _highlighted;
        private bool _wet;
        private bool _crushed;
        private int _objectId = -1;
        private byte _shownNameFace = 255;

        /// <summary>Builds the whole look from what the parcel is. Called once, from the parcel's build.</summary>
        public void Build(Parcel parcel, DefinitionRegistry registry)
        {
            if (parcel == null || registry == null || registry.Balance == null || registry.Theme == null)
            {
                Debug.LogError("[BOXCO] Cannot build a parcel view without the parcel and its configs.", this);
                return;
            }

            _balance = registry.Balance;
            _theme = registry.Theme;
            _parcel = parcel;

            _body = ParcelVisualKit.Build(
                transform, registry.Theme, parcel.Dimensions, out _visualRoot);

            ApplyFlags(parcel.Flags);
            if (_shading == null)
            {
                BuildShading();
            }
            RefreshIdentity();

            // Late join walks into a depot whose boxes are already marked, so the marks are part of
            // building the look and not only something that happens while somebody watches.
            ApplyPrints();
        }

        private void Update()
        {
            if (_parcel != null)
            {
                RefreshIdentity();
                if (_printsDirty || _drawingVersion != StampSlots.DrawingVersion)
                {
                    ApplyPrints();
                }
            }
        }

        internal void InvalidatePrints() => _printsDirty = true;

        private void ReleasePrints()
        {
            if (_prints != null)
            {
                _prints.gameObject.SetActive(false);
                Destroy(_prints.gameObject);
                _prints = null;
            }
            foreach (Mesh mesh in _printMeshes)
            {
                Destroy(mesh);
            }
            _printMeshes.Clear();
        }

        private void OnDestroy() => ReleasePrints();

        private void RefreshIdentity()
        {
            if (_parcel.ObjectId >= 0 && _parcel.ObjectId != _objectId)
            {
                _objectId = _parcel.ObjectId;
                _baseColor = _wet ? _theme.cardboardWet : ParcelVisualKit.Cardboard(_theme, _objectId);
                _body.sharedMaterial = MaterialKit.Matte(_baseColor);
                BuildQr();
                BuildStreaks();
                Repaint();
            }

            byte face = _parcel.NamePrinted ? _parcel.NameFace : (byte)255;
            if (face != _shownNameFace)
            {
                _shownNameFace = face;
                BuildName();
            }
        }

        /// <summary>
        /// Wet uses the wet tint and crushed uses the crushed silhouette, even when both apply.
        /// </summary>
        public void ApplyFlags(ParcelFlags flags)
        {
            bool wet = (flags & ParcelFlags.Wet) != 0;
            bool crushed = (flags & ParcelFlags.Crushed) != 0;
            bool opened = (flags & ParcelFlags.Opened) != 0;

            bool shapeChanged = _crushed != crushed;
            bool surfaceChanged = _wet != wet || shapeChanged;
            _wet = wet;
            _crushed = crushed;
            _baseColor = wet ? _theme.cardboardWet : ParcelVisualKit.Cardboard(_theme, _objectId);
            _body.sharedMaterial = MaterialKit.Matte(_baseColor);
            Material tape = MaterialKit.Tape(wet ? _theme.tapeWet : _theme.tape);
            foreach (string part in new[] { "Tape_Top", "Tape_Front", "Tape_Back" })
            {
                Transform strip = _visualRoot.Find(part);
                strip.GetComponent<MeshRenderer>().sharedMaterial = tape;
                strip.gameObject.SetActive(!opened);
            }
            if (shapeChanged)
            {
                ParcelVisualKit.SetShape(_visualRoot, _parcel.Dimensions, _theme, crushed);
                BuildShading();
            }
            if (surfaceChanged)
            {
                BuildQr();
                BuildName();
                BuildStreaks();
                ApplyPrints();
            }
            if (_qr != null)
            {
                _qr.gameObject.SetActive(!opened);
            }
            ApplyOpenFlaps(opened);

            Repaint();
        }

        private void BuildQr()
        {
            if (_qr != null)
            {
                Destroy(_qr.gameObject);
                _qr = null;
            }

            if (_objectId < 0)
            {
                return;
            }

            Vector3 size = _parcel.Dimensions;
            float side = Mathf.Min(size.x * 0.23f, size.z * 0.28f, 0.085f);
            Vector3 center = new Vector3(size.x * 0.29f, size.y * 0.5f, 0f);
            _qr = PartKit.VisualRoot(transform, "QrPrint");
            PlaceInk(_qr, "QR", 2, center, side, side,
                ParcelPrintKit.Qr(_objectId, _theme.printInk));
            _qr.gameObject.SetActive(!_parcel.Opened);
        }

        private void BuildName()
        {
            if (_name != null)
            {
                Destroy(_name.gameObject);
                _name = null;
            }

            if (!_parcel.NamePrinted || _parcel.NameFace > 5)
            {
                return;
            }

            byte face = _parcel.NameFace;
            StampPrint.AxesOf(face, out Vector3 across, out Vector3 up);
            Vector3 normal = StampPrint.NormalOf(face);
            Vector3 size = _parcel.Dimensions;
            float width = Mathf.Abs(Vector3.Dot(size, across)) * 0.78f;
            float height = Mathf.Min(size.y * 0.29f, 0.075f);
            float halfOut = Mathf.Abs(Vector3.Dot(size, normal)) * 0.5f;
            Vector3 center = normal * halfOut + up * (size.y * 0.06f);
            _name = PartKit.VisualRoot(transform, "RecipientPrint");
            PlaceInk(_name, "Name", face, center, width, height,
                ParcelPrintKit.Name(_parcel.RecipientName, _theme.printInk));
        }

        private void BuildStreaks()
        {
            if (_streaks != null)
            {
                Destroy(_streaks.gameObject);
                _streaks = null;
            }

            if (!_wet || _objectId < 0)
            {
                return;
            }

            _streaks = PartKit.VisualRoot(transform, "WetStreaks");
            Vector3 size = _parcel.Dimensions;
            foreach (byte face in new byte[] { 0, 1, 2, 4, 5 })
            {
                StampPrint.AxesOf(face, out Vector3 across, out Vector3 up);
                Vector3 normal = StampPrint.NormalOf(face);
                float width = Mathf.Abs(Vector3.Dot(size, across)) * 0.93f;
                float height = Mathf.Abs(Vector3.Dot(size, up)) * 0.93f;
                float halfOut = Mathf.Abs(Vector3.Dot(size, normal)) * 0.5f;
                PlaceInk(_streaks, $"Streak_{face}", face, normal * (halfOut - 0.0005f), width, height,
                    ParcelPrintKit.WetStreak(_objectId * 17 + face, _theme.cardboardWetStreak));
            }
        }

        private void BuildShading()
        {
            if (_shading != null)
            {
                Destroy(_shading.gameObject);
            }

            _shading = PartKit.VisualRoot(transform, "CornerShade");
            Vector3 size = _parcel.Dimensions;
            foreach (byte face in new byte[] { 0, 1, 2, 4, 5 })
            {
                StampPrint.AxesOf(face, out Vector3 across, out Vector3 up);
                Vector3 normal = StampPrint.NormalOf(face);
                float width = Mathf.Abs(Vector3.Dot(size, across)) * 0.95f;
                float height = Mathf.Abs(Vector3.Dot(size, up)) * 0.95f;
                float halfOut = Mathf.Abs(Vector3.Dot(size, normal)) * 0.5f;
                PlaceInk(_shading, $"Shade_{face}", face, normal * (halfOut - 0.001f), width, height,
                    ParcelPrintKit.CornerShade());
            }
        }

        private void PlaceInk(Transform parent, string name, byte face, Vector3 center,
            float width, float height, Material material)
        {
            StampPrint.AxesOf(face, out Vector3 across, out Vector3 up);
            Vector3 normal = StampPrint.NormalOf(face);
            across = Vector3.Cross(up, normal);
            Mesh mesh = ParcelPrintKit.FacePatch(_parcel.Dimensions, center, across, up, normal,
                width, height, _crushed);
            PartKit.Place(parent, name, Vector3.zero, mesh, material);
        }

        /// <summary>
        /// The four flaps standing up off the lid of a box that has been opened.
        ///
        /// Four flaps, the torn end of the tape and paper hide what was inside.
        /// </summary>
        private void ApplyOpenFlaps(bool opened)
        {
            if (_flaps != null)
            {
                Destroy(_flaps.gameObject);
                _flaps = null;
            }

            if (!opened || _parcel == null || _theme == null)
            {
                return;
            }

            Vector3 size = _parcel.Dimensions;
            float thickness = Mathf.Min(size.x, size.z) * 0.02f;
            Material card = MaterialKit.Matte(_baseColor);

            _flaps = PartKit.VisualRoot(transform, "Flaps");

            // Two along X and two along Z, hinged at the rim and leaning outwards.
            for (int i = 0; i < 4; i++)
            {
                bool alongX = i < 2;
                int sign = i % 2 == 0 ? 1 : -1;
                float half = (alongX ? size.z : size.x) * 0.5f;
                float span = (alongX ? size.x : size.z) * 0.96f;
                float length = half * 0.9f;

                Vector3 hinge = alongX
                    ? new Vector3(0f, size.y * 0.5f, sign * half)
                    : new Vector3(sign * half, size.y * 0.5f, 0f);
                if (_crushed)
                {
                    hinge = MeshKit.CrushPoint(hinge, size);
                }

                var flap = new GameObject($"Flap_{i}").transform;
                flap.SetParent(_flaps, false);
                flap.localPosition = hinge;
                // Leaning out over the edge they are hinged on: a rotation about X tips a flap along
                // Z and one about Z tips it along X, which is why the two cases use opposite signs.
                flap.localRotation = alongX
                    ? Quaternion.Euler(sign * 62f, 0f, 0f)
                    : Quaternion.Euler(0f, 0f, sign * -62f);

                PartKit.Box(flap, "Card", new Vector3(0f, length * 0.5f, 0f),
                    alongX
                        ? new Vector3(span, length, thickness)
                        : new Vector3(thickness, length, span),
                    card);
            }

            Vector3 opening = new Vector3(0f, size.y * 0.5f, 0f);
            if (_crushed)
            {
                opening = MeshKit.CrushPoint(opening, size);
            }
            PartKit.Box(_flaps, "InnerShadow", opening + Vector3.up * 0.003f,
                new Vector3(size.x * 0.85f, 0.004f, size.z * 0.85f),
                MaterialKit.Matte(_theme.cardboardDark * 0.6f));

            Material paper = MaterialKit.Matte(_theme.label);
            float piece = Mathf.Min(size.x, size.z) * 0.17f;
            for (int i = 0; i < 5; i++)
            {
                float x = ((i * 3) % 5 - 2) * size.x * 0.14f;
                float z = ((i * 2) % 5 - 2) * size.z * 0.12f;
                Vector3 paperAt = new Vector3(x, size.y * 0.5f, z);
                if (_crushed)
                {
                    paperAt = MeshKit.CrushPoint(paperAt, size);
                }
                GameObject wad = PartKit.Rock(_flaps, $"Paper_{i}",
                    paperAt + Vector3.up * (piece * 0.3f), piece, i + 13, paper);
                wad.transform.localScale = new Vector3(1.2f, 0.38f, 0.9f);
            }

            var tornTape = PartKit.VisualRoot(_flaps, "TornTape");
            Vector3 tapeAt = new Vector3(0f, size.y * 0.5f, size.z * 0.5f);
            if (_crushed)
            {
                tapeAt = MeshKit.CrushPoint(tapeAt, size);
            }
            tornTape.localPosition = tapeAt + new Vector3(0f, piece * 0.45f, piece * 0.12f);
            tornTape.localRotation = Quaternion.Euler(35f, 0f, 0f);
            PartKit.Box(tornTape, "Fragment", Vector3.zero,
                new Vector3(size.x * 0.16f, 0.003f, piece * 0.9f),
                MaterialKit.Tape(_wet ? _theme.tapeWet : _theme.tape));
        }

        /// <summary>
        /// Redraws every mark on this box.
        ///
        /// Thrown away and rebuilt rather than kept in step one by one: a box carries a dozen marks at
        /// most, they change a handful of times in its life, and a diff would be more machinery than
        /// the thing it manages.
        ///
        /// Marks stay in the parcel frame; the same surface deformation bends their decal mesh.
        /// </summary>
        public void ApplyPrints()
        {
            if (_parcel == null || _balance == null)
            {
                return;
            }

            _printsDirty = false;
            _drawingVersion = StampSlots.DrawingVersion;
            ReleasePrints();

            IReadOnlyList<StampPrint> marks = _parcel.Prints;
            if (marks.Count == 0)
            {
                _prints = null;
                return;
            }

            StampSlots.Ensure(_balance.stampSlots, Color.black);

            _prints = PartKit.VisualRoot(transform, "Prints");
            Vector3 size = _parcel.Dimensions;
            float side = Mathf.Min(size.x, Mathf.Min(size.y, size.z))
                * _balance.stampPrintSize * _balance.stampPrintScale;
            var batches = new Dictionary<Material, ParcelPrintKit.StampMesh>();

            for (int i = 0; i < marks.Count; i++)
            {
                StampPrint mark = marks[i];
                Material material = mark.IsSmudge
                    ? StampSlots.Smudge(_theme, _wet)
                    : _wet ? StampSlots.WetMaterialOf(mark.Slot, mark.Revision)
                        : StampSlots.MaterialOf(mark.Slot, mark.Revision);
                if (material == null)
                {
                    continue;
                }

                if (!batches.TryGetValue(material, out ParcelPrintKit.StampMesh batch))
                {
                    batch = new ParcelPrintKit.StampMesh();
                    batches.Add(material, batch);
                }
                StampPrint.AxesOf(mark.Face, out _, out Vector3 up);
                Vector3 normal = StampPrint.NormalOf(mark.Face);
                Vector3 across = Vector3.Cross(up, normal);
                // Clear the tape's outer surface too; otherwise a mark centred on the sealing band disappears.
                batch.Add(size, mark.LocalPosition(size, 0f), across, up, normal, side, _crushed,
                    Mathf.Min(size.x, Mathf.Min(size.y, size.z)) * 0.012f + 0.0005f + i * 0.000001f);
            }
            foreach (KeyValuePair<Material, ParcelPrintKit.StampMesh> entry in batches)
            {
                Mesh mesh = entry.Value.Build();
                _printMeshes.Add(mesh);
                PartKit.Place(_prints, "StampBatch", Vector3.zero, mesh, entry.Key);
            }
        }

        /// <summary>
        /// Lifts the parcel the player is aiming at out of the pile. Purely local: what one player is looking
        /// at is nobody else's business, and it must never travel.
        /// </summary>
        public void SetHighlighted(bool highlighted)
        {
            if (_highlighted == highlighted)
            {
                return;
            }

            _highlighted = highlighted;
            Repaint();
        }

        /// <summary>
        /// One place that writes the property block. Base colour and highlight both land in the same
        /// colour, so setting either separately would erase the other.
        /// </summary>
        private void Repaint()
        {
            if (_body == null)
            {
                return;
            }

            Color tint = _highlighted
                ? Color.Lerp(_baseColor, Color.white, HighlightBlend)
                : _baseColor;

            _propertyBlock ??= new MaterialPropertyBlock();
            _body.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetColor(BaseColorId, tint);
            _body.SetPropertyBlock(_propertyBlock);
        }
    }
}
