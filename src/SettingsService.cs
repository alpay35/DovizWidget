using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using DovizWidget.Models;

namespace DovizWidget.Services
{
    public class SettingsService
    {
        private const string AppFolderName = "DovizWidget";
        private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupValueName = "DovizWidget";

        private readonly string _appDataDir;
        private readonly string _settingsPath;
        private readonly string _wallpaperSettingsPath;
        private readonly string _historyPath;
        private readonly JavaScriptSerializer _json;

        public string AppDataDir
        {
            get { return _appDataDir; }
        }

        public SettingsService()
        {
            _appDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                AppFolderName);
            Directory.CreateDirectory(_appDataDir);
            _settingsPath = Path.Combine(_appDataDir, "settings.json");
            _wallpaperSettingsPath = Path.Combine(_appDataDir, "wallpaper_settings.json");
            _historyPath = Path.Combine(_appDataDir, "intraday_cache.json");
            _json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        }

        public WidgetSettings LoadSettings()
        {
            try
            {
                if (File.Exists(_settingsPath))
                {
                    string raw = File.ReadAllText(_settingsPath, Encoding.UTF8);
                    var loaded = _json.Deserialize<WidgetSettings>(raw);
                    if (loaded != null)
                    {
                        if (loaded.RefreshSeconds < 10) loaded.RefreshSeconds = 30;
                        if (loaded.Opacity < 0.4 || loaded.Opacity > 1.0) loaded.Opacity = 0.96;
                        if (string.IsNullOrWhiteSpace(loaded.PinMode)) loaded.PinMode = "Normal";
                        if (string.IsNullOrWhiteSpace(loaded.SelectedAsset)) loaded.SelectedAsset = "USD";
                        if (string.IsNullOrWhiteSpace(loaded.SelectedSourceId)) loaded.SelectedSourceId = "serbest";
                        if (string.IsNullOrWhiteSpace(loaded.NewsCategory)) loaded.NewsCategory = "Top";
                        if (loaded.Wallpaper == null || !raw.Contains("\"Wallpaper\""))
                        {
                            var wpBackup = LoadStandaloneWallpaperSettings();
                            if (wpBackup != null) loaded.Wallpaper = wpBackup;
                            else if (loaded.Wallpaper == null) loaded.Wallpaper = new WallpaperSettings();
                        }
                        loaded.Wallpaper.Normalize();
                        return loaded;
                    }
                }
            }
            catch
            {
                // Return defaults on corrupted settings file.
            }
            var def = new WidgetSettings();
            var standalone = LoadStandaloneWallpaperSettings();
            if (standalone != null)
            {
                standalone.Normalize();
                def.Wallpaper = standalone;
            }
            return def;
        }

        private WallpaperSettings LoadStandaloneWallpaperSettings()
        {
            try
            {
                if (File.Exists(_wallpaperSettingsPath))
                {
                    string raw = File.ReadAllText(_wallpaperSettingsPath, Encoding.UTF8);
                    return _json.Deserialize<WallpaperSettings>(raw);
                }
            }
            catch
            {
                // Ignore corrupted backup
            }
            return null;
        }

        public void SaveSettings(WidgetSettings settings)
        {
            try
            {
                string raw = _json.Serialize(settings);
                File.WriteAllText(_settingsPath, raw, Encoding.UTF8);
                if (settings != null && settings.Wallpaper != null)
                {
                    File.WriteAllText(_wallpaperSettingsPath, _json.Serialize(settings.Wallpaper), Encoding.UTF8);
                }
            }
            catch
            {
                // Ignore transient file lock errors.
            }
        }

        public DailyHistoryCache LoadHistoryForToday()
        {
            string todayKey = DateTime.Now.ToString("yyyy-MM-dd");
            try
            {
                if (File.Exists(_historyPath))
                {
                    string raw = File.ReadAllText(_historyPath, Encoding.UTF8);
                    var cache = _json.Deserialize<DailyHistoryCache>(raw);
                    if (cache != null)
                    {
                        if (cache.DateKey == todayKey)
                        {
                            if (cache.Ranges == null) cache.Ranges = new System.Collections.Generic.Dictionary<string, SourceRangeState>();
                            if (cache.PreviousClose == null) cache.PreviousClose = new System.Collections.Generic.Dictionary<string, decimal>();
                            return cache;
                        }

                        // Roll over yesterday's last observed values as previous close hints.
                        var rolled = new DailyHistoryCache { DateKey = todayKey };
                        if (cache.Ranges != null)
                        {
                            foreach (var kv in cache.Ranges)
                            {
                                if (kv.Value != null && kv.Value.Ticks != null && kv.Value.Ticks.Count > 0)
                                {
                                    rolled.PreviousClose[kv.Key] = kv.Value.Ticks[kv.Value.Ticks.Count - 1].Value;
                                }
                            }
                        }
                        return rolled;
                    }
                }
            }
            catch
            {
                // Start clean cache if unreadable.
            }
            return new DailyHistoryCache { DateKey = todayKey };
        }

        public void SaveHistory(DailyHistoryCache cache)
        {
            try
            {
                if (cache == null) return;
                string raw = _json.Serialize(cache);
                File.WriteAllText(_historyPath, raw, Encoding.UTF8);
            }
            catch
            {
                // Ignore transient file lock errors.
            }
        }

        public bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(StartupValueName);
                    return val != null && !string.IsNullOrWhiteSpace(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public bool SetStartupEnabled(bool enable, string exePath)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryPath, true))
                {
                    if (key == null) return false;
                    if (enable)
                    {
                        key.SetValue(StartupValueName, "\"" + exePath + "\"");
                    }
                    else
                    {
                        if (key.GetValue(StartupValueName) != null)
                            key.DeleteValue(StartupValueName, false);
                    }
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
