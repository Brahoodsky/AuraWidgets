using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;

namespace AuraWidgets
{
    public class WidgetLayout
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public bool Visible { get; set; }

        public WidgetLayout()
        {
            Visible = true;
        }

        public WidgetLayout(double left, double top, bool visible)
        {
            Left = left;
            Top = top;
            Visible = visible;
        }
    }

    public class TodoItem
    {
        public string Id { get; set; }
        public string Text { get; set; }
        public bool Done { get; set; }

        public TodoItem()
        {
            Id = Guid.NewGuid().ToString("N");
            Text = "";
            Done = false;
        }

        public TodoItem(string text, bool done)
        {
            Id = Guid.NewGuid().ToString("N");
            Text = text;
            Done = done;
        }
    }

    public class AppSettings
    {
        public string Theme { get; set; }
        public double Opacity { get; set; }
        public bool Locked { get; set; }
        public bool AlwaysOnTop { get; set; }
        public string CityName { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public WidgetLayout Weather { get; set; }
        public WidgetLayout System { get; set; }
        public WidgetLayout Media { get; set; }
        public WidgetLayout Todo { get; set; }
        public List<TodoItem> Todos { get; set; }
        public string QuickNote { get; set; }
        public int ActiveTodoTab { get; set; }
        public bool IslandTopmost { get; set; }
        public bool AutoHideFullscreen { get; set; }
        public bool IslandPinned { get; set; }
        public int ConfigVersion { get; set; }
        public bool SpotifyDynamicTheme { get; set; }
        public bool DailyWeatherWallpaper { get; set; }
        public string WallpaperScheduleMode { get; set; }
        public string LastWallpaperDate { get; set; }
        public string LastWallpaperHourKey { get; set; }
        public string LastWallpaperCategory { get; set; }
        public string LastWallpaperPath { get; set; }
        public string OriginalWallpaperPath { get; set; }
        public List<string> RecentWallpaperIds { get; set; }
        public string AssistantGeminiApiKey { get; set; }
        public bool AssistantVoiceReply { get; set; }
        public bool AssistantWakeWordEnabled { get; set; }
        public bool AssistantAutoScanScreen { get; set; }

        public AppSettings()
        {
            Theme = "LightFrosted";
            Opacity = 0.96;
            Locked = false;
            AlwaysOnTop = false;
            CityName = "Safranbolu";
            Latitude = 41.25083;
            Longitude = 32.69417;
            Weather = new WidgetLayout(714, 12, true);
            System = new WidgetLayout(1032, 12, true);
            Media = new WidgetLayout(714, 330, true);
            Todo = new WidgetLayout(1032, 330, true);
            Todos = new List<TodoItem>();
            QuickNote = "";
            ActiveTodoTab = 0;
            IslandTopmost = false;
            AutoHideFullscreen = true;
            IslandPinned = false;
            ConfigVersion = 0;
            SpotifyDynamicTheme = true;
            DailyWeatherWallpaper = true;
            WallpaperScheduleMode = "Hourly";
            LastWallpaperDate = "";
            LastWallpaperHourKey = "";
            LastWallpaperCategory = "";
            LastWallpaperPath = "";
            OriginalWallpaperPath = "";
            RecentWallpaperIds = new List<string>();
            AssistantGeminiApiKey = "";
            AssistantVoiceReply = true;
            AssistantWakeWordEnabled = false;
            AssistantAutoScanScreen = false;
        }

        public static AppSettings CreateDefault()
        {
            AppSettings s = new AppSettings();
            s.ConfigVersion = 4;
            s.Todos.Add(new TodoItem("Masaüstü widgetlerini keşfet", false));
            s.Todos.Add(new TodoItem("Hızlı sistem optimizasyonunu dene", false));
            s.ResetPositions();
            return s;
        }

        public void ResetPositions()
        {
            Rect wa = SystemParameters.WorkArea;
            if (wa.Width >= 1340 && wa.Height >= 710)
            {
                Weather.Left = 714;
                Weather.Top = 12;
                System.Left = 1032;
                System.Top = 12;
                Media.Left = 714;
                Media.Top = 330;
                Todo.Left = 1032;
                Todo.Top = 330;
            }
            else
            {
                double rightX1 = Math.Max(wa.Left + 8, wa.Right - 644);
                double rightX2 = Math.Max(wa.Left + 8, wa.Right - 326);
                double topY = wa.Top + 10;
                double bottomY = Math.Max(topY + 318, wa.Bottom - 392);
                Weather.Left = rightX1;
                Weather.Top = topY;
                System.Left = rightX2;
                System.Top = topY;
                Media.Left = rightX1;
                Media.Top = bottomY;
                Todo.Left = rightX2;
                Todo.Top = bottomY;
            }
        }
    }

    public class HourlyForecastItem
    {
        public string HourLabel { get; set; }
        public int Temperature { get; set; }
        public string Category { get; set; }
        public int RainProbability { get; set; }
        public bool IsCurrent { get; set; }
    }

    public class ForecastDay
    {
        public string DayLabel { get; set; }
        public string Category { get; set; }
        public int MaxTemp { get; set; }
        public int MinTemp { get; set; }
        public int RainProbability { get; set; }
    }

    public class WeatherSnapshot
    {
        public string CityName { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public int Temperature { get; set; }
        public int ApparentTemperature { get; set; }
        public int Humidity { get; set; }
        public int WindSpeed { get; set; }
        public int RainProbability { get; set; }
        public int TodayMaxRainProbability { get; set; }
        public bool IsDay { get; set; }
        public string ConditionText { get; set; }
        public string Category { get; set; }
        public List<HourlyForecastItem> HourlyForecast { get; set; }
        public List<ForecastDay> Forecast { get; set; }
        public DateTime UpdatedAt { get; set; }

        public WeatherSnapshot()
        {
            HourlyForecast = new List<HourlyForecastItem>();
            Forecast = new List<ForecastDay>();
            UpdatedAt = DateTime.Now;
        }
    }

    public class MediaTrackInfo
    {
        public string Title { get; set; }
        public string Artist { get; set; }
        public string SourceName { get; set; }
        public bool IsPlaying { get; set; }
        public bool HasMedia { get; set; }
        public bool IsSpotify { get; set; }
        public bool? IsShuffleActive { get; set; }
        public int RepeatMode { get; set; }
        public TimeSpan Position { get; set; }
        public TimeSpan Duration { get; set; }
        public DateTimeOffset TimelineUpdatedAt { get; set; }
        public bool SupportsTimeline { get; set; }
        public byte[] ThumbnailBytes { get; set; }

        public MediaTrackInfo()
        {
            Title = "Medya oynatılmıyor";
            Artist = "Müzik / video açın";
            SourceName = "Hazır";
            IsPlaying = false;
            HasMedia = false;
            IsSpotify = false;
            RepeatMode = 0;
        }
    }

    public class MsTodoTask
    {
        public string LocalId { get; set; }
        public string Subject { get; set; }
        public string FolderName { get; set; }
        public bool IsCompleted { get; set; }
        public bool IsImportant { get; set; }
        public bool IsMyDay { get; set; }
        public string DueDate { get; set; }
    }

    public class MsTodoSyncResult
    {
        public bool Available { get; set; }
        public DateTime SyncedAt { get; set; }
        public List<MsTodoTask> Tasks { get; set; }

        public MsTodoSyncResult()
        {
            Tasks = new List<MsTodoTask>();
            SyncedAt = DateTime.Now;
        }
    }

    public class SystemStatsSnapshot
    {
        public int CpuPercent { get; set; }
        public int CpuCores { get; set; }
        public int RamPercent { get; set; }
        public double RamUsedGb { get; set; }
        public double RamTotalGb { get; set; }
        public double RamFreeGb { get; set; }
        public int DiskPercent { get; set; }
        public double DiskFreeGb { get; set; }
        public double DiskTotalGb { get; set; }
        public double NetDownKbps { get; set; }
        public double NetUpKbps { get; set; }
        public TimeSpan Uptime { get; set; }
    }

    public class OptimizeReport
    {
        public double FreedRamMb { get; set; }
        public double FreedDiskMb { get; set; }
        public int DeletedFiles { get; set; }
        public string SummaryText { get; set; }
    }

    public class WallpaperFetchResult
    {
        public bool Success { get; set; }
        public string FilePath { get; set; }
        public string WallpaperId { get; set; }
        public string Resolution { get; set; }
        public string Category { get; set; }
        public string ErrorMessage { get; set; }
    }

    public static class SettingsStore
    {
        private static readonly object SyncLock = new object();

        public static string SettingsDirectory
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AuraWidgets");
            }
        }

        public static string SettingsFilePath
        {
            get
            {
                return Path.Combine(SettingsDirectory, "settings.json");
            }
        }

        public static AppSettings Load()
        {
            lock (SyncLock)
            {
                try
                {
                    if (!File.Exists(SettingsFilePath))
                    {
                        AppSettings created = AppSettings.CreateDefault();
                        SaveInternal(created);
                        return created;
                    }

                    string json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
                    if (string.IsNullOrWhiteSpace(json))
                    {
                        return AppSettings.CreateDefault();
                    }

                    JavaScriptSerializer serializer = new JavaScriptSerializer();
                    AppSettings loaded = serializer.Deserialize<AppSettings>(json);
                    if (loaded == null)
                    {
                        return AppSettings.CreateDefault();
                    }

                    if (string.IsNullOrWhiteSpace(loaded.Theme))
                    {
                        loaded.Theme = "LightFrosted";
                    }
                    if (loaded.Opacity < 0.4 || loaded.Opacity > 1.0)
                    {
                        loaded.Opacity = 0.96;
                    }
                    if (loaded.Weather == null) loaded.Weather = new WidgetLayout(714, 12, true);
                    if (loaded.System == null) loaded.System = new WidgetLayout(1032, 12, true);
                    if (loaded.Media == null) loaded.Media = new WidgetLayout(714, 330, true);
                    if (loaded.Todo == null) loaded.Todo = new WidgetLayout(1032, 330, true);
                    if (loaded.Todos == null) loaded.Todos = new List<TodoItem>();
                    if (loaded.QuickNote == null) loaded.QuickNote = "";
                    if (loaded.RecentWallpaperIds == null) loaded.RecentWallpaperIds = new List<string>();
                    if (loaded.LastWallpaperDate == null) loaded.LastWallpaperDate = "";
                    if (loaded.LastWallpaperHourKey == null) loaded.LastWallpaperHourKey = "";
                    if (loaded.LastWallpaperCategory == null) loaded.LastWallpaperCategory = "";
                    if (loaded.LastWallpaperPath == null) loaded.LastWallpaperPath = "";
                    if (loaded.OriginalWallpaperPath == null) loaded.OriginalWallpaperPath = "";
                    if (loaded.AssistantGeminiApiKey == null) loaded.AssistantGeminiApiKey = "";
                    if (!string.Equals(loaded.WallpaperScheduleMode, "Hourly", StringComparison.Ordinal) &&
                        !string.Equals(loaded.WallpaperScheduleMode, "WeatherChange", StringComparison.Ordinal) &&
                        !string.Equals(loaded.WallpaperScheduleMode, "Daily", StringComparison.Ordinal))
                    {
                        loaded.WallpaperScheduleMode = "Hourly";
                    }

                    if (loaded.ConfigVersion < 2)
                    {
                        loaded.CityName = "Safranbolu";
                        loaded.Latitude = 41.25083;
                        loaded.Longitude = 32.69417;
                        loaded.IslandTopmost = false;
                        loaded.SpotifyDynamicTheme = true;
                        loaded.ConfigVersion = 2;
                        SaveInternal(loaded);
                    }

                    if (loaded.ConfigVersion < 3)
                    {
                        loaded.DailyWeatherWallpaper = true;
                        loaded.ConfigVersion = 3;
                        SaveInternal(loaded);
                    }

                    if (loaded.ConfigVersion < 4)
                    {
                        loaded.WallpaperScheduleMode = "Hourly";
                        loaded.DailyWeatherWallpaper = true;
                        loaded.ConfigVersion = 4;
                        SaveInternal(loaded);
                    }

                    return loaded;
                }
                catch
                {
                    return AppSettings.CreateDefault();
                }
            }
        }

        public static void Save(AppSettings settings)
        {
            if (settings == null) return;
            lock (SyncLock)
            {
                SaveInternal(settings);
            }
        }

        private static void SaveInternal(AppSettings settings)
        {
            try
            {
                if (!Directory.Exists(SettingsDirectory))
                {
                    Directory.CreateDirectory(SettingsDirectory);
                }

                JavaScriptSerializer serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(settings);
                string tmpPath = SettingsFilePath + ".tmp";
                File.WriteAllText(tmpPath, json, new UTF8Encoding(false));
                if (File.Exists(SettingsFilePath))
                {
                    File.Delete(SettingsFilePath);
                }
                File.Move(tmpPath, SettingsFilePath);
            }
            catch
            {
            }
        }
    }
}
