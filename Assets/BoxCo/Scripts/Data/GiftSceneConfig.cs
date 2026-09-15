using System;
using UnityEngine;

namespace BoxCo.Data
{
    /// <summary>One note of the serenade. A midi number of zero is a rest.</summary>
    [Serializable]
    public struct GiftNote
    {
        [Tooltip("MIDI note number: 60 is middle C, 67 is the G above it. 0 is a rest.")]
        public int midi;

        [Tooltip("Length in beats, where a beat is one quarter note.")]
        public float beats;

        public bool IsRest => midi <= 0;
    }

    /// <summary>
    /// Hand corrections for one model, on top of the shared numbers. Every field is an offset from
    /// the shared value, so a row of zeros is "as generated" - and a model that came in with its
    /// origin somewhere odd, or its head lower than the others, gets its own line rather than a
    /// change that moves every cat.
    /// </summary>
    [Serializable]
    public struct GiftCatTuning
    {
        [Tooltip("Metres to raise (or lower, negative) the model on its box.")]
        public float lift;

        [Tooltip("Added to the model's scale factor: 0.2 is a fifth bigger, -0.2 a fifth smaller.")]
        public float scale;

        [Tooltip("Added to hatUp / hatForward / hatTiltDegrees for this cat.")]
        public float hatUp;

        public float hatForward;
        public float hatTilt;

        [Tooltip("Added to envelopeMouthUp / envelopeMouthForward for this cat.")]
        public float envelopeUp;

        public float envelopeForward;
    }

    /// <summary>
    /// How one cat sings the tune: which way it is shifted, how far off true, and how loud.
    ///
    /// The recording itself comes from the choir sounds asset. Shifting stretches a recording, so the
    /// runtime cuts each note at its beat rather than trusting the clip's own length.
    /// </summary>
    [Serializable]
    public struct GiftVoice
    {
        [Tooltip("Semitones added to every melody note for this voice. -12 sings an octave below.")]
        public int interval;

        [Tooltip("A few cents off true, so several voices on one note read as a chorus rather than a copy.")]
        public float detuneCents;

        [Range(0f, 1f)]
        public float volume;
    }

    /// <summary>
    /// Everything the choir scene can be tuned by, in one asset: who the letter is for, what it says,
    /// which cats turn up, how they sound and how fast they sing.
    ///
    /// Plain public fields like the other config blobs - this is a designer-facing set of knobs, not a
    /// contract. Text is the exception to "content is data" being for designers: the whole scene exists
    /// for one person, and the text is written for them, so it lives here rather than in a table.
    /// </summary>
    [CreateAssetMenu(menuName = "BOXCO/Gift Scene Config", fileName = "GiftSceneConfig")]
    public sealed class GiftSceneConfig : ScriptableObject
    {
        [Header("The letter")]
        public string recipientName = "Гость";

        [TextArea(2, 4)]
        public string letterTitle = "С днём рождения, {name}!";

        [TextArea(6, 20)]
        [Tooltip("{name} is replaced with the recipient's name. Placeholder until the real text arrives.")]
        public string letterBody =
            "Здесь будет текст поздравления.\n\n" +
            "Он ещё не написан — это заглушка, чтобы проверить, что письмо открывается, читается и закрывается.";

        [Tooltip("The Steam wallet code. A placeholder until the real one is pasted in.")]
        public string steamCode = "XXXXX-XXXXX-XXXXX";

        public string steamRedeemUrl = "https://store.steampowered.com/account/redeemwalletcode";

        [Header("The guide under the letter")]
        [Tooltip("The line that unfolds the guide.")]
        public string guideToggleText = "Как активировать подарок?";

        [Tooltip("One entry per line of the guide, shown in order. Number them yourself if you want numbers.")]
        [TextArea(1, 3)]
        public string[] guideSteps =
        {
            "1. Откройте Steam и войдите в аккаунт, на который нужен подарок.",
            "2. Откройте страницу активации кода кошелька — кнопка ниже.",
            "3. Вставьте скопированный код в поле на этой странице.",
            "4. Подтвердите активацию — сумма появится в кошельке Steam.",
        };

        [Tooltip("The button inside the guide that opens the browser.")]
        public string guideButtonText = "Открыть страницу активации";

        [Header("The cats")]
        [Tooltip("Model assets, one per cat, in the order they are picked. The first one leads the singing.")]
        public GameObject[] cats;

        [Tooltip("Names, parallel to the models above. Shown in prompts and under the letter.")]
        public string[] catNames;

        [Tooltip("Per-model corrections, parallel to the models above. Missing entries mean no correction.")]
        public GiftCatTuning[] catTuning;

        [Tooltip("How many stand up to sing, clamped to the models available.")]
        [Range(3, 5)]
        public int choirSize = 4;

        [Tooltip("Height of an average cat in metres. Each model is scaled so its bounds match this.")]
        public float catHeight = 0.42f;

        [Tooltip("Spread of sizes around the average: the smallest cat is the one with the late bass note.")]
        [Range(0f, 0.5f)]
        public float sizeVariety = 0.25f;

        [Tooltip("Rotation applied to every model so that it stands on +Y and faces along +Z. The generator " +
                 "exports Z-up, which lands a cat on its face until it is tipped back by ninety degrees.")]
        public Vector3 modelRotationOffset = new Vector3(-90f, 0f, 0f);

        [Tooltip("Margin around a cat's own bounds for the aim probe. Small: the cats stand close, and a wide " +
                 "box on one steals the aim meant for the next.")]
        public float hitPadding = 0.04f;

        [Header("The boxes they stand on")]
        [Tooltip("Edge of an average pedestal box in metres. Each one differs from it a little, by a fixed pattern.")]
        public float pedestalSize = 0.5f;

        [Range(0f, 0.5f)]
        public float pedestalVariety = 0.22f;

        [Header("The light over them")]
        [Tooltip("How high above the choir's floor the light sits. There is no fixture, only the light.")]
        public float lampHeight = 2.3f;

        public Color lampColor = new Color(1f, 0.9f, 0.72f);
        public float lampIntensity = 9f;
        public float lampRange = 7f;

        [Tooltip("Full width of the cone of light, degrees.")]
        public float lampSpotAngle = 85f;

        [Header("The garland")]
        [Tooltip("Letters on the pennants, Latin capitals and spaces only - the letters are built from " +
                 "little cubes, and only those glyphs exist. Empty means no garland.")]
        public string garlandText = "HAPPY BIRTHDAY";

        [Tooltip("Height of the two ends above the choir's floor. The middle hangs lower by the sag.")]
        public float garlandHeight = 2.45f;

        [Tooltip("How far the middle droops below the ends, in metres.")]
        public float garlandSag = 0.35f;

        [Tooltip("Distance between the ends. 0 takes it from the width of the row plus a margin.")]
        public float garlandWidth;

        [Tooltip("How far in front of the row it hangs, towards the player, so the lamp is behind it.")]
        public float garlandForward = 0.4f;

        [Header("Props on the cat")]
        [Tooltip("The hat's height as a fraction of the cat's height.")]
        public float hatSize = 0.55f;

        [Tooltip("Where the hat sits: up as a fraction of the height, forward as a fraction of half the depth.")]
        public float hatUp = 0.98f;

        public float hatForward = 0.45f;
        public float hatTiltDegrees = -14f;

        [Tooltip("The envelope's width as a fraction of the cat's height.")]
        public float envelopeSize = 0.42f;

        [Tooltip("Where the mouth is, the same way: up as a fraction of height, forward of half the depth.")]
        public float envelopeMouthUp = 0.6f;

        public float envelopeMouthForward = 1.0f;
        public float envelopeTiltDegrees = 32f;

        [Header("Where they stand")]
        [Tooltip("In the depot the choir stands at the doorway of the customer room, this far from the door " +
                 "line - positive into the room, negative back into the hall - facing the counter. A fixed " +
                 "spot, so a camera swung round at the wrong moment can never put them inside a wall. Minus " +
                 "garlandForward strings the garland exactly across the opening.")]
        public float choirDoorwayInset = -0.4f;

        [Tooltip("Where there is no depot - the gallery - the choir appears this far behind the viewer instead.")]
        public float choirDistance = 2.6f;

        [Tooltip("Radius of the semicircle they stand on.")]
        public float choirRadius = 0.95f;

        [Tooltip("Total angle of the semicircle, degrees.")]
        public float choirArcDegrees = 110f;

        [Header("Pacing")]
        [Tooltip("From the choir appearing to the first 'meow?'.")]
        public float summonDelaySeconds = 1.2f;

        [Tooltip("How long the player may ignore them before the hint appears.")]
        public float hintSeconds = 8f;

        public string hintText = "Кажется, вас зовут…";

        [Tooltip("Beats per minute. Twenty-five beats of song: 72 is about twenty-one seconds.")]
        public float tempoBpm = 72f;

        [Tooltip("Silence after the last note before the smallest cat adds its own.")]
        public float codaSeconds = 0.5f;

        [Tooltip("Two short hops forward by the cat with the envelope, each this long.")]
        public float courierHopSeconds = 0.42f;

        public float courierHopDistance = 0.32f;

        [Header("Movement")]
        [Tooltip("Frames per second the motion is quantised to. Low on purpose: the models are angular " +
                 "and a choppy step suits them better than a smooth one.")]
        public float motionStepsPerSecond = 15f;

        public float hopHeight = 0.07f;
        public float bigHopHeight = 0.16f;
        public float nodDegrees = 11f;
        public float swayDegrees = 6f;

        [Header("Voices")]
        [Tooltip("The recordings: the call, the singing, the last word. Drop files into that asset, not here.")]
        public ChoirSounds sounds;

        [Tooltip("The lead voice sings the tune as written.")]
        public GiftVoice lead;

        [Tooltip("Quieter voices behind the lead. Each cat after the first takes the next one, wrapping round.")]
        public GiftVoice[] support;

        [Tooltip("How far apart the cats' voices are when stroked, in semitones from the biggest cat to the " +
                 "smallest. The biggest is the lowest.")]
        public float petPitchSpreadSemitones = 9f;

        public float voiceMinDistance = 1.5f;
        public float voiceMaxDistance = 16f;

        [Range(0f, 1f)]
        [Tooltip("How much of the room tone is left while the cats sing.")]
        public float ambienceDuck = 0.25f;

        [Header("The tune")]
        [Tooltip("Happy Birthday in G, in 3/4, quarter note as one beat. A midi of 0 is a rest.")]
        public GiftNote[] melody;

        [Tooltip("The note the lead cat jumps on: the high one in 'dear'.")]
        public int showpieceMidi = 79;

        public string LetterTitle => Fill(letterTitle);
        public string LetterBody => Fill(letterBody);

        public GiftCatTuning TuningFor(int index) =>
            catTuning != null && index >= 0 && index < catTuning.Length ? catTuning[index] : default;

        public string CatName(int index) =>
            catNames != null && index >= 0 && index < catNames.Length && !string.IsNullOrEmpty(catNames[index])
                ? catNames[index]
                : $"Кот {index + 1}";

        private string Fill(string text) =>
            string.IsNullOrEmpty(text) ? string.Empty : text.Replace("{name}", recipientName);
    }
}
