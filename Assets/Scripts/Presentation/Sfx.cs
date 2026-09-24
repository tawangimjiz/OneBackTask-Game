using System;
using OneBack.Core;
using UnityEngine;

namespace OneBack.Presentation
{
    /// <summary>
    /// Four short, synthesized tones - Tap, Correct, Incorrect, Timeout. No audio asset files
    /// exist in this project; generating them in code keeps sound self-contained rather than
    /// depending on an import that would have to be committed as binary and licensed.
    ///
    /// Every call is AudioSource.PlayOneShot, which schedules playback and returns immediately -
    /// it never blocks the caller. Nothing here is ever called from inside TrialRunner's
    /// SubmitAnswer/RT-clock path; PlayTap is wired at PressOnsetTarget.OnPointerDown, AFTER the
    /// press has already been forwarded to whatever is measuring it, and the outcome sounds are
    /// wired where feedback is already shown - well after the clock has stopped and the trial has
    /// been classified. See those call sites' own comments.
    ///
    /// Wrapped in try/catch: a missing audio device (e.g. a headless batchmode test run) must
    /// never throw and never block the instrument - the same "patient is never blocked" principle
    /// spec 9.2 applies to the network, applied here to sound.
    /// </summary>
    public static class Sfx
    {
        private const int SampleRate = 44100;

        private static AudioSource _source;
        private static AudioClip _tap;
        private static AudioClip _correct;
        private static AudioClip _incorrect;
        private static AudioClip _timeout;

        public static void PlayTap() => Play(ref _tap, BuildTap);
        public static void PlayCorrect() => Play(ref _correct, BuildCorrect);
        public static void PlayIncorrect() => Play(ref _incorrect, BuildIncorrect);
        public static void PlayTimeout() => Play(ref _timeout, BuildTimeout);

        /// <summary>
        /// Maps a trial's outcome to one of the three feedback tones, the same grouping
        /// Strings.FeedbackFor already uses for the on-screen text:
        ///   - Hit/CorrectRejection -> Correct
        ///   - Miss/FalseAlarm -> Incorrect
        ///   - Omission -> Timeout
        ///   - Anticipation -> Incorrect (a guess, not a decision - closest of the three tones)
        ///   - Invalidated -> no sound at all, matching Strings.Skipped/PracticeCoaching's own
        ///     "this did not count" treatment (spec 9.3): a sound here would read as a verdict on
        ///     a trial the patient never saw.
        /// </summary>
        public static void PlayForOutcome(TrialOutcome outcome)
        {
            switch (outcome)
            {
                case TrialOutcome.Hit:
                case TrialOutcome.CorrectRejection:
                    PlayCorrect();
                    break;
                case TrialOutcome.Miss:
                case TrialOutcome.FalseAlarm:
                case TrialOutcome.Anticipation:
                    PlayIncorrect();
                    break;
                case TrialOutcome.Omission:
                    PlayTimeout();
                    break;
                    // Invalidated: no sound.
            }
        }

        private static void Play(ref AudioClip cached, Func<AudioClip> build)
        {
            if (!AppSettings.SoundEnabled) return;

            try
            {
                if (cached == null) cached = build();
                var source = Source;
                if (source == null || cached == null) return;
                source.PlayOneShot(cached, 0.55f);
            }
            catch (Exception e)
            {
                // Decorative only - never let a missing audio device or clip failure reach the
                // patient as an error, and never let it interrupt the caller.
                Debug.LogWarning("[Sfx] playback failed, continuing without sound: " + e.Message);
            }
        }

        private static AudioSource Source
        {
            get
            {
                if (_source != null) return _source;

                var go = new GameObject("Sfx");
                UnityEngine.Object.DontDestroyOnLoad(go);
                _source = go.AddComponent<AudioSource>();
                _source.playOnAwake = false;
                _source.spatialBlend = 0f;

                // Unity cannot output ANY audio without an AudioListener somewhere in the scene -
                // no exception, no warning a patient would ever see, just total silence. This
                // Canvas-only, Screen Space Overlay scene has no Camera and therefore no listener
                // (confirmed: zero AudioListener in the saved scene), which is why every PlayOneShot
                // call below was already succeeding and still never audible. Added here, once,
                // rather than to the scene, so Sfx stays self-contained; guarded by
                // FindAnyObjectByType so this never doubles up if a listener is ever added properly
                // (Unity logs a warning, not an error, for two - but there is no reason to risk it).
                if (UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null)
                    go.AddComponent<AudioListener>();

                return _source;
            }
        }

        // ---- tone builders --------------------------------------------------

        private static AudioClip BuildTap() => Tone(new[] { 900f }, 45, 0.5f);
        private static AudioClip BuildCorrect() => Tone(new[] { 880f, 1175f }, 90, 0.55f);
        private static AudioClip BuildIncorrect() => Tone(new[] { 300f }, 170, 0.4f);
        private static AudioClip BuildTimeout() => Tone(new[] { 500f }, 220, 0.4f);

        /// <summary>
        /// Concatenates one short sine-wave note per frequency, each with a linear fade-in/out
        /// envelope so consecutive notes and the clip's own start/end never click.
        /// </summary>
        private static AudioClip Tone(float[] frequenciesHz, int msPerNote, float volume)
        {
            int samplesPerNote = SampleRate * msPerNote / 1000;
            int totalSamples = samplesPerNote * frequenciesHz.Length;
            var data = new float[totalSamples];
            int fadeSamples = Mathf.Min(samplesPerNote / 4, 200);

            for (int n = 0; n < frequenciesHz.Length; n++)
            {
                float freq = frequenciesHz[n];
                int baseIndex = n * samplesPerNote;
                for (int i = 0; i < samplesPerNote; i++)
                {
                    float t = i / (float)SampleRate;
                    float envelope = fadeSamples <= 0
                        ? 1f
                        : Mathf.Clamp01(Mathf.Min(i, samplesPerNote - i) / (float)fadeSamples);
                    data[baseIndex + i] = Mathf.Sin(2f * Mathf.PI * freq * t) * volume * envelope;
                }
            }

            var clip = AudioClip.Create("sfx", totalSamples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
