using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>
    /// Every sound in the game and how loud it sits, in one asset.
    ///
    /// Clips are optional on purpose. A slot left empty is simply silent - no source is made, nothing is
    /// logged past a single warning - so the game runs complete while the sound is still being found, and
    /// dropping a file into the slot is the whole of adding a sound.
    ///
    /// Volumes here are the level at a full slider; the audio buses multiply them by whatever the player
    /// set. A ticking parcel and the room tone are not meant to be equally loud.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Audio Config", fileName = "AudioConfig")]
    public sealed class AudioConfig : ScriptableObject
    {
        [Header("Warehouse ambience")]
        [Tooltip("Looping room tone. Stands in for the building until authored sound arrives.")]
        public AudioClip ambienceLoop;

        public float ambienceVolume = 0.7f;
        public float ambienceMinDistance = 3f;
        public float ambienceMaxDistance = 22f;

        [Header("The vehicle")]
        [Tooltip("Looping engine, played only while the vehicle is actually moving. Its speed drives the " +
                 "volume and pitch, so the lorry revs up and settles as it rolls in.")]
        public AudioClip truckEngineLoop;

        public float truckVolume = 0.8f;
        public float truckPitchIdle = 0.8f;
        public float truckPitchDriving = 1.15f;
        public float truckMinDistance = 4f;
        public float truckMaxDistance = 40f;

        [Tooltip("One shot when the vehicle finishes docking. An air brake, a handbrake - whatever says " +
                 "'it has arrived' without a word.")]
        public AudioClip truckBrake;

        public float truckBrakeVolume = 0.7f;

        [Header("The garage door")]
        [Tooltip("Looping rattle while the door is moving, in either direction.")]
        public AudioClip garageDoorLoop;

        public float garageDoorVolume = 0.6f;

        [Tooltip("One shot when the door finishes, open or shut.")]
        public AudioClip garageDoorThud;

        public float garageDoorThudVolume = 0.7f;
        public float garageDoorMinDistance = 3f;
        public float garageDoorMaxDistance = 30f;

        [Header("Buttons on walls")]
        [Tooltip("The clunk of a physical button in the depot: dispatch, open up, invite, start.")]
        public AudioClip buttonPress;

        public float buttonVolume = 0.8f;
        public float buttonMinDistance = 2f;
        public float buttonMaxDistance = 18f;

        [Header("The pallet")]
        [Tooltip("One shot as the film is cut: a blade through stretched plastic, and it dropping away.")]
        public AudioClip palletCut;

        public float palletCutVolume = 0.8f;

        [Header("The jack")]
        [Tooltip("One stroke of the hand pump: a short hydraulic clack, the forks creaking up a step.")]
        public AudioClip jackPump;

        public float jackPumpVolume = 0.7f;

        [Tooltip("The lever to lowering: the valve's hiss as the forks sink to the bottom.")]
        public AudioClip jackLower;

        public float jackLowerVolume = 0.6f;

        [Tooltip("A quiet mechanical click as the lowered forks come fully and properly under a pallet.")]
        public AudioClip jackClick;

        public float jackClickVolume = 0.5f;

        [Tooltip("Looping rumble of the jack's wheels on concrete; its volume follows how fast it rolls.")]
        public AudioClip jackRollLoop;

        public float jackRollVolume = 0.45f;
        public float jackMinDistance = 1.5f;
        public float jackMaxDistance = 14f;

        [Header("The fitting room")]
        [Tooltip("Looping rummage from behind a shut door: film, tape, a shifting box.")]
        public AudioClip fittingRustle;

        [Tooltip("The pleased noise a client makes when they are going to keep it. Silence means " +
                 "they are not, which is the whole hint (GDD v2.1 §05).")]
        public AudioClip fittingPleased;

        public float fittingVolume = 0.6f;
        public float fittingMinDistance = 1.5f;
        public float fittingMaxDistance = 9f;

        [Header("The scales")]
        [Tooltip("An ordinary box: one soft click of the spring.")]
        public AudioClip scalesLight;

        [Tooltip("A heavy one: a bell and the spring shuddering.")]
        public AudioClip scalesHeavy;

        public float scalesVolume = 0.75f;

        [Header("The scanner")]
        [Tooltip("Quiet conveyor motor while a parcel travels through the tunnel.")]
        public AudioClip scannerBeltLoop;

        [Tooltip("Short confirmation when the name is printed in the tunnel.")]
        public AudioClip scannerBeep;

        public float scannerVolume = 0.6f;

        [Header("Placing things")]
        [Tooltip("One short dull sound when a placement is refused: the box stays in the hands and the " +
                 "ghost shakes (§10). Heard by the player it happened to and nobody else. An empty slot is " +
                 "a silent refusal.")]
        public AudioClip placeRefused;

        public float placeRefusedVolume = 0.6f;
        public float placeRefusedMinDistance = 1.5f;
        public float placeRefusedMaxDistance = 10f;

        [Header("Interface")]
        [Tooltip("Cursor moving onto a button. Short and quiet - it fires constantly.")]
        public AudioClip uiHover;

        [Tooltip("A menu button, toggle or dropdown being clicked.")]
        public AudioClip uiClick;

        public float uiHoverVolume = 0.35f;
        public float uiClickVolume = 0.7f;
    }
}
