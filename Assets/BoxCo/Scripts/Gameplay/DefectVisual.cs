using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    /// <summary>
    /// What a defective parcel looks like, for the defects that cannot be heard.
    ///
    /// A smell has no audio equivalent, so it is the one defect that has to be seen. That is a weaker mechanic
    /// than listening - a cloud can be spotted from the far end of the hall, where a tick has to be walked
    /// towards - which is why the haze is small and faint. It should make a player look twice at the shelf
    /// they are already standing at, not mark the room.
    ///
    /// Everything comes out of the lid, and gravity decides what it then does: drift and hang, or throw
    /// itself up and arc back down. Coming out of the underside was tried and did not work - the drops were
    /// already below the box and behind whatever it was standing on before anyone could see them.
    ///
    /// **Only the mesh ever moves.** A parcel is an unscaled root carrying the collider, the top face's cell
    /// grid and anything stacked on it; the mesh is one child of that root. Shaking the child is therefore
    /// free: the box that is jittering still occupies exactly the cells it did, still catches the aim probe
    /// where it always did, and the tower on top of it does not wobble. Shaking the root would have made a
    /// live parcel unstackable, which is the opposite of what a defect should do to the sorting job.
    ///
    /// Generated from a handful of numbers rather than authored, in the same spirit as the rest of the
    /// greybox. The moment somebody makes a real effect, dropping it into the defect asset takes over.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DefectVisual : MonoBehaviour
    {
        private GameObject _effect;
        private Transform _mesh;
        private Vector3 _restPosition;
        private Quaternion _restRotation;
        private float _amplitude;
        private float _angle;
        private float _speed;
        private float _phase;
        private bool _hidden;

        public void Play(DefectDefinition defect, Vector3 parcelDimensions, Transform mesh)
        {
            if (defect == null)
            {
                return;
            }

            SetUpShake(defect, mesh);

            var anchor = new Vector3(0f, parcelDimensions.y * 0.5f, 0f);

            if (defect.EffectPrefab != null)
            {
                _effect = Instantiate(defect.EffectPrefab, transform);
                _effect.transform.localPosition = anchor;
                return;
            }

            if (defect.EffectRadius > 0f)
            {
                _effect = BuildEffect(defect, anchor);
            }
        }

        /// <summary>Still and silent while the parcel is contained, for the same reason its sound is muted.</summary>
        public void SetHidden(bool hidden)
        {
            _hidden = hidden;

            if (_effect != null)
            {
                _effect.SetActive(!hidden);
            }

            if (hidden && _mesh != null)
            {
                _mesh.localPosition = _restPosition;
                _mesh.localRotation = _restRotation;
            }
        }

        /// <summary>
        /// Puts the mesh back where it belongs. This component is destroyed outright when a parcel stops
        /// being broken, and a box left frozen mid-twitch would sit crooked on its shelf forever.
        /// </summary>
        private void OnDestroy()
        {
            if (_mesh != null)
            {
                _mesh.localPosition = _restPosition;
                _mesh.localRotation = _restRotation;
            }

            if (_effect != null)
            {
                Destroy(_effect);
            }
        }

        private void Update()
        {
            if (_mesh == null || _hidden)
            {
                return;
            }

            // Perlin rather than a sine: a box that twitches on a clean rhythm reads as an animation, and the
            // point is that something inside it is alive and does not have one.
            float t = Time.time * _speed + _phase;
            var offset = new Vector3(Wander(t, 0f), Wander(t, 11.3f), Wander(t, 23.7f)) * _amplitude;
            var tilt = new Vector3(Wander(t, 37.1f), Wander(t, 51.9f), Wander(t, 67.3f)) * _angle;

            _mesh.localPosition = _restPosition + offset;
            _mesh.localRotation = _restRotation * Quaternion.Euler(tilt);
        }

        private void SetUpShake(DefectDefinition defect, Transform mesh)
        {
            if (!defect.Shakes || mesh == null)
            {
                return;
            }

            _mesh = mesh;
            _restPosition = mesh.localPosition;
            _restRotation = mesh.localRotation;
            _amplitude = defect.ShakeAmplitude;
            _angle = defect.ShakeAngle;
            _speed = defect.ShakeSpeed;

            // Every box gets its own place in the noise, or a shelf of live parcels would twitch in unison.
            _phase = Random.value * 100f;
        }

        private static float Wander(float time, float seed) => Mathf.PerlinNoise(time, seed) * 2f - 1f;

        private GameObject BuildEffect(DefectDefinition defect, Vector3 anchor)
        {
            var host = new GameObject("Defect_Effect");
            host.transform.SetParent(transform, false);
            host.transform.localPosition = anchor;

            // Thrown upwards against gravity rather than drifting on it. Both leave the same place; only this
            // one comes back down.
            bool fountain = defect.EffectGravity > 0f;

            var system = host.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = system.main;
            main.startLifetime = fountain ? 1.5f : 2.4f;
            main.startSize = defect.EffectRadius * (fountain ? 0.28f : 0.9f);
            main.startColor = defect.EffectColor;
            main.maxParticles = 64;
            main.gravityModifier = defect.EffectGravity;
            main.startSpeed = defect.EffectSpeed;

            // World space, so a plume trails off a parcel that is being carried instead of hanging on it
            // like a flag.
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = defect.EffectRate;

            ParticleSystem.ShapeModule shape = system.shape;
            if (fountain)
            {
                // A cone aimed at the ceiling. The shape module points along its own +Z, so it has to be
                // turned to face up - left alone it would spray horizontally out of the front of the box.
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 26f;
                shape.radius = defect.EffectRadius * 0.15f;
                shape.rotation = new Vector3(-90f, 0f, 0f);
            }
            else
            {
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = defect.EffectRadius * 0.5f;
            }

            var renderer = host.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = GreyboxMaterials.Translucent(defect.EffectColor);
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return host;
        }
    }
}
