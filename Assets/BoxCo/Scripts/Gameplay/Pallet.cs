using BoxCo.Core;
using BoxCo.Data;
using BoxCo.Net;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// One pallet's existence, as the network sees it: whether the film is cut, and where it is - on
    /// the vehicle's bed, on somebody's jack, or standing on the floor at a pose of the crew's choosing.
    ///
    /// The pose is the crew's because GDD v2.2 §01/§04 give the pallet no spot of its own: it goes
    /// wherever there is floor for it, and finding that floor is the evening's work. What is *on* the
    /// pallet replicates parcel by parcel through ordinary placements on its base, so this stays small.
    /// </summary>
    public struct PalletRecord
    {
        public ushort Number;

        /// <summary>Non-zero once somebody has cut the film. Never goes back.</summary>
        public byte Cut;

        /// <summary>Still on the vehicle's bed, where it arrived. Cleared the moment a jack takes it.</summary>
        public byte OnBed;

        /// <summary>Client id of whoever is wheeling it about on the jack, or -1.</summary>
        public int Carrier;

        /// <summary>Where it stands when it is on the floor.</summary>
        public float X;

        public float Z;
        public float Yaw;

        public bool IsCut => Cut != 0;
        public bool IsOnBed => OnBed != 0;
        public bool IsCarried => Carrier >= 0;
    }

    /// <summary>
    /// The pallet: local scenery over replicated truth.
    ///
    /// The base board, its one storage surface and the film are built by every machine from the
    /// record; the boxes are networked parcels parked on the base and stacked on each other like
    /// anywhere else, which is what lets the crew take any bottom box with its tower and is why late
    /// join is free. The film is the only thing with a life of its own: sealed until one cut, then gone -
    /// and with it the lock on the base, so an opened pallet is an ordinary place to put boxes (§10.1).
    /// A pallet outlives its cargo: emptied, it stays where it is until somebody wheels it to the skip.
    ///
    /// Where the whole thing stands is decided every frame from the record by the keeper, the way a
    /// client's position is decided from their queue slot: nothing about the pose is animated on the
    /// wire, only stated.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Pallet : MonoBehaviour, IInteractable
    {
        private const float CutSeconds = 0.7f;

        private Transform _film;
        private float _filmHeight;
        private float _baseTop;
        private float _cutStartedAt = -1f;

        public ushort Number { get; private set; }

        /// <summary>The one surface the towers stand on.</summary>
        public StorageSurface Base { get; private set; }

        /// <summary>Whether the film is off, as this machine currently shows it.</summary>
        public bool IsCut { get; private set; }

        /// <summary>The footprint on the floor, for the "is there room" question.</summary>
        public Vector3 Footprint { get; private set; }

        public void Configure(
            ushort number, StorageSurface baseSurface, Transform film, float baseTop, float filmHeight,
            Vector3 footprint)
        {
            Number = number;
            Base = baseSurface;
            _film = film;
            _baseTop = baseTop;
            _filmHeight = filmHeight;
            Footprint = footprint;
        }

        /// <summary>Anything at all still standing on the base. Towers count through their root.</summary>
        public bool IsEmpty => Base == null || Base.Grid.IsEmpty;

        /// <summary>This pallet's record on the session, or default if it has already gone.</summary>
        public PalletRecord Record
        {
            get
            {
                GameSession session = GameSession.Instance;
                if (session != null)
                {
                    foreach (PalletRecord record in session.Pallets)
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

        /// <summary>
        /// Takes the film off. Animated when it happens in front of somebody; instant for a machine that
        /// joins after the fact, where a film sliding off an already half-unpacked pallet would be odd.
        /// </summary>
        public void SetCut(bool animate)
        {
            if (IsCut)
            {
                return;
            }

            IsCut = true;

            // The film was the only reason nothing could be put on it. From here the base offers placement
            // under the ordinary rules, on the floor, on the jack and in the vehicle alike.
            if (Base != null)
            {
                Base.SetPlacementLocked(null);
            }

            if (_film == null)
            {
                return;
            }

            if (!animate)
            {
                _film.gameObject.SetActive(false);
                return;
            }

            // Nothing on it may be interacted with through the film any more; the aim goes to the boxes.
            var collider = _film.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = false;
            }

            _cutStartedAt = Time.time;

            AudioConfig audio = GameContext.Instance != null && GameContext.Instance.Registry != null
                ? GameContext.Instance.Registry.Audio
                : null;
            if (audio != null)
            {
                Sfx.PlayAt(audio.palletCut, _film.position, audio.palletCutVolume,
                    audio.buttonMinDistance, audio.buttonMaxDistance);
            }
        }

        private void Update()
        {
            if (_cutStartedAt < 0f || _film == null)
            {
                return;
            }

            // Cut from the top: the film drops down the pallet like a sleeve being pulled off and is gone.
            float t = Mathf.Clamp01((Time.time - _cutStartedAt) / CutSeconds);
            float eased = 1f - Mathf.Pow(1f - t, 2f);
            float height = Mathf.Max(0.01f, _filmHeight * (1f - eased));

            Vector3 scale = _film.localScale;
            _film.localScale = new Vector3(scale.x, height, scale.z);
            _film.localPosition = new Vector3(0f, _baseTop + height * 0.5f, 0f);

            if (t >= 1f)
            {
                _film.gameObject.SetActive(false);
                _cutStartedAt = -1f;
            }
        }

        // -------------------------------------------------------------------------------------------------
        // The jack. Aiming at the pallet itself - its base or its film - is how it is picked up.
        // -------------------------------------------------------------------------------------------------

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            PalletRecord record = Record;

            // An opened pallet with a box in the hands is a place to put it, and the surface answers for it.
            if (IsCut && interactor.Carrier.IsCarrying)
            {
                prompt = null;
                return false;
            }

            if (record.IsCarried)
            {
                prompt = record.Carrier == LocalClientId
                    ? "Паллет на рохле — [ЛКМ] опустить"
                    : $"Паллет везёт {NetworkPlayer.NameFor(record.Carrier)}";
                return true;
            }

            if (interactor.HeldTool != ToolKind.Jack)
            {
                prompt = record.IsOnBed ? "Паллет в кузове — нужна рохля" : "Паллет — нужна рохля, чтобы двигать";
                return true;
            }

            if (interactor.CarriedPallet != null)
            {
                prompt = "На рохле уже паллет";
                return true;
            }

            prompt = "[ЛКМ] Подвести рохлю";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (interactor.HeldTool == ToolKind.Jack && interactor.CarriedPallet == null && !Record.IsCarried)
            {
                GameSession.Instance?.RequestLiftPallet(Number);
            }
        }

        private static int LocalClientId => NetworkPlayer.Local != null ? NetworkPlayer.Local.OwnerId : -2;
    }

    /// <summary>
    /// Marks the pallet base as belonging to a pallet, which is what the film rule hangs off. The surface
    /// itself is an ordinary StorageSurface.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PalletLayer : MonoBehaviour
    {
        public Pallet Owner { get; private set; }
        public StorageSurface Surface { get; private set; }

        public void Configure(Pallet owner, StorageSurface surface)
        {
            Owner = owner;
            Surface = surface;
        }

        /// <summary>Nothing comes off a pallet, and nothing goes on it, until the film has been cut.</summary>
        public bool IsSealed => Owner != null && !Owner.IsCut;

    }

    /// <summary>
    /// The film as something to aim at: one cut, with the knife, and the pallet is open. The cut
    /// itself is the host's decision, because whether a pallet is open is game state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PalletFilm : MonoBehaviour, IInteractable
    {
        private Pallet _pallet;

        public void Configure(Pallet pallet)
        {
            _pallet = pallet;
        }

        public bool TryGetPrompt(PlayerInteractor interactor, out string prompt)
        {
            if (_pallet == null || _pallet.IsCut)
            {
                prompt = null;
                return false;
            }

            // With the jack in hand the film is the pallet, so the pallet answers instead.
            if (interactor.HeldTool == ToolKind.Jack)
            {
                return _pallet.TryGetPrompt(interactor, out prompt);
            }

            prompt = interactor.HeldTool == ToolKind.Knife
                ? "[ЛКМ] Разрезать плёнку"
                : "Плёнка — нужен нож";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (_pallet == null || _pallet.IsCut)
            {
                return;
            }

            if (interactor.HeldTool == ToolKind.Jack)
            {
                _pallet.Interact(interactor);
                return;
            }

            // Wherever it is: a pallet with boxes cannot be set down (Q2), so one on the jack has to be opened
            // there or it could never be emptied.
            if (interactor.HeldTool == ToolKind.Knife)
            {
                GameSession.Instance?.RequestCutPallet(_pallet.Number);
            }
        }
    }
}
