using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AuraWidgets
{
    public static class Program
    {
        private const string WakeEventName = "Local\\AuraWidgets_WakeSignal_v1";
        private static Mutex _singleInstanceMutex;
        private static EventWaitHandle _wakeEvent;
        private static volatile bool _wakeStop;
        private static AppSettings _settings;
        private static DynamicIslandWindow _island;
        private static NotifyIcon _trayIcon;
        private static bool _userHidden;

        [STAThread]
        public static void Main(string[] args)
        {
            bool previewCollapsed = false;
            bool previewExpanded = false;
            bool previewSpotify = false;
            bool testStability = false;
            bool testWallpaperFetch = false;
            bool testTools = false;
            bool testAssistant = false;
            int previewTab = 0;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--preview-collapsed") previewCollapsed = true;
                    else if (args[i] == "--preview-expanded") previewExpanded = true;
                    else if (args[i] == "--preview-spotify") previewSpotify = true;
                    else if (args[i] == "--test-stability") testStability = true;
                    else if (args[i] == "--test-wallpaper-fetch") testWallpaperFetch = true;
                    else if (args[i] == "--test-tools") testTools = true;
                    else if (args[i] == "--test-assistant") testAssistant = true;
                    else if (args[i] == "--preview-tab-1") { previewExpanded = true; previewTab = 1; }
                    else if (args[i] == "--preview-tab-2") { previewExpanded = true; previewTab = 2; }
                    else if (args[i] == "--preview-tab-3") { previewExpanded = true; previewTab = 3; }
                }
            }

            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;

            if (testWallpaperFetch)
            {
                RunWallpaperFetchTest();
                return;
            }
            if (testTools)
            {
                RunToolsIntegrationTest();
                return;
            }
            if (testAssistant)
            {
                RunAssistantIntegrationTest();
                return;
            }

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, "Local\\AuraWidgets_SingleInstance_v1", out createdNew);
            if (!createdNew)
            {
                try
                {
                    using (EventWaitHandle existingWake = EventWaitHandle.OpenExisting(WakeEventName))
                    {
                        existingWake.Set();
                    }
                }
                catch
                {
                }
                return;
            }

            System.Windows.Application app = new System.Windows.Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
            {
                NativeDesktop.AppendErrorLog("DispatcherUnhandledException", e.Exception);
                e.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                NativeDesktop.AppendErrorLog("AppDomainUnhandledException", e.ExceptionObject as Exception);
            };
            TaskScheduler.UnobservedTaskException += delegate(object s, UnobservedTaskExceptionEventArgs e)
            {
                NativeDesktop.AppendErrorLog("UnobservedTaskException", e.Exception);
                e.SetObserved();
            };

            _settings = SettingsStore.Load();

            _island = new DynamicIslandWindow(_settings, SaveSettings);
            bool isPreview = (previewCollapsed || previewExpanded || previewSpotify || testStability);
            _island.IsPreviewRun = isPreview;
            _island.Show();

            if (!isPreview)
            {
                try
                {
                    _wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);
                    Thread wakeThread = new Thread(delegate()
                    {
                        while (!_wakeStop)
                        {
                            try
                            {
                                if (_wakeEvent == null || !_wakeEvent.WaitOne()) break;
                                if (_wakeStop) break;
                                if (app.Dispatcher != null)
                                {
                                    app.Dispatcher.BeginInvoke(new Action(delegate()
                                    {
                                        _userHidden = false;
                                        if (_island != null) _island.WakeAndShow();
                                    }));
                                }
                            }
                            catch
                            {
                                break;
                            }
                        }
                    });
                    wakeThread.IsBackground = true;
                    wakeThread.Start();
                }
                catch
                {
                }
            }

            if (testStability)
            {
                app.Dispatcher.BeginInvoke(new Action(async delegate()
                {
                    await _island.RunSpotifyThemeStressTestAsync();
                }), DispatcherPriority.Loaded);
            }
            else if (previewSpotify)
            {
                _island.ForcePreviewSpotify();
            }
            else if (previewExpanded)
            {
                _island.ForceExpandForPreview(previewTab);
            }
            else if (previewCollapsed)
            {
                _island.ForceCollapsedForPreview();
            }

            CreateTrayIcon(app);
            if (!previewCollapsed && !previewExpanded && !previewSpotify && !testStability)
            {
                _trayIcon.ShowBalloonTip(3500, "AuraWidgets Dynamic Island", "Ada masaüstünüzün üst ortasında aktif. Üzerine gelerek genişletebilirsiniz.", ToolTipIcon.Info);
            }

            NativeDesktop.WriteStartupLog(string.Format(
                "Started: {0:yyyy-MM-dd HH:mm:ss}\r\nMode: DynamicIslandV5\r\nDesktop: {1}\r\nCity: {2}\r\nTheme: {3}\r\nDesktopOnly: {4}\r\nSpotifyDynamicTheme: {5}\r\nDailyWeatherWallpaper: {6}\r\nWallpaperMode: {7}\r\n",
                DateTime.Now,
                NativeDesktop.GetCurrentDesktopName(),
                _settings.CityName,
                _settings.Theme,
                !_settings.IslandTopmost,
                _settings.SpotifyDynamicTheme,
                _settings.DailyWeatherWallpaper,
                _settings.WallpaperScheduleMode));

            SystemEvents.DisplaySettingsChanged += delegate(object s, EventArgs e)
            {
                if (app.Dispatcher != null)
                {
                    app.Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        _island.RecenterOnScreen();
                        _island.SyncZOrder();
                    }));
                }
            };

            app.Exit += delegate(object s, ExitEventArgs e)
            {
                _wakeStop = true;
                if (_wakeEvent != null)
                {
                    try { _wakeEvent.Set(); } catch { }
                    try { _wakeEvent.Dispose(); } catch { }
                    _wakeEvent = null;
                }
                SaveSettings();
                if (_trayIcon != null)
                {
                    _trayIcon.Visible = false;
                    _trayIcon.Dispose();
                    _trayIcon = null;
                }
                if (_singleInstanceMutex != null)
                {
                    try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                    _singleInstanceMutex.Dispose();
                    _singleInstanceMutex = null;
                }
            };

            app.Run();
        }

        private static void RunWallpaperFetchTest()
        {
            string outPath = Path.Combine(SettingsStore.SettingsDirectory, "wallpaper_test.txt");
            try
            {
                if (!Directory.Exists(SettingsStore.SettingsDirectory))
                {
                    Directory.CreateDirectory(SettingsStore.SettingsDirectory);
                }

                WeatherSnapshot snap = WeatherService.FetchWeatherAsync(41.25083, 32.69417, "Safranbolu").GetAwaiter().GetResult();
                string mood = WallpaperService.ResolveMood(snap);
                WallpaperFetchResult wp = WallpaperService.Fetch4KWallpaperAsync(mood, new List<string>()).GetAwaiter().GetResult();
                double sizeMb = 0;
                if (wp != null && !string.IsNullOrEmpty(wp.FilePath) && File.Exists(wp.FilePath))
                {
                    sizeMb = new FileInfo(wp.FilePath).Length / (1024.0 * 1024.0);
                }

                string report = string.Format(
                    CultureInfo.InvariantCulture,
                    "Success: {0}\r\nCategory: {1}\r\nResolution: {2}\r\nFileSizeMB: {3:F2}\r\nFilePath: {4}\r\nErrorMessage: {5}\r\n",
                    wp != null && wp.Success,
                    wp != null ? wp.Category : mood,
                    wp != null ? (wp.Resolution ?? "") : "",
                    sizeMb,
                    wp != null ? (wp.FilePath ?? "") : "",
                    wp != null ? (wp.ErrorMessage ?? "") : "null result");
                File.WriteAllText(outPath, report, new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                try
                {
                    File.WriteAllText(outPath, "Success: False\r\nErrorMessage: " + ex.ToString(), new UTF8Encoding(false));
                }
                catch
                {
                }
            }
        }

        private static void RunToolsIntegrationTest()
        {
            string outPath = Path.Combine(SettingsStore.SettingsDirectory, "tools_test.txt");
            try
            {
                if (!Directory.Exists(SettingsStore.SettingsDirectory))
                {
                    Directory.CreateDirectory(SettingsStore.SettingsDirectory);
                }

                // 1. Offline Screen OCR test
                string ocrText = "";
                using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(520, 120))
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
                using (System.Drawing.Font font = new System.Drawing.Font("Segoe UI", 26f, System.Drawing.FontStyle.Bold))
                {
                    g.Clear(System.Drawing.Color.White);
                    g.DrawString("Safranbolu Hava 12", font, System.Drawing.Brushes.Black, 20, 32);
                    ocrText = OcrService.RecognizeBitmapAsync(bmp).GetAwaiter().GetResult();
                }
                bool ocrOk = ocrText.IndexOf("Safranbolu", StringComparison.OrdinalIgnoreCase) >= 0 && ocrText.Contains("12");

                // 2. QR Code encoder test
                bool[,] mat = QrCodeEncoder.Encode("http://192.168.1.42:51234/abcd1234/");
                int qrSize = mat != null ? mat.GetLength(0) : 0;
                bool qrOk = qrSize >= 29;

                // 3. Non-admin QR Bridge HTTP loopback test (GET + POST)
                string receivedFromPhone = "";
                bool getOk = false;
                bool postOk = false;
                using (QrBridgeServer srv = new QrBridgeServer())
                {
                    srv.SetTextPayload("Merhaba Telefon Test");
                    srv.OnTextReceivedFromPhone = delegate(string t) { receivedFromPhone = t; };
                    using (System.Net.Http.HttpClient hc = new System.Net.Http.HttpClient())
                    {
                        string localUrl = "http://127.0.0.1:" + srv.Port + "/" + srv.Token + "/";
                        string html = hc.GetStringAsync(localUrl).GetAwaiter().GetResult();
                        getOk = html.Contains("Merhaba Telefon Test");

                        System.Net.Http.StringContent form = new System.Net.Http.StringContent("text=Merhaba+PC+Panosu", Encoding.UTF8, "application/x-www-form-urlencoded");
                        System.Net.Http.HttpResponseMessage resp = hc.PostAsync(localUrl + "send", form).GetAwaiter().GetResult();
                        postOk = resp.IsSuccessStatusCode && string.Equals(receivedFromPhone, "Merhaba PC Panosu", StringComparison.Ordinal);
                    }
                }

                string report = string.Format(
                    CultureInfo.InvariantCulture,
                    "AllPassed: {0}\r\nOcrOK: {1} (Text='{2}')\r\nQrOK: {3} (Matrix={4}x{4})\r\nBridgeGetOK: {5}\r\nBridgePostOK: {6} (Received='{7}')\r\n",
                    ocrOk && qrOk && getOk && postOk,
                    ocrOk, ocrText,
                    qrOk, qrSize,
                    getOk,
                    postOk, receivedFromPhone);
                File.WriteAllText(outPath, report, new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(outPath, "AllPassed: False\r\nError: " + ex.ToString(), new UTF8Encoding(false)); } catch { }
            }
        }

        private static void RunAssistantIntegrationTest()
        {
            string outPath = Path.Combine(SettingsStore.SettingsDirectory, "assistant_test.txt");
            try
            {
                if (!Directory.Exists(SettingsStore.SettingsDirectory))
                {
                    Directory.CreateDirectory(SettingsStore.SettingsDirectory);
                }

                // 1. WinRT Turkish TTS synthesis test
                byte[] wav = TurkishTtsService.SynthesizeToWavBytesAsync("Merhaba, ekran taramaya hazırım.").GetAwaiter().GetResult();
                bool ttsOk = wav != null && wav.Length > 1000 && wav[0] == (byte)'R' && wav[1] == (byte)'I' && wav[2] == (byte)'F' && wav[3] == (byte)'F';

                // 2. Wake-word command parser test
                string wakeCmd;
                bool wakeOk = WakeWordListener.TryExtractWakeCommand("Hey Google ekranda ne var?", out wakeCmd)
                              && string.Equals(wakeCmd, "ekranda ne var", StringComparison.OrdinalIgnoreCase);

                // 3. Consent prompt detection & in-memory screen payload pipeline test
                bool screenCueOk = AssistantAiClient.NeedsScreenPermissionPrompt("ekranıma bak bu hatayı çöz");
                ScreenCapturePayload cap = null;
                string captureMode = "RealDesktop";
                try
                {
                    cap = AssistantAiClient.CaptureScreenAsync(1280).GetAwaiter().GetResult();
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    captureMode = "SandboxBitmapFallback";
                    using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(1600, 900))
                    using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
                    using (System.Drawing.Font font = new System.Drawing.Font("Segoe UI", 30f, System.Drawing.FontStyle.Bold))
                    {
                        g.Clear(System.Drawing.Color.White);
                        g.DrawString("Aura Asistan Ekran Testi", font, System.Drawing.Brushes.Black, 80, 120);
                        cap = AssistantAiClient.CaptureBitmapToPayloadAsync(bmp, 1280).GetAwaiter().GetResult();
                    }
                }
                bool captureOk = cap != null && cap.JpegBytes != null && cap.JpegBytes.Length > 1024
                                 && cap.JpegBytes[0] == 0xFF && cap.JpegBytes[1] == 0xD8
                                 && cap.OcrText != null && cap.OcrText.Length > 0;

                // 4. Local & AI action tag execution tests
                string noted = "";
                AssistantCommandContext ctx = new AssistantCommandContext
                {
                    AppendQuickNote = delegate(string t) { noted = t; },
                    GetWeatherSummary = delegate() { return "Safranbolu 12°C, Açık"; }
                };
                string localRes = AssistantCommandExecutor.TryExecuteLocalCommandAsync("hava durumu nasıl", ctx).GetAwaiter().GetResult();
                string tagRes = AssistantCommandExecutor.ExecuteAiActionTagAsync("NOTE|Test notu", ctx).GetAwaiter().GetResult();
                bool cmdOk = localRes != null && localRes.Contains("Safranbolu") && string.Equals(noted, "Test notu", StringComparison.Ordinal) && !string.IsNullOrEmpty(tagRes);

                // 5. Python STT availability check
                bool sttPyOk = SpeechToTextService.IsPythonAvailable();

                bool allOk = ttsOk && wakeOk && screenCueOk && captureOk && cmdOk && sttPyOk;
                string report = string.Format(
                    CultureInfo.InvariantCulture,
                    "AllPassed: {0}\r\nTtsOK: {1} (Bytes={2})\r\nWakeOK: {3} (Cmd='{4}')\r\nScreenCueOK: {5}\r\nCaptureOK: {6} (Mode={7}, JpegBytes={8}, Size={9}x{10}, OcrLen={11})\r\nCmdOK: {12}\r\nPythonSttOK: {13}\r\n",
                    allOk,
                    ttsOk, wav != null ? wav.Length : 0,
                    wakeOk, wakeCmd,
                    screenCueOk,
                    captureOk, captureMode, cap != null && cap.JpegBytes != null ? cap.JpegBytes.Length : 0, cap != null ? cap.Width : 0, cap != null ? cap.Height : 0, cap != null && cap.OcrText != null ? cap.OcrText.Length : 0,
                    cmdOk,
                    sttPyOk);
                File.WriteAllText(outPath, report, new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                try { File.WriteAllText(outPath, "AllPassed: False\r\nError: " + ex.ToString(), new UTF8Encoding(false)); } catch { }
            }
        }

        private static void SaveSettings()
        {
            SettingsStore.Save(_settings);
        }

        private static void CreateTrayIcon(System.Windows.Application app)
        {
            _trayIcon = new NotifyIcon();
            _trayIcon.Icon = TrayIconFactory.CreateIcon();
            _trayIcon.Text = "AuraWidgets — Dynamic Island";
            _trayIcon.Visible = true;

            ContextMenuStrip menu = new ContextMenuStrip();

            ToolStripMenuItem headerItem = new ToolStripMenuItem("AuraWidgets — Dynamic Island");
            headerItem.Enabled = false;
            menu.Items.Add(headerItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem showHideItem = new ToolStripMenuItem("Adayı Göster");
            showHideItem.Click += delegate(object s, EventArgs e)
            {
                _userHidden = !_userHidden;
                _island.SetUserHidden(_userHidden);
            };
            menu.Items.Add(showHideItem);

            ToolStripMenuItem pinItem = new ToolStripMenuItem("Genişlet / Sabitle");
            pinItem.Click += delegate(object s, EventArgs e)
            {
                if (_userHidden)
                {
                    _userHidden = false;
                    _island.SetUserHidden(false);
                }
                _island.SetPinned(!_settings.IslandPinned);
            };
            menu.Items.Add(pinItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem themeMenu = new ToolStripMenuItem("Tema");
            string[] themeKeys = ThemeManager.GetThemeKeys();
            List<ToolStripMenuItem> themeItems = new List<ToolStripMenuItem>();
            for (int i = 0; i < themeKeys.Length; i++)
            {
                string key = themeKeys[i];
                ThemePalette pal = ThemeManager.GetPalette(key);
                ToolStripMenuItem item = new ToolStripMenuItem(pal.DisplayName);
                item.Tag = key;
                item.Click += delegate(object s, EventArgs e)
                {
                    _island.SetBaseTheme(key);
                    SaveSettings();
                };
                themeItems.Add(item);
                themeMenu.DropDownItems.Add(item);
            }
            menu.Items.Add(themeMenu);

            ToolStripMenuItem spotifyDynItem = new ToolStripMenuItem("Spotify Çalarken Dinamik Tema");
            spotifyDynItem.Click += delegate(object s, EventArgs e)
            {
                _island.SetSpotifyDynamicTheme(!_settings.SpotifyDynamicTheme);
                SaveSettings();
            };
            menu.Items.Add(spotifyDynItem);

            ToolStripMenuItem opacityMenu = new ToolStripMenuItem("Saydamlık");
            double[] opacityVals = new double[] { 1.0, 0.96, 0.88, 0.78 };
            string[] opacityLabels = new string[] { "%100 (Opak)", "%96 (Önerilen)", "%88 (Yarı Saydam)", "%78 (Hafif Cam)" };
            List<ToolStripMenuItem> opacityItems = new List<ToolStripMenuItem>();
            for (int i = 0; i < opacityVals.Length; i++)
            {
                double val = opacityVals[i];
                ToolStripMenuItem item = new ToolStripMenuItem(opacityLabels[i]);
                item.Tag = val;
                item.Click += delegate(object s, EventArgs e)
                {
                    _island.SetIslandOpacity(val);
                    SaveSettings();
                };
                opacityItems.Add(item);
                opacityMenu.DropDownItems.Add(item);
            }
            menu.Items.Add(opacityMenu);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem desktopOnlyItem = new ToolStripMenuItem("Sadece Masaüstünde Göster");
            desktopOnlyItem.Click += delegate(object s, EventArgs e)
            {
                _island.SetTopmostMode(false);
                SaveSettings();
            };
            menu.Items.Add(desktopOnlyItem);

            ToolStripMenuItem topmostItem = new ToolStripMenuItem("Her Zaman Üstte");
            topmostItem.Click += delegate(object s, EventArgs e)
            {
                _island.SetTopmostMode(true);
                SaveSettings();
            };
            menu.Items.Add(topmostItem);

            ToolStripMenuItem fsHideItem = new ToolStripMenuItem("Tam Ekranda Otomatik Gizle");
            fsHideItem.Click += delegate(object s, EventArgs e)
            {
                _island.SetAutoHideFullscreen(!_settings.AutoHideFullscreen);
                SaveSettings();
            };
            menu.Items.Add(fsHideItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem refreshWeatherItem = new ToolStripMenuItem("Hava Durumunu Yenile");
            refreshWeatherItem.Click += delegate(object s, EventArgs e)
            {
                app.Dispatcher.BeginInvoke(new Action(async delegate()
                {
                    await _island.RefreshWeatherAsync(false);
                }));
            };
            menu.Items.Add(refreshWeatherItem);

            ToolStripMenuItem wpMenu = new ToolStripMenuItem("4K Hava Duvar Kağıdı");

            ToolStripMenuItem wpAutoItem = new ToolStripMenuItem("Otomatik Değiştir");
            wpAutoItem.Click += delegate(object s, EventArgs e)
            {
                _island.SetDailyWeatherWallpaper(!_settings.DailyWeatherWallpaper);
                SaveSettings();
            };
            wpMenu.DropDownItems.Add(wpAutoItem);
            wpMenu.DropDownItems.Add(new ToolStripSeparator());

            ToolStripMenuItem wpHourlyItem = new ToolStripMenuItem("Saatlik (Hava + Gün Vakti)");
            wpHourlyItem.Click += delegate(object s, EventArgs e)
            {
                _island.SetWallpaperScheduleMode("Hourly");
                SaveSettings();
            };
            wpMenu.DropDownItems.Add(wpHourlyItem);

            ToolStripMenuItem wpWeatherChangeItem = new ToolStripMenuItem("Hava Değiştikçe");
            wpWeatherChangeItem.Click += delegate(object s, EventArgs e)
            {
                _island.SetWallpaperScheduleMode("WeatherChange");
                SaveSettings();
            };
            wpMenu.DropDownItems.Add(wpWeatherChangeItem);

            ToolStripMenuItem wpDailyItem = new ToolStripMenuItem("Günlük (Günde 1 Kez)");
            wpDailyItem.Click += delegate(object s, EventArgs e)
            {
                _island.SetWallpaperScheduleMode("Daily");
                SaveSettings();
            };
            wpMenu.DropDownItems.Add(wpDailyItem);
            wpMenu.DropDownItems.Add(new ToolStripSeparator());

            ToolStripMenuItem applyWpNowItem = new ToolStripMenuItem("Şimdi Yeni 4K Duvar Kağıdı Uygula");
            applyWpNowItem.Click += delegate(object s, EventArgs e)
            {
                app.Dispatcher.BeginInvoke(new Action(async delegate()
                {
                    await _island.ApplyWeatherWallpaperAsync(null, true);
                }));
            };
            wpMenu.DropDownItems.Add(applyWpNowItem);

            ToolStripMenuItem restoreWpItem = new ToolStripMenuItem("Eski Duvar Kağıdına Dön");
            restoreWpItem.Click += delegate(object s, EventArgs e)
            {
                _island.RestoreOriginalWallpaper();
            };
            wpMenu.DropDownItems.Add(restoreWpItem);

            menu.Items.Add(wpMenu);

            ToolStripMenuItem assistantItem = new ToolStripMenuItem("Aura Asistan (Sesli & Ekran — Alt+Shift+A)");
            assistantItem.Click += delegate(object s, EventArgs e) { _island.OpenAssistant(false, null); };
            menu.Items.Add(assistantItem);

            ToolStripMenuItem wakeWordItem = new ToolStripMenuItem("\"Hey Google / Hey Aura\" Dinleme");
            wakeWordItem.Click += delegate(object s, EventArgs e)
            {
                _island.SetWakeWordEnabled(!_settings.AssistantWakeWordEnabled);
                SaveSettings();
            };
            menu.Items.Add(wakeWordItem);

            ToolStripMenuItem ocrItem = new ToolStripMenuItem("Ekran Metni Kopyala (OCR — Alt+Shift+S)");
            ocrItem.Click += delegate(object s, EventArgs e) { _island.StartScreenOcrCapture(); };
            menu.Items.Add(ocrItem);

            ToolStripMenuItem qrBridgeItem = new ToolStripMenuItem("PC ↔ Telefon QR Köprüsü");
            qrBridgeItem.Click += delegate(object s, EventArgs e) { _island.OpenQrBridge(null); };
            menu.Items.Add(qrBridgeItem);

            ToolStripMenuItem openTodoItem = new ToolStripMenuItem("Microsoft To Do'yu Aç");
            openTodoItem.Click += delegate(object s, EventArgs e) { DynamicIslandWindow.LaunchMicrosoftToDo(); };
            menu.Items.Add(openTodoItem);

            ToolStripMenuItem refreshTodoItem = new ToolStripMenuItem("Microsoft To Do Yenile");
            refreshTodoItem.Click += delegate(object s, EventArgs e)
            {
                app.Dispatcher.BeginInvoke(new Action(async delegate()
                {
                    await _island.SyncMicrosoftToDoAsync(true);
                }));
            };
            menu.Items.Add(refreshTodoItem);

            ToolStripMenuItem optNowItem = new ToolStripMenuItem("Hızlı Sistem Optimizasyonu");
            optNowItem.Click += delegate(object s, EventArgs e)
            {
                app.Dispatcher.BeginInvoke(new Action(async delegate()
                {
                    if (_userHidden)
                    {
                        _userHidden = false;
                        _island.SetUserHidden(false);
                    }
                    _island.ExpandToTab(2);
                    await _island.TriggerOptimizeAllAsync();
                }));
            };
            menu.Items.Add(optNowItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem autoStartItem = new ToolStripMenuItem("Windows ile Başlat");
            autoStartItem.Click += delegate(object s, EventArgs e)
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                bool current = AutoStartManager.IsEnabled();
                AutoStartManager.SetEnabled(!current, exePath);
            };
            menu.Items.Add(autoStartItem);

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Çıkış");
            exitItem.Click += delegate(object s, EventArgs e)
            {
                if (_island != null) _island.AllowExit = true;
                app.Shutdown();
            };
            menu.Items.Add(exitItem);

            menu.Opening += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                showHideItem.Checked = !_userHidden;
                pinItem.Checked = _settings.IslandPinned;
                spotifyDynItem.Checked = _settings.SpotifyDynamicTheme;
                wpAutoItem.Checked = _settings.DailyWeatherWallpaper;
                string wpMode = string.IsNullOrWhiteSpace(_settings.WallpaperScheduleMode) ? "Hourly" : _settings.WallpaperScheduleMode;
                wpHourlyItem.Checked = _settings.DailyWeatherWallpaper && string.Equals(wpMode, "Hourly", StringComparison.Ordinal);
                wpWeatherChangeItem.Checked = _settings.DailyWeatherWallpaper && string.Equals(wpMode, "WeatherChange", StringComparison.Ordinal);
                wpDailyItem.Checked = _settings.DailyWeatherWallpaper && string.Equals(wpMode, "Daily", StringComparison.Ordinal);
                restoreWpItem.Enabled = !string.IsNullOrWhiteSpace(_settings.OriginalWallpaperPath) && File.Exists(_settings.OriginalWallpaperPath);
                desktopOnlyItem.Checked = !_settings.IslandTopmost;
                topmostItem.Checked = _settings.IslandTopmost;
                fsHideItem.Checked = _settings.AutoHideFullscreen;
                wakeWordItem.Checked = _settings.AssistantWakeWordEnabled;
                autoStartItem.Checked = AutoStartManager.IsEnabled();

                for (int i = 0; i < themeItems.Count; i++)
                {
                    string k = themeItems[i].Tag as string;
                    themeItems[i].Checked = string.Equals(k, _settings.Theme, StringComparison.OrdinalIgnoreCase);
                }

                for (int i = 0; i < opacityItems.Count; i++)
                {
                    double v = (double)opacityItems[i].Tag;
                    opacityItems[i].Checked = Math.Abs(v - _settings.Opacity) < 0.02;
                }
            };

            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += delegate(object s, EventArgs e)
            {
                if (_userHidden)
                {
                    _userHidden = false;
                    _island.SetUserHidden(false);
                }
                _island.SetPinned(!_settings.IslandPinned);
            };
        }
    }
}
