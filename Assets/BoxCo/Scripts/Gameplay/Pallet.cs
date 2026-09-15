using BoxCo.Core;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// One pallet's existence, as the network sees it: which spot it stands on, and whether the film
    /// has been cut. What is *on* it replicates parcel by parcel through ordinary placements - towers
    /// of boxes standing on the base and on each other - so this stays three numbers.
    /// </summary>
    public struct PalletRecord
    {
        public ushort Number;
        public byte Spot;

        /// <summary>Non-zero once somebody has cut the film. Never goes back.</summary>
        public byte Cut;

        public bool IsCut => Cut != 0;
    }

    /// <summary>
    /// The pallet standing in the bay: local scenery over replicated truth.
    ///
    /// The base board, its one storage surface and the film are built by every machine from the
    /// record; the boxes are networked parcels parked on the base and stacked on each other like
    /// anywhere else, which is what lets the crew take any bottom box with its tower and is why late
    /// join is free. The film is the only thing with a life of its own: sealed until one cut, then gone.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Pallet : MonoBehaviour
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

        public void Configure(ushort number, StorageSurface baseSurface, Transform film, float baseTop, float filmHeight)
        {
            Number = number;
            Base = baseSurface;
            _film = film;
            _baseTop = baseTop;
            _filmHeight = filmHeight;
        }

        /// <summary>Anything at all still standing on the base. Towers count through their root.</summary>
        public bool IsEmpty => Base == null || Base.Grid.IsEmpty;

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
    }

    /// <summary>
    /// Marks the pallet base as belonging to a pallet, which is what the film rule and the
    /// no-putting-back rule hang off. The surface itself is an ordinary StorageSurface.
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

        /// <summary>Nothing comes off a pallet until the film has been cut.</summary>
        public bool IsSealed => Owner != null && !Owner.IsCut;
    }

    /// <summary>
    /// The film as something to aim at: one cut, with free hands, and the pallet is open. The cut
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

            prompt = interactor.Carrier.IsCarrying
                ? "Плёнка — нужны свободные руки"
                : "[ЛКМ] Разрезать плёнку";
            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (_pallet != null && !_pallet.IsCut && !interactor.Carrier.IsCarrying)
            {
                GameSession.Instance?.RequestCutPallet(_pallet.Number);
            }
        }
    }
}
