using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace AuraWidgets
{
    public class CitySearchResult
    {
        public bool Found { get; set; }
        public string Name { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
    }

    public static class WeatherService
    {
        private static readonly HttpClient Http = CreateClient();

        private static HttpClient CreateClient()
        {
            HttpClient client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(8);
            try
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("AuraWidgets/1.0");
            }
            catch
            {
            }
            return client;
        }

        public static async Task<CitySearchResult> DetectCityAsync()
        {
            CitySearchResult fallback = new CitySearchResult();
            fallback.Found = true;
            fallback.Name = "Safranbolu";
            fallback.Latitude = 41.25083;
            fallback.Longitude = 32.69417;

            try
            {
                string json = await Http.GetStringAsync("http://ip-api.com/json/?fields=status,city,regionName,lat,lon,countryCode");
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> dict = ser.Deserialize<Dictionary<string, object>>(json);
                if (dict != null && dict.ContainsKey("status") && string.Equals(Convert.ToString(dict["status"]), "success", StringComparison.OrdinalIgnoreCase))
                {
                    CitySearchResult res = new CitySearchResult();
                    res.Found = true;
                    string city = dict.ContainsKey("city") ? Convert.ToString(dict["city"]) : "";
                    if (string.IsNullOrWhiteSpace(city) && dict.ContainsKey("regionName"))
                    {
                        city = Convert.ToString(dict["regionName"]);
                    }
                    res.Name = string.IsNullOrWhiteSpace(city) ? "Safranbolu" : city.Trim();
                    res.Latitude = dict.ContainsKey("lat") ? Convert.ToDouble(dict["lat"], CultureInfo.InvariantCulture) : 41.25083;
                    res.Longitude = dict.ContainsKey("lon") ? Convert.ToDouble(dict["lon"], CultureInfo.InvariantCulture) : 32.69417;
                    return res;
                }
            }
            catch
            {
            }

            return fallback;
        }

        public static async Task<CitySearchResult> SearchCityAsync(string query)
        {
            CitySearchResult fail = new CitySearchResult();
            fail.Found = false;
            if (string.IsNullOrWhiteSpace(query)) return fail;

            try
            {
                string url = "https://geocoding-api.open-meteo.com/v1/search?name=" + Uri.EscapeDataString(query.Trim()) + "&count=1&language=tr&format=json";
                string json = await Http.GetStringAsync(url);
                JavaScriptSerializer ser = new JavaScriptSerializer();
                Dictionary<string, object> dict = ser.Deserialize<Dictionary<string, object>>(json);
                if (dict != null && dict.ContainsKey("results"))
                {
                    ArrayList list = dict["results"] as ArrayList;
                    if (list != null && list.Count > 0)
                    {
                        Dictionary<string, object> first = list[0] as Dictionary<string, object>;
                        if (first != null)
                        {
                            CitySearchResult res = new CitySearchResult();
                            res.Found = true;
                            res.Name = first.ContainsKey("name") ? Convert.ToString(first["name"]) : query.Trim();
                            res.Latitude = Convert.ToDouble(first["latitude"], CultureInfo.InvariantCulture);
                            res.Longitude = Convert.ToDouble(first["longitude"], CultureInfo.InvariantCulture);
                            return res;
                        }
                    }
                }
            }
            catch
            {
            }

            return fail;
        }

        public static async Task<WeatherSnapshot> FetchWeatherAsync(double lat, double lon, string cityName)
        {
            string url = string.Format(
                CultureInfo.InvariantCulture,
                "https://api.open-meteo.com/v1/forecast?latitude={0:F4}&longitude={1:F4}&current=temperature_2m,relative_humidity_2m,apparent_temperature,is_day,weather_code,wind_speed_10m,precipitation_probability&hourly=temperature_2m,weather_code,precipitation_probability,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max&timezone=auto&forecast_days=4",
                lat, lon);

            string json = await Http.GetStringAsync(url);
            JavaScriptSerializer ser = new JavaScriptSerializer();
            Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);

            WeatherSnapshot snap = new WeatherSnapshot();
            snap.CityName = string.IsNullOrWhiteSpace(cityName) ? "Safranbolu" : cityName;
            snap.Latitude = lat;
            snap.Longitude = lon;
            snap.UpdatedAt = DateTime.Now;

            DateTime cityNow = DateTime.Now;
            bool hasCurRain = false;

            if (root != null && root.ContainsKey("current"))
            {
                Dictionary<string, object> cur = root["current"] as Dictionary<string, object>;
                if (cur != null)
                {
                    snap.Temperature = (int)Math.Round(ToDouble(cur, "temperature_2m"));
                    snap.ApparentTemperature = (int)Math.Round(ToDouble(cur, "apparent_temperature"));
                    snap.Humidity = (int)Math.Round(ToDouble(cur, "relative_humidity_2m"));
                    snap.WindSpeed = (int)Math.Round(ToDouble(cur, "wind_speed_10m"));
                    if (cur.ContainsKey("precipitation_probability") && cur["precipitation_probability"] != null)
                    {
                        hasCurRain = true;
                        snap.RainProbability = Math.Max(0, Math.Min(100, ToInt(cur, "precipitation_probability")));
                    }
                    if (cur.ContainsKey("time") && cur["time"] != null)
                    {
                        DateTime parsedNow;
                        if (DateTime.TryParse(Convert.ToString(cur["time"]), CultureInfo.InvariantCulture, DateTimeStyles.None, out parsedNow))
                        {
                            cityNow = parsedNow;
                        }
                    }
                    snap.IsDay = ToInt(cur, "is_day") == 1;
                    int code = ToInt(cur, "weather_code");
                    string desc;
                    string cat;
                    MapWmoCode(code, snap.IsDay, out desc, out cat);
                    snap.ConditionText = desc;
                    snap.Category = cat;
                }
            }

            if (root != null && root.ContainsKey("hourly"))
            {
                Dictionary<string, object> hourly = root["hourly"] as Dictionary<string, object>;
                if (hourly != null)
                {
                    ArrayList hTimes = hourly.ContainsKey("time") ? hourly["time"] as ArrayList : null;
                    ArrayList hTemps = hourly.ContainsKey("temperature_2m") ? hourly["temperature_2m"] as ArrayList : null;
                    ArrayList hCodes = hourly.ContainsKey("weather_code") ? hourly["weather_code"] as ArrayList : null;
                    ArrayList hRains = hourly.ContainsKey("precipitation_probability") ? hourly["precipitation_probability"] as ArrayList : null;
                    ArrayList hIsDay = hourly.ContainsKey("is_day") ? hourly["is_day"] as ArrayList : null;

                    if (hTimes != null && hTemps != null && hCodes != null)
                    {
                        int hCount = Math.Min(hTimes.Count, Math.Min(hTemps.Count, hCodes.Count));
                        DateTime cityCurrentHour = new DateTime(cityNow.Year, cityNow.Month, cityNow.Day, cityNow.Hour, 0, 0);

                        int startIdx = -1;
                        for (int i = 0; i < hCount; i++)
                        {
                            DateTime hDt;
                            if (hTimes[i] != null && DateTime.TryParse(Convert.ToString(hTimes[i]), CultureInfo.InvariantCulture, DateTimeStyles.None, out hDt))
                            {
                                if (hDt >= cityCurrentHour)
                                {
                                    startIdx = i;
                                    break;
                                }
                            }
                        }
                        if (startIdx < 0) startIdx = 0;

                        for (int i = startIdx; i < hCount && snap.HourlyForecast.Count < 18; i++)
                        {
                            HourlyForecastItem item = new HourlyForecastItem();
                            DateTime hDt = DateTime.MinValue;
                            bool parsedOk = hTimes[i] != null && DateTime.TryParse(Convert.ToString(hTimes[i]), CultureInfo.InvariantCulture, DateTimeStyles.None, out hDt);
                            item.HourLabel = parsedOk ? hDt.ToString("HH:00", CultureInfo.InvariantCulture) : ("+" + (i - startIdx) + "s");
                            item.IsCurrent = snap.HourlyForecast.Count == 0;

                            int wcode = SafeArrayInt(hCodes, i);
                            bool isDay = hIsDay != null ? (SafeArrayInt(hIsDay, i) == 1) : (parsedOk ? (hDt.Hour >= 6 && hDt.Hour < 19) : true);
                            string hDesc;
                            string hCat;
                            MapWmoCode(wcode, isDay, out hDesc, out hCat);
                            item.Category = hCat;
                            item.Temperature = (int)Math.Round(SafeArrayDouble(hTemps, i));
                            item.RainProbability = Math.Max(0, Math.Min(100, SafeArrayInt(hRains, i)));
                            snap.HourlyForecast.Add(item);
                        }

                        if (!hasCurRain && snap.HourlyForecast.Count > 0)
                        {
                            snap.RainProbability = snap.HourlyForecast[0].RainProbability;
                        }
                    }
                }
            }

            if (root != null && root.ContainsKey("daily"))
            {
                Dictionary<string, object> daily = root["daily"] as Dictionary<string, object>;
                if (daily != null)
                {
                    ArrayList times = daily.ContainsKey("time") ? daily["time"] as ArrayList : null;
                    ArrayList codes = daily.ContainsKey("weather_code") ? daily["weather_code"] as ArrayList : null;
                    ArrayList maxes = daily.ContainsKey("temperature_2m_max") ? daily["temperature_2m_max"] as ArrayList : null;
                    ArrayList mins = daily.ContainsKey("temperature_2m_min") ? daily["temperature_2m_min"] as ArrayList : null;
                    ArrayList rainMaxes = daily.ContainsKey("precipitation_probability_max") ? daily["precipitation_probability_max"] as ArrayList : null;

                    if (rainMaxes != null && rainMaxes.Count > 0)
                    {
                        snap.TodayMaxRainProbability = Math.Max(0, Math.Min(100, SafeArrayInt(rainMaxes, 0)));
                    }

                    if (times != null && codes != null && maxes != null && mins != null)
                    {
                        int count = Math.Min(times.Count, Math.Min(codes.Count, Math.Min(maxes.Count, mins.Count)));
                        for (int i = 1; i < count && snap.Forecast.Count < 3; i++)
                        {
                            ForecastDay fd = new ForecastDay();
                            DateTime dt;
                            if (times[i] != null && DateTime.TryParse(Convert.ToString(times[i]), CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
                            {
                                fd.DayLabel = (i == 1) ? "Yarın" : GetTurkishShortDay(dt.DayOfWeek);
                            }
                            else
                            {
                                fd.DayLabel = "+" + i + "g";
                            }

                            int wcode = SafeArrayInt(codes, i);
                            string dummyDesc;
                            string cat;
                            MapWmoCode(wcode, true, out dummyDesc, out cat);
                            fd.Category = cat;
                            fd.MaxTemp = (int)Math.Round(SafeArrayDouble(maxes, i));
                            fd.MinTemp = (int)Math.Round(SafeArrayDouble(mins, i));
                            fd.RainProbability = Math.Max(0, Math.Min(100, SafeArrayInt(rainMaxes, i)));
                            snap.Forecast.Add(fd);
                        }
                    }
                }
            }

            return snap;
        }

        private static double SafeArrayDouble(ArrayList list, int index)
        {
            if (list == null || index < 0 || index >= list.Count || list[index] == null) return 0;
            return Convert.ToDouble(list[index], CultureInfo.InvariantCulture);
        }

        private static int SafeArrayInt(ArrayList list, int index)
        {
            if (list == null || index < 0 || index >= list.Count || list[index] == null) return 0;
            return Convert.ToInt32(list[index], CultureInfo.InvariantCulture);
        }

        private static double ToDouble(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return 0;
            return Convert.ToDouble(dict[key], CultureInfo.InvariantCulture);
        }

        private static int ToInt(Dictionary<string, object> dict, string key)
        {
            if (dict == null || !dict.ContainsKey(key) || dict[key] == null) return 0;
            return Convert.ToInt32(dict[key], CultureInfo.InvariantCulture);
        }

        private static string GetTurkishShortDay(DayOfWeek day)
        {
            switch (day)
            {
                case DayOfWeek.Monday: return "Pzt";
                case DayOfWeek.Tuesday: return "Sal";
                case DayOfWeek.Wednesday: return "Çar";
                case DayOfWeek.Thursday: return "Per";
                case DayOfWeek.Friday: return "Cum";
                case DayOfWeek.Saturday: return "Cmt";
                default: return "Paz";
            }
        }

        private static void MapWmoCode(int code, bool isDay, out string description, out string category)
        {
            if (code == 0)
            {
                description = "Açık";
                category = isDay ? "ClearDay" : "ClearNight";
                return;
            }
            if (code == 1)
            {
                description = "Az Bulutlu";
                category = isDay ? "PartlyCloudy" : "ClearNight";
                return;
            }
            if (code == 2)
            {
                description = "Parçalı Bulutlu";
                category = "PartlyCloudy";
                return;
            }
            if (code == 3)
            {
                description = "Kapalı";
                category = "Cloudy";
                return;
            }
            if (code == 45 || code == 48)
            {
                description = "Sisli";
                category = "Fog";
                return;
            }
            if (code == 51 || code == 53 || code == 55 || code == 56 || code == 57)
            {
                description = "Çiseleme";
                category = "Rain";
                return;
            }
            if (code == 61 || code == 63 || code == 65 || code == 66 || code == 67)
            {
                description = "Yağmurlu";
                category = "Rain";
                return;
            }
            if (code == 80 || code == 81 || code == 82)
            {
                description = "Sağanak";
                category = "Rain";
                return;
            }
            if (code == 71 || code == 73 || code == 75 || code == 77 || code == 85 || code == 86)
            {
                description = "Karlı";
                category = "Snow";
                return;
            }
            if (code == 95 || code == 96 || code == 99)
            {
                description = "Fırtınalı";
                category = "Storm";
                return;
            }
            description = "Bulutlu";
            category = "Cloudy";
        }
    }

    public static class MediaService
    {
        private static GlobalSystemMediaTransportControlsSessionManager _manager;
        private static bool _initFailed;
        private static string _cachedThumbKey = "";
        private static byte[] _cachedThumbBytes;

        private static Task<T> WinRtToTask<T>(IAsyncOperation<T> operation)
        {
            TaskCompletionSource<T> tcs = new TaskCompletionSource<T>();
            if (operation == null)
            {
                tcs.TrySetResult(default(T));
                return tcs.Task;
            }
            try
            {
                operation.Completed = delegate(IAsyncOperation<T> asyncInfo, AsyncStatus status)
                {
                    if (status == AsyncStatus.Completed)
                    {
                        try { tcs.TrySetResult(asyncInfo.GetResults()); }
                        catch (Exception ex) { tcs.TrySetException(ex); }
                    }
                    else if (status == AsyncStatus.Canceled)
                    {
                        tcs.TrySetCanceled();
                    }
                    else
                    {
                        tcs.TrySetException(new Exception("WinRT async failed: " + status));
                    }
                };
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
            return tcs.Task;
        }

        private static async Task<GlobalSystemMediaTransportControlsSessionManager> EnsureManagerAsync()
        {
            if (_manager != null) return _manager;
            if (_initFailed) return null;
            try
            {
                _manager = await WinRtToTask(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
                return _manager;
            }
            catch
            {
                _initFailed = true;
                return null;
            }
        }

        private static GlobalSystemMediaTransportControlsSession PickActiveSession(GlobalSystemMediaTransportControlsSessionManager mgr)
        {
            if (mgr == null) return null;
            GlobalSystemMediaTransportControlsSession current = mgr.GetCurrentSession();
            if (current != null)
            {
                try
                {
                    GlobalSystemMediaTransportControlsSessionPlaybackInfo info = current.GetPlaybackInfo();
                    if (info != null && info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    {
                        return current;
                    }
                }
                catch
                {
                }
            }

            try
            {
                IReadOnlyList<GlobalSystemMediaTransportControlsSession> all = mgr.GetSessions();
                if (all != null)
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        try
                        {
                            GlobalSystemMediaTransportControlsSessionPlaybackInfo pinfo = all[i].GetPlaybackInfo();
                            if (pinfo != null && pinfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                            {
                                return all[i];
                            }
                        }
                        catch
                        {
                        }
                    }
                    if (current != null) return current;
                    if (all.Count > 0) return all[0];
                }
            }
            catch
            {
            }

            return current;
        }

        public static async Task<MediaTrackInfo> GetCurrentTrackAsync()
        {
            try
            {
                GlobalSystemMediaTransportControlsSessionManager mgr = await EnsureManagerAsync();
                GlobalSystemMediaTransportControlsSession session = PickActiveSession(mgr);
                if (session != null)
                {
                    GlobalSystemMediaTransportControlsSessionMediaProperties props = await WinRtToTask(session.TryGetMediaPropertiesAsync());
                    if (props != null && (!string.IsNullOrWhiteSpace(props.Title) || !string.IsNullOrWhiteSpace(props.Artist)))
                    {
                        MediaTrackInfo info = new MediaTrackInfo();
                        info.Title = string.IsNullOrWhiteSpace(props.Title) ? "Bilinmeyen Parça" : props.Title.Trim();
                        info.Artist = string.IsNullOrWhiteSpace(props.Artist) ? "Bilinmeyen Sanatçı" : props.Artist.Trim();
                        info.HasMedia = true;

                        try
                        {
                            GlobalSystemMediaTransportControlsSessionPlaybackInfo pinfo = session.GetPlaybackInfo();
                            if (pinfo != null)
                            {
                                info.IsPlaying = pinfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                                info.IsShuffleActive = pinfo.IsShuffleActive;
                                if (pinfo.AutoRepeatMode.HasValue)
                                {
                                    if (pinfo.AutoRepeatMode.Value == MediaPlaybackAutoRepeatMode.List) info.RepeatMode = 1;
                                    else if (pinfo.AutoRepeatMode.Value == MediaPlaybackAutoRepeatMode.Track) info.RepeatMode = 2;
                                    else info.RepeatMode = 0;
                                }
                            }
                        }
                        catch
                        {
                        }

                        try
                        {
                            GlobalSystemMediaTransportControlsSessionTimelineProperties tl = session.GetTimelineProperties();
                            if (tl != null && tl.EndTime > TimeSpan.Zero)
                            {
                                info.Position = tl.Position;
                                info.Duration = tl.EndTime;
                                info.TimelineUpdatedAt = tl.LastUpdatedTime;
                                info.SupportsTimeline = true;
                            }
                        }
                        catch
                        {
                        }

                        info.SourceName = ResolveSourceLabel(session.SourceAppUserModelId, info.Title, info.Artist);
                        info.IsSpotify = string.Equals(info.SourceName, "Spotify", StringComparison.OrdinalIgnoreCase);

                        string trackKey = info.SourceName + "|" + info.Title + "|" + info.Artist;
                        if (string.Equals(trackKey, _cachedThumbKey, StringComparison.Ordinal) && _cachedThumbBytes != null)
                        {
                            info.ThumbnailBytes = _cachedThumbBytes;
                        }
                        else if (props.Thumbnail != null)
                        {
                            try
                            {
                                using (IRandomAccessStreamWithContentType stream = await WinRtToTask(props.Thumbnail.OpenReadAsync()))
                                {
                                    if (stream != null && stream.Size > 0 && stream.Size < 5 * 1024 * 1024)
                                    {
                                        uint size = (uint)stream.Size;
                                        using (DataReader reader = new DataReader(stream.GetInputStreamAt(0)))
                                        {
                                            uint loaded = await WinRtToTask<uint>(reader.LoadAsync(size));
                                            if (loaded > 0)
                                            {
                                                byte[] bytes = new byte[loaded];
                                                reader.ReadBytes(bytes);
                                                info.ThumbnailBytes = bytes;
                                                _cachedThumbKey = trackKey;
                                                _cachedThumbBytes = bytes;
                                            }
                                        }
                                    }
                                }
                            }
                            catch
                            {
                            }
                        }
                        else
                        {
                            _cachedThumbKey = trackKey;
                            _cachedThumbBytes = null;
                        }

                        return info;
                    }
                }
            }
            catch
            {
            }

            MediaTrackInfo fallback = NativeDesktop.DetectMediaFromWindows();
            if (fallback != null)
            {
                fallback.IsSpotify = string.Equals(fallback.SourceName, "Spotify", StringComparison.OrdinalIgnoreCase);
                return fallback;
            }

            return new MediaTrackInfo();
        }

        public static async Task ToggleShuffleAsync(bool currentState)
        {
            try
            {
                GlobalSystemMediaTransportControlsSessionManager mgr = await EnsureManagerAsync();
                GlobalSystemMediaTransportControlsSession session = PickActiveSession(mgr);
                if (session != null)
                {
                    await WinRtToTask(session.TryChangeShuffleActiveAsync(!currentState));
                }
            }
            catch
            {
            }
        }

        public static async Task CycleRepeatModeAsync(int currentMode)
        {
            try
            {
                GlobalSystemMediaTransportControlsSessionManager mgr = await EnsureManagerAsync();
                GlobalSystemMediaTransportControlsSession session = PickActiveSession(mgr);
                if (session != null)
                {
                    MediaPlaybackAutoRepeatMode next = MediaPlaybackAutoRepeatMode.List;
                    if (currentMode == 1) next = MediaPlaybackAutoRepeatMode.Track;
                    else if (currentMode == 2) next = MediaPlaybackAutoRepeatMode.None;
                    await WinRtToTask(session.TryChangeAutoRepeatModeAsync(next));
                }
            }
            catch
            {
            }
        }

        public static async Task SeekAsync(TimeSpan targetPosition)
        {
            try
            {
                GlobalSystemMediaTransportControlsSessionManager mgr = await EnsureManagerAsync();
                GlobalSystemMediaTransportControlsSession session = PickActiveSession(mgr);
                if (session != null)
                {
                    long ticks = Math.Max(0, targetPosition.Ticks);
                    await WinRtToTask(session.TryChangePlaybackPositionAsync(ticks));
                }
            }
            catch
            {
            }
        }

        public static async Task PlayPauseAsync()
        {
            try
            {
                GlobalSystemMediaTransportControlsSessionManager mgr = await EnsureManagerAsync();
                GlobalSystemMediaTransportControlsSession session = PickActiveSession(mgr);
                if (session != null)
                {
                    bool ok = await WinRtToTask(session.TryTogglePlayPauseAsync());
                    if (ok) return;
                }
            }
            catch
            {
            }
            NativeDesktop.SendMediaKey(NativeDesktop.VK_MEDIA_PLAY_PAUSE);
        }

        public static async Task NextAsync()
        {
            try
            {
                GlobalSystemMediaTransportControlsSessionManager mgr = await EnsureManagerAsync();
                GlobalSystemMediaTransportControlsSession session = PickActiveSession(mgr);
                if (session != null)
                {
                    bool ok = await WinRtToTask(session.TrySkipNextAsync());
                    if (ok) return;
                }
            }
            catch
            {
            }
            NativeDesktop.SendMediaKey(NativeDesktop.VK_MEDIA_NEXT_TRACK);
        }

        public static async Task PrevAsync()
        {
            try
            {
                GlobalSystemMediaTransportControlsSessionManager mgr = await EnsureManagerAsync();
                GlobalSystemMediaTransportControlsSession session = PickActiveSession(mgr);
                if (session != null)
                {
                    bool ok = await WinRtToTask(session.TrySkipPreviousAsync());
                    if (ok) return;
                }
            }
            catch
            {
            }
            NativeDesktop.SendMediaKey(NativeDesktop.VK_MEDIA_PREV_TRACK);
        }

        private static string ResolveSourceLabel(string appId, string title, string artist)
        {
            string id = (appId ?? "").ToLowerInvariant();
            string combined = ((title ?? "") + " " + (artist ?? "")).ToLowerInvariant();

            if (id.Contains("spotify") || combined.Contains("spotify")) return "Spotify";
            if (combined.Contains("youtube")) return "YouTube";
            if (id.Contains("chrome")) return "Chrome";
            if (id.Contains("msedge") || id.Contains("edge")) return "Edge";
            if (id.Contains("firefox")) return "Firefox";
            if (id.Contains("zune") || id.Contains("groove") || id.Contains("media")) return "Müzik";
            if (id.Contains("vlc")) return "VLC";
            return "Medya";
        }
    }

    public class SystemMonitorService
    {
        private ulong _lastIdleTime;
        private ulong _lastKernelTime;
        private ulong _lastUserTime;
        private bool _hasCpuBaseline;
        private long _lastRxBytes;
        private long _lastTxBytes;
        private DateTime _lastNetTime;
        private bool _hasNetBaseline;

        public SystemMonitorService()
        {
            _hasCpuBaseline = NativeDesktop.TryGetSystemCpuTimes(out _lastIdleTime, out _lastKernelTime, out _lastUserTime);
            SampleNetworkTotals(out _lastRxBytes, out _lastTxBytes);
            _lastNetTime = DateTime.UtcNow;
            _hasNetBaseline = true;
        }

        public Task<SystemStatsSnapshot> CaptureStatsAsync()
        {
            return Task.Run(delegate()
            {
                return CaptureStats();
            });
        }

        public SystemStatsSnapshot CaptureStats()
        {
            SystemStatsSnapshot s = new SystemStatsSnapshot();
            s.CpuCores = Environment.ProcessorCount;

            ulong idleNow, kernelNow, userNow;
            if (NativeDesktop.TryGetSystemCpuTimes(out idleNow, out kernelNow, out userNow))
            {
                if (_hasCpuBaseline && idleNow >= _lastIdleTime && kernelNow >= _lastKernelTime && userNow >= _lastUserTime)
                {
                    ulong idleDiff = idleNow - _lastIdleTime;
                    ulong kernelDiff = kernelNow - _lastKernelTime;
                    ulong userDiff = userNow - _lastUserTime;
                    ulong total = kernelDiff + userDiff;
                    if (total > 0 && total >= idleDiff)
                    {
                        s.CpuPercent = Math.Max(0, Math.Min(100, (int)Math.Round(((total - idleDiff) * 100.0) / total)));
                    }
                }
                _lastIdleTime = idleNow;
                _lastKernelTime = kernelNow;
                _lastUserTime = userNow;
                _hasCpuBaseline = true;
            }

            double ramTotal, ramUsed, ramFree;
            int ramPct;
            NativeDesktop.GetMemoryStatus(out ramTotal, out ramUsed, out ramFree, out ramPct);
            s.RamTotalGb = ramTotal;
            s.RamUsedGb = ramUsed;
            s.RamFreeGb = ramFree;
            s.RamPercent = ramPct;

            try
            {
                string sysRoot = Path.GetPathRoot(Environment.SystemDirectory);
                if (string.IsNullOrEmpty(sysRoot)) sysRoot = "C:\\";
                DriveInfo drive = new DriveInfo(sysRoot);
                if (drive.IsReady && drive.TotalSize > 0)
                {
                    s.DiskTotalGb = drive.TotalSize / (1024.0 * 1024.0 * 1024.0);
                    s.DiskFreeGb = drive.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                    double used = s.DiskTotalGb - s.DiskFreeGb;
                    s.DiskPercent = (int)Math.Round((used / s.DiskTotalGb) * 100.0);
                }
            }
            catch
            {
            }

            long rxNow, txNow;
            SampleNetworkTotals(out rxNow, out txNow);
            DateTime now = DateTime.UtcNow;
            double secs = (now - _lastNetTime).TotalSeconds;
            if (_hasNetBaseline && secs >= 0.25)
            {
                long rxDelta = Math.Max(0, rxNow - _lastRxBytes);
                long txDelta = Math.Max(0, txNow - _lastTxBytes);
                s.NetDownKbps = (rxDelta / 1024.0) / secs;
                s.NetUpKbps = (txDelta / 1024.0) / secs;
            }
            _lastRxBytes = rxNow;
            _lastTxBytes = txNow;
            _lastNetTime = now;

            try
            {
                s.Uptime = TimeSpan.FromMilliseconds(NativeDesktop.GetTickCount64());
            }
            catch
            {
                s.Uptime = TimeSpan.Zero;
            }

            return s;
        }

        private static void SampleNetworkTotals(out long rxBytes, out long txBytes)
        {
            rxBytes = 0;
            txBytes = 0;
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    try
                    {
                        IPv4InterfaceStatistics stats = nic.GetIPv4Statistics();
                        rxBytes += stats.BytesReceived;
                        txBytes += stats.BytesSent;
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        public static Task<OptimizeReport> OptimizeRamAsync()
        {
            return Task.Run(delegate()
            {
                OptimizeReport rep = new OptimizeReport();
                rep.FreedRamMb = NativeDesktop.TrimAccessibleProcessesMemory();
                if (rep.FreedRamMb >= 1.0)
                {
                    rep.SummaryText = string.Format("✓ Bellek optimize edildi ({0:F0} MB RAM kazanıldı)", rep.FreedRamMb);
                }
                else
                {
                    rep.SummaryText = "✓ Bellek çalışma kümeleri optimize edildi";
                }
                return rep;
            });
        }

        public static Task<OptimizeReport> CleanTempAsync()
        {
            return Task.Run(delegate()
            {
                OptimizeReport rep = new OptimizeReport();
                int files;
                double mb;
                NativeDesktop.CleanUserTempFiles(out files, out mb);
                rep.DeletedFiles = files;
                rep.FreedDiskMb = mb;
                if (files > 0)
                {
                    rep.SummaryText = string.Format("✓ {0} geçici dosya ({1:F1} MB) temizlendi", files, mb);
                }
                else
                {
                    rep.SummaryText = "✓ Geçici önbellek zaten temiz";
                }
                return rep;
            });
        }

        public static Task<OptimizeReport> OptimizeAllAsync()
        {
            return Task.Run(delegate()
            {
                OptimizeReport rep = new OptimizeReport();
                rep.FreedRamMb = NativeDesktop.TrimAccessibleProcessesMemory();
                int files;
                double diskMb;
                NativeDesktop.CleanUserTempFiles(out files, out diskMb);
                rep.DeletedFiles = files;
                rep.FreedDiskMb = diskMb;

                if (rep.FreedRamMb >= 1.0 && diskMb >= 0.5)
                {
                    rep.SummaryText = string.Format("✓ {0:F0} MB RAM + {1:F1} MB önbellek temizlendi", rep.FreedRamMb, diskMb);
                }
                else if (rep.FreedRamMb >= 1.0)
                {
                    rep.SummaryText = string.Format("✓ {0:F0} MB RAM kazanıldı, önbellek temiz", rep.FreedRamMb);
                }
                else if (files > 0)
                {
                    rep.SummaryText = string.Format("✓ RAM dengelendi + {0:F1} MB önbellek temizlendi", diskMb);
                }
                else
                {
                    rep.SummaryText = "✓ Sistem optimize edildi (RAM & önbellek temiz)";
                }
                return rep;
            });
        }
    }

    public static class MicrosoftToDoService
    {
        private const int SQLITE_OK = 0;
        private const int SQLITE_OPEN_READONLY = 1;
        private const int SQLITE_ROW = 100;

        [DllImport(@"C:\Windows\System32\winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2(byte[] filename, out IntPtr ppDb, int flags, IntPtr zVfs);

        [DllImport(@"C:\Windows\System32\winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(IntPtr db, byte[] zSql, int nByte, out IntPtr ppStmt, IntPtr pzTail);

        [DllImport(@"C:\Windows\System32\winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr stmt);

        [DllImport(@"C:\Windows\System32\winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text(IntPtr stmt, int iCol);

        [DllImport(@"C:\Windows\System32\winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_int(IntPtr stmt, int iCol);

        [DllImport(@"C:\Windows\System32\winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr stmt);

        [DllImport(@"C:\Windows\System32\winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr db);

        public static string FindDatabasePath()
        {
            try
            {
                string pkgRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
                if (!Directory.Exists(pkgRoot)) return null;

                string[] todoDirs = Directory.GetDirectories(pkgRoot, "Microsoft.Todos_*");
                string bestPath = null;
                DateTime bestTime = DateTime.MinValue;

                for (int i = 0; i < todoDirs.Length; i++)
                {
                    string accountsRoot = Path.Combine(todoDirs[i], "LocalState", "AccountsRoot");
                    if (!Directory.Exists(accountsRoot)) continue;

                    string[] dbs = Directory.GetFiles(accountsRoot, "todosqlite.db", SearchOption.AllDirectories);
                    for (int j = 0; j < dbs.Length; j++)
                    {
                        DateTime stamp = GetStampForFile(dbs[j]);
                        if (bestPath == null || stamp > bestTime)
                        {
                            bestTime = stamp;
                            bestPath = dbs[j];
                        }
                    }
                }
                return bestPath;
            }
            catch
            {
                return null;
            }
        }

        public static DateTime GetDbStamp(string dbPath)
        {
            if (string.IsNullOrEmpty(dbPath)) return DateTime.MinValue;
            return GetStampForFile(dbPath);
        }

        private static DateTime GetStampForFile(string dbPath)
        {
            DateTime maxTime = DateTime.MinValue;
            try
            {
                if (File.Exists(dbPath))
                {
                    DateTime t = File.GetLastWriteTimeUtc(dbPath);
                    if (t > maxTime) maxTime = t;
                }
                string wal = dbPath + "-wal";
                if (File.Exists(wal))
                {
                    DateTime tw = File.GetLastWriteTimeUtc(wal);
                    if (tw > maxTime) maxTime = tw;
                }
            }
            catch
            {
            }
            return maxTime;
        }

        public static Task<MsTodoSyncResult> LoadTasksAsync()
        {
            return Task.Run(delegate()
            {
                return LoadTasks();
            });
        }

        public static MsTodoSyncResult LoadTasks()
        {
            MsTodoSyncResult res = new MsTodoSyncResult();
            string srcDb = FindDatabasePath();
            if (string.IsNullOrEmpty(srcDb) || !File.Exists(srcDb))
            {
                res.Available = false;
                return res;
            }

            string token = Guid.NewGuid().ToString("N");
            string tmpDb = Path.Combine(Path.GetTempPath(), "aurawidgets_todo_" + token + ".db");
            string tmpWal = tmpDb + "-wal";
            string tmpShm = tmpDb + "-shm";
            IntPtr db = IntPtr.Zero;

            try
            {
                File.Copy(srcDb, tmpDb, true);
                if (File.Exists(srcDb + "-wal")) File.Copy(srcDb + "-wal", tmpWal, true);
                if (File.Exists(srcDb + "-shm")) File.Copy(srcDb + "-shm", tmpShm, true);

                byte[] pathBytes = Encoding.UTF8.GetBytes(tmpDb + "\0");
                int rc = sqlite3_open_v2(pathBytes, out db, SQLITE_OPEN_READONLY, IntPtr.Zero);
                if (rc != SQLITE_OK || db == IntPtr.Zero)
                {
                    res.Available = false;
                    return res;
                }

                res.Available = true;
                res.SyncedAt = DateTime.Now;

                Dictionary<string, string> folders = new Dictionary<string, string>(StringComparer.Ordinal);
                IntPtr folderStmt = IntPtr.Zero;
                try
                {
                    byte[] fSql = Encoding.UTF8.GetBytes("SELECT local_id, name, folder_type FROM task_folders WHERE deleted = 0\0");
                    if (sqlite3_prepare_v2(db, fSql, -1, out folderStmt, IntPtr.Zero) == SQLITE_OK && folderStmt != IntPtr.Zero)
                    {
                        while (sqlite3_step(folderStmt) == SQLITE_ROW)
                        {
                            string fid = ReadUtf8Column(folderStmt, 0);
                            string fname = ReadUtf8Column(folderStmt, 1);
                            string ftype = ReadUtf8Column(folderStmt, 2);
                            if (string.Equals(ftype, "com.microsoft.outlook.email.flagged", StringComparison.OrdinalIgnoreCase))
                            {
                                fname = "Bayraklı E-postalar";
                            }
                            if (!string.IsNullOrEmpty(fid))
                            {
                                folders[fid] = string.IsNullOrWhiteSpace(fname) ? "Görevler" : fname;
                            }
                        }
                    }
                }
                finally
                {
                    if (folderStmt != IntPtr.Zero) sqlite3_finalize(folderStmt);
                }

                string todayStr = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                IntPtr taskStmt = IntPtr.Zero;
                try
                {
                    string sql = "SELECT local_id, subject, task_folder_local_id, status, importance, committed_date, due_date " +
                                 "FROM tasks WHERE deleted = 0 " +
                                 "ORDER BY CASE WHEN status = 'Completed' THEN 1 ELSE 0 END, importance DESC, _id DESC\0";
                    byte[] tSql = Encoding.UTF8.GetBytes(sql);
                    if (sqlite3_prepare_v2(db, tSql, -1, out taskStmt, IntPtr.Zero) == SQLITE_OK && taskStmt != IntPtr.Zero)
                    {
                        while (sqlite3_step(taskStmt) == SQLITE_ROW)
                        {
                            string subj = ReadUtf8Column(taskStmt, 1);
                            if (string.IsNullOrWhiteSpace(subj)) continue;

                            string folderId = ReadUtf8Column(taskStmt, 2);
                            string status = ReadUtf8Column(taskStmt, 3);
                            int imp = sqlite3_column_int(taskStmt, 4);
                            string committed = ReadUtf8Column(taskStmt, 5);
                            string due = ReadUtf8Column(taskStmt, 6);

                            MsTodoTask task = new MsTodoTask();
                            task.LocalId = ReadUtf8Column(taskStmt, 0);
                            task.Subject = subj.Trim();
                            task.FolderName = folders.ContainsKey(folderId) ? folders[folderId] : "Görevler";
                            task.IsCompleted = string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase);
                            task.IsImportant = imp > 0;
                            task.IsMyDay = string.Equals(committed, todayStr, StringComparison.OrdinalIgnoreCase);
                            task.DueDate = due;
                            res.Tasks.Add(task);
                        }
                    }
                }
                finally
                {
                    if (taskStmt != IntPtr.Zero) sqlite3_finalize(taskStmt);
                }
            }
            catch
            {
                res.Available = false;
            }
            finally
            {
                if (db != IntPtr.Zero)
                {
                    try { sqlite3_close(db); } catch { }
                }
                TryDeleteFile(tmpDb);
                TryDeleteFile(tmpWal);
                TryDeleteFile(tmpShm);
            }

            return res;
        }

        private static string ReadUtf8Column(IntPtr stmt, int col)
        {
            IntPtr ptr = sqlite3_column_text(stmt, col);
            if (ptr == IntPtr.Zero) return "";
            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0) len++;
            if (len == 0) return "";
            byte[] buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        internal static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
            }
            catch
            {
            }
        }
    }

    public static class WallpaperService
    {
        private static readonly HttpClient Http = CreateClient();
        private static readonly Random Rand = new Random();

        private static HttpClient CreateClient()
        {
            HttpClient client = new HttpClient();
            client.Timeout = TimeSpan.FromSeconds(25);
            try
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("AuraWidgets/1.0");
            }
            catch
            {
            }
            return client;
        }

        public static string WallpapersDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "AuraWidgets",
                    "Wallpapers");
            }
        }

        public static string GetQueryForCategory(string category)
        {
            if (category == "Sunrise") return "sunrise+landscape+-anime+-car";
            if (category == "Sunset") return "sunset+landscape+-anime+-car";
            if (category == "NightCloudy") return "night+mountains+-anime+-car";
            if (category == "ClearDay") return "sunny+landscape+-anime+-car";
            if (category == "ClearNight") return "starry+night+-anime+-car";
            if (category == "PartlyCloudy") return "sky+mountains+-anime+-car";
            if (category == "Cloudy") return "cloudy+landscape+-anime+-car";
            if (category == "Fog") return "mist+forest+-anime";
            if (category == "Rain") return "rain+nature+-anime+-car";
            if (category == "Snow") return "snow+landscape+-anime+-car";
            if (category == "Storm") return "lightning+storm+-anime+-car";
            return "nature+landscape+-anime+-car";
        }

        public static string ResolveMood(WeatherSnapshot snap)
        {
            if (snap == null) return "PartlyCloudy";

            string cat = string.IsNullOrWhiteSpace(snap.Category) ? "PartlyCloudy" : snap.Category;
            if (snap.RainProbability >= 55 && (cat == "Cloudy" || cat == "PartlyCloudy"))
            {
                return "Rain";
            }
            if (cat == "Rain" || cat == "Snow" || cat == "Storm" || cat == "Fog")
            {
                return cat;
            }
            if (!snap.IsDay)
            {
                return (cat == "ClearNight") ? "ClearNight" : "NightCloudy";
            }

            int hour = DateTime.Now.Hour;
            if (hour >= 5 && hour <= 8) return "Sunrise";
            if (hour >= 16 && hour <= 19) return "Sunset";
            return cat;
        }

        public static async Task<WallpaperFetchResult> Fetch4KWallpaperAsync(string category, List<string> recentIds)
        {
            WallpaperFetchResult result = new WallpaperFetchResult();
            result.Category = category;

            string tempPath = null;
            try
            {
                string query = GetQueryForCategory(category);
                ArrayList rawList = await SearchWallhavenAsync(query);
                if (rawList == null || rawList.Count == 0)
                {
                    rawList = await SearchWallhavenAsync("nature+landscape+-anime+-car");
                }

                if (rawList == null || rawList.Count == 0)
                {
                    result.ErrorMessage = "4K duvar kağıdı adayı bulunamadı.";
                    return result;
                }

                List<Dictionary<string, object>> preferred = new List<Dictionary<string, object>>();
                List<Dictionary<string, object>> relaxed = new List<Dictionary<string, object>>();
                HashSet<string> recentSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (recentIds != null)
                {
                    for (int i = 0; i < recentIds.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(recentIds[i])) recentSet.Add(recentIds[i]);
                    }
                }

                for (int i = 0; i < rawList.Count; i++)
                {
                    Dictionary<string, object> item = rawList[i] as Dictionary<string, object>;
                    if (item == null) continue;

                    string imgUrl = item.ContainsKey("path") ? Convert.ToString(item["path"]) : "";
                    string id = item.ContainsKey("id") ? Convert.ToString(item["id"]) : "";
                    if (string.IsNullOrWhiteSpace(imgUrl) || string.IsNullOrWhiteSpace(id)) continue;

                    int dimX = item.ContainsKey("dimension_x") && item["dimension_x"] != null ? Convert.ToInt32(item["dimension_x"], CultureInfo.InvariantCulture) : 0;
                    int dimY = item.ContainsKey("dimension_y") && item["dimension_y"] != null ? Convert.ToInt32(item["dimension_y"], CultureInfo.InvariantCulture) : 0;
                    long fSize = item.ContainsKey("file_size") && item["file_size"] != null ? Convert.ToInt64(item["file_size"], CultureInfo.InvariantCulture) : 0;

                    if (dimX >= 3840 && dimY >= 2160)
                    {
                        relaxed.Add(item);
                        if (!recentSet.Contains(id) && fSize <= 16L * 1024L * 1024L)
                        {
                            preferred.Add(item);
                        }
                    }
                }

                List<Dictionary<string, object>> pool = preferred.Count > 0 ? preferred : relaxed;
                if (pool.Count == 0)
                {
                    for (int i = 0; i < rawList.Count; i++)
                    {
                        Dictionary<string, object> item = rawList[i] as Dictionary<string, object>;
                        if (item != null && item.ContainsKey("path") && item["path"] != null) pool.Add(item);
                    }
                }

                if (pool.Count == 0)
                {
                    result.ErrorMessage = "Uygun çözünürlükte duvar kağıdı bulunamadı.";
                    return result;
                }

                int topRange = Math.Min(10, pool.Count);
                Dictionary<string, object> chosen = pool[Rand.Next(topRange)];

                string chosenId = Convert.ToString(chosen["id"]);
                string chosenUrl = Convert.ToString(chosen["path"]);
                string chosenRes = chosen.ContainsKey("resolution") && chosen["resolution"] != null ? Convert.ToString(chosen["resolution"]) : "4K";
                string fileType = chosen.ContainsKey("file_type") && chosen["file_type"] != null ? Convert.ToString(chosen["file_type"]) : "";
                string ext = ".jpg";
                if (chosenUrl.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || fileType.IndexOf("png", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    ext = ".png";
                }

                string dir = WallpapersDirectory;
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                byte[] imgBytes = await Http.GetByteArrayAsync(chosenUrl);
                if (imgBytes == null || imgBytes.Length < 4096)
                {
                    result.ErrorMessage = "Görsel indirilemedi.";
                    return result;
                }

                tempPath = Path.Combine(dir, "tmp_" + Guid.NewGuid().ToString("N") + ext);
                File.WriteAllBytes(tempPath, imgBytes);

                using (System.Drawing.Image decoded = System.Drawing.Image.FromFile(tempPath))
                {
                    if (decoded.Width < 1920 || decoded.Height < 1080)
                    {
                        result.ErrorMessage = "İndirilen görsel beklenen boyutta değil.";
                        return result;
                    }
                    if (string.IsNullOrEmpty(chosenRes) || chosenRes == "4K")
                    {
                        chosenRes = decoded.Width + "x" + decoded.Height;
                    }
                }

                string safeCat = string.IsNullOrWhiteSpace(category) ? "Weather" : category;
                string fileName = string.Format(
                    CultureInfo.InvariantCulture,
                    "weather_{0:yyyyMMdd_HH}_{1}_{2}{3}",
                    DateTime.Now,
                    safeCat,
                    chosenId,
                    ext);
                string finalPath = Path.Combine(dir, fileName);
                if (File.Exists(finalPath))
                {
                    File.Delete(finalPath);
                }
                File.Move(tempPath, finalPath);
                tempPath = null;

                PruneOldWallpapers(dir, 5);

                result.Success = true;
                result.FilePath = finalPath;
                result.WallpaperId = chosenId;
                result.Resolution = chosenRes;
                return result;
            }
            catch (Exception ex)
            {
                result.ErrorMessage = ex.Message;
                return result;
            }
            finally
            {
                if (!string.IsNullOrEmpty(tempPath))
                {
                    MicrosoftToDoService.TryDeleteFile(tempPath);
                }
            }
        }

        private static async Task<ArrayList> SearchWallhavenAsync(string query)
        {
            string url = string.Format(
                CultureInfo.InvariantCulture,
                "https://wallhaven.cc/api/v1/search?q={0}&categories=100&purity=100&atleast=3840x2160&ratios=16x9&sorting=favorites&order=desc",
                query);
            string json = await Http.GetStringAsync(url);
            JavaScriptSerializer ser = new JavaScriptSerializer();
            Dictionary<string, object> root = ser.Deserialize<Dictionary<string, object>>(json);
            if (root != null && root.ContainsKey("data"))
            {
                return root["data"] as ArrayList;
            }
            return null;
        }

        private static void PruneOldWallpapers(string dir, int keepCount)
        {
            try
            {
                DirectoryInfo di = new DirectoryInfo(dir);
                if (!di.Exists) return;
                FileInfo[] files = di.GetFiles("weather_*.*");
                if (files.Length <= keepCount) return;

                Array.Sort(files, delegate(FileInfo a, FileInfo b)
                {
                    return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);
                });

                for (int i = keepCount; i < files.Length; i++)
                {
                    MicrosoftToDoService.TryDeleteFile(files[i].FullName);
                }
            }
            catch
            {
            }
        }
    }
}
