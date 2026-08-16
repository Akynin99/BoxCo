using BoxCo.Core;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Fades one ambience source with the session's sense of place.
    ///
    /// Unity audio has no occlusion: a wall stops a player but not a sound, and the mail car is parked two
    /// metres behind one. Rather than teach walls to block sound for exactly one case, the depot's room tone
    /// follows the same phases that keep the car's door shut - silent while the crew is "travelling", rising
    /// with the arrival, full once the doors are open. The fade-in doubles as the sound of pulling into a
    /// station, which is more than a mute would have given.
    ///
    /// This owns the source's volume outright, every frame, sliders included - a second writer trading turns
    /// with the settings bus is how a volume ends up wrong on whichever machine wrote last.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AmbienceGate : MonoBehaviour
    {
        private const float FadeSpeed = 1.2f;

        private AudioSource _source;
        private float _baseVolume;
        private float _gate;

        public void Configure(AudioSource source, float baseVolume)
        {
            _source = source;
            _baseVolume = baseVolume;
            _gate = TargetGate();
            Apply();
        }

        private void Update()
        {
            _gate = Mathf.MoveTowards(_gate, TargetGate(), FadeSpeed * Time.deltaTime);
            Apply();
        }

        private static float TargetGate()
        {
            GameSession session = GameSession.Instance;
            if (session == null)
            {
                // Offline iteration has no session and no car, so the depot just sounds like itself.
                return 1f;
            }

            switch (session.Phase)
            {
                case ShiftPhase.Idle:
                case ShiftPhase.Waiting:
                    return 0f;

                case ShiftPhase.TrainArriving:
                    BalanceConfig balance = session.Balance;
                    float duration = balance != null ? balance.trainArrivalSeconds : 5f;
                    return Mathf.Clamp01(session.SecondsInPhase / Mathf.Max(0.01f, duration));

                default:
                    return 1f;
            }
        }

        private void Apply()
        {
            if (_source != null)
            {
                _source.volume = _baseVolume * GameSettings.VolumeOf(AudioBus.Effects) * _gate;
            }
        }
    }
}
