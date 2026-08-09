using BoxCo.Core;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// The noise a defective parcel makes about itself. Fully spatialised on purpose: the mechanic is that
    /// everyone nearby hears it and nobody is told where it is, so the falloff curve is the mechanic's
    /// difficulty dial rather than a presentation detail.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ParcelAudio : MonoBehaviour
    {
        private AudioSource _source;

        public void Play(DefectDefinition defect, AudioConfig config)
        {
            if (defect == null || defect.LoopSound == null || config == null)
            {
                return;
            }

            _source = gameObject.AddComponent<AudioSource>();
            _source.clip = defect.LoopSound;
            _source.loop = true;
            _source.playOnAwake = false;

            _source.spatialBlend = 1f;
            _source.rolloffMode = config.defectRolloff;
            _source.minDistance = config.defectMinDistance;
            _source.maxDistance = config.defectMaxDistance;
            _source.dopplerLevel = 0f;
            AudioBuses.Register(_source, AudioBus.Effects, config.defectVolume);
            _source.Play();
        }
    }
}
