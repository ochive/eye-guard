using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EyeGuard.Core
{
    /// <summary>
    /// 用户可配置设置，默认保存在 %APPDATA%\EyeGuard\settings.json。
    /// </summary>
    public sealed class AppSettings
    {
        public const int DefaultIntervalMinutes = 60;
        public const int DefaultBlackoutDurationSeconds = 60;
        public const int DefaultWarningSeconds = 60;
        public const bool DefaultPauseOnFullscreen = true;
        public const bool DefaultPauseOnIdle = true;
        public const int DefaultIdleThresholdMinutes = 5;
        public const int MinIdleThresholdMinutes = 1;
        public const int MaxIdleThresholdMinutes = 60;

        public const int MinIntervalMinutes = 1;
        public const int MaxIntervalMinutes = 240;
        public const int MinBlackoutDurationSeconds = 5;
        public const int MaxBlackoutDurationSeconds = 600;
        public const int MaxWarningSeconds = 300;

        public const string ProductName = "眼睛小护士";
        public const string ProductDescription = "用来提供长期坐在电脑前的你保护眼睛。起来走一走、动一动、喝杯水。";

        private static readonly JsonSerializerOptions SerializerOptions = new()
        {
            WriteIndented = true
        };

        public int IntervalMinutes { get; set; } = DefaultIntervalMinutes;
        public int BlackoutDurationSeconds { get; set; } = DefaultBlackoutDurationSeconds;
        public int WarningSeconds { get; set; } = DefaultWarningSeconds;
        public bool PauseOnFullscreen { get; set; } = DefaultPauseOnFullscreen;
        public bool PauseOnIdle { get; set; } = DefaultPauseOnIdle;
        public int IdleThresholdMinutes { get; set; } = DefaultIdleThresholdMinutes;
        public bool HasShownFirstRunHint { get; set; }

        [JsonIgnore]
        public int IntervalTotalSeconds => IntervalMinutes * 60;

        public static string SettingsFilePath
        {
            get
            {
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (string.IsNullOrWhiteSpace(appData))
                {
                    appData = AppContext.BaseDirectory;
                }

                return Path.Combine(appData, "EyeGuard", "settings.json");
            }
        }

        public static AppSettings Load()
        {
            try
            {
                var path = SettingsFilePath;
                if (!File.Exists(path))
                {
                    return new AppSettings();
                }

                var json = File.ReadAllText(path);
                var settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
                settings.Normalize();
                return settings;
            }
            catch
            {
                return new AppSettings();
            }
        }

        public bool Save()
        {
            try
            {
                Normalize();
                var path = SettingsFilePath;
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(path, JsonSerializer.Serialize(this, SerializerOptions));
                return true;
            }
            catch
            {
                return false;
            }
        }

        public void Normalize()
        {
            IntervalMinutes = Math.Clamp(IntervalMinutes, MinIntervalMinutes, MaxIntervalMinutes);
            BlackoutDurationSeconds = Math.Clamp(BlackoutDurationSeconds, MinBlackoutDurationSeconds, MaxBlackoutDurationSeconds);
            IdleThresholdMinutes = Math.Clamp(IdleThresholdMinutes, MinIdleThresholdMinutes, MaxIdleThresholdMinutes);

            var maxWarning = Math.Min(MaxWarningSeconds, IntervalTotalSeconds - 1);
            WarningSeconds = Math.Clamp(WarningSeconds, 0, maxWarning);
        }
    }
}
