using System;
using UnityEngine;

namespace OneBack.Presentation
{
    public enum Theme
    {
        Light,
        Dark,
    }

    /// <summary>
    /// The two settings the Home screen's toggle buttons control - theme and sound. Both persist
    /// across sessions via PlayerPrefs (which WebGL backs with IndexedDB/localStorage, so this
    /// survives a page reload the same way it would on any platform) and both default the FIRST
    /// time a patient ever opens this build: Light theme, sound on.
    ///
    /// Deliberately NOT part of SessionContext/TierConfig: those are the PATIENT's clinical
    /// context (tier, seed, patient id) and are meant to be fully reproducible from the URL alone.
    /// Theme and sound are DEVICE/OPERATOR preferences - which tablet this is, whether the room is
    /// quiet - and have no clinical meaning, so they live here instead, next to Sfx rather than
    /// next to TierConfig.
    /// </summary>
    public static class AppSettings
    {
        private const string ThemeKey = "OneBack.Theme";
        private const string SoundKey = "OneBack.SoundEnabled";

        public static event Action ThemeChanged;

        private static Theme? _theme;

        public static Theme CurrentTheme
        {
            get
            {
                if (_theme == null)
                    _theme = PlayerPrefs.GetInt(ThemeKey, (int)Theme.Light) == (int)Theme.Dark
                        ? Theme.Dark
                        : Theme.Light;
                return _theme.Value;
            }
            set
            {
                if (_theme == value) return;
                _theme = value;
                PlayerPrefs.SetInt(ThemeKey, (int)value);
                PlayerPrefs.Save();
                ThemeChanged?.Invoke();
            }
        }

        private static bool? _soundEnabled;

        public static bool SoundEnabled
        {
            get
            {
                if (_soundEnabled == null)
                    _soundEnabled = PlayerPrefs.GetInt(SoundKey, 1) != 0;
                return _soundEnabled.Value;
            }
            set
            {
                if (_soundEnabled == value) return;
                _soundEnabled = value;
                PlayerPrefs.SetInt(SoundKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>
        /// Test-only: drops the in-memory cache WITHOUT touching PlayerPrefs, so the next read
        /// goes back through PlayerPrefs.Get* for real - proving a written value actually
        /// persisted, not just that the cached field held onto it. See ResetForTests, which is the
        /// opposite (clears PlayerPrefs too) and is the one SetUp/TearDown should use.
        /// </summary>
        internal static void ClearCacheForTests()
        {
            _theme = null;
            _soundEnabled = null;
        }

        /// <summary>Test-only reset so PlayMode/EditMode tests never read or leave behind a real
        /// developer's PlayerPrefs value - see AppSettingsTests.</summary>
        internal static void ResetForTests()
        {
            _theme = null;
            _soundEnabled = null;
            PlayerPrefs.DeleteKey(ThemeKey);
            PlayerPrefs.DeleteKey(SoundKey);
        }
    }
}
