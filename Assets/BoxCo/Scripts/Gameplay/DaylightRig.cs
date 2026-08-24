using System.Collections.Generic;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// Makes the depot look like the hour it is: sky colour, stars, sun angle, ambient fill and the
    /// depot's own lamps.
    ///
    /// The hour is not a clock and not a phase. It is a single number from 0 (first light) to 1 (deep
    /// night), and the depot walks along it **as the work gets done** - a step of daylight per client
    /// served, a step of dusk per box loaded onto the lorry. That is the only reading of "time passing"
    /// GDD v2 allows: nothing in this game may be on a countdown, so the day advances because the crew
    /// advanced it. A slow shift really is a longer afternoon.
    ///
    /// There is no sun in the sky, deliberately. The directional light still swings across the day and
    /// still drags the shadows with it, but the skybox draws only colour and stars - a drawn sun disc
    /// would be a second, brighter light source in the window that nothing could put out.
    ///
    /// Nothing here replicates. The phase and the work fraction already do, and they are the whole input,
    /// so every machine arrives at the same sky. The easing between two positions on the day is local
    /// smoothing of a value that moves in steps; two machines can differ for the second it takes to
    /// settle, which is the honest shape for something no rule depends on.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DaylightRig : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ZenithId = Shader.PropertyToID("_ZenithColor");
        private static readonly int HorizonId = Shader.PropertyToID("_HorizonColor");
        private static readonly int GroundId = Shader.PropertyToID("_GroundColor");
        private static readonly int StarsId = Shader.PropertyToID("_StarStrength");

        private readonly List<Light> _lamps = new List<Light>();
        private readonly List<Renderer> _lampFixtures = new List<Renderer>();

        private DepotGreyboxConfig _config;
        private Light _sun;
        private Material _sky;
        private MaterialPropertyBlock _fixtureBlock;

        private float _position;
        private bool _settled;

        /// <summary>
        /// A hand on the clock for scenes without a session - the showcase's 1-4 keys. Negative means
        /// nobody is holding it and the day is read off the game as always.
        /// </summary>
        public float OverridePosition { get; set; } = -1f;

        public void Configure(DepotGreyboxConfig config, List<Light> lamps, List<Renderer> fixtures)
        {
            _config = config;
            _lamps.Clear();
            _lamps.AddRange(lamps);
            _lampFixtures.Clear();
            _lampFixtures.AddRange(fixtures);

            // Flat ambient rather than the skybox's, because a skybox that changes every frame would have
            // its ambient probe rebaked every frame. Driving one colour is both cheaper and exact.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;

            // A light haze, tinted by the hour below. It is what separates the scenery layers into
            // planes of depth - parallax says how far things are, fog says it in colour.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.011f;

            if (config.skybox != null)
            {
                // An instance, never the asset: writing colours into the shared material would edit the
                // file on disk and leave last night's sky in the project after play mode ended.
                _sky = new Material(config.skybox) { name = "DepotSky (runtime)" };
                RenderSettings.skybox = _sky;
            }

            _sun = FindSun();
            if (_sun == null)
            {
                Debug.LogError("[BOXCO] No directional light in the depot scene, so the day cannot change.", this);
                enabled = false;
            }
        }

        private void OnDestroy()
        {
            if (_sky != null)
            {
                Destroy(_sky);
            }
        }

        /// <summary>The scene's sun. Found rather than wired, because it belongs to the scene, not the greybox.</summary>
        private static Light FindSun()
        {
            Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            foreach (Light light in lights)
            {
                if (light.type == LightType.Directional)
                {
                    return light;
                }
            }

            return null;
        }

        private void Update()
        {
            if (_config == null || _sun == null)
            {
                return;
            }

            float target = OverridePosition >= 0f ? OverridePosition : TargetPosition();

            if (!_settled)
            {
                // First frame, and every late joiner's first frame: the day simply is where it is. Nobody
                // should have to sit through a sunrise they were not there for.
                _settled = true;
                _position = target;
            }
            else
            {
                // Exponential rather than a constant speed, and that is the difference between the light
                // sliding and the light stepping. The day arrives in jumps - one client served on a list
                // of ten is five percent of the whole sky at once - and a constant speed would cross a
                // jump that small in a frame or two. This settles over the same second and a half whether
                // the jump was tiny or a whole phase wide.
                _position = Mathf.Lerp(
                    _position, target, 1f - Mathf.Exp(-_config.skyEaseSpeed * Time.deltaTime));
            }

            Apply(SampleSky(_position));
        }

        /// <summary>
        /// Where the day has got to, 0 to 1.
        ///
        /// Each phase owns a stretch of the day and the phase's own progress says how far along that
        /// stretch we are - so serving half the clients puts the sun exactly halfway down the afternoon.
        /// The stretches are contiguous, which is what makes a phase change invisible: the day carries on
        /// from where the last phase left it rather than jumping to a new setting.
        /// </summary>
        private static float TargetPosition()
        {
            GameSession session = GameSession.Instance;
            if (session == null)
            {
                // Offline iteration in the Depot scene: midday, nothing to follow.
                return 0.35f;
            }

            float from;
            float to;

            switch (session.Phase)
            {
                case ShiftPhase.Idle:
                case ShiftPhase.Waiting:
                    return 0f;

                case ShiftPhase.TrainArriving:
                    from = 0f;
                    to = 0.04f;
                    break;

                case ShiftPhase.Morning:
                    from = 0.04f;
                    to = 0.12f;
                    break;

                // The long one. Half the day's light is spent on the queue, because the queue is the day.
                case ShiftPhase.Day:
                    from = 0.12f;
                    to = 0.62f;
                    break;

                case ShiftPhase.TruckArriving:
                    from = 0.62f;
                    to = 0.68f;
                    break;

                // Dusk, paid for one loaded box at a time.
                case ShiftPhase.Evening:
                    from = 0.68f;
                    to = 0.88f;
                    break;

                // Night falls while the lorry pulls away.
                case ShiftPhase.TruckLeaving:
                    from = 0.88f;
                    to = 1f;
                    break;

                default:
                    return 1f;
            }

            return Mathf.Lerp(from, to, Mathf.Clamp01(session.PhaseProgress));
        }

        /// <summary>
        /// The four authored keys blended into the sky for one position on the day. Morning sits at 0 and
        /// night at 1 by definition; where midday and dusk fall between them is a config question, and
        /// moving them is how the designer decides how long the depot stays bright.
        /// </summary>
        private SkyState SampleSky(float position)
        {
            float midday = Mathf.Clamp(_config.skyMiddayAt, 0.02f, 0.96f);
            float dusk = Mathf.Clamp(_config.skyDuskAt, midday + 0.02f, 0.98f);

            if (position <= midday)
            {
                return Blend(_config.skyMorning, _config.skyDay, Mathf.InverseLerp(0f, midday, position));
            }

            if (position <= dusk)
            {
                return Blend(_config.skyDay, _config.skyEvening, Mathf.InverseLerp(midday, dusk, position));
            }

            return Blend(_config.skyEvening, _config.skyNight, Mathf.InverseLerp(dusk, 1f, position));
        }

        private static SkyState Blend(SkyState a, SkyState b, float t)
        {
            return new SkyState
            {
                sunColor = Color.Lerp(a.sunColor, b.sunColor, t),
                sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t),

                // Slerped as a rotation rather than lerped as three numbers: the sun swings past 180
                // degrees of yaw between morning and evening, and euler angles take the wrong way round.
                sunAngles = Quaternion.Slerp(
                    Quaternion.Euler(a.sunAngles), Quaternion.Euler(b.sunAngles), t).eulerAngles,

                ambient = Color.Lerp(a.ambient, b.ambient, t),
                lamps = Mathf.Lerp(a.lamps, b.lamps, t),
                skyZenith = Color.Lerp(a.skyZenith, b.skyZenith, t),
                skyHorizon = Color.Lerp(a.skyHorizon, b.skyHorizon, t),
                stars = Mathf.Lerp(a.stars, b.stars, t)
            };
        }

        private void Apply(SkyState sky)
        {
            _sun.color = sky.sunColor;
            _sun.intensity = sky.sunIntensity;
            _sun.transform.rotation = Quaternion.Euler(sky.sunAngles);
            RenderSettings.ambientLight = sky.ambient;
            RenderSettings.fogColor = Color.Lerp(sky.skyHorizon, sky.ambient, 0.35f);

            if (_sky != null)
            {
                _sky.SetColor(ZenithId, sky.skyZenith);
                _sky.SetColor(HorizonId, sky.skyHorizon);

                // The ground half of the sky is the ambient colour: whatever is below the horizon out
                // there should not read brighter than the depot floor in here.
                _sky.SetColor(GroundId, sky.ambient * 0.5f);
                _sky.SetFloat(StarsId, sky.stars);
            }

            float lampIntensity = sky.lamps * _config.lampIntensity;
            bool lampsOn = sky.lamps > 0.02f;
            foreach (Light lamp in _lamps)
            {
                if (lamp != null)
                {
                    lamp.intensity = lampIntensity;

                    // Switched off entirely when they contribute nothing, so a bright afternoon costs no
                    // per-object light slots on cargo standing under them.
                    lamp.enabled = lampsOn;
                }
            }

            // The fixture is a box, not a bulb, so it has to be told to look lit. Through a property block
            // rather than a material, or nine lamps would be nine materials.
            _fixtureBlock ??= new MaterialPropertyBlock();
            Color glow = Color.Lerp(_config.wallColor * 0.6f, _config.lampColor, sky.lamps);
            foreach (Renderer fixture in _lampFixtures)
            {
                if (fixture == null)
                {
                    continue;
                }

                fixture.GetPropertyBlock(_fixtureBlock);
                _fixtureBlock.SetColor(BaseColorId, glow);
                fixture.SetPropertyBlock(_fixtureBlock);
            }
        }
    }
}
