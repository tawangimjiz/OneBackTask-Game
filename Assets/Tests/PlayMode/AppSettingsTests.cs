using NUnit.Framework;
using OneBack.Presentation;

namespace OneBack.Tests
{
    /// <summary>
    /// AppSettings is the one piece of this project that touches REAL PlayerPrefs (a developer's
    /// actual Unity Editor preferences, not a sandbox) - see ResetForTests. Every test here resets
    /// both keys before and after, so a failed assertion never leaves a stray "OneBack.Theme"/
    /// "OneBack.SoundEnabled" value sitting in the developer's own registry.
    /// </summary>
    public sealed class AppSettingsTests
    {
        [SetUp]
        public void ResetBefore() => AppSettings.ResetForTests();

        [TearDown]
        public void ResetAfter() => AppSettings.ResetForTests();

        [Test]
        public void DefaultsAreLightThemeAndSoundOn()
        {
            Assert.AreEqual(Theme.Light, AppSettings.CurrentTheme,
                "the shipped default must be Light, not whatever Theme(0) happens to be");
            Assert.IsTrue(AppSettings.SoundEnabled, "sound should default on");
        }

        [Test]
        public void ThemeRoundTripsThroughPlayerPrefs()
        {
            AppSettings.CurrentTheme = Theme.Dark;
            AppSettings.ClearCacheForTests(); // forces the next read back through PlayerPrefs, not the cached field

            Assert.AreEqual(Theme.Dark, AppSettings.CurrentTheme,
                "a set value must survive being re-read from PlayerPrefs");
        }

        [Test]
        public void SoundEnabledRoundTripsThroughPlayerPrefs()
        {
            AppSettings.SoundEnabled = false;
            AppSettings.ClearCacheForTests();

            Assert.IsFalse(AppSettings.SoundEnabled,
                "a set value must survive being re-read from PlayerPrefs");
        }

        [Test]
        public void SettingTheSameThemeTwiceDoesNotRefireThemeChanged()
        {
            AppSettings.CurrentTheme = Theme.Dark;
            int fired = 0;
            void Handler() => fired++;
            AppSettings.ThemeChanged += Handler;

            AppSettings.CurrentTheme = Theme.Dark;

            AppSettings.ThemeChanged -= Handler;
            Assert.AreEqual(0, fired, "re-setting the same theme should be a no-op, not a repaint");
        }

        [Test]
        public void ChangingThemeFiresThemeChangedExactlyOnce()
        {
            int fired = 0;
            void Handler() => fired++;
            AppSettings.ThemeChanged += Handler;

            AppSettings.CurrentTheme = Theme.Dark;

            AppSettings.ThemeChanged -= Handler;
            Assert.AreEqual(1, fired);
        }
    }
}
