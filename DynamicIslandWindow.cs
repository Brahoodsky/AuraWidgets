using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace AuraWidgets
{
    public class DynamicIslandWindow : Window
    {
        private const double HostWidth = 660.0;
        private const double HostHeight = 360.0;
        private const double CollapsedIdleWidth = 388.0;
        private const double CollapsedMediaWidth = 416.0;
        private const double CollapsedHeight = 40.0;
        private const double ExpandedWidth = 612.0;
        private const double ExpandedHeight = 308.0;

        private const string StoreSpotifyAumid = @"shell:AppsFolder\SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify";

        private readonly AppSettings _settings;
        private readonly Action _saveSettings;
        private readonly SystemMonitorService _monitor;

        private ThemePalette _basePalette;
        private ThemePalette _palette;
        private string _appliedThemeSignature = "";
        private bool _spotifyDynamicActive;
        private bool _spotifyThemeManualBypass;
        private Color _cachedSpotifyAccent = Color.FromRgb(29, 185, 84);
        private byte[] _cachedAccentThumbBytes;

        private bool _isExpanded;
        private bool _isInitializedNative;
        private bool _hiddenForFullscreen;
        private bool _isOccludedByApp;
        private bool _userHidden;
        private bool _previewSpotifyMode;
        private bool _isCapturingStats;
        private bool _isSyncingTodo;
        private int _activeTab;
        private int _todoFilterMode; // 0 = Günüm, 1 = Tümü, 2 = Yerel
        private DateTime _lastZOrderSyncUtc = DateTime.MinValue;
        private const int OcrHotkeyId = 9001;
        private const int AssistantHotkeyId = 9002;
        private QrBridgeWindow _qrWindow;
        private AssistantWindow _assistantWindow;
        private WakeWordListener _wakeListener;
        private bool _isCapturingOcr;
        private HwndSource _hwndSource;

        public bool AllowExit { get; set; }
        public bool IsPreviewRun { get; set; }

        private NativeDesktop.DesktopForegroundWatcher _desktopWatcher;
        private readonly DispatcherTimer _desktopRaiseTimer;

        private readonly Border _islandHaloBorder;
        private readonly Border _islandBorder;
        private readonly Grid _collapsedLayer;
        private readonly Grid _expandedLayer;
        private readonly TranslateTransform _expandedTransform;

        // Collapsed Pill Controls (NO Clock/Date)
        private readonly Grid _collapsedIdlePanel;
        private readonly ContentControl _pillWeatherIcon;
        private readonly TextBlock _pillTempText;
        private readonly TextBlock _pillCityText;
        private readonly ContentControl _pillRainIconHost;
        private readonly TextBlock _pillRainText;
        private readonly TextBlock _pillDot;
        private readonly Ellipse _pillStatusDot;
        private readonly TextBlock _pillStatsText;

        private readonly Grid _collapsedMediaPanel;
        private readonly Border _pillArtBorder;
        private readonly TextBlock _pillArtFallback;
        private readonly Rectangle[] _eqBars = new Rectangle[3];
        private readonly TextBlock _pillMediaTitle;
        private readonly TextBlock _pillMediaDot;
        private readonly ContentControl _pillMediaWeatherIcon;
        private readonly TextBlock _pillMediaTemp;

        private readonly Grid _collapsedVolumeOverlay;
        private readonly TextBlock _pillVolToastIcon;
        private readonly TextBlock _pillVolToastText;
        private readonly Border _pillVolToastTrack;
        private readonly Border _pillVolToastFill;

        // Expanded Header Controls
        private readonly Border _navPillTrack;
        private readonly Button[] _tabButtons = new Button[4];
        private readonly TextBlock[] _tabLabels = new TextBlock[4];
        private readonly Button _themeBtn;
        private readonly TextBlock _themeIcon;
        private readonly Button _pinBtn;
        private readonly TextBlock _pinIcon;
        private readonly Button _collapseBtn;
        private readonly TextBlock _collapseIcon;

        private readonly Grid _tabViewport;
        private readonly UIElement[] _tabViews = new UIElement[4];
        private readonly TranslateTransform[] _tabTransforms = new TranslateTransform[4];

        // Tab 0: Overview (Bento) — Col 0: Spotify / Media + Timeline + 5 Controls + Volume
        private readonly Border _ovMediaCard;
        private readonly TextBlock _ovMediaHdrIcon;
        private readonly TextBlock _ovMediaHdr;
        private readonly Button _ovSourceBtn;
        private readonly Border _ovSourceBadge;
        private readonly TextBlock _ovSourceLabel;
        private readonly Border _ovArtBorder;
        private readonly TextBlock _ovArtIcon;
        private readonly TextBlock _ovTrackTitle;
        private readonly TextBlock _ovTrackArtist;
        private readonly Grid _ovTimelineHitArea;
        private readonly Border _ovTimelineTrack;
        private readonly Border _ovTimelineFill;
        private readonly TextBlock _ovPosText;
        private readonly TextBlock _ovDurText;
        private readonly Button _ovShuffleBtn;
        private readonly TextBlock _ovShuffleIcon;
        private readonly Button _ovPrevBtn;
        private readonly Button _ovPlayBtn;
        private readonly TextBlock _ovPlayIcon;
        private readonly Button _ovNextBtn;
        private readonly Button _ovRepeatBtn;
        private readonly TextBlock _ovRepeatIcon;
        private readonly Border _ovVolDivider;
        private readonly Button _ovMuteBtn;
        private readonly TextBlock _ovMuteIcon;
        private readonly Slider _ovVolumeSlider;
        private readonly TextBlock _ovVolPctText;

        // Tab 0 — Col 1: Safranbolu Weather (NO Clock/Date) + System Bars
        private readonly Border _ovWeatherCard;
        private readonly ContentControl _ovWeatherIcon;
        private readonly TextBlock _ovTempText;
        private readonly TextBlock _ovCondText;
        private readonly TextBlock _ovCityIcon;
        private readonly TextBlock _ovCityText;
        private readonly TextBlock _ovWeatherSubText;

        private readonly Border _ovSysCard;
        private readonly TextBlock _ovSysHdr;
        private readonly Button _ovSysDetailBtn;
        private readonly TextBlock _ovSysDetailLbl;
        private readonly Border[] _ovBarTracks = new Border[3];
        private readonly Border[] _ovBarFills = new Border[3];
        private readonly TextBlock[] _ovBarNames = new TextBlock[3];
        private readonly TextBlock[] _ovBarPcts = new TextBlock[3];
        private readonly Button _ovQuickOptBtn;
        private readonly TextBlock _ovQuickOptLbl;

        // Tab 0 — Col 2: Shortcuts + Microsoft To Do Preview
        private readonly Border _ovShortcutsCard;
        private readonly TextBlock _ovShortcutsHdr;
        private readonly Border[] _ovShortcutTiles = new Border[8];
        private readonly TextBlock[] _ovShortcutLbls = new TextBlock[8];

        private readonly Border _ovTodoCard;
        private readonly Ellipse _ovTodoSyncDot;
        private readonly TextBlock _ovTodoHdr;
        private readonly Button _ovTodoAllBtn;
        private readonly TextBlock _ovTodoAllLbl;
        private readonly StackPanel _ovTodoPreviewList;
        private readonly TextBlock _ovTodoFooter;

        // Tab 1: Full Weather View (Safranbolu, Hourly + Rain % + 3-Day, NO Clock/Date)
        private readonly Border _wLeftCard;
        private readonly ContentControl _wFullIconHost;
        private readonly TextBlock _wFullTempText;
        private readonly TextBlock _wFullCondText;
        private readonly Border _wRainBadge;
        private readonly ContentControl _wRainBadgeIcon;
        private readonly TextBlock _wRainBadgeText;
        private readonly Border _wMetricsPill;
        private readonly TextBlock _wFeelsLabel;
        private readonly TextBlock _wFeelsVal;
        private readonly TextBlock _wHumLabel;
        private readonly TextBlock _wHumVal;
        private readonly TextBlock _wWindLabel;
        private readonly TextBlock _wWindVal;
        private readonly Border _wCitySubPill;
        private readonly Grid _wCityNormalRow;
        private readonly Grid _wCitySearchRow;
        private readonly Button _wCityBtn;
        private readonly TextBlock _wCityPinIcon;
        private readonly TextBlock _wCityLabel;
        private readonly Button _wWallpaperBtn;
        private readonly TextBlock _wWallpaperIcon;
        private readonly Button _wRefreshBtn;
        private readonly TextBlock _wRefreshIcon;
        private readonly Border _wSearchBoxBorder;
        private readonly TextBox _cityInput;
        private readonly TextBlock _cityPlaceholder;
        private readonly Button _wSearchOkBtn;
        private readonly Button _wSearchCancelBtn;

        private readonly Border _wHourlyCard;
        private readonly TextBlock _wHourlyHdrText;
        private readonly Button _wHourlyLeftBtn;
        private readonly TextBlock _wHourlyLeftIcon;
        private readonly Button _wHourlyRightBtn;
        private readonly TextBlock _wHourlyRightIcon;
        private readonly ScrollViewer _wHourlyScroll;
        private readonly StackPanel _wHourlyPanel;

        private readonly Border _wDailyCard;
        private readonly TextBlock _wForecastHdrText;
        private readonly Border[] _wForecastCards = new Border[3];
        private readonly TextBlock[] _wForecastDays = new TextBlock[3];
        private readonly ContentControl[] _wForecastRainIcons = new ContentControl[3];
        private readonly TextBlock[] _wForecastRains = new TextBlock[3];
        private readonly ContentControl[] _wForecastIcons = new ContentControl[3];
        private readonly TextBlock[] _wForecastMaxTemps = new TextBlock[3];
        private readonly TextBlock[] _wForecastMinTemps = new TextBlock[3];

        // Tab 2: Full System View
        private readonly Border _sGaugesCard;
        private readonly CircularGaugeControl _cpuGauge;
        private readonly CircularGaugeControl _ramGauge;
        private readonly CircularGaugeControl _diskGauge;
        private readonly Border _sTelemetryPill;
        private readonly TextBlock _sNetText;
        private readonly TextBlock _sFreeRamText;
        private readonly TextBlock _sUptimeText;
        private readonly Border _sActionsCard;
        private readonly TextBlock _sActionsHdr;
        private readonly Button _sTaskMgrBtn;
        private readonly TextBlock _sTaskMgrIcon;
        private readonly TextBlock _sTaskMgrLbl;
        private readonly Button _sOptAllBtn;
        private readonly TextBlock _sOptAllIcon;
        private readonly TextBlock _sOptAllLbl;
        private readonly Button _sOptRamBtn;
        private readonly TextBlock _sOptRamLbl;
        private readonly Button _sOptTempBtn;
        private readonly TextBlock _sOptTempLbl;
        private readonly Border _sStatusBox;
        private readonly TextBlock _sStatusText;

        // Tab 3: Microsoft To Do + Quick Notes
        private readonly Border _tTodoPanel;
        private readonly Ellipse _tSyncDot;
        private readonly TextBlock _tTodoHdr;
        private readonly Button _tRefreshTodoBtn;
        private readonly TextBlock _tRefreshTodoIcon;
        private readonly Button _tOpenTodoAppBtn;
        private readonly TextBlock _tOpenTodoAppIcon;
        private readonly Border _tFilterTrack;
        private readonly Button[] _tFilterBtns = new Button[3];
        private readonly TextBlock[] _tFilterLbls = new TextBlock[3];
        private readonly Border _tAddBoxBorder;
        private readonly TextBox _newTodoBox;
        private readonly TextBlock _newTodoPlaceholder;
        private readonly Button _tAddTodoBtn;
        private readonly StackPanel _tTodoListPanel;
        private readonly Grid _tTodoFooterRow;
        private readonly TextBlock _tTodoFooter;
        private readonly Button _tClearDoneBtn;
        private readonly TextBlock _tClearDoneLbl;

        private readonly Border _tNotePanel;
        private readonly TextBlock _tNoteHdr;
        private readonly TextBlock _tNoteCountText;
        private readonly Border _tNoteEditorBorder;
        private readonly TextBox _noteBox;
        private readonly TextBlock _notePlaceholder;
        private readonly Button _tQrNoteBtn;
        private readonly TextBlock _tQrNoteLbl;
        private readonly Button _tCopyNoteBtn;
        private readonly TextBlock _tCopyNoteLbl;
        private readonly Button _tClearNoteBtn;
        private readonly TextBlock _tClearNoteLbl;

        // Timers & State
        private readonly DispatcherTimer _expandHoverTimer;
        private readonly DispatcherTimer _collapseTimer;
        private readonly DispatcherTimer _timelineTickTimer;
        private readonly DispatcherTimer _eqTimer;
        private readonly DispatcherTimer _statsTimer;
        private readonly DispatcherTimer _mediaTimer;
        private readonly DispatcherTimer _volumeTimer;
        private readonly DispatcherTimer _weatherTimer;
        private readonly DispatcherTimer _todoSyncTimer;
        private readonly DispatcherTimer _fullscreenTimer;
        private readonly DispatcherTimer _noteSaveDebounce;
        private readonly DispatcherTimer _statusResetTimer;
        private readonly DispatcherTimer _volumeToastTimer;
        private readonly DispatcherTimer _wallpaperMsgResetTimer;
        private readonly DispatcherTimer _wallpaperScheduleTimer;
        private readonly Random _rand = new Random();

        private WeatherSnapshot _latestWeather;
        private SystemStatsSnapshot _lastStats;
        private MediaTrackInfo _lastMedia;
        private MsTodoSyncResult _msTodoResult;
        private string _msTodoDbPath;
        private DateTime _lastMsTodoDbStamp = DateTime.MinValue;
        private byte[] _lastThumbBytes;
        private bool _isLoadingWeather;
        private bool _isApplyingWallpaper;
        private bool _isPollingMedia;
        private bool _isOptimizing;
        private bool _isUpdatingSlider;
        private bool _isDraggingSlider;
        private bool _suppressNoteEvent;
        private DateTime _lastUserVolumeChangeUtc = DateTime.MinValue;

        public DynamicIslandWindow(AppSettings settings, Action saveSettings)
        {
            _settings = settings;
            _saveSettings = saveSettings;
            _monitor = new SystemMonitorService();
            _basePalette = ThemeManager.GetPalette(_settings.Theme);
            _palette = _basePalette;
            _msTodoResult = new MsTodoSyncResult();

            Title = "AuraWidgets - Dynamic Island";
            Width = HostWidth;
            Height = HostHeight;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Background = Brushes.Transparent;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            FontFamily = new FontFamily("Segoe UI");

            RecenterOnScreen();

            Grid hostRoot = new Grid { Background = Brushes.Transparent };

            _islandHaloBorder = new Border
            {
                CornerRadius = new CornerRadius(21.5),
                Padding = new Thickness(1.5),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 7, 0, 0),
                Background = new SolidColorBrush(Color.FromArgb(26, 15, 23, 42))
            };

            _islandBorder = new Border
            {
                Width = CollapsedIdleWidth,
                Height = CollapsedHeight,
                CornerRadius = new CornerRadius(20),
                BorderThickness = new Thickness(1.2),
                ClipToBounds = true
            };

            Grid islandInner = new Grid { ClipToBounds = true };

            // 1. COLLAPSED PILL LAYER (NO CLOCK / DATE)
            _collapsedLayer = new Grid { Margin = new Thickness(15, 0, 15, 0) };

            _collapsedIdlePanel = new Grid
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _collapsedIdlePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _collapsedIdlePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _collapsedIdlePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel pillWeatherStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _pillWeatherIcon = new ContentControl { Width = 18, Height = 18, Margin = new Thickness(0, 0, 5, 0) };
            _pillWeatherIcon.Content = WeatherIconFactory.Create("PartlyCloudy", 18);
            _pillTempText = new TextBlock { Text = "--°", FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            _pillCityText = new TextBlock { Text = string.IsNullOrWhiteSpace(_settings.CityName) ? "Safranbolu" : _settings.CityName, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _pillRainIconHost = new ContentControl { Width = 10, Height = 10, Margin = new Thickness(7, 1, 2, 0), VerticalAlignment = VerticalAlignment.Center };
            _pillRainIconHost.Content = WeatherIconFactory.CreateRaindrop(10, _palette.RainBrush);
            _pillRainText = new TextBlock { Text = "%0", FontSize = 10.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            pillWeatherStack.Children.Add(_pillWeatherIcon);
            pillWeatherStack.Children.Add(_pillTempText);
            pillWeatherStack.Children.Add(_pillCityText);
            pillWeatherStack.Children.Add(_pillRainIconHost);
            pillWeatherStack.Children.Add(_pillRainText);
            Grid.SetColumn(pillWeatherStack, 0);
            _collapsedIdlePanel.Children.Add(pillWeatherStack);

            _pillDot = new TextBlock { Text = "•", FontSize = 11, Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_pillDot, 1);
            _collapsedIdlePanel.Children.Add(_pillDot);

            StackPanel pillSysStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _pillStatusDot = new Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 1, 6, 0) };
            _pillStatsText = new TextBlock { Text = "CPU --% · RAM --%", FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            pillSysStack.Children.Add(_pillStatusDot);
            pillSysStack.Children.Add(_pillStatsText);
            Grid.SetColumn(pillSysStack, 2);
            _collapsedIdlePanel.Children.Add(pillSysStack);

            // Media Playing Collapsed Row
            _collapsedMediaPanel = new Grid { VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
            _collapsedMediaPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _collapsedMediaPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _collapsedMediaPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _collapsedMediaPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _pillArtBorder = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(7), VerticalAlignment = VerticalAlignment.Center };
            _pillArtFallback = WidgetBase.CreateMdl2Icon("\uE8D6", 12, Brushes.White);
            _pillArtBorder.Child = _pillArtFallback;
            Grid.SetColumn(_pillArtBorder, 0);
            _collapsedMediaPanel.Children.Add(_pillArtBorder);

            StackPanel eqStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0), Height = 16 };
            for (int i = 0; i < 3; i++)
            {
                Rectangle bar = new Rectangle { Width = 2.6, Height = 6 + (i * 3), RadiusX = 1.3, RadiusY = 1.3, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(i == 0 ? 0 : 2, 0, 0, 1) };
                _eqBars[i] = bar;
                eqStack.Children.Add(bar);
            }
            Grid.SetColumn(eqStack, 1);
            _collapsedMediaPanel.Children.Add(eqStack);

            _pillMediaTitle = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0) };
            Grid.SetColumn(_pillMediaTitle, 2);
            _collapsedMediaPanel.Children.Add(_pillMediaTitle);

            StackPanel pillMediaRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _pillMediaDot = new TextBlock { Text = "•", FontSize = 10, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            _pillMediaWeatherIcon = new ContentControl { Width = 17, Height = 17, Margin = new Thickness(0, 0, 4, 0) };
            _pillMediaWeatherIcon.Content = WeatherIconFactory.Create("PartlyCloudy", 17);
            _pillMediaTemp = new TextBlock { Text = "--°", FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            pillMediaRight.Children.Add(_pillMediaDot);
            pillMediaRight.Children.Add(_pillMediaWeatherIcon);
            pillMediaRight.Children.Add(_pillMediaTemp);
            Grid.SetColumn(pillMediaRight, 3);
            _collapsedMediaPanel.Children.Add(pillMediaRight);

            _collapsedVolumeOverlay = new Grid { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Visibility = Visibility.Collapsed };
            StackPanel volToastRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _pillVolToastIcon = WidgetBase.CreateMdl2Icon("\uE767", 13, Brushes.Gray);
            _pillVolToastText = new TextBlock { Text = "Ses %50", FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(7, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            _pillVolToastTrack = new Border { Width = 96, Height = 5, CornerRadius = new CornerRadius(2.5), VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
            _pillVolToastFill = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left, Width = 48 };
            _pillVolToastTrack.Child = _pillVolToastFill;
            volToastRow.Children.Add(_pillVolToastIcon);
            volToastRow.Children.Add(_pillVolToastText);
            volToastRow.Children.Add(_pillVolToastTrack);
            _collapsedVolumeOverlay.Children.Add(volToastRow);

            _collapsedLayer.Children.Add(_collapsedIdlePanel);
            _collapsedLayer.Children.Add(_collapsedMediaPanel);
            _collapsedLayer.Children.Add(_collapsedVolumeOverlay);
            islandInner.Children.Add(_collapsedLayer);

            // 2. EXPANDED LAYER
            _expandedLayer = new Grid { Margin = new Thickness(16, 12, 16, 12), Visibility = Visibility.Collapsed, Opacity = 0 };
            _expandedTransform = new TranslateTransform(0, 0);
            _expandedLayer.RenderTransform = _expandedTransform;
            _expandedLayer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            _expandedLayer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
            _expandedLayer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Top Nav Bar
            Grid topBar = new Grid();
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _navPillTrack = new Border { CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), Padding = new Thickness(3), HorizontalAlignment = HorizontalAlignment.Left };
            StackPanel tabBtnStack = new StackPanel { Orientation = Orientation.Horizontal };
            string[] tabTitles = new string[] { "Genel Bakış", "Hava Durumu", "Sistem", "To Do & Not" };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                TextBlock lbl = new TextBlock { Text = tabTitles[i], FontSize = 11, FontWeight = FontWeights.SemiBold };
                Button tb = WidgetBase.CreateFlatButton(lbl, 8, new Thickness(11, 3, 11, 3));
                tb.BorderThickness = new Thickness(0);
                tb.Margin = new Thickness(i == 0 ? 0 : 2, 0, 0, 0);
                tb.Click += delegate(object s, RoutedEventArgs e) { SelectTab(idx, true); };
                _tabLabels[i] = lbl;
                _tabButtons[i] = tb;
                tabBtnStack.Children.Add(tb);
            }
            _navPillTrack.Child = tabBtnStack;
            Grid.SetColumn(_navPillTrack, 0);
            topBar.Children.Add(_navPillTrack);

            StackPanel topUtilityBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _themeIcon = WidgetBase.CreateMdl2Icon("\uE790", 12, Brushes.Gray);
            _themeBtn = WidgetBase.CreateFlatButton(_themeIcon, 14, new Thickness(0));
            _themeBtn.Width = 28;
            _themeBtn.Height = 28;
            _themeBtn.ToolTip = "Temayı değiştir";
            _themeBtn.Click += delegate(object s, RoutedEventArgs e) { CycleTheme(); };
            AttachButtonHover(_themeBtn, delegate() { return _palette.ButtonBackground; }, delegate() { return _palette.ButtonHover; });

            _pinIcon = WidgetBase.CreateMdl2Icon("\uE718", 11.5, Brushes.Gray);
            _pinBtn = WidgetBase.CreateFlatButton(_pinIcon, 14, new Thickness(0));
            _pinBtn.Width = 28;
            _pinBtn.Height = 28;
            _pinBtn.Margin = new Thickness(6, 0, 6, 0);
            _pinBtn.ToolTip = "Adanın açık kalmasını sabitle";
            _pinBtn.Click += delegate(object s, RoutedEventArgs e) { SetPinned(!_settings.IslandPinned); };

            _collapseIcon = WidgetBase.CreateMdl2Icon("\uE70E", 11, Brushes.Gray);
            _collapseBtn = WidgetBase.CreateFlatButton(_collapseIcon, 14, new Thickness(0));
            _collapseBtn.Width = 28;
            _collapseBtn.Height = 28;
            _collapseBtn.ToolTip = "Adanı daralt";
            _collapseBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                _settings.IslandPinned = false;
                if (_saveSettings != null) _saveSettings();
                UpdatePinVisuals();
                CollapseIsland();
            };
            AttachButtonHover(_collapseBtn, delegate() { return _palette.ButtonBackground; }, delegate() { return _palette.ButtonHover; });

            topUtilityBtns.Children.Add(_themeBtn);
            topUtilityBtns.Children.Add(_pinBtn);
            topUtilityBtns.Children.Add(_collapseBtn);
            Grid.SetColumn(topUtilityBtns, 1);
            topBar.Children.Add(topUtilityBtns);
            Grid.SetRow(topBar, 0);
            _expandedLayer.Children.Add(topBar);

            _tabViewport = new Grid { ClipToBounds = true };
            Grid.SetRow(_tabViewport, 2);
            _expandedLayer.Children.Add(_tabViewport);

            // ==========================================================
            // TAB 0: OVERVIEW (3-Column Apple Bento Grid)
            // ==========================================================
            Grid ovGrid = new Grid();
            ovGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
            ovGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            ovGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(176) });
            ovGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            ovGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Col 0: Spotify / Media + Seek Timeline + 5 Controls + Volume
            _ovMediaCard = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(11, 9, 11, 9) };
            Grid ovMediaRoot = new Grid();
            ovMediaRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
            ovMediaRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            ovMediaRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            ovMediaRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            ovMediaRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });

            Grid ovMediaHdrRow = new Grid();
            ovMediaHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ovMediaHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel mediaTitlePair = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _ovMediaHdrIcon = WidgetBase.CreateMdl2Icon("\uE8D6", 11.5, Brushes.Gray);
            _ovMediaHdrIcon.Margin = new Thickness(0, 0, 5, 0);
            _ovMediaHdr = new TextBlock { Text = "Medya", FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            mediaTitlePair.Children.Add(_ovMediaHdrIcon);
            mediaTitlePair.Children.Add(_ovMediaHdr);

            _ovSourceBadge = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(7, 1.5, 7, 1.5) };
            _ovSourceLabel = new TextBlock { Text = "Hazır", FontSize = 9.5, FontWeight = FontWeights.SemiBold };
            _ovSourceBadge.Child = _ovSourceLabel;
            _ovSourceBtn = WidgetBase.CreateFlatButton(_ovSourceBadge, 8, new Thickness(0));
            _ovSourceBtn.Background = Brushes.Transparent;
            _ovSourceBtn.BorderBrush = Brushes.Transparent;
            _ovSourceBtn.ToolTip = "Spotify uygulamasını aç";
            _ovSourceBtn.Click += delegate(object s, RoutedEventArgs e) { LaunchSpotify(); };
            Grid.SetColumn(mediaTitlePair, 0);
            Grid.SetColumn(_ovSourceBtn, 1);
            ovMediaHdrRow.Children.Add(mediaTitlePair);
            ovMediaHdrRow.Children.Add(_ovSourceBtn);
            Grid.SetRow(ovMediaHdrRow, 0);
            ovMediaRoot.Children.Add(ovMediaHdrRow);

            Grid ovTrackRow = new Grid { VerticalAlignment = VerticalAlignment.Center };
            ovTrackRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            ovTrackRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _ovArtBorder = new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
            _ovArtIcon = WidgetBase.CreateMdl2Icon("\uE8D6", 18, Brushes.White);
            _ovArtBorder.Child = _ovArtIcon;
            _ovArtBorder.ToolTip = "Spotify'ı aç";
            _ovArtBorder.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { LaunchSpotify(); };
            Grid.SetColumn(_ovArtBorder, 0);
            ovTrackRow.Children.Add(_ovArtBorder);

            StackPanel ovTrackInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _ovTrackTitle = new TextBlock { Text = "Medya oynatılmıyor", FontSize = 11.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            _ovTrackArtist = new TextBlock { Text = "Spotify veya YouTube açın", FontSize = 10, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            ovTrackInfo.Children.Add(_ovTrackTitle);
            ovTrackInfo.Children.Add(_ovTrackArtist);
            Grid.SetColumn(ovTrackInfo, 1);
            ovTrackRow.Children.Add(ovTrackInfo);
            Grid.SetRow(ovTrackRow, 1);
            ovMediaRoot.Children.Add(ovTrackRow);

            // Interactive Timeline / Seek Row
            StackPanel timelineStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _ovTimelineHitArea = new Grid { Height = 12, Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = "Şarkıda konuma git" };
            _ovTimelineTrack = new Border { Height = 4, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
            _ovTimelineFill = new Border { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            _ovTimelineTrack.Child = _ovTimelineFill;
            _ovTimelineHitArea.Children.Add(_ovTimelineTrack);
            _ovTimelineHitArea.MouseLeftButtonUp += async delegate(object s, MouseButtonEventArgs e)
            {
                if (_lastMedia == null || !_lastMedia.SupportsTimeline || _lastMedia.Duration <= TimeSpan.Zero) return;
                double w = _ovTimelineHitArea.ActualWidth;
                if (w <= 1) return;
                double frac = Math.Max(0.0, Math.Min(1.0, e.GetPosition(_ovTimelineHitArea).X / w));
                TimeSpan target = TimeSpan.FromTicks((long)(_lastMedia.Duration.Ticks * frac));
                await MediaService.SeekAsync(target);
                await Task.Delay(150);
                await PollMediaAsync();
            };

            Grid timeLabelsRow = new Grid { Margin = new Thickness(0, 1, 0, 0) };
            _ovPosText = new TextBlock { Text = "--:--", FontSize = 9, HorizontalAlignment = HorizontalAlignment.Left };
            _ovDurText = new TextBlock { Text = "--:--", FontSize = 9, HorizontalAlignment = HorizontalAlignment.Right };
            timeLabelsRow.Children.Add(_ovPosText);
            timeLabelsRow.Children.Add(_ovDurText);
            timelineStack.Children.Add(_ovTimelineHitArea);
            timelineStack.Children.Add(timeLabelsRow);
            Grid.SetRow(timelineStack, 2);
            ovMediaRoot.Children.Add(timelineStack);

            // 5 Spotify Transport Controls (Shuffle, Prev, Play, Next, Repeat)
            StackPanel ovTransport = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };

            _ovShuffleIcon = WidgetBase.CreateMdl2Icon("\uE8B1", 10.5, Brushes.Gray);
            _ovShuffleBtn = WidgetBase.CreateFlatButton(_ovShuffleIcon, 12, new Thickness(0));
            _ovShuffleBtn.Width = 24;
            _ovShuffleBtn.Height = 24;
            _ovShuffleBtn.ToolTip = "Karıştır";
            _ovShuffleBtn.Click += async delegate(object s, RoutedEventArgs e)
            {
                bool cur = _lastMedia != null && _lastMedia.IsShuffleActive == true;
                await MediaService.ToggleShuffleAsync(cur);
                await Task.Delay(180);
                await PollMediaAsync();
            };

            _ovPrevBtn = WidgetBase.CreateFlatButton(WidgetBase.CreateMdl2Icon("\uE892", 10.5, Brushes.Gray), 13, new Thickness(0));
            _ovPrevBtn.Width = 26;
            _ovPrevBtn.Height = 26;
            _ovPrevBtn.Margin = new Thickness(6, 0, 0, 0);
            _ovPrevBtn.ToolTip = "Önceki parça";
            _ovPrevBtn.Click += async delegate(object s, RoutedEventArgs e) { await MediaService.PrevAsync(); await PollMediaAsync(); };
            AttachButtonHover(_ovPrevBtn, delegate() { return _palette.ButtonBackground; }, delegate() { return _palette.ButtonHover; });

            _ovPlayIcon = WidgetBase.CreateMdl2Icon("\uE768", 12.5, Brushes.White);
            _ovPlayBtn = WidgetBase.CreateFlatButton(_ovPlayIcon, 16, new Thickness(0));
            _ovPlayBtn.Width = 32;
            _ovPlayBtn.Height = 32;
            _ovPlayBtn.Margin = new Thickness(7, 0, 7, 0);
            _ovPlayBtn.ToolTip = "Oynat / Duraklat";
            _ovPlayBtn.Click += async delegate(object s, RoutedEventArgs e) { await MediaService.PlayPauseAsync(); await Task.Delay(250); await PollMediaAsync(); };
            AttachButtonHover(_ovPlayBtn, delegate() { return _palette.AccentBrush; }, delegate() { return _palette.AccentHover; });

            _ovNextBtn = WidgetBase.CreateFlatButton(WidgetBase.CreateMdl2Icon("\uE893", 10.5, Brushes.Gray), 13, new Thickness(0));
            _ovNextBtn.Width = 26;
            _ovNextBtn.Height = 26;
            _ovNextBtn.Margin = new Thickness(0, 0, 6, 0);
            _ovNextBtn.ToolTip = "Sonraki parça";
            _ovNextBtn.Click += async delegate(object s, RoutedEventArgs e) { await MediaService.NextAsync(); await PollMediaAsync(); };
            AttachButtonHover(_ovNextBtn, delegate() { return _palette.ButtonBackground; }, delegate() { return _palette.ButtonHover; });

            _ovRepeatIcon = WidgetBase.CreateMdl2Icon("\uE8EE", 10.5, Brushes.Gray);
            _ovRepeatBtn = WidgetBase.CreateFlatButton(_ovRepeatIcon, 12, new Thickness(0));
            _ovRepeatBtn.Width = 24;
            _ovRepeatBtn.Height = 24;
            _ovRepeatBtn.ToolTip = "Tekrarla (Kapalı / Liste / Parça)";
            _ovRepeatBtn.Click += async delegate(object s, RoutedEventArgs e)
            {
                int cur = _lastMedia != null ? _lastMedia.RepeatMode : 0;
                await MediaService.CycleRepeatModeAsync(cur);
                await Task.Delay(180);
                await PollMediaAsync();
            };

            ovTransport.Children.Add(_ovShuffleBtn);
            ovTransport.Children.Add(_ovPrevBtn);
            ovTransport.Children.Add(_ovPlayBtn);
            ovTransport.Children.Add(_ovNextBtn);
            ovTransport.Children.Add(_ovRepeatBtn);
            Grid.SetRow(ovTransport, 3);
            ovMediaRoot.Children.Add(ovTransport);

            _ovVolDivider = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 4, 0, 0), Margin = new Thickness(0, 2, 0, 0) };
            Grid ovVolRow = new Grid();
            ovVolRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            ovVolRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ovVolRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });

            _ovMuteIcon = WidgetBase.CreateMdl2Icon("\uE767", 12.5, Brushes.Gray);
            _ovMuteBtn = WidgetBase.CreateFlatButton(_ovMuteIcon, 6, new Thickness(2));
            _ovMuteBtn.Background = Brushes.Transparent;
            _ovMuteBtn.BorderBrush = Brushes.Transparent;
            _ovMuteBtn.ToolTip = "Sesi kapat / aç";
            _ovMuteBtn.Click += delegate(object s, RoutedEventArgs e) { AudioVolumeController.ToggleMute(); SyncVolumeFromSystem(); };
            Grid.SetColumn(_ovMuteBtn, 0);
            ovVolRow.Children.Add(_ovMuteBtn);

            _ovVolumeSlider = WidgetBase.CreateStyledSlider(_palette.RingTrack, _palette.AccentBrush, _palette.AccentBrush);
            _ovVolumeSlider.Margin = new Thickness(4, 0, 4, 0);
            _ovVolumeSlider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(delegate(object s, DragStartedEventArgs e) { _isDraggingSlider = true; }));
            _ovVolumeSlider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(delegate(object s, DragCompletedEventArgs e)
            {
                _isDraggingSlider = false;
                _lastUserVolumeChangeUtc = DateTime.UtcNow;
                ScheduleLeaveCollapseIfNeeded();
            }));
            _ovVolumeSlider.PreviewMouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { _lastUserVolumeChangeUtc = DateTime.UtcNow; };
            _ovVolumeSlider.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> e)
            {
                if (_isUpdatingSlider) return;
                _lastUserVolumeChangeUtc = DateTime.UtcNow;
                int pct = (int)Math.Round(e.NewValue);
                _ovVolPctText.Text = "%" + pct;
                AudioVolumeController.SetVolumePercent(pct);
                _ovMuteIcon.Text = pct == 0 ? "\uE74F" : "\uE767";
            };
            Grid.SetColumn(_ovVolumeSlider, 1);
            ovVolRow.Children.Add(_ovVolumeSlider);

            _ovVolPctText = new TextBlock { Text = "%50", FontSize = 10, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetColumn(_ovVolPctText, 2);
            ovVolRow.Children.Add(_ovVolPctText);

            _ovVolDivider.Child = ovVolRow;
            Grid.SetRow(_ovVolDivider, 4);
            ovMediaRoot.Children.Add(_ovVolDivider);

            _ovMediaCard.Child = ovMediaRoot;
            Grid.SetColumn(_ovMediaCard, 0);
            ovGrid.Children.Add(_ovMediaCard);

            // Col 1: Safranbolu Weather (NO Clock/Date) + System Quick Optimize
            Grid ovMidCol = new Grid();
            ovMidCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(114) });
            ovMidCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            ovMidCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _ovWeatherCard = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(11, 9, 11, 9), Cursor = Cursors.Hand };
            _ovWeatherCard.ToolTip = "Saatlik ve 3 günlük hava tahminini aç";
            _ovWeatherCard.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { SelectTab(1, true); };

            Grid ovWeatherGrid = new Grid();
            ovWeatherGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            ovWeatherGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
            ovWeatherGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(15) });

            Grid ovWTop = new Grid { VerticalAlignment = VerticalAlignment.Center };
            ovWTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ovWTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _ovWeatherIcon = new ContentControl { Width = 42, Height = 42, VerticalAlignment = VerticalAlignment.Center };
            _ovWeatherIcon.Content = WeatherIconFactory.Create("PartlyCloudy", 42);
            Grid.SetColumn(_ovWeatherIcon, 0);
            ovWTop.Children.Add(_ovWeatherIcon);

            StackPanel ovWTempStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            _ovTempText = new TextBlock { Text = "--°", FontSize = 25, FontWeight = FontWeights.Light, HorizontalAlignment = HorizontalAlignment.Right };
            _ovCondText = new TextBlock { Text = "...", FontSize = 10, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 96 };
            ovWTempStack.Children.Add(_ovTempText);
            ovWTempStack.Children.Add(_ovCondText);
            Grid.SetColumn(ovWTempStack, 1);
            ovWTop.Children.Add(ovWTempStack);
            Grid.SetRow(ovWTop, 0);
            ovWeatherGrid.Children.Add(ovWTop);

            StackPanel ovCityRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _ovCityIcon = WidgetBase.CreateMdl2Icon("\uE707", 10.5, Brushes.Gray);
            _ovCityIcon.Margin = new Thickness(0, 0, 4, 0);
            _ovCityText = new TextBlock { Text = "Safranbolu", FontSize = 11.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            ovCityRow.Children.Add(_ovCityIcon);
            ovCityRow.Children.Add(_ovCityText);
            Grid.SetRow(ovCityRow, 1);
            ovWeatherGrid.Children.Add(ovCityRow);

            _ovWeatherSubText = new TextBlock { Text = "Yağmur %-- • Hiss. --° • Nem %--", FontSize = 9.1, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(_ovWeatherSubText, 2);
            ovWeatherGrid.Children.Add(_ovWeatherSubText);

            _ovWeatherCard.Child = ovWeatherGrid;
            Grid.SetRow(_ovWeatherCard, 0);
            ovMidCol.Children.Add(_ovWeatherCard);

            _ovSysCard = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(11, 9, 11, 9) };
            Grid ovSysRoot = new Grid();
            ovSysRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
            ovSysRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            ovSysRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });

            Grid ovSysHdrRow = new Grid();
            ovSysHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ovSysHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _ovSysHdr = new TextBlock { Text = "Sistem", FontSize = 11, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            _ovSysDetailLbl = new TextBlock { Text = "Detay →", FontSize = 10, FontWeight = FontWeights.SemiBold };
            _ovSysDetailBtn = WidgetBase.CreateFlatButton(_ovSysDetailLbl, 6, new Thickness(4, 1, 4, 1));
            _ovSysDetailBtn.Background = Brushes.Transparent;
            _ovSysDetailBtn.BorderBrush = Brushes.Transparent;
            _ovSysDetailBtn.Click += delegate(object s, RoutedEventArgs e) { SelectTab(2, true); };
            Grid.SetColumn(_ovSysHdr, 0);
            Grid.SetColumn(_ovSysDetailBtn, 1);
            ovSysHdrRow.Children.Add(_ovSysHdr);
            ovSysHdrRow.Children.Add(_ovSysDetailBtn);
            Grid.SetRow(ovSysHdrRow, 0);
            ovSysRoot.Children.Add(ovSysHdrRow);

            StackPanel ovBarsPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            string[] barLabels = new string[] { "CPU", "RAM", "Disk" };
            for (int i = 0; i < 3; i++)
            {
                Grid bRow = new Grid { Margin = new Thickness(0, i == 0 ? 0 : 4, 0, 0) };
                bRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
                bRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                bRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });

                TextBlock bName = new TextBlock { Text = barLabels[i], FontSize = 10, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
                Border track = new Border { Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
                Border fill = new Border { Height = 6, CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
                track.Child = fill;
                TextBlock bPct = new TextBlock { Text = "0%", FontSize = 10, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };

                Grid.SetColumn(bName, 0);
                Grid.SetColumn(track, 1);
                Grid.SetColumn(bPct, 2);
                bRow.Children.Add(bName);
                bRow.Children.Add(track);
                bRow.Children.Add(bPct);
                ovBarsPanel.Children.Add(bRow);

                _ovBarNames[i] = bName;
                _ovBarTracks[i] = track;
                _ovBarFills[i] = fill;
                _ovBarPcts[i] = bPct;
            }
            Grid.SetRow(ovBarsPanel, 1);
            ovSysRoot.Children.Add(ovBarsPanel);

            _ovQuickOptLbl = new TextBlock { Text = "Hızlı Optimize Et", FontSize = 10.5, FontWeight = FontWeights.SemiBold };
            _ovQuickOptBtn = WidgetBase.CreateFlatButton(_ovQuickOptLbl, 9, new Thickness(6, 0, 6, 0));
            _ovQuickOptBtn.Height = 27;
            _ovQuickOptBtn.Click += async delegate(object s, RoutedEventArgs e) { await TriggerOptimizeAllAsync(); };
            _ovQuickOptBtn.MouseEnter += delegate(object s, MouseEventArgs e) { _ovQuickOptBtn.Background = _palette.AccentHover; };
            _ovQuickOptBtn.MouseLeave += delegate(object s, MouseEventArgs e) { _ovQuickOptBtn.Background = _palette.AccentBrush; };
            Grid.SetRow(_ovQuickOptBtn, 2);
            ovSysRoot.Children.Add(_ovQuickOptBtn);

            _ovSysCard.Child = ovSysRoot;
            Grid.SetRow(_ovSysCard, 2);
            ovMidCol.Children.Add(_ovSysCard);
            Grid.SetColumn(ovMidCol, 2);
            ovGrid.Children.Add(ovMidCol);

            // Col 2: Quick Shortcuts (with Store Spotify & MS To Do) + Microsoft To Do Preview
            Grid ovRightCol = new Grid();
            ovRightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(122) });
            ovRightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            ovRightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _ovShortcutsCard = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(7, 7, 7, 7) };
            Grid ovScRoot = new Grid();
            ovScRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
            ovScRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _ovShortcutsHdr = new TextBlock { Text = "Hızlı Başlatıcı", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(2, 0, 0, 1) };
            Grid.SetRow(_ovShortcutsHdr, 0);
            ovScRoot.Children.Add(_ovShortcutsHdr);

            UniformGrid scGrid = new UniformGrid { Rows = 2, Columns = 4, Margin = new Thickness(0, 2, 0, 0) };
            AddOverviewShortcut(scGrid, 0, "Spotify", "Spotify (Microsoft Store)", "\uE8D6", "#1DB954", delegate() { LaunchSpotify(); });
            AddOverviewShortcut(scGrid, 1, "YouTube", "YouTube", "\uE714", "#EF4444", delegate() { OpenUrl("https://www.youtube.com"); });
            AddOverviewShortcut(scGrid, 2, "To Do", "Microsoft To Do", "\uE73A", "#2563EB", delegate() { LaunchMicrosoftToDo(); });
            AddOverviewShortcut(scGrid, 3, "Chrome", "Google Chrome", "\uE774", "#0284C7", delegate() { LaunchChrome(); });
            AddOverviewShortcut(scGrid, 4, "Dosya", "Dosya Gezgini", "\uE8B7", "#F59E0B", delegate() { StartProcess("explorer.exe", null); });
            AddOverviewShortcut(scGrid, 5, "Asistan", "Aura Asistan (Sesli & Ekran — Alt+Shift+A)", "\uE720", "#EC4899", delegate() { OpenAssistant(false, null); });
            AddOverviewShortcut(scGrid, 6, "QR Aktar", "PC ↔ Telefon QR Köprüsü", "\uED14", "#0D9488", delegate() { OpenQrBridge(null); });
            AddOverviewShortcut(scGrid, 7, "OCR", "Ekran Metni Kopyala (Alt+Shift+S)", "\uE8C1", "#8B5CF6", delegate() { StartScreenOcrCapture(); });
            Grid.SetRow(scGrid, 1);
            ovScRoot.Children.Add(scGrid);

            _ovShortcutsCard.Child = ovScRoot;
            Grid.SetRow(_ovShortcutsCard, 0);
            ovRightCol.Children.Add(_ovShortcutsCard);

            _ovTodoCard = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(10, 8, 10, 8) };
            Grid ovTodoRoot = new Grid();
            ovTodoRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
            ovTodoRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            ovTodoRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(15) });

            Grid ovTodoHdrRow = new Grid();
            ovTodoHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ovTodoHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel ovTodoHdrLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _ovTodoSyncDot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 1, 5, 0) };
            _ovTodoHdr = new TextBlock { Text = "Microsoft To Do", FontSize = 10.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            ovTodoHdrLeft.Children.Add(_ovTodoSyncDot);
            ovTodoHdrLeft.Children.Add(_ovTodoHdr);

            _ovTodoAllLbl = new TextBlock { Text = "Tümü →", FontSize = 10, FontWeight = FontWeights.SemiBold };
            _ovTodoAllBtn = WidgetBase.CreateFlatButton(_ovTodoAllLbl, 6, new Thickness(4, 1, 4, 1));
            _ovTodoAllBtn.Background = Brushes.Transparent;
            _ovTodoAllBtn.BorderBrush = Brushes.Transparent;
            _ovTodoAllBtn.Click += delegate(object s, RoutedEventArgs e) { SelectTab(3, true); };
            Grid.SetColumn(ovTodoHdrLeft, 0);
            Grid.SetColumn(_ovTodoAllBtn, 1);
            ovTodoHdrRow.Children.Add(ovTodoHdrLeft);
            ovTodoHdrRow.Children.Add(_ovTodoAllBtn);
            Grid.SetRow(ovTodoHdrRow, 0);
            ovTodoRoot.Children.Add(ovTodoHdrRow);

            _ovTodoPreviewList = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(_ovTodoPreviewList, 1);
            ovTodoRoot.Children.Add(_ovTodoPreviewList);

            _ovTodoFooter = new TextBlock { FontSize = 9, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetRow(_ovTodoFooter, 2);
            ovTodoRoot.Children.Add(_ovTodoFooter);

            _ovTodoCard.Child = ovTodoRoot;
            Grid.SetRow(_ovTodoCard, 2);
            ovRightCol.Children.Add(_ovTodoCard);
            Grid.SetColumn(ovRightCol, 4);
            ovGrid.Children.Add(ovRightCol);

            AddTabView(0, ovGrid);

            // ==========================================================
            // TAB 1: WEATHER (Safranbolu, Hourly + Rain % + 3-Day, NO Clock/Date)
            // ==========================================================
            Grid wTabGrid = new Grid();
            wTabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(198) });
            wTabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            wTabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _wLeftCard = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(12, 10, 12, 10) };
            Grid wLeftRoot = new Grid();
            wLeftRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            wLeftRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            wLeftRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            wLeftRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });

            Grid wHeroGrid = new Grid { VerticalAlignment = VerticalAlignment.Center };
            wHeroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            wHeroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _wFullIconHost = new ContentControl { Width = 50, Height = 50, VerticalAlignment = VerticalAlignment.Center };
            _wFullIconHost.Content = WeatherIconFactory.Create("PartlyCloudy", 50);
            Grid.SetColumn(_wFullIconHost, 0);
            wHeroGrid.Children.Add(_wFullIconHost);

            StackPanel wTempCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
            _wFullTempText = new TextBlock { Text = "--°", FontSize = 34, FontWeight = FontWeights.Light, HorizontalAlignment = HorizontalAlignment.Right };
            _wFullCondText = new TextBlock { Text = "...", FontSize = 11, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 108 };
            wTempCol.Children.Add(_wFullTempText);
            wTempCol.Children.Add(_wFullCondText);
            Grid.SetColumn(wTempCol, 1);
            wHeroGrid.Children.Add(wTempCol);
            Grid.SetRow(wHeroGrid, 0);
            wLeftRoot.Children.Add(wHeroGrid);

            _wRainBadge = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 2, 0, 6) };
            StackPanel rainBadgeRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            _wRainBadgeIcon = new ContentControl { Width = 11, Height = 11, Margin = new Thickness(0, 1, 5, 0), VerticalAlignment = VerticalAlignment.Center };
            _wRainBadgeIcon.Content = WeatherIconFactory.CreateRaindrop(11, _palette.RainBrush);
            _wRainBadgeText = new TextBlock { Text = "Yağmur: %--", FontSize = 10, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            rainBadgeRow.Children.Add(_wRainBadgeIcon);
            rainBadgeRow.Children.Add(_wRainBadgeText);
            _wRainBadge.Child = rainBadgeRow;
            Grid.SetRow(_wRainBadge, 1);
            wLeftRoot.Children.Add(_wRainBadge);

            _wMetricsPill = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(6, 5, 6, 5), Margin = new Thickness(0, 0, 0, 7) };
            Grid metricsGrid = new Grid();
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            metricsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel mCol0 = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            _wFeelsLabel = new TextBlock { Text = "Hiss.", FontSize = 8.5, HorizontalAlignment = HorizontalAlignment.Center };
            _wFeelsVal = new TextBlock { Text = "--°", FontSize = 10.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            mCol0.Children.Add(_wFeelsLabel);
            mCol0.Children.Add(_wFeelsVal);
            Grid.SetColumn(mCol0, 0);
            metricsGrid.Children.Add(mCol0);

            StackPanel mCol1 = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            _wHumLabel = new TextBlock { Text = "Nem", FontSize = 8.5, HorizontalAlignment = HorizontalAlignment.Center };
            _wHumVal = new TextBlock { Text = "%--", FontSize = 10.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            mCol1.Children.Add(_wHumLabel);
            mCol1.Children.Add(_wHumVal);
            Grid.SetColumn(mCol1, 1);
            metricsGrid.Children.Add(mCol1);

            StackPanel mCol2 = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            _wWindLabel = new TextBlock { Text = "Rüzgar", FontSize = 8.5, HorizontalAlignment = HorizontalAlignment.Center };
            _wWindVal = new TextBlock { Text = "-- km/s", FontSize = 10, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
            mCol2.Children.Add(_wWindLabel);
            mCol2.Children.Add(_wWindVal);
            Grid.SetColumn(mCol2, 2);
            metricsGrid.Children.Add(mCol2);

            _wMetricsPill.Child = metricsGrid;
            Grid.SetRow(_wMetricsPill, 2);
            wLeftRoot.Children.Add(_wMetricsPill);

            _wCitySubPill = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(7, 4, 5, 4), VerticalAlignment = VerticalAlignment.Bottom };
            Grid cityArea = new Grid();
            _wCityNormalRow = new Grid();
            _wCityNormalRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _wCityNormalRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _wCityNormalRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel cityBtnContent = new StackPanel { Orientation = Orientation.Horizontal };
            _wCityPinIcon = WidgetBase.CreateMdl2Icon("\uE707", 11, Brushes.Gray);
            _wCityPinIcon.Margin = new Thickness(0, 0, 5, 0);
            _wCityLabel = new TextBlock { Text = "Safranbolu", FontSize = 11.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            cityBtnContent.Children.Add(_wCityPinIcon);
            cityBtnContent.Children.Add(_wCityLabel);
            _wCityBtn = WidgetBase.CreateFlatButton(cityBtnContent, 7, new Thickness(3, 2, 4, 2));
            _wCityBtn.Background = Brushes.Transparent;
            _wCityBtn.BorderBrush = Brushes.Transparent;
            _wCityBtn.HorizontalAlignment = HorizontalAlignment.Left;
            _wCityBtn.ToolTip = "Şehir değiştirmek için tıklayın";
            _wCityBtn.Click += delegate(object s, RoutedEventArgs e) { ToggleCitySearch(true); };
            Grid.SetColumn(_wCityBtn, 0);
            _wCityNormalRow.Children.Add(_wCityBtn);

            _wWallpaperIcon = WidgetBase.CreateMdl2Icon("\uEB9F", 11, Brushes.Gray);
            _wWallpaperBtn = WidgetBase.CreateFlatButton(_wWallpaperIcon, 7, new Thickness(4, 3, 4, 3));
            _wWallpaperBtn.Background = Brushes.Transparent;
            _wWallpaperBtn.BorderBrush = Brushes.Transparent;
            _wWallpaperBtn.ToolTip = "Bugünkü havaya göre yeni 4K duvar kağıdı uygula";
            _wWallpaperBtn.Click += delegate(object s, RoutedEventArgs e) { FireAndForget(ApplyWeatherWallpaperAsync(null, true), "WallpaperBtnClick"); };
            AttachButtonHover(_wWallpaperBtn, delegate() { return Brushes.Transparent; }, delegate() { return _palette.ButtonHover; });
            Grid.SetColumn(_wWallpaperBtn, 1);
            _wCityNormalRow.Children.Add(_wWallpaperBtn);

            _wRefreshIcon = WidgetBase.CreateMdl2Icon("\uE72C", 11, Brushes.Gray);
            _wRefreshBtn = WidgetBase.CreateFlatButton(_wRefreshIcon, 7, new Thickness(4, 3, 4, 3));
            _wRefreshBtn.Background = Brushes.Transparent;
            _wRefreshBtn.BorderBrush = Brushes.Transparent;
            _wRefreshBtn.ToolTip = "Hava durumunu yenile";
            _wRefreshBtn.Click += async delegate(object s, RoutedEventArgs e) { await RefreshWeatherAsync(false); };
            AttachButtonHover(_wRefreshBtn, delegate() { return Brushes.Transparent; }, delegate() { return _palette.ButtonHover; });
            Grid.SetColumn(_wRefreshBtn, 2);
            _wCityNormalRow.Children.Add(_wRefreshBtn);

            _wCitySearchRow = new Grid { Visibility = Visibility.Collapsed };
            _wCitySearchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _wCitySearchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _wCitySearchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _wSearchBoxBorder = new Border { CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), Padding = new Thickness(5, 2, 5, 2) };
            Grid cityInputGrid = new Grid();
            _cityInput = new TextBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontSize = 11, VerticalContentAlignment = VerticalAlignment.Center };
            _cityInput.KeyDown += async delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) await SubmitCitySearchAsync();
                else if (e.Key == Key.Escape) ToggleCitySearch(false);
            };
            _cityInput.TextChanged += delegate(object s, TextChangedEventArgs e)
            {
                _cityPlaceholder.Visibility = string.IsNullOrEmpty(_cityInput.Text) ? Visibility.Visible : Visibility.Collapsed;
            };
            _cityInput.LostKeyboardFocus += delegate(object s, KeyboardFocusChangedEventArgs e) { ScheduleLeaveCollapseIfNeeded(); };
            _cityPlaceholder = new TextBlock { Text = "Şehir yaz + Enter...", FontSize = 10, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
            cityInputGrid.Children.Add(_cityPlaceholder);
            cityInputGrid.Children.Add(_cityInput);
            _wSearchBoxBorder.Child = cityInputGrid;
            Grid.SetColumn(_wSearchBoxBorder, 0);
            _wCitySearchRow.Children.Add(_wSearchBoxBorder);

            _wSearchOkBtn = WidgetBase.CreateFlatButton(WidgetBase.CreateMdl2Icon("\uE73E", 10, Brushes.White), 7, new Thickness(5, 3, 5, 3));
            _wSearchOkBtn.Margin = new Thickness(3, 0, 0, 0);
            _wSearchOkBtn.Click += async delegate(object s, RoutedEventArgs e) { await SubmitCitySearchAsync(); };
            Grid.SetColumn(_wSearchOkBtn, 1);
            _wCitySearchRow.Children.Add(_wSearchOkBtn);

            _wSearchCancelBtn = WidgetBase.CreateFlatButton(WidgetBase.CreateMdl2Icon("\uE711", 9.5, Brushes.Gray), 7, new Thickness(5, 3, 5, 3));
            _wSearchCancelBtn.Margin = new Thickness(3, 0, 0, 0);
            _wSearchCancelBtn.Click += delegate(object s, RoutedEventArgs e) { ToggleCitySearch(false); };
            Grid.SetColumn(_wSearchCancelBtn, 2);
            _wCitySearchRow.Children.Add(_wSearchCancelBtn);

            cityArea.Children.Add(_wCityNormalRow);
            cityArea.Children.Add(_wCitySearchRow);
            _wCitySubPill.Child = cityArea;
            Grid.SetRow(_wCitySubPill, 3);
            wLeftRoot.Children.Add(_wCitySubPill);

            _wLeftCard.Child = wLeftRoot;
            Grid.SetColumn(_wLeftCard, 0);
            wTabGrid.Children.Add(_wLeftCard);

            Grid wRightCol = new Grid();
            wRightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(120) });
            wRightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(8) });
            wRightCol.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _wHourlyCard = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(10, 7, 10, 8) };
            Grid hourlyRoot = new Grid();
            hourlyRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
            hourlyRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Grid hourlyHdrRow = new Grid();
            hourlyHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hourlyHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _wHourlyHdrText = new TextBlock { Text = "Saatlik Tahmin — Gün İçi", FontSize = 10.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };

            StackPanel hourlyNavBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _wHourlyLeftIcon = WidgetBase.CreateMdl2Icon("\uE76B", 9, Brushes.Gray);
            _wHourlyLeftBtn = WidgetBase.CreateFlatButton(_wHourlyLeftIcon, 6, new Thickness(0));
            _wHourlyLeftBtn.Width = 22;
            _wHourlyLeftBtn.Height = 18;
            _wHourlyLeftBtn.ToolTip = "Önceki saatler";
            _wHourlyLeftBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                _wHourlyScroll.ScrollToHorizontalOffset(Math.Max(0.0, _wHourlyScroll.HorizontalOffset - 177.0));
            };
            AttachButtonHover(_wHourlyLeftBtn, delegate() { return _palette.ButtonBackground; }, delegate() { return _palette.ButtonHover; });

            _wHourlyRightIcon = WidgetBase.CreateMdl2Icon("\uE76C", 9, Brushes.Gray);
            _wHourlyRightBtn = WidgetBase.CreateFlatButton(_wHourlyRightIcon, 6, new Thickness(0));
            _wHourlyRightBtn.Width = 22;
            _wHourlyRightBtn.Height = 18;
            _wHourlyRightBtn.Margin = new Thickness(4, 0, 0, 0);
            _wHourlyRightBtn.ToolTip = "Sonraki saatler";
            _wHourlyRightBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                _wHourlyScroll.ScrollToHorizontalOffset(Math.Min(_wHourlyScroll.ScrollableWidth, _wHourlyScroll.HorizontalOffset + 177.0));
            };
            AttachButtonHover(_wHourlyRightBtn, delegate() { return _palette.ButtonBackground; }, delegate() { return _palette.ButtonHover; });

            hourlyNavBtns.Children.Add(_wHourlyLeftBtn);
            hourlyNavBtns.Children.Add(_wHourlyRightBtn);
            Grid.SetColumn(_wHourlyHdrText, 0);
            Grid.SetColumn(hourlyNavBtns, 1);
            hourlyHdrRow.Children.Add(_wHourlyHdrText);
            hourlyHdrRow.Children.Add(hourlyNavBtns);
            Grid.SetRow(hourlyHdrRow, 0);
            hourlyRoot.Children.Add(hourlyHdrRow);

            _wHourlyScroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Margin = new Thickness(0, 4, 0, 0),
                CanContentScroll = false
            };
            _wHourlyScroll.PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                double step = (e.Delta > 0) ? -118.0 : 118.0;
                double next = Math.Max(0.0, Math.Min(_wHourlyScroll.ScrollableWidth, _wHourlyScroll.HorizontalOffset + step));
                _wHourlyScroll.ScrollToHorizontalOffset(next);
                e.Handled = true;
            };
            _wHourlyPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _wHourlyScroll.Content = _wHourlyPanel;
            Grid.SetRow(_wHourlyScroll, 1);
            hourlyRoot.Children.Add(_wHourlyScroll);

            _wHourlyCard.Child = hourlyRoot;
            Grid.SetRow(_wHourlyCard, 0);
            wRightCol.Children.Add(_wHourlyCard);

            _wDailyCard = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(10, 7, 10, 8) };
            Grid dailyRoot = new Grid();
            dailyRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
            dailyRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _wForecastHdrText = new TextBlock { Text = "3 Günlük Tahmin — Safranbolu", FontSize = 10.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(_wForecastHdrText, 0);
            dailyRoot.Children.Add(_wForecastHdrText);

            Grid wForecastGrid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            for (int i = 0; i < 3; i++)
            {
                wForecastGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Border fc = new Border
                {
                    CornerRadius = new CornerRadius(11),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(8, 5, 8, 5),
                    Margin = new Thickness(i == 0 ? 0 : 3.5, 0, i == 2 ? 0 : 3.5, 0)
                };
                Grid fGrid = new Grid();
                fGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                fGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

                Grid fTopRow = new Grid();
                fTopRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                fTopRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                TextBlock fDay = new TextBlock { Text = i == 0 ? "Yarın" : "...", FontSize = 10.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
                StackPanel fRainStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                ContentControl fRainIcon = new ContentControl { Width = 9, Height = 9, Margin = new Thickness(0, 1, 2, 0), VerticalAlignment = VerticalAlignment.Center };
                fRainIcon.Content = WeatherIconFactory.CreateRaindrop(9, _palette.RainBrush);
                TextBlock fRainText = new TextBlock { Text = "%0", FontSize = 9, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
                fRainStack.Children.Add(fRainIcon);
                fRainStack.Children.Add(fRainText);
                Grid.SetColumn(fDay, 0);
                Grid.SetColumn(fRainStack, 1);
                fTopRow.Children.Add(fDay);
                fTopRow.Children.Add(fRainStack);
                Grid.SetRow(fTopRow, 0);
                fGrid.Children.Add(fTopRow);

                Grid fBotRow = new Grid { Margin = new Thickness(0, 3, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                fBotRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                fBotRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                ContentControl fIcon = new ContentControl { Width = 30, Height = 30, VerticalAlignment = VerticalAlignment.Center };
                fIcon.Content = WeatherIconFactory.Create("PartlyCloudy", 30);
                StackPanel fTempCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
                TextBlock fMaxTemp = new TextBlock { Text = "--°", FontSize = 13.5, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
                TextBlock fMinTemp = new TextBlock { Text = "--°", FontSize = 9.5, HorizontalAlignment = HorizontalAlignment.Right };
                fTempCol.Children.Add(fMaxTemp);
                fTempCol.Children.Add(fMinTemp);
                Grid.SetColumn(fIcon, 0);
                Grid.SetColumn(fTempCol, 1);
                fBotRow.Children.Add(fIcon);
                fBotRow.Children.Add(fTempCol);
                Grid.SetRow(fBotRow, 1);
                fGrid.Children.Add(fBotRow);

                fc.Child = fGrid;
                Grid.SetColumn(fc, i);
                wForecastGrid.Children.Add(fc);

                _wForecastCards[i] = fc;
                _wForecastDays[i] = fDay;
                _wForecastRainIcons[i] = fRainIcon;
                _wForecastRains[i] = fRainText;
                _wForecastIcons[i] = fIcon;
                _wForecastMaxTemps[i] = fMaxTemp;
                _wForecastMinTemps[i] = fMinTemp;
            }
            Grid.SetRow(wForecastGrid, 1);
            dailyRoot.Children.Add(wForecastGrid);

            _wDailyCard.Child = dailyRoot;
            Grid.SetRow(_wDailyCard, 2);
            wRightCol.Children.Add(_wDailyCard);

            Grid.SetColumn(wRightCol, 2);
            wTabGrid.Children.Add(wRightCol);
            AddTabView(1, wTabGrid);

            // ==========================================================
            // TAB 2: FULL SYSTEM MONITOR & OPTIMIZER
            // ==========================================================
            Grid sTabGrid = new Grid();
            sTabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(344) });
            sTabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            sTabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _sGaugesCard = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(12, 12, 12, 10) };
            Grid sLeftRoot = new Grid();
            sLeftRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sLeftRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });

            Grid sRingsGrid = new Grid { VerticalAlignment = VerticalAlignment.Center };
            sRingsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sRingsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sRingsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _cpuGauge = new CircularGaugeControl(68, 6.0, "CPU");
            _ramGauge = new CircularGaugeControl(68, 6.0, "RAM");
            _diskGauge = new CircularGaugeControl(68, 6.0, "Disk C:");
            Grid.SetColumn(_cpuGauge.Root, 0);
            Grid.SetColumn(_ramGauge.Root, 1);
            Grid.SetColumn(_diskGauge.Root, 2);
            sRingsGrid.Children.Add(_cpuGauge.Root);
            sRingsGrid.Children.Add(_ramGauge.Root);
            sRingsGrid.Children.Add(_diskGauge.Root);
            Grid.SetRow(sRingsGrid, 0);
            sLeftRoot.Children.Add(sRingsGrid);

            _sTelemetryPill = new Border { CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 6, 0, 0) };
            Grid sTelGrid = new Grid();
            sTelGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sTelGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sTelGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _sNetText = new TextBlock { Text = "↓ 0 KB/s  ↑ 0 KB/s", FontSize = 10.5, VerticalAlignment = VerticalAlignment.Center };
            _sFreeRamText = new TextBlock { Text = "Boş: -- GB", FontSize = 10.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            _sUptimeText = new TextBlock { Text = "0dk", FontSize = 10, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_sNetText, 0);
            Grid.SetColumn(_sFreeRamText, 1);
            Grid.SetColumn(_sUptimeText, 2);
            sTelGrid.Children.Add(_sNetText);
            sTelGrid.Children.Add(_sFreeRamText);
            sTelGrid.Children.Add(_sUptimeText);
            _sTelemetryPill.Child = sTelGrid;
            Grid.SetRow(_sTelemetryPill, 1);
            sLeftRoot.Children.Add(_sTelemetryPill);

            _sGaugesCard.Child = sLeftRoot;
            Grid.SetColumn(_sGaugesCard, 0);
            sTabGrid.Children.Add(_sGaugesCard);

            _sActionsCard = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(12, 11, 12, 11) };
            Grid sRightRoot = new Grid();
            sRightRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
            sRightRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            sRightRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });

            Grid sHdrRow = new Grid();
            sHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _sActionsHdr = new TextBlock { Text = "Sistem Bakımı", FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };

            StackPanel taskMgrInner = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _sTaskMgrIcon = WidgetBase.CreateMdl2Icon("\uE9D9", 10.5, Brushes.Gray);
            _sTaskMgrIcon.Margin = new Thickness(0, 0, 4, 0);
            _sTaskMgrLbl = new TextBlock { Text = "Görev Yön.", FontSize = 9.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            taskMgrInner.Children.Add(_sTaskMgrIcon);
            taskMgrInner.Children.Add(_sTaskMgrLbl);
            _sTaskMgrBtn = WidgetBase.CreateFlatButton(taskMgrInner, 7, new Thickness(6, 2, 6, 2));
            _sTaskMgrBtn.ToolTip = "Görev Yöneticisini Aç";
            _sTaskMgrBtn.Click += delegate(object s, RoutedEventArgs e) { StartProcess("taskmgr.exe", null); };
            AttachButtonHover(_sTaskMgrBtn, delegate() { return _palette.ButtonBackground; }, delegate() { return _palette.ButtonHover; });

            Grid.SetColumn(_sActionsHdr, 0);
            Grid.SetColumn(_sTaskMgrBtn, 1);
            sHdrRow.Children.Add(_sActionsHdr);
            sHdrRow.Children.Add(_sTaskMgrBtn);
            Grid.SetRow(sHdrRow, 0);
            sRightRoot.Children.Add(sHdrRow);

            StackPanel sBtnCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            StackPanel sOptAllInner = new StackPanel { Orientation = Orientation.Horizontal };
            _sOptAllIcon = WidgetBase.CreateMdl2Icon("\uE945", 13, Brushes.White);
            _sOptAllIcon.Margin = new Thickness(0, 0, 6, 0);
            _sOptAllLbl = new TextBlock { Text = "Hızlı Optimize Et", FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            sOptAllInner.Children.Add(_sOptAllIcon);
            sOptAllInner.Children.Add(_sOptAllLbl);
            _sOptAllBtn = WidgetBase.CreateFlatButton(sOptAllInner, 11, new Thickness(8, 0, 8, 0));
            _sOptAllBtn.Height = 36;
            _sOptAllBtn.Click += async delegate(object s, RoutedEventArgs e) { await TriggerOptimizeAllAsync(); };
            _sOptAllBtn.MouseEnter += delegate(object s, MouseEventArgs e) { _sOptAllBtn.Background = _palette.AccentHover; };
            _sOptAllBtn.MouseLeave += delegate(object s, MouseEventArgs e) { _sOptAllBtn.Background = _palette.AccentBrush; };

            _sOptRamLbl = new TextBlock { Text = "RAM Çalışma Alanını Temizle", FontSize = 11, FontWeight = FontWeights.SemiBold };
            _sOptRamBtn = WidgetBase.CreateFlatButton(_sOptRamLbl, 10, new Thickness(8, 0, 8, 0));
            _sOptRamBtn.Height = 31;
            _sOptRamBtn.Margin = new Thickness(0, 8, 0, 8);
            _sOptRamBtn.Click += async delegate(object s, RoutedEventArgs e) { await RunOptimizeRamAsync(); };
            _sOptRamBtn.MouseEnter += delegate(object s, MouseEventArgs e) { _sOptRamBtn.Background = _palette.ButtonHover; };
            _sOptRamBtn.MouseLeave += delegate(object s, MouseEventArgs e) { _sOptRamBtn.Background = _palette.ButtonBackground; };

            _sOptTempLbl = new TextBlock { Text = "Geçici Önbelleği Temizle", FontSize = 11, FontWeight = FontWeights.SemiBold };
            _sOptTempBtn = WidgetBase.CreateFlatButton(_sOptTempLbl, 10, new Thickness(8, 0, 8, 0));
            _sOptTempBtn.Height = 31;
            _sOptTempBtn.Click += async delegate(object s, RoutedEventArgs e) { await RunCleanTempAsync(); };
            _sOptTempBtn.MouseEnter += delegate(object s, MouseEventArgs e) { _sOptTempBtn.Background = _palette.ButtonHover; };
            _sOptTempBtn.MouseLeave += delegate(object s, MouseEventArgs e) { _sOptTempBtn.Background = _palette.ButtonBackground; };

            sBtnCol.Children.Add(_sOptAllBtn);
            sBtnCol.Children.Add(_sOptRamBtn);
            sBtnCol.Children.Add(_sOptTempBtn);
            Grid.SetRow(sBtnCol, 1);
            sRightRoot.Children.Add(sBtnCol);

            _sStatusBox = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(8, 5, 8, 5) };
            _sStatusText = new TextBlock { Text = "Tek tık bellek ve önbellek bakımı", FontSize = 10, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center };
            _sStatusBox.Child = _sStatusText;
            Grid.SetRow(_sStatusBox, 2);
            sRightRoot.Children.Add(_sStatusBox);

            _sActionsCard.Child = sRightRoot;
            Grid.SetColumn(_sActionsCard, 2);
            sTabGrid.Children.Add(_sActionsCard);
            AddTabView(2, sTabGrid);

            // ==========================================================
            // TAB 3: MICROSOFT TO DO SYNC + QUICK NOTES
            // ==========================================================
            Grid tTabGrid = new Grid();
            tTabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.12, GridUnitType.Star) });
            tTabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            tTabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.88, GridUnitType.Star) });

            _tTodoPanel = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(12, 10, 12, 10) };
            Grid tTodoRoot = new Grid();
            tTodoRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
            tTodoRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            tTodoRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            tTodoRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            tTodoRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });

            Grid tTodoHdrRow = new Grid();
            tTodoHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tTodoHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            tTodoHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel tHdrLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _tSyncDot = new Ellipse { Width = 7, Height = 7, Margin = new Thickness(0, 1, 6, 0) };
            _tTodoHdr = new TextBlock { Text = "Microsoft To Do", FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            tHdrLeft.Children.Add(_tSyncDot);
            tHdrLeft.Children.Add(_tTodoHdr);

            _tRefreshTodoIcon = WidgetBase.CreateMdl2Icon("\uE72C", 11, Brushes.Gray);
            _tRefreshTodoBtn = WidgetBase.CreateFlatButton(_tRefreshTodoIcon, 7, new Thickness(5, 3, 5, 3));
            _tRefreshTodoBtn.Background = Brushes.Transparent;
            _tRefreshTodoBtn.BorderBrush = Brushes.Transparent;
            _tRefreshTodoBtn.ToolTip = "Microsoft To Do görevlerini yenile";
            _tRefreshTodoBtn.Click += delegate(object s, RoutedEventArgs e) { FireAndForget(SyncMicrosoftToDoAsync(true), "RefreshTodoClick"); };

            _tOpenTodoAppIcon = WidgetBase.CreateMdl2Icon("\uE8A7", 11, Brushes.Gray);
            _tOpenTodoAppBtn = WidgetBase.CreateFlatButton(_tOpenTodoAppIcon, 7, new Thickness(5, 3, 5, 3));
            _tOpenTodoAppBtn.Margin = new Thickness(2, 0, 0, 0);
            _tOpenTodoAppBtn.Background = Brushes.Transparent;
            _tOpenTodoAppBtn.BorderBrush = Brushes.Transparent;
            _tOpenTodoAppBtn.ToolTip = "Microsoft To Do uygulamasını aç";
            _tOpenTodoAppBtn.Click += delegate(object s, RoutedEventArgs e) { LaunchMicrosoftToDo(); };

            Grid.SetColumn(tHdrLeft, 0);
            Grid.SetColumn(_tRefreshTodoBtn, 1);
            Grid.SetColumn(_tOpenTodoAppBtn, 2);
            tTodoHdrRow.Children.Add(tHdrLeft);
            tTodoHdrRow.Children.Add(_tRefreshTodoBtn);
            tTodoHdrRow.Children.Add(_tOpenTodoAppBtn);
            Grid.SetRow(tTodoHdrRow, 0);
            tTodoRoot.Children.Add(tTodoHdrRow);

            // Filter Pills: Günüm | Tümü | Yerel
            _tFilterTrack = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Padding = new Thickness(2), Margin = new Thickness(0, 3, 0, 2) };
            Grid filterGrid = new Grid();
            string[] filterNames = new string[] { "Günüm", "Tümü", "Yerel" };
            for (int i = 0; i < 3; i++)
            {
                int fIdx = i;
                filterGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                TextBlock flbl = new TextBlock { Text = filterNames[i], FontSize = 10, FontWeight = FontWeights.SemiBold };
                Button fbtn = WidgetBase.CreateFlatButton(flbl, 7, new Thickness(4, 2, 4, 2));
                fbtn.BorderThickness = new Thickness(0);
                fbtn.Click += delegate(object s, RoutedEventArgs e) { SetTodoFilter(fIdx); };
                Grid.SetColumn(fbtn, i);
                filterGrid.Children.Add(fbtn);
                _tFilterBtns[i] = fbtn;
                _tFilterLbls[i] = flbl;
            }
            _tFilterTrack.Child = filterGrid;
            Grid.SetRow(_tFilterTrack, 1);
            tTodoRoot.Children.Add(_tFilterTrack);

            // Local Add Input (visible when filter == Yerel)
            _tAddBoxBorder = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Padding = new Thickness(8, 3, 3, 3), Margin = new Thickness(0, 5, 0, 0), Visibility = Visibility.Collapsed };
            Grid addTodoGrid = new Grid();
            addTodoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            addTodoGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid newTodoWrap = new Grid();
            _newTodoBox = new TextBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontSize = 11.5, VerticalContentAlignment = VerticalAlignment.Center };
            _newTodoBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) AddTodoFromInput(); };
            _newTodoBox.TextChanged += delegate(object s, TextChangedEventArgs e)
            {
                _newTodoPlaceholder.Visibility = string.IsNullOrEmpty(_newTodoBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            };
            _newTodoPlaceholder = new TextBlock { Text = "Yeni yerel görev ekle...", FontSize = 11, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
            newTodoWrap.Children.Add(_newTodoPlaceholder);
            newTodoWrap.Children.Add(_newTodoBox);
            Grid.SetColumn(newTodoWrap, 0);
            addTodoGrid.Children.Add(newTodoWrap);

            _tAddTodoBtn = WidgetBase.CreateFlatButton(WidgetBase.CreateMdl2Icon("\uE710", 11, Brushes.White), 8, new Thickness(0));
            _tAddTodoBtn.Width = 24;
            _tAddTodoBtn.Height = 24;
            _tAddTodoBtn.Click += delegate(object s, RoutedEventArgs e) { AddTodoFromInput(); };
            Grid.SetColumn(_tAddTodoBtn, 1);
            addTodoGrid.Children.Add(_tAddTodoBtn);
            _tAddBoxBorder.Child = addTodoGrid;
            Grid.SetRow(_tAddBoxBorder, 2);
            tTodoRoot.Children.Add(_tAddBoxBorder);

            ScrollViewer todoScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 5, 0, 4) };
            _tTodoListPanel = new StackPanel();
            todoScroll.Content = _tTodoListPanel;
            Grid.SetRow(todoScroll, 3);
            tTodoRoot.Children.Add(todoScroll);

            _tTodoFooterRow = new Grid();
            _tTodoFooterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _tTodoFooterRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _tTodoFooter = new TextBlock { FontSize = 9.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            _tClearDoneLbl = new TextBlock { Text = "Tamamlananları Sil", FontSize = 9.5, FontWeight = FontWeights.SemiBold };
            _tClearDoneBtn = WidgetBase.CreateFlatButton(_tClearDoneLbl, 6, new Thickness(5, 1, 5, 1));
            _tClearDoneBtn.Background = Brushes.Transparent;
            _tClearDoneBtn.BorderBrush = Brushes.Transparent;
            _tClearDoneBtn.Click += delegate(object s, RoutedEventArgs e) { ClearCompletedTodos(); };
            Grid.SetColumn(_tTodoFooter, 0);
            Grid.SetColumn(_tClearDoneBtn, 1);
            _tTodoFooterRow.Children.Add(_tTodoFooter);
            _tTodoFooterRow.Children.Add(_tClearDoneBtn);
            Grid.SetRow(_tTodoFooterRow, 4);
            tTodoRoot.Children.Add(_tTodoFooterRow);

            _tTodoPanel.Child = tTodoRoot;
            Grid.SetColumn(_tTodoPanel, 0);
            tTabGrid.Children.Add(_tTodoPanel);

            // Right: Quick Notes
            _tNotePanel = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), Padding = new Thickness(12, 10, 12, 10) };
            Grid tNoteRoot = new Grid();
            tNoteRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(22) });
            tNoteRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            tNoteRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(26) });

            Grid tNoteHdrRow = new Grid();
            tNoteHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tNoteHdrRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _tNoteHdr = new TextBlock { Text = "Hızlı Not", FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            _tNoteCountText = new TextBlock { Text = "0 karakter", FontSize = 10, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_tNoteHdr, 0);
            Grid.SetColumn(_tNoteCountText, 1);
            tNoteHdrRow.Children.Add(_tNoteHdr);
            tNoteHdrRow.Children.Add(_tNoteCountText);
            Grid.SetRow(tNoteHdrRow, 0);
            tNoteRoot.Children.Add(tNoteHdrRow);

            _tNoteEditorBorder = new Border { CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(0, 5, 0, 6) };
            Grid noteEditGrid = new Grid();
            _noteBox = new TextBox
            {
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                FontSize = 11.5,
                VerticalContentAlignment = VerticalAlignment.Top
            };
            _notePlaceholder = new TextBlock { Text = "Hızlı notlarını buraya yaz...\nOtomatik kaydedilir.", FontSize = 11, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Top };
            noteEditGrid.Children.Add(_notePlaceholder);
            noteEditGrid.Children.Add(_noteBox);
            _tNoteEditorBorder.Child = noteEditGrid;
            Grid.SetRow(_tNoteEditorBorder, 1);
            tNoteRoot.Children.Add(_tNoteEditorBorder);

            StackPanel noteBtnsRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _tQrNoteLbl = new TextBlock { Text = "QR Gönder", FontSize = 10.5, FontWeight = FontWeights.SemiBold };
            _tQrNoteBtn = WidgetBase.CreateFlatButton(_tQrNoteLbl, 8, new Thickness(9, 3, 9, 3));
            _tQrNoteBtn.Margin = new Thickness(0, 0, 6, 0);
            _tQrNoteBtn.ToolTip = "Notu QR kod ile telefona aktar";
            _tQrNoteBtn.Click += delegate(object s, RoutedEventArgs e) { OpenQrBridge(_noteBox.Text); };
            AttachButtonHover(_tQrNoteBtn, delegate() { return _palette.ButtonBackground; }, delegate() { return _palette.ButtonHover; });

            _tCopyNoteLbl = new TextBlock { Text = "Kopyala", FontSize = 10.5, FontWeight = FontWeights.SemiBold };
            _tCopyNoteBtn = WidgetBase.CreateFlatButton(_tCopyNoteLbl, 8, new Thickness(9, 3, 9, 3));
            _tCopyNoteBtn.Margin = new Thickness(0, 0, 6, 0);
            _tCopyNoteBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                try
                {
                    if (!string.IsNullOrEmpty(_noteBox.Text))
                    {
                        Clipboard.SetText(_noteBox.Text);
                        _tCopyNoteLbl.Text = "Kopyalandı ✓";
                    }
                }
                catch { }
            };

            _tClearNoteLbl = new TextBlock { Text = "Temizle", FontSize = 10.5, FontWeight = FontWeights.SemiBold };
            _tClearNoteBtn = WidgetBase.CreateFlatButton(_tClearNoteLbl, 8, new Thickness(9, 3, 9, 3));
            _tClearNoteBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                _noteBox.Text = "";
                _settings.QuickNote = "";
                if (_saveSettings != null) _saveSettings();
                UpdateNotePlaceholderAndCount();
            };
            AttachButtonHover(_tCopyNoteBtn, delegate() { return _palette.ButtonBackground; }, delegate() { return _palette.ButtonHover; });
            AttachButtonHover(_tClearNoteBtn, delegate() { return _palette.ButtonBackground; }, delegate() { return _palette.ButtonHover; });

            noteBtnsRow.Children.Add(_tQrNoteBtn);
            noteBtnsRow.Children.Add(_tCopyNoteBtn);
            noteBtnsRow.Children.Add(_tClearNoteBtn);
            Grid.SetRow(noteBtnsRow, 2);
            tNoteRoot.Children.Add(noteBtnsRow);

            _tNotePanel.Child = tNoteRoot;
            Grid.SetColumn(_tNotePanel, 2);
            tTabGrid.Children.Add(_tNotePanel);
            AddTabView(3, tTabGrid);

            islandInner.Children.Add(_expandedLayer);
            _islandBorder.Child = islandInner;
            _islandHaloBorder.Child = _islandBorder;
            hostRoot.Children.Add(_islandHaloBorder);
            Content = hostRoot;

            // Mouse & Focus Hooks
            _islandBorder.MouseEnter += OnIslandMouseEnter;
            _islandBorder.MouseLeave += OnIslandMouseLeave;
            _islandBorder.MouseLeftButtonUp += OnIslandMouseLeftButtonUp;
            _islandBorder.PreviewMouseWheel += OnIslandPreviewMouseWheel;
            PreviewKeyDown += OnIslandPreviewKeyDown;
            _newTodoBox.LostKeyboardFocus += delegate(object s, KeyboardFocusChangedEventArgs e) { ScheduleLeaveCollapseIfNeeded(); };
            _noteBox.LostKeyboardFocus += delegate(object s, KeyboardFocusChangedEventArgs e) { ScheduleLeaveCollapseIfNeeded(); };

            // Timers (all heavy work runs off UI thread and skips when collapsed/hidden)
            _desktopRaiseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _desktopRaiseTimer.Tick += delegate(object s, EventArgs e)
            {
                _desktopRaiseTimer.Stop();
                if (!_settings.IslandTopmost) SyncZOrder();
            };

            _expandHoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
            _expandHoverTimer.Tick += delegate(object s, EventArgs e)
            {
                _expandHoverTimer.Stop();
                if (_islandBorder.IsMouseOver && !_isExpanded) ExpandIsland();
            };

            _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(340) };
            _collapseTimer.Tick += delegate(object s, EventArgs e)
            {
                _collapseTimer.Stop();
                if (!_islandBorder.IsMouseOver && !IsCollapseBlocked() && _isExpanded) CollapseIsland();
            };

            _timelineTickTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timelineTickTimer.Tick += delegate(object s, EventArgs e)
            {
                if (_isExpanded && _activeTab == 0 && _lastMedia != null && _lastMedia.IsPlaying && _lastMedia.SupportsTimeline)
                {
                    UpdateTimelineUI();
                }
            };

            _eqTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(420) };
            _eqTimer.Tick += delegate(object s, EventArgs e) { AnimateEqualizerBars(); };

            _statsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _statsTimer.Tick += delegate(object s, EventArgs e) { FireAndForget(RefreshStatsAsync(), "StatsTimer"); };
            _statsTimer.Start();

            _mediaTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2000) };
            _mediaTimer.Tick += delegate(object s, EventArgs e) { FireAndForget(PollMediaAsync(), "MediaTimer"); };
            _mediaTimer.Start();

            _volumeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(750) };
            _volumeTimer.Tick += delegate(object s, EventArgs e)
            {
                if (_isExpanded && _activeTab == 0 && !_userHidden && !_hiddenForFullscreen)
                {
                    SyncVolumeFromSystem();
                }
            };

            _volumeToastTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
            _volumeToastTimer.Tick += delegate(object s, EventArgs e)
            {
                _volumeToastTimer.Stop();
                HideCollapsedVolumeToast();
            };

            _wallpaperMsgResetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            _wallpaperMsgResetTimer.Tick += delegate(object s, EventArgs e)
            {
                _wallpaperMsgResetTimer.Stop();
                UpdateRainBadgeFromLatestWeather();
            };

            _wallpaperScheduleTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            _wallpaperScheduleTimer.Tick += delegate(object s, EventArgs e)
            {
                if (IsPreviewRun || !_settings.DailyWeatherWallpaper || _isLoadingWeather || _isApplyingWallpaper) return;
                string mode = string.IsNullOrWhiteSpace(_settings.WallpaperScheduleMode) ? "Hourly" : _settings.WallpaperScheduleMode;
                if (mode == "Hourly")
                {
                    string hourKey = DateTime.Now.ToString("yyyy-MM-dd-HH", CultureInfo.InvariantCulture);
                    if (!string.Equals(hourKey, _settings.LastWallpaperHourKey, StringComparison.Ordinal))
                    {
                        FireAndForget(RefreshWeatherAsync(false), "HourlyWallpaperTick");
                    }
                }
                else if (mode == "Daily")
                {
                    string today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    if (!string.Equals(today, _settings.LastWallpaperDate, StringComparison.Ordinal))
                    {
                        FireAndForget(RefreshWeatherAsync(false), "DailyWallpaperTick");
                    }
                }
            };
            _wallpaperScheduleTimer.Start();

            _weatherTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
            _weatherTimer.Tick += delegate(object s, EventArgs e) { FireAndForget(RefreshWeatherAsync(false), "WeatherTimer"); };
            _weatherTimer.Start();

            _todoSyncTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _todoSyncTimer.Tick += delegate(object s, EventArgs e) { FireAndForget(SyncMicrosoftToDoAsync(false), "TodoSyncTimer"); };
            _todoSyncTimer.Start();

            _fullscreenTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _fullscreenTimer.Tick += delegate(object s, EventArgs e)
            {
                CheckFullscreenAutoHide();
                UpdateOcclusionState();
            };
            _fullscreenTimer.Start();

            _noteSaveDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            _noteSaveDebounce.Tick += delegate(object s, EventArgs e)
            {
                _noteSaveDebounce.Stop();
                _settings.QuickNote = _noteBox.Text;
                if (_saveSettings != null) _saveSettings();
            };

            _statusResetTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
            _statusResetTimer.Tick += delegate(object s, EventArgs e)
            {
                _statusResetTimer.Stop();
                _sStatusText.Text = "Tek tık bellek ve önbellek bakımı";
                _sStatusText.Foreground = _palette.TextMuted;
                _ovQuickOptLbl.Text = "Hızlı Optimize Et";
            };

            _suppressNoteEvent = true;
            _noteBox.Text = _settings.QuickNote ?? "";
            _suppressNoteEvent = false;
            UpdateNotePlaceholderAndCount();
            _noteBox.TextChanged += delegate(object s, TextChangedEventArgs e)
            {
                if (_suppressNoteEvent) return;
                _tCopyNoteLbl.Text = "Kopyala";
                UpdateNotePlaceholderAndCount();
                _noteSaveDebounce.Stop();
                _noteSaveDebounce.Start();
            };

            SourceInitialized += OnWindowSourceInitialized;
            StateChanged += OnWindowStateChanged;
            Closing += OnWindowClosing;
            Loaded += OnWindowLoaded;
            Closed += OnWindowClosed;

            ApplyTheme(_basePalette);
            UpdateWallpaperButtonTooltip();
            SelectTab(0, false);

            if (_settings.IslandPinned)
            {
                ForceExpandForPreview(0);
                _volumeTimer.Start();
                _timelineTickTimer.Start();
            }
            else
            {
                _islandBorder.Opacity = GetTargetCollapsedOpacity();
            }
        }

        private static async void FireAndForget(Task task, string context)
        {
            if (task == null) return;
            try
            {
                await task;
            }
            catch (Exception ex)
            {
                NativeDesktop.AppendErrorLog(context, ex);
            }
        }

        private void AddTabView(int index, UIElement view)
        {
            TranslateTransform tt = new TranslateTransform(0, 0);
            view.RenderTransform = tt;
            view.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
            _tabViews[index] = view;
            _tabTransforms[index] = tt;
            _tabViewport.Children.Add(view);
        }

        private void AddOverviewShortcut(UniformGrid parent, int idx, string shortLabel, string toolTip, string glyph, string hexColor, Action onClick)
        {
            Border circle = new Border
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hexColor)),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            circle.Child = WidgetBase.CreateMdl2Icon(glyph, 10, Brushes.White);

            TextBlock lbl = new TextBlock
            {
                Text = shortLabel,
                FontSize = 8,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            StackPanel st = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            st.Children.Add(circle);
            st.Children.Add(lbl);

            Button btn = WidgetBase.CreateFlatButton(st, 8, new Thickness(0));
            btn.Background = Brushes.Transparent;
            btn.BorderBrush = Brushes.Transparent;
            btn.HorizontalAlignment = HorizontalAlignment.Stretch;
            btn.VerticalAlignment = VerticalAlignment.Stretch;
            btn.ToolTip = toolTip;
            btn.Click += delegate(object s, RoutedEventArgs e) { onClick(); };

            Border tile = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Margin = new Thickness(1.5) };
            tile.Child = btn;
            tile.MouseEnter += delegate(object s, MouseEventArgs e) { tile.Background = _palette.ButtonHover; };
            tile.MouseLeave += delegate(object s, MouseEventArgs e) { tile.Background = _palette.InputBackground; };

            parent.Children.Add(tile);
            _ovShortcutTiles[idx] = tile;
            _ovShortcutLbls[idx] = lbl;
        }

        private void OnWindowSourceInitialized(object sender, EventArgs e)
        {
            _isInitializedNative = true;
            NativeDesktop.ApplyToolWindowStyle(this);
            SyncZOrder();

            IntPtr hwnd = GetHwnd();
            _hwndSource = HwndSource.FromHwnd(hwnd);
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProcHook);
            }
            if (!IsPreviewRun)
            {
                NativeDesktop.RegisterHotKey(hwnd, OcrHotkeyId, NativeDesktop.MOD_ALT | NativeDesktop.MOD_SHIFT, NativeDesktop.VK_S);
                NativeDesktop.RegisterHotKey(hwnd, AssistantHotkeyId, NativeDesktop.MOD_ALT | NativeDesktop.MOD_SHIFT, NativeDesktop.VK_A);
                StartOrSyncWakeListener();
            }

            _desktopWatcher = new NativeDesktop.DesktopForegroundWatcher(delegate()
            {
                if (!_settings.IslandTopmost && Dispatcher != null)
                {
                    Dispatcher.BeginInvoke(new Action(delegate()
                    {
                        _desktopRaiseTimer.Stop();
                        _desktopRaiseTimer.Start();
                    }));
                }
            });
        }

        private IntPtr WndProcHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeDesktop.WM_HOTKEY)
            {
                int id = wParam.ToInt32();
                if (id == OcrHotkeyId)
                {
                    StartScreenOcrCapture();
                    handled = true;
                }
                else if (id == AssistantHotkeyId)
                {
                    OpenAssistant(true, null);
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        private void OnWindowStateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                WindowState = WindowState.Normal;
                SyncZOrder();
            }
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!AllowExit)
            {
                e.Cancel = true;
                SetUserHidden(true);
            }
        }

        private async void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            try
            {
                SyncZOrder();
                SyncVolumeFromSystem();
                await RefreshStatsAsync();
                if (IsPreviewRun)
                {
                    LoadPrivacySafePreviewData();
                }
                else
                {
                    await SyncMicrosoftToDoAsync(true);
                }
                await RefreshWeatherAsync(string.IsNullOrWhiteSpace(_settings.CityName));
                if (!_previewSpotifyMode && !IsPreviewRun)
                {
                    await PollMediaAsync();
                }
            }
            catch (Exception ex)
            {
                NativeDesktop.AppendErrorLog("OnWindowLoaded", ex);
            }
        }

        private void LoadPrivacySafePreviewData()
        {
            MsTodoSyncResult sample = new MsTodoSyncResult();
            sample.Available = true;
            sample.SyncedAt = DateTime.Now;
            sample.Tasks.Add(new MsTodoTask { LocalId = "preview1", Subject = "Günlük planı gözden geçir", FolderName = "Görevler", IsMyDay = true, IsImportant = true });
            sample.Tasks.Add(new MsTodoTask { LocalId = "preview2", Subject = "Kısa bir mola ver", FolderName = "Görevler", IsMyDay = true });
            _msTodoResult = sample;

            _suppressNoteEvent = true;
            _noteBox.Text = "";
            _suppressNoteEvent = false;
            UpdateNotePlaceholderAndCount();
            RebuildTodos();
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            if (!IsPreviewRun)
            {
                try { NativeDesktop.UnregisterHotKey(GetHwnd(), OcrHotkeyId); } catch { }
                try { NativeDesktop.UnregisterHotKey(GetHwnd(), AssistantHotkeyId); } catch { }
            }
            if (_hwndSource != null)
            {
                try { _hwndSource.RemoveHook(WndProcHook); } catch { }
                _hwndSource = null;
            }
            if (_wakeListener != null)
            {
                try { _wakeListener.Stop(); } catch { }
                _wakeListener = null;
            }
            if (_assistantWindow != null)
            {
                try { _assistantWindow.Close(); } catch { }
                _assistantWindow = null;
            }
            TurkishTtsService.StopSpeaking();
            if (_qrWindow != null)
            {
                try { _qrWindow.Close(); } catch { }
                _qrWindow = null;
            }
            if (_desktopWatcher != null)
            {
                _desktopWatcher.Stop();
                _desktopWatcher = null;
            }
        }

        public IntPtr GetHwnd()
        {
            return new WindowInteropHelper(this).Handle;
        }

        public void SyncZOrder()
        {
            SyncZOrder(false);
        }

        public void SyncZOrder(bool force)
        {
            if (!_isInitializedNative) return;
            DateTime now = DateTime.UtcNow;
            if (!force && (now - _lastZOrderSyncUtc).TotalMilliseconds < 180) return;
            _lastZOrderSyncUtc = now;
            NativeDesktop.PlaceAboveDesktop(this, _settings.IslandTopmost, null);
        }

        public void WakeAndShow()
        {
            _isOccludedByApp = false;
            if (_userHidden) SetUserHidden(false);
            if (_hiddenForFullscreen)
            {
                _hiddenForFullscreen = false;
                UpdateEffectiveVisibility();
            }
            RecenterOnScreen();
            SyncZOrder(true);
            if (!_isExpanded) ExpandIsland();
        }

        private void SchedulePostWallpaperZOrderSync()
        {
            SyncZOrder(true);
            DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
            t.Tick += delegate(object s, EventArgs e)
            {
                t.Stop();
                SyncZOrder(true);
            };
            t.Start();
        }

        public void RecenterOnScreen()
        {
            Left = Math.Round((SystemParameters.PrimaryScreenWidth - HostWidth) / 2.0);
            Top = 0;
        }

        public void SetUserHidden(bool hidden)
        {
            _userHidden = hidden;
            UpdateEffectiveVisibility();
        }

        public void SetTopmostMode(bool topmost)
        {
            _settings.IslandTopmost = topmost;
            if (!topmost) _hiddenForFullscreen = false;
            UpdateEffectiveVisibility();
            SyncZOrder();
        }

        public void SetAutoHideFullscreen(bool autoHide)
        {
            _settings.AutoHideFullscreen = autoHide;
            if (!autoHide)
            {
                _hiddenForFullscreen = false;
                UpdateEffectiveVisibility();
            }
            else
            {
                CheckFullscreenAutoHide();
            }
        }

        public void SetSpotifyDynamicTheme(bool enabled)
        {
            _settings.SpotifyDynamicTheme = enabled;
            if (enabled) _spotifyThemeManualBypass = false;
            if (!enabled && _spotifyDynamicActive)
            {
                _spotifyDynamicActive = false;
                ApplyTheme(_basePalette);
            }
            else if (enabled && _lastMedia != null && _lastMedia.IsSpotify && _lastMedia.IsPlaying)
            {
                ApplySpotifyDynamicThemeFromTrack(_lastMedia);
            }
        }

        public void SetBaseTheme(string themeKey)
        {
            _settings.Theme = themeKey;
            _basePalette = ThemeManager.GetPalette(themeKey);
            if (_spotifyDynamicActive || (_lastMedia != null && _lastMedia.IsSpotify && _lastMedia.IsPlaying))
            {
                _spotifyThemeManualBypass = true;
                _spotifyDynamicActive = false;
            }
            ApplyTheme(_basePalette);
        }

        public void SetIslandOpacity(double opacity)
        {
            _settings.Opacity = Math.Max(0.55, Math.Min(1.0, opacity));
            _islandBorder.Opacity = _isExpanded ? _settings.Opacity : GetTargetCollapsedOpacity();
        }

        public void SetPinned(bool pinned)
        {
            _settings.IslandPinned = pinned;
            if (_saveSettings != null) _saveSettings();
            UpdatePinVisuals();
            if (pinned && !_isExpanded) ExpandIsland();
            else if (!pinned && !_islandBorder.IsMouseOver && _isExpanded) CollapseIsland();
        }

        public void ExpandToTab(int tabIndex)
        {
            if (!_isExpanded) ExpandIsland();
            SelectTab(tabIndex, true);
        }

        public void ForceExpandForPreview(int tabIndex)
        {
            _expandHoverTimer.Stop();
            _collapseTimer.Stop();
            _volumeToastTimer.Stop();
            _isExpanded = true;
            _islandBorder.BeginAnimation(WidthProperty, null);
            _islandBorder.BeginAnimation(HeightProperty, null);
            _islandBorder.BeginAnimation(OpacityProperty, null);
            _islandBorder.Width = ExpandedWidth;
            _islandBorder.Height = ExpandedHeight;
            _islandBorder.CornerRadius = new CornerRadius(24);
            _islandHaloBorder.CornerRadius = new CornerRadius(25.5);
            _islandBorder.Opacity = _settings.Opacity;
            _collapsedVolumeOverlay.Visibility = Visibility.Collapsed;
            _collapsedLayer.Visibility = Visibility.Collapsed;
            _collapsedLayer.Opacity = 0;
            _expandedLayer.Visibility = Visibility.Visible;
            _expandedLayer.Opacity = 1;
            _expandedTransform.Y = 0;
            SelectTab(tabIndex, false);
        }

        public void ForceCollapsedForPreview()
        {
            _expandHoverTimer.Stop();
            _collapseTimer.Stop();
            _volumeToastTimer.Stop();
            _isExpanded = false;
            _islandBorder.BeginAnimation(WidthProperty, null);
            _islandBorder.BeginAnimation(HeightProperty, null);
            _islandBorder.BeginAnimation(OpacityProperty, null);
            _islandBorder.Width = GetTargetCollapsedWidth();
            _islandBorder.Height = CollapsedHeight;
            _islandBorder.CornerRadius = new CornerRadius(20);
            _islandHaloBorder.CornerRadius = new CornerRadius(21.5);
            _islandBorder.Opacity = GetTargetCollapsedOpacity();
            _expandedLayer.Visibility = Visibility.Collapsed;
            _expandedLayer.Opacity = 0;
            _collapsedVolumeOverlay.Visibility = Visibility.Collapsed;
            _collapsedLayer.Visibility = Visibility.Visible;
            _collapsedLayer.Opacity = 1;
        }

        public async Task RunSpotifyThemeStressTestAsync()
        {
            try
            {
                _previewSpotifyMode = true;
                await Task.Delay(500);

                byte[] art1 = BuildSampleAlbumArtBytes();
                MediaTrackInfo sim1 = new MediaTrackInfo
                {
                    Title = "Blinding Lights",
                    Artist = "The Weeknd — After Hours",
                    SourceName = "Spotify",
                    IsSpotify = true,
                    IsPlaying = true,
                    HasMedia = true,
                    IsShuffleActive = true,
                    RepeatMode = 1,
                    Position = TimeSpan.FromSeconds(45),
                    Duration = TimeSpan.FromSeconds(200),
                    TimelineUpdatedAt = DateTimeOffset.Now,
                    SupportsTimeline = true,
                    ThumbnailBytes = art1
                };
                ApplyMediaInfoToUI(sim1);
                ExpandIsland();
                await Task.Delay(450);

                // Second track with distinct warm magenta/coral art to test re-theming
                byte[] art2 = BuildWarmAlbumArtBytes();
                MediaTrackInfo sim2 = new MediaTrackInfo
                {
                    Title = "Midnight City",
                    Artist = "M83 — Hurry Up, We're Dreaming",
                    SourceName = "Spotify",
                    IsSpotify = true,
                    IsPlaying = true,
                    HasMedia = true,
                    IsShuffleActive = false,
                    RepeatMode = 2,
                    Position = TimeSpan.FromSeconds(88),
                    Duration = TimeSpan.FromSeconds(243),
                    TimelineUpdatedAt = DateTimeOffset.Now,
                    SupportsTimeline = true,
                    ThumbnailBytes = art2
                };
                ApplyMediaInfoToUI(sim2);
                SelectTab(1, true);
                await Task.Delay(250);
                SelectTab(2, true);
                await Task.Delay(250);
                SelectTab(3, true);
                await Task.Delay(250);
                SelectTab(0, true);
                await Task.Delay(250);

                // Pause Spotify -> revert to LightFrosted -> Play again
                sim2.IsPlaying = false;
                ApplyMediaInfoToUI(sim2);
                await Task.Delay(250);
                sim2.IsPlaying = true;
                ApplyMediaInfoToUI(sim2);
                await Task.Delay(250);
                CollapseIsland();
            }
            catch (Exception ex)
            {
                NativeDesktop.AppendErrorLog("StressTest", ex);
            }
        }

        private static byte[] BuildWarmAlbumArtBytes()
        {
            using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(64, 64))
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
            using (System.Drawing.Drawing2D.LinearGradientBrush br = new System.Drawing.Drawing2D.LinearGradientBrush(
                new System.Drawing.Point(0, 0),
                new System.Drawing.Point(64, 64),
                System.Drawing.Color.FromArgb(236, 72, 153),
                System.Drawing.Color.FromArgb(139, 92, 246)))
            using (MemoryStream ms = new MemoryStream())
            {
                g.FillRectangle(br, 0, 0, 64, 64);
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                return ms.ToArray();
            }
        }

        public void ForcePreviewSpotify()
        {
            _previewSpotifyMode = true;

            byte[] sampleArt = BuildSampleAlbumArtBytes();
            MediaTrackInfo sim = new MediaTrackInfo();
            sim.Title = "Blinding Lights";
            sim.Artist = "The Weeknd — After Hours";
            sim.SourceName = "Spotify";
            sim.IsSpotify = true;
            sim.IsPlaying = true;
            sim.HasMedia = true;
            sim.IsShuffleActive = true;
            sim.RepeatMode = 1;
            sim.Position = TimeSpan.FromSeconds(102);
            sim.Duration = TimeSpan.FromSeconds(200);
            sim.TimelineUpdatedAt = DateTimeOffset.Now;
            sim.SupportsTimeline = true;
            sim.ThumbnailBytes = sampleArt;

            ApplyMediaInfoToUI(sim);
            ForceExpandForPreview(0);
        }

        private static byte[] BuildSampleAlbumArtBytes()
        {
            using (System.Drawing.Bitmap bmp = new System.Drawing.Bitmap(64, 64))
            using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(bmp))
            using (System.Drawing.Drawing2D.LinearGradientBrush br = new System.Drawing.Drawing2D.LinearGradientBrush(
                new System.Drawing.Point(0, 0),
                new System.Drawing.Point(64, 64),
                System.Drawing.Color.FromArgb(29, 185, 84),
                System.Drawing.Color.FromArgb(14, 116, 144)))
            using (MemoryStream ms = new MemoryStream())
            {
                g.FillRectangle(br, 0, 0, 64, 64);
                using (System.Drawing.SolidBrush orb = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(160, 16, 185, 129)))
                {
                    g.FillEllipse(orb, 14, 14, 36, 36);
                }
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                return ms.ToArray();
            }
        }

        private void CheckFullscreenAutoHide()
        {
            if (!_settings.IslandTopmost || !_settings.AutoHideFullscreen || _userHidden)
            {
                if (_hiddenForFullscreen)
                {
                    _hiddenForFullscreen = false;
                    UpdateEffectiveVisibility();
                }
                return;
            }

            bool fs = NativeDesktop.IsForegroundFullscreen(GetHwnd());
            if (fs != _hiddenForFullscreen)
            {
                _hiddenForFullscreen = fs;
                UpdateEffectiveVisibility();
            }
        }

        private void UpdateOcclusionState()
        {
            if (_settings.IslandTopmost || _isExpanded || IsPreviewRun || _userHidden || _hiddenForFullscreen)
            {
                _isOccludedByApp = false;
                return;
            }

            double pillW = _islandBorder.Width > 0 ? _islandBorder.Width : CollapsedIdleWidth;
            int pillLeft = (int)Math.Round(Left + (HostWidth - pillW) / 2.0);
            int pillTop = 8;
            int pillRight = pillLeft + (int)Math.Round(pillW);
            int pillBottom = 48;

            bool occluded = NativeDesktop.IsScreenRectCoveredByForeground(GetHwnd(), pillLeft, pillTop, pillRight, pillBottom);
            if (occluded == _isOccludedByApp) return;

            _isOccludedByApp = occluded;
            if (occluded)
            {
                if (_eqTimer.IsEnabled) _eqTimer.Stop();
            }
            else
            {
                if (_lastMedia != null && _lastMedia.HasMedia && _lastMedia.IsPlaying && IsVisible && !_eqTimer.IsEnabled)
                {
                    _eqTimer.Start();
                }
                FireAndForget(RefreshStatsAsync(), "ResumeStats");
                FireAndForget(PollMediaAsync(), "ResumeMedia");
            }
        }

        private void UpdateEffectiveVisibility()
        {
            bool shouldShow = !_userHidden && !_hiddenForFullscreen;
            if (shouldShow && !IsVisible)
            {
                Show();
                SyncZOrder();
            }
            else if (!shouldShow && IsVisible)
            {
                Hide();
            }
        }

        private double GetTargetCollapsedWidth()
        {
            if (_lastMedia != null && _lastMedia.HasMedia && _lastMedia.IsPlaying) return CollapsedMediaWidth;
            return CollapsedIdleWidth;
        }

        private double GetTargetCollapsedOpacity()
        {
            return Math.Max(0.76, _settings.Opacity - 0.05);
        }

        private bool IsCollapseBlocked()
        {
            return _settings.IslandPinned ||
                   _isOptimizing ||
                   _isDraggingSlider ||
                   _cityInput.IsKeyboardFocusWithin ||
                   _newTodoBox.IsKeyboardFocusWithin ||
                   _noteBox.IsKeyboardFocusWithin;
        }

        private void ScheduleLeaveCollapseIfNeeded()
        {
            if (!_islandBorder.IsMouseOver && !IsCollapseBlocked() && _isExpanded)
            {
                _collapseTimer.Stop();
                _collapseTimer.Start();
            }
        }

        private static bool IsInsideScrollOrTextInput(DependencyObject current)
        {
            while (current != null)
            {
                if (current is ScrollViewer || current is TextBoxBase)
                {
                    return true;
                }
                if (current is Visual || current is System.Windows.Media.Media3D.Visual3D)
                {
                    current = VisualTreeHelper.GetParent(current);
                }
                else
                {
                    current = LogicalTreeHelper.GetParent(current);
                }
            }
            return false;
        }

        private static void AttachButtonHover(Button btn, Func<Brush> normalBg, Func<Brush> hoverBg)
        {
            if (btn == null) return;
            btn.MouseEnter += delegate(object s, MouseEventArgs e)
            {
                if (btn.IsEnabled) btn.Background = hoverBg();
            };
            btn.MouseLeave += delegate(object s, MouseEventArgs e)
            {
                btn.Background = normalBg();
            };
        }

        private void OnIslandPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && _isExpanded)
            {
                if (_wCitySearchRow.Visibility == Visibility.Visible)
                {
                    ToggleCitySearch(false);
                    e.Handled = true;
                    return;
                }
                Keyboard.ClearFocus();
                if (!_settings.IslandPinned && !_isOptimizing)
                {
                    CollapseIsland();
                }
                e.Handled = true;
            }
        }

        private void OnIslandPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            DependencyObject src = e.OriginalSource as DependencyObject;
            if (IsInsideScrollOrTextInput(src))
            {
                return;
            }

            int curVol;
            bool muted;
            AudioVolumeController.GetVolumeState(out curVol, out muted);
            int delta = e.Delta > 0 ? 4 : -4;
            int nextVol = Math.Max(0, Math.Min(100, curVol + delta));

            _lastUserVolumeChangeUtc = DateTime.UtcNow;
            AudioVolumeController.SetVolumePercent(nextVol);

            _isUpdatingSlider = true;
            try
            {
                _ovVolumeSlider.Value = nextVol;
                _ovVolPctText.Text = nextVol == 0 ? "Sessiz" : ("%" + nextVol);
                _ovMuteIcon.Text = nextVol == 0 ? "\uE74F" : "\uE767";
            }
            finally
            {
                _isUpdatingSlider = false;
            }

            if (!_isExpanded)
            {
                ShowCollapsedVolumeToast(nextVol, nextVol == 0);
            }
            e.Handled = true;
        }

        private void ShowCollapsedVolumeToast(int vol, bool muted)
        {
            _collapsedIdlePanel.Visibility = Visibility.Collapsed;
            _collapsedMediaPanel.Visibility = Visibility.Collapsed;
            _collapsedVolumeOverlay.Visibility = Visibility.Visible;

            _pillVolToastIcon.Text = (muted || vol == 0) ? "\uE74F" : "\uE767";
            _pillVolToastText.Text = muted ? "Sessiz" : ("Ses %" + vol);
            _pillVolToastTrack.Visibility = Visibility.Visible;
            double w = _pillVolToastTrack.Width > 0 ? _pillVolToastTrack.Width : 96.0;
            _pillVolToastFill.Width = (muted || vol <= 0) ? 0.0 : Math.Max(4.0, (vol / 100.0) * w);

            _volumeToastTimer.Stop();
            _volumeToastTimer.Start();
        }

        private void ShowCollapsedInfoToast(string glyph, string message)
        {
            _collapsedIdlePanel.Visibility = Visibility.Collapsed;
            _collapsedMediaPanel.Visibility = Visibility.Collapsed;
            _collapsedVolumeOverlay.Visibility = Visibility.Visible;

            _pillVolToastIcon.Text = glyph;
            _pillVolToastText.Text = message;
            _pillVolToastTrack.Visibility = Visibility.Collapsed;

            _volumeToastTimer.Stop();
            _volumeToastTimer.Start();
        }

        private void HideCollapsedVolumeToast()
        {
            _collapsedVolumeOverlay.Visibility = Visibility.Collapsed;
            _pillVolToastTrack.Visibility = Visibility.Visible;
            bool showMediaPill = _lastMedia != null && _lastMedia.HasMedia && _lastMedia.IsPlaying;
            _collapsedMediaPanel.Visibility = showMediaPill ? Visibility.Visible : Visibility.Collapsed;
            _collapsedIdlePanel.Visibility = showMediaPill ? Visibility.Collapsed : Visibility.Visible;
        }

        public async void StartScreenOcrCapture()
        {
            if (_isCapturingOcr) return;
            _isCapturingOcr = true;
            try
            {
                if (_isExpanded) CollapseIsland();
                _islandBorder.BeginAnimation(OpacityProperty, null);
                _islandBorder.Opacity = 0;
                await Task.Delay(150);

                System.Drawing.Rectangle bounds = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
                System.Drawing.Bitmap fullScreen = new System.Drawing.Bitmap(bounds.Width, bounds.Height);
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(fullScreen))
                {
                    g.CopyFromScreen(bounds.X, bounds.Y, 0, 0, bounds.Size);
                }

                _islandBorder.Opacity = _isExpanded ? _settings.Opacity : GetTargetCollapsedOpacity();

                ScreenOcrOverlayWindow overlay = new ScreenOcrOverlayWindow(fullScreen, async delegate(System.Drawing.Bitmap crop)
                {
                    if (crop == null)
                    {
                        _isCapturingOcr = false;
                        return;
                    }
                    try
                    {
                        string text = await OcrService.RecognizeBitmapAsync(crop);
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            Clipboard.SetText(text);
                            ShowCollapsedInfoToast("\uE8C1", string.Format("✓ OCR kopyalandı ({0} kar.)", text.Length));
                        }
                        else
                        {
                            ShowCollapsedInfoToast("\uE8C1", "Metin bulunamadı");
                        }
                    }
                    catch (Exception ex)
                    {
                        NativeDesktop.AppendErrorLog("ScreenOcrRecognize", ex);
                        ShowCollapsedInfoToast("\uE8C1", "OCR okunamadı");
                    }
                    finally
                    {
                        try { crop.Dispose(); } catch { }
                        _isCapturingOcr = false;
                    }
                });
                overlay.Show();
            }
            catch (Exception ex)
            {
                _islandBorder.Opacity = _isExpanded ? _settings.Opacity : GetTargetCollapsedOpacity();
                _isCapturingOcr = false;
                NativeDesktop.AppendErrorLog("StartScreenOcrCapture", ex);
            }
        }

        public void OpenQrBridge(string initialText)
        {
            try
            {
                if (_qrWindow != null)
                {
                    if (!string.IsNullOrWhiteSpace(initialText)) _qrWindow.SetSharedText(initialText);
                    _qrWindow.Activate();
                    return;
                }

                _qrWindow = new QrBridgeWindow(_palette, initialText, delegate(string fromPhone)
                {
                    try
                    {
                        if (!string.IsNullOrWhiteSpace(fromPhone))
                        {
                            Clipboard.SetText(fromPhone);
                            ShowCollapsedInfoToast("\uED14", "✓ Telefondan panoya alındı");
                        }
                    }
                    catch { }
                });
                _qrWindow.Closed += delegate(object s, EventArgs e) { _qrWindow = null; };
                _qrWindow.Show();
                _qrWindow.Activate();
            }
            catch (Exception ex)
            {
                NativeDesktop.AppendErrorLog("OpenQrBridge", ex);
            }
        }

        public void SetWakeWordEnabled(bool enabled)
        {
            _settings.AssistantWakeWordEnabled = enabled;
            if (_saveSettings != null) _saveSettings();
            StartOrSyncWakeListener();
            ShowCollapsedInfoToast("\uE720", enabled ? "\"Hey Google / Hey Aura\" açık" : "Sesli uyandırma kapalı");
        }

        private void StartOrSyncWakeListener()
        {
            try
            {
                if (_settings.AssistantWakeWordEnabled && !IsPreviewRun)
                {
                    if (_wakeListener == null) _wakeListener = new WakeWordListener();
                    if (!_wakeListener.IsRunning)
                    {
                        _wakeListener.Start(delegate(string cmd)
                        {
                            if (Dispatcher != null)
                            {
                                Dispatcher.BeginInvoke(new Action(delegate()
                                {
                                    OpenAssistant(string.IsNullOrWhiteSpace(cmd), cmd);
                                }));
                            }
                        });
                    }
                    if (_assistantWindow == null) _wakeListener.Resume();
                }
                else if (_wakeListener != null)
                {
                    _wakeListener.Stop();
                }
            }
            catch (Exception ex)
            {
                NativeDesktop.AppendErrorLog("StartOrSyncWakeListener", ex);
            }
        }

        public void OpenAssistant(bool startListening, string initialPrompt)
        {
            try
            {
                if (_wakeListener != null) _wakeListener.Pause();

                if (_assistantWindow != null)
                {
                    _assistantWindow.Activate();
                    _assistantWindow.StartExternalQuery(startListening, initialPrompt);
                    return;
                }

                AssistantCommandContext ctx = new AssistantCommandContext
                {
                    StartOcr = delegate() { StartScreenOcrCapture(); },
                    OpenQrBridge = delegate(string txt) { OpenQrBridge(txt); },
                    AppendQuickNote = delegate(string txt)
                    {
                        if (string.IsNullOrWhiteSpace(txt)) return;
                        string cur = _noteBox.Text ?? "";
                        string next = string.IsNullOrWhiteSpace(cur) ? txt : (cur.TrimEnd() + "\r\n• " + txt);
                        _noteBox.Text = next;
                        _settings.QuickNote = next;
                        if (_saveSettings != null) _saveSettings();
                        UpdateNotePlaceholderAndCount();
                    },
                    TriggerOptimize = async delegate()
                    {
                        await TriggerOptimizeAllAsync();
                        return new OptimizeReport { SummaryText = "Sistem RAM ve önbellek optimizasyonu tamamlandı." };
                    },
                    TriggerWallpaperChange = async delegate()
                    {
                        await ApplyWeatherWallpaperAsync(null, true);
                    },
                    GetWeatherSummary = delegate()
                    {
                        if (_latestWeather == null) return "Hava durumu bilgisi henüz güncellenmedi.";
                        return string.Format("{0}: {1}°C (hissedilen {2}°C), {3}, yağmur olasılığı %{4}.",
                            _latestWeather.CityName, _latestWeather.Temperature, _latestWeather.ApparentTemperature,
                            _latestWeather.ConditionText, _latestWeather.RainProbability);
                    },
                    GetSystemStatsSummary = delegate()
                    {
                        if (_lastStats == null) return "Sistem verileri henüz toplanmadı.";
                        return string.Format("CPU %{0}, RAM %{1} (boş {2:F1} GB), Disk C %{3} ({4:F0} GB boş).",
                            _lastStats.CpuPercent, _lastStats.RamPercent, _lastStats.RamFreeGb,
                            _lastStats.DiskPercent, _lastStats.DiskFreeGb);
                    },
                    ShowToast = delegate(string g, string m) { ShowCollapsedInfoToast(g, m); },
                    LaunchSpotify = delegate() { LaunchSpotify(); },
                    LaunchChrome = delegate() { LaunchChrome(); },
                    LaunchToDo = delegate() { LaunchMicrosoftToDo(); }
                };

                _assistantWindow = new AssistantWindow(_settings, _palette, ctx, _saveSettings, delegate(bool wakeEnabled)
                {
                    SetWakeWordEnabled(wakeEnabled);
                });
                _assistantWindow.Closed += delegate(object s, EventArgs e)
                {
                    _assistantWindow = null;
                    if (_wakeListener != null && _settings.AssistantWakeWordEnabled)
                    {
                        _wakeListener.Resume();
                    }
                };
                _assistantWindow.Show();
                _assistantWindow.Activate();
                _assistantWindow.StartExternalQuery(startListening, initialPrompt);
            }
            catch (Exception ex)
            {
                NativeDesktop.AppendErrorLog("OpenAssistant", ex);
            }
        }

        private void OnIslandMouseEnter(object sender, MouseEventArgs e)
        {
            _collapseTimer.Stop();
            if (!_isExpanded)
            {
                _expandHoverTimer.Stop();
                _expandHoverTimer.Start();
            }
        }

        private void OnIslandMouseLeave(object sender, MouseEventArgs e)
        {
            _expandHoverTimer.Stop();
            if (_isExpanded && !IsCollapseBlocked())
            {
                _collapseTimer.Stop();
                _collapseTimer.Start();
            }
        }

        private void OnIslandMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isExpanded)
            {
                _expandHoverTimer.Stop();
                ExpandIsland();
            }
        }

        private void ExpandIsland()
        {
            if (_isExpanded) return;
            _isExpanded = true;
            _isOccludedByApp = false;
            if (_eqTimer.IsEnabled) _eqTimer.Stop();
            if (_volumeToastTimer.IsEnabled) _volumeToastTimer.Stop();
            HideCollapsedVolumeToast();
            _islandBorder.CornerRadius = new CornerRadius(24);
            _islandHaloBorder.CornerRadius = new CornerRadius(25.5);

            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            _islandBorder.BeginAnimation(WidthProperty, new DoubleAnimation(ExpandedWidth, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
            _islandBorder.BeginAnimation(HeightProperty, new DoubleAnimation(ExpandedHeight, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
            _islandBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(_settings.Opacity, TimeSpan.FromMilliseconds(180)));

            DoubleAnimation colFade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(90));
            colFade.Completed += delegate(object s, EventArgs e) { if (_isExpanded) _collapsedLayer.Visibility = Visibility.Collapsed; };
            _collapsedLayer.BeginAnimation(OpacityProperty, colFade);

            _expandedLayer.Visibility = Visibility.Visible;
            _expandedLayer.Opacity = 0;
            _expandedTransform.Y = -6;

            DoubleAnimation expFade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { BeginTime = TimeSpan.FromMilliseconds(55), EasingFunction = ease };
            DoubleAnimation expSlide = new DoubleAnimation(-6, 0, TimeSpan.FromMilliseconds(180)) { BeginTime = TimeSpan.FromMilliseconds(55), EasingFunction = ease };
            _expandedLayer.BeginAnimation(OpacityProperty, expFade);
            _expandedTransform.BeginAnimation(TranslateTransform.YProperty, expSlide);

            if (!_volumeTimer.IsEnabled) _volumeTimer.Start();
            if (!_timelineTickTimer.IsEnabled) _timelineTickTimer.Start();

            if (_activeTab == 0)
            {
                SyncVolumeFromSystem();
                if (_lastStats != null) RenderStatsToUI(_lastStats);
                UpdateTimelineUI();
            }
            else if (_activeTab == 2 && _lastStats != null)
            {
                RenderStatsToUI(_lastStats);
            }
        }

        private void CollapseIsland()
        {
            if (!_isExpanded) return;
            _isExpanded = false;
            if (_volumeTimer.IsEnabled) _volumeTimer.Stop();
            if (_timelineTickTimer.IsEnabled) _timelineTickTimer.Stop();

            CubicEase outEase = new CubicEase { EasingMode = EasingMode.EaseIn };
            DoubleAnimation expFade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(95)) { EasingFunction = outEase };
            expFade.Completed += delegate(object s, EventArgs e) { if (!_isExpanded) _expandedLayer.Visibility = Visibility.Collapsed; };
            _expandedLayer.BeginAnimation(OpacityProperty, expFade);
            _expandedTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-5, TimeSpan.FromMilliseconds(95)));

            CubicEase contractEase = new CubicEase { EasingMode = EasingMode.EaseOut };
            _islandBorder.BeginAnimation(WidthProperty, new DoubleAnimation(GetTargetCollapsedWidth(), TimeSpan.FromMilliseconds(200)) { EasingFunction = contractEase });
            DoubleAnimation hAnim = new DoubleAnimation(CollapsedHeight, TimeSpan.FromMilliseconds(200)) { EasingFunction = contractEase };
            hAnim.Completed += delegate(object s, EventArgs e)
            {
                if (!_isExpanded)
                {
                    _islandBorder.CornerRadius = new CornerRadius(20);
                    _islandHaloBorder.CornerRadius = new CornerRadius(21.5);
                    if (!_isOccludedByApp && _lastMedia != null && _lastMedia.HasMedia && _lastMedia.IsPlaying && !_eqTimer.IsEnabled)
                    {
                        _eqTimer.Start();
                    }
                }
            };
            _islandBorder.BeginAnimation(HeightProperty, hAnim);
            _islandBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(GetTargetCollapsedOpacity(), TimeSpan.FromMilliseconds(180)));

            HideCollapsedVolumeToast();
            _collapsedLayer.Visibility = Visibility.Visible;
            _collapsedLayer.Opacity = 0;
            _collapsedLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)) { BeginTime = TimeSpan.FromMilliseconds(75) });
        }

        public void SelectTab(int index, bool animate)
        {
            if (index < 0 || index >= _tabViews.Length) return;
            int prev = _activeTab;
            _activeTab = index;
            UpdateTabHeaderStyles();

            for (int i = 0; i < _tabViews.Length; i++)
            {
                if (i == index)
                {
                    _tabViews[i].Visibility = Visibility.Visible;
                    if (animate && prev != index)
                    {
                        double startX = index > prev ? 18.0 : -18.0;
                        CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                        _tabViews[i].BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
                        _tabTransforms[i].BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(startX, 0, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
                    }
                    else
                    {
                        _tabViews[i].BeginAnimation(OpacityProperty, null);
                        _tabTransforms[i].BeginAnimation(TranslateTransform.XProperty, null);
                        _tabViews[i].Opacity = 1;
                        _tabTransforms[i].X = 0;
                    }
                }
                else
                {
                    _tabViews[i].Visibility = Visibility.Collapsed;
                }
            }

            if (_isExpanded)
            {
                if (index == 0)
                {
                    SyncVolumeFromSystem();
                    if (_lastStats != null) RenderStatsToUI(_lastStats);
                    UpdateTimelineUI();
                }
                else if (index == 2 && _lastStats != null)
                {
                    RenderStatsToUI(_lastStats);
                }
            }
        }

        private void CycleTheme()
        {
            bool spotifyPlaying = _settings.SpotifyDynamicTheme && _lastMedia != null && _lastMedia.IsSpotify && _lastMedia.IsPlaying;
            string[] keys = ThemeManager.GetThemeKeys();

            if (spotifyPlaying && _spotifyDynamicActive)
            {
                SetBaseTheme(keys[0]);
                if (_saveSettings != null) _saveSettings();
                return;
            }

            int curIdx = -1;
            for (int i = 0; i < keys.Length; i++)
            {
                if (string.Equals(keys[i], _settings.Theme, StringComparison.OrdinalIgnoreCase))
                {
                    curIdx = i;
                    break;
                }
            }

            if (spotifyPlaying && curIdx == keys.Length - 1)
            {
                _spotifyThemeManualBypass = false;
                ApplySpotifyDynamicThemeFromTrack(_lastMedia);
                return;
            }

            int nextIdx = (curIdx + 1) % keys.Length;
            SetBaseTheme(keys[nextIdx]);
            if (_saveSettings != null) _saveSettings();
        }

        private void UpdateTabHeaderStyles()
        {
            for (int i = 0; i < _tabButtons.Length; i++)
            {
                if (i == _activeTab)
                {
                    _tabButtons[i].Background = _palette.AccentBrush;
                    _tabLabels[i].Foreground = _palette.TextOnAccent;
                }
                else
                {
                    _tabButtons[i].Background = Brushes.Transparent;
                    _tabLabels[i].Foreground = _palette.TextSecondary;
                }
            }
        }

        private void UpdatePinVisuals()
        {
            if (_settings.IslandPinned)
            {
                _pinBtn.Background = _palette.AccentBrush;
                _pinBtn.BorderBrush = _palette.AccentBrush;
                _pinIcon.Foreground = _palette.TextOnAccent;
            }
            else
            {
                _pinBtn.Background = _palette.ButtonBackground;
                _pinBtn.BorderBrush = _palette.SubCardBorder;
                _pinIcon.Foreground = _palette.TextSecondary;
            }
        }

        private void AnimateEqualizerBars()
        {
            for (int i = 0; i < _eqBars.Length; i++)
            {
                _eqBars[i].Height = _rand.Next(5, 16);
            }
        }

        private void UpdateTimelineUI()
        {
            if (_lastMedia == null || !_lastMedia.SupportsTimeline || _lastMedia.Duration <= TimeSpan.Zero)
            {
                _ovTimelineFill.Width = 0;
                _ovPosText.Text = "--:--";
                _ovDurText.Text = "--:--";
                return;
            }

            TimeSpan pos = _lastMedia.Position;
            if (_lastMedia.IsPlaying && _lastMedia.TimelineUpdatedAt != DateTimeOffset.MinValue)
            {
                TimeSpan delta = DateTimeOffset.Now - _lastMedia.TimelineUpdatedAt;
                if (delta > TimeSpan.Zero && delta < TimeSpan.FromMinutes(20))
                {
                    pos = pos + delta;
                }
            }
            if (pos < TimeSpan.Zero) pos = TimeSpan.Zero;
            if (pos > _lastMedia.Duration) pos = _lastMedia.Duration;

            double frac = pos.TotalSeconds / _lastMedia.Duration.TotalSeconds;
            double trackW = _ovTimelineTrack.ActualWidth > 10 ? _ovTimelineTrack.ActualWidth : 184.0;
            _ovTimelineFill.Width = Math.Max(4.0, Math.Min(trackW, trackW * frac));
            _ovPosText.Text = FormatDuration(pos);
            _ovDurText.Text = FormatDuration(_lastMedia.Duration);
        }

        private static string FormatDuration(TimeSpan ts)
        {
            if (ts.TotalHours >= 1.0)
            {
                return string.Format("{0}:{1:D2}:{2:D2}", (int)ts.TotalHours, ts.Minutes, ts.Seconds);
            }
            return string.Format("{0}:{1:D2}", (int)ts.TotalMinutes, ts.Seconds);
        }

        private async Task RefreshStatsAsync()
        {
            if (_isCapturingStats || _userHidden || _hiddenForFullscreen || (_isOccludedByApp && !_isExpanded)) return;
            _isCapturingStats = true;
            try
            {
                SystemStatsSnapshot s = await _monitor.CaptureStatsAsync();
                _lastStats = s;
                RenderStatsToUI(s);
            }
            catch (Exception ex)
            {
                NativeDesktop.AppendErrorLog("RefreshStatsAsync", ex);
            }
            finally
            {
                _isCapturingStats = false;
            }
        }

        private void RenderStatsToUI(SystemStatsSnapshot s)
        {
            if (s == null) return;

            _pillStatsText.Text = string.Format("CPU {0}% · RAM {1}%", s.CpuPercent, s.RamPercent);
            int maxLoad = Math.Max(s.CpuPercent, s.RamPercent);
            if (maxLoad >= 88) _pillStatusDot.Fill = _palette.DangerBrush;
            else if (maxLoad >= 70) _pillStatusDot.Fill = _palette.WarningBrush;
            else _pillStatusDot.Fill = _palette.SuccessBrush;

            if (_isExpanded && _activeTab == 0)
            {
                UpdateMiniBar(0, s.CpuPercent);
                UpdateMiniBar(1, s.RamPercent);
                UpdateMiniBar(2, s.DiskPercent);
            }

            if (_isExpanded && _activeTab == 2)
            {
                _cpuGauge.Update(s.CpuPercent, s.CpuCores + " Çekirdek", _palette);
                _ramGauge.Update(s.RamPercent, string.Format("{0:F1}/{1:F0} GB", s.RamUsedGb, s.RamTotalGb), _palette);
                _diskGauge.Update(s.DiskPercent, string.Format("{0:F0} GB boş", s.DiskFreeGb), _palette);

                _sNetText.Text = string.Format("↓ {0}  ↑ {1}", FormatSpeed(s.NetDownKbps), FormatSpeed(s.NetUpKbps));
                _sFreeRamText.Text = string.Format("Boş: {0:F1} GB", s.RamFreeGb);
                if (s.Uptime.TotalDays >= 1.0) _sUptimeText.Text = string.Format("{0}g {1}s", (int)s.Uptime.TotalDays, s.Uptime.Hours);
                else if (s.Uptime.TotalHours >= 1.0) _sUptimeText.Text = string.Format("{0}s {1}dk", (int)s.Uptime.TotalHours, s.Uptime.Minutes);
                else _sUptimeText.Text = string.Format("{0} dk", Math.Max(1, s.Uptime.Minutes));
            }
        }

        private void UpdateMiniBar(int index, int percent)
        {
            int clamped = Math.Max(0, Math.Min(100, percent));
            _ovBarPcts[index].Text = clamped + "%";
            double maxW = _ovBarTracks[index].ActualWidth > 10 ? _ovBarTracks[index].ActualWidth : 82.0;
            _ovBarFills[index].Width = Math.Max(4.0, (clamped / 100.0) * maxW);
            if (clamped >= 88) _ovBarFills[index].Background = _palette.DangerBrush;
            else if (clamped >= 70) _ovBarFills[index].Background = _palette.WarningBrush;
            else _ovBarFills[index].Background = _palette.AccentBrush;
        }

        private static string FormatSpeed(double kbps)
        {
            if (kbps >= 1024.0) return string.Format("{0:F1} MB/s", kbps / 1024.0);
            return string.Format("{0:F0} KB/s", kbps);
        }

        public async Task TriggerOptimizeAllAsync()
        {
            if (_isOptimizing) return;
            SetOptimizingBusy(true, "Sistem optimize ediliyor...");
            try
            {
                OptimizeReport rep = await SystemMonitorService.OptimizeAllAsync();
                ShowOptimizeResult(rep.SummaryText, "✓ Optimize edildi");
                await RefreshStatsAsync();
            }
            finally { SetOptimizingBusy(false, null); }
        }

        private async Task RunOptimizeRamAsync()
        {
            if (_isOptimizing) return;
            SetOptimizingBusy(true, "RAM çalışma alanları temizleniyor...");
            try
            {
                OptimizeReport rep = await SystemMonitorService.OptimizeRamAsync();
                ShowOptimizeResult(rep.SummaryText, "✓ RAM temizlendi");
                await RefreshStatsAsync();
            }
            finally { SetOptimizingBusy(false, null); }
        }

        private async Task RunCleanTempAsync()
        {
            if (_isOptimizing) return;
            SetOptimizingBusy(true, "Geçici önbellek taranıyor...");
            try
            {
                OptimizeReport rep = await SystemMonitorService.CleanTempAsync();
                ShowOptimizeResult(rep.SummaryText, "✓ Önbellek temiz");
                await RefreshStatsAsync();
            }
            finally { SetOptimizingBusy(false, null); }
        }

        private void SetOptimizingBusy(bool busy, string msg)
        {
            _isOptimizing = busy;
            _ovQuickOptBtn.IsEnabled = !busy;
            _sOptAllBtn.IsEnabled = !busy;
            _sOptRamBtn.IsEnabled = !busy;
            _sOptTempBtn.IsEnabled = !busy;
            if (busy && msg != null)
            {
                _statusResetTimer.Stop();
                _sStatusText.Foreground = _palette.AccentBrush;
                _sStatusText.Text = msg;
                _ovQuickOptLbl.Text = "Optimize ediliyor...";
            }
            else if (!busy)
            {
                ScheduleLeaveCollapseIfNeeded();
            }
        }

        private void ShowOptimizeResult(string fullMsg, string shortLabel)
        {
            _sStatusText.Foreground = _palette.SuccessBrush;
            _sStatusText.Text = fullMsg;
            _ovQuickOptLbl.Text = shortLabel;
            _statusResetTimer.Stop();
            _statusResetTimer.Start();
        }

        private void ToggleCitySearch(bool open)
        {
            if (open)
            {
                _wCityNormalRow.Visibility = Visibility.Collapsed;
                _wCitySearchRow.Visibility = Visibility.Visible;
                _cityPlaceholder.Text = "Şehir yaz + Enter...";
                _cityInput.Text = "";
                _cityInput.Focus();
            }
            else
            {
                _wCitySearchRow.Visibility = Visibility.Collapsed;
                _wCityNormalRow.Visibility = Visibility.Visible;
            }
        }

        private async Task SubmitCitySearchAsync()
        {
            string q = _cityInput.Text;
            if (string.IsNullOrWhiteSpace(q)) { ToggleCitySearch(false); return; }
            _wSearchOkBtn.IsEnabled = false;
            try
            {
                CitySearchResult res = await WeatherService.SearchCityAsync(q);
                if (res != null && res.Found)
                {
                    _settings.CityName = res.Name;
                    _settings.Latitude = res.Latitude;
                    _settings.Longitude = res.Longitude;
                    if (_saveSettings != null) _saveSettings();
                    ToggleCitySearch(false);
                    await RefreshWeatherAsync(false);
                }
                else
                {
                    _cityInput.Text = "";
                    _cityPlaceholder.Text = "Şehir bulunamadı";
                }
            }
            finally { _wSearchOkBtn.IsEnabled = true; }
        }

        public async Task RefreshWeatherAsync(bool detectFirst)
        {
            if (_isLoadingWeather) return;
            _isLoadingWeather = true;
            _wRefreshBtn.IsEnabled = false;
            try
            {
                if (detectFirst || string.IsNullOrWhiteSpace(_settings.CityName))
                {
                    _settings.CityName = "Safranbolu";
                    _settings.Latitude = 41.25083;
                    _settings.Longitude = 32.69417;
                    if (_saveSettings != null) _saveSettings();
                }

                WeatherSnapshot snap = await WeatherService.FetchWeatherAsync(_settings.Latitude, _settings.Longitude, _settings.CityName);
                _latestWeather = snap;
                RenderWeather(snap);
                if (_settings.DailyWeatherWallpaper && !IsPreviewRun)
                {
                    FireAndForget(ApplyWeatherWallpaperAsync(snap, false), "DailyWeatherWallpaper");
                }
            }
            catch
            {
                if (_latestWeather == null)
                {
                    string c = string.IsNullOrWhiteSpace(_settings.CityName) ? "Safranbolu" : _settings.CityName;
                    _pillCityText.Text = c;
                    _ovCityText.Text = c;
                    _wCityLabel.Text = c;
                    _ovCondText.Text = "Çevrimdışı";
                    _wFullCondText.Text = "Bağlantı yok";
                }
            }
            finally
            {
                _wRefreshBtn.IsEnabled = true;
                _isLoadingWeather = false;
            }
        }

        private void RenderWeather(WeatherSnapshot snap)
        {
            if (snap == null) return;
            string tStr = snap.Temperature + "°";

            _pillTempText.Text = tStr;
            _pillCityText.Text = snap.CityName;
            _pillRainText.Text = "%" + snap.RainProbability;
            _pillRainIconHost.Content = WeatherIconFactory.CreateRaindrop(10, _palette.RainBrush);
            _pillWeatherIcon.Content = WeatherIconFactory.Create(snap.Category, 18);
            _pillMediaTemp.Text = tStr;
            _pillMediaWeatherIcon.Content = WeatherIconFactory.Create(snap.Category, 17);

            _ovCityText.Text = snap.CityName;
            _ovTempText.Text = tStr;
            _ovCondText.Text = snap.ConditionText;
            _ovWeatherSubText.Text = string.Format("Yağmur %{0} • Hiss. {1}° • Nem %{2}", snap.RainProbability, snap.ApparentTemperature, snap.Humidity);
            _ovWeatherIcon.Content = WeatherIconFactory.Create(snap.Category, 42);

            _wCityLabel.Text = snap.CityName;
            _wForecastHdrText.Text = "3 Günlük Tahmin — " + snap.CityName;
            _wFullTempText.Text = tStr;
            _wFullCondText.Text = snap.ConditionText;
            _wFullIconHost.Content = WeatherIconFactory.Create(snap.Category, 50);

            _wRainBadgeIcon.Content = WeatherIconFactory.CreateRaindrop(11, _palette.RainBrush);
            UpdateRainBadgeFromLatestWeather();

            _wFeelsVal.Text = snap.ApparentTemperature + "°";
            _wHumVal.Text = "%" + snap.Humidity;
            _wWindVal.Text = snap.WindSpeed + " km/s";

            for (int i = 0; i < 3; i++)
            {
                if (i < snap.Forecast.Count)
                {
                    ForecastDay fd = snap.Forecast[i];
                    _wForecastDays[i].Text = fd.DayLabel;
                    _wForecastRainIcons[i].Content = WeatherIconFactory.CreateRaindrop(9, _palette.RainBrush);
                    _wForecastRains[i].Text = "%" + fd.RainProbability;
                    _wForecastIcons[i].Content = WeatherIconFactory.Create(fd.Category, 30);
                    _wForecastMaxTemps[i].Text = fd.MaxTemp + "°";
                    _wForecastMinTemps[i].Text = fd.MinTemp + "°";
                }
            }

            RebuildHourlyForecastCards();
        }

        private void UpdateRainBadgeFromLatestWeather()
        {
            if (_latestWeather == null) return;
            if (_latestWeather.TodayMaxRainProbability > _latestWeather.RainProbability)
            {
                _wRainBadgeText.Text = string.Format("Şimdi %{0} • Maks %{1}", _latestWeather.RainProbability, _latestWeather.TodayMaxRainProbability);
            }
            else
            {
                _wRainBadgeText.Text = "Yağmur: %" + _latestWeather.RainProbability;
            }
        }

        public void SetDailyWeatherWallpaper(bool enabled)
        {
            _settings.DailyWeatherWallpaper = enabled;
            UpdateWallpaperButtonTooltip();
            if (_saveSettings != null) _saveSettings();
            if (enabled && !IsPreviewRun)
            {
                FireAndForget(ApplyWeatherWallpaperAsync(null, false), "EnableDailyWallpaper");
            }
        }

        public void SetWallpaperScheduleMode(string mode)
        {
            if (mode != "Hourly" && mode != "WeatherChange" && mode != "Daily")
            {
                mode = "Hourly";
            }
            _settings.WallpaperScheduleMode = mode;
            _settings.DailyWeatherWallpaper = true;
            UpdateWallpaperButtonTooltip();
            if (_saveSettings != null) _saveSettings();
            if (!IsPreviewRun)
            {
                FireAndForget(ApplyWeatherWallpaperAsync(null, false), "WallpaperModeChange");
            }
        }

        private void UpdateWallpaperButtonTooltip()
        {
            if (_wWallpaperBtn == null) return;
            string modeLabel;
            if (!_settings.DailyWeatherWallpaper)
            {
                modeLabel = "Kapalı";
            }
            else if (_settings.WallpaperScheduleMode == "Daily")
            {
                modeLabel = "Günlük";
            }
            else if (_settings.WallpaperScheduleMode == "WeatherChange")
            {
                modeLabel = "Hava Değiştikçe";
            }
            else
            {
                modeLabel = "Saatlik";
            }
            _wWallpaperBtn.ToolTip = "4K Hava Duvar Kağıdı (" + modeLabel + ") — Şimdi değiştirmek için tıklayın";
        }

        public bool RestoreOriginalWallpaper()
        {
            if (!string.IsNullOrWhiteSpace(_settings.OriginalWallpaperPath) && File.Exists(_settings.OriginalWallpaperPath))
            {
                bool ok = NativeDesktop.SetDesktopWallpaper(_settings.OriginalWallpaperPath);
                if (ok)
                {
                    _settings.DailyWeatherWallpaper = false;
                    UpdateWallpaperButtonTooltip();
                    if (_saveSettings != null) _saveSettings();
                    SchedulePostWallpaperZOrderSync();
                    _wallpaperMsgResetTimer.Stop();
                    _wRainBadgeText.Text = "✓ Eski duvar kağıdı yüklendi";
                    _wallpaperMsgResetTimer.Start();
                    return true;
                }
            }
            return false;
        }

        public async Task ApplyWeatherWallpaperAsync(WeatherSnapshot snap, bool forceNew)
        {
            if (_isApplyingWallpaper) return;
            if (!forceNew && (!_settings.DailyWeatherWallpaper || IsPreviewRun)) return;

            _isApplyingWallpaper = true;
            _wWallpaperBtn.IsEnabled = false;
            try
            {
                if (snap == null)
                {
                    snap = _latestWeather;
                }
                if (snap == null)
                {
                    await RefreshWeatherAsync(false);
                    snap = _latestWeather;
                }

                string today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                string hourKey = DateTime.Now.ToString("yyyy-MM-dd-HH", CultureInfo.InvariantCulture);
                string mood = WallpaperService.ResolveMood(snap);
                bool hasValidFile = !string.IsNullOrEmpty(_settings.LastWallpaperPath) && File.Exists(_settings.LastWallpaperPath);
                string mode = string.IsNullOrWhiteSpace(_settings.WallpaperScheduleMode) ? "Hourly" : _settings.WallpaperScheduleMode;

                if (!forceNew && hasValidFile)
                {
                    if (mode == "Hourly" &&
                        string.Equals(_settings.LastWallpaperHourKey, hourKey, StringComparison.Ordinal) &&
                        string.Equals(_settings.LastWallpaperCategory, mood, StringComparison.Ordinal))
                    {
                        return;
                    }
                    if (mode == "WeatherChange" &&
                        string.Equals(_settings.LastWallpaperCategory, mood, StringComparison.Ordinal))
                    {
                        return;
                    }
                    if (mode == "Daily" &&
                        string.Equals(_settings.LastWallpaperDate, today, StringComparison.Ordinal))
                    {
                        return;
                    }
                }

                if (string.IsNullOrWhiteSpace(_settings.OriginalWallpaperPath))
                {
                    string currentWp = NativeDesktop.GetCurrentWallpaperPath();
                    if (!string.IsNullOrWhiteSpace(currentWp) &&
                        File.Exists(currentWp) &&
                        currentWp.IndexOf(WallpaperService.WallpapersDirectory, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        _settings.OriginalWallpaperPath = currentWp;
                        if (_saveSettings != null) _saveSettings();
                    }
                }

                _wallpaperMsgResetTimer.Stop();
                _wRainBadgeText.Text = "4K duvar kağıdı indiriliyor...";

                WallpaperFetchResult res = await WallpaperService.Fetch4KWallpaperAsync(mood, _settings.RecentWallpaperIds);
                bool applied = false;
                if (res != null && res.Success)
                {
                    string wpFile = res.FilePath;
                    applied = await Task.Run(delegate() { return NativeDesktop.SetDesktopWallpaper(wpFile); });
                }
                if (applied)
                {
                    _settings.LastWallpaperDate = today;
                    _settings.LastWallpaperHourKey = hourKey;
                    _settings.LastWallpaperCategory = mood;
                    _settings.LastWallpaperPath = res.FilePath;
                    if (_settings.RecentWallpaperIds == null) _settings.RecentWallpaperIds = new List<string>();
                    if (!string.IsNullOrEmpty(res.WallpaperId))
                    {
                        _settings.RecentWallpaperIds.RemoveAll(delegate(string x) { return string.Equals(x, res.WallpaperId, StringComparison.OrdinalIgnoreCase); });
                        _settings.RecentWallpaperIds.Add(res.WallpaperId);
                        while (_settings.RecentWallpaperIds.Count > 30)
                        {
                            _settings.RecentWallpaperIds.RemoveAt(0);
                        }
                    }
                    if (_saveSettings != null) _saveSettings();
                    SchedulePostWallpaperZOrderSync();

                    _wRainBadgeText.Text = string.Format("✓ 4K duvar kağıdı ({0})", res.Resolution);
                    _wallpaperMsgResetTimer.Start();
                }
                else
                {
                    _wRainBadgeText.Text = "Duvar kağıdı alınamadı";
                    _wallpaperMsgResetTimer.Start();
                }
            }
            catch (Exception ex)
            {
                NativeDesktop.AppendErrorLog("ApplyWeatherWallpaperAsync", ex);
                _wRainBadgeText.Text = "Duvar kağıdı alınamadı";
                _wallpaperMsgResetTimer.Start();
            }
            finally
            {
                _wWallpaperBtn.IsEnabled = true;
                _isApplyingWallpaper = false;
            }
        }

        private void RebuildHourlyForecastCards()
        {
            _wHourlyPanel.Children.Clear();
            if (_latestWeather == null || _latestWeather.HourlyForecast == null || _latestWeather.HourlyForecast.Count == 0)
            {
                _wHourlyPanel.Children.Add(new TextBlock
                {
                    Text = "Saatlik tahmin yükleniyor...",
                    FontSize = 10,
                    Foreground = _palette.TextMuted,
                    Margin = new Thickness(4, 24, 0, 0)
                });
                return;
            }

            List<HourlyForecastItem> items = _latestWeather.HourlyForecast;
            for (int i = 0; i < items.Count; i++)
            {
                HourlyForecastItem h = items[i];
                Border card = new Border
                {
                    Width = 54,
                    Height = 76,
                    CornerRadius = new CornerRadius(11),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(3, 4, 3, 4),
                    Margin = new Thickness(0, 0, i == items.Count - 1 ? 0 : 5, 0),
                    Background = h.IsCurrent ? _palette.AccentSoft : _palette.InputBackground,
                    BorderBrush = h.IsCurrent ? _palette.AccentBrush : _palette.SubCardBorder
                };

                StackPanel col = new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };

                TextBlock hourTxt = new TextBlock
                {
                    Text = h.IsCurrent ? "Şimdi" : h.HourLabel,
                    FontSize = 9,
                    FontWeight = h.IsCurrent ? FontWeights.Bold : FontWeights.SemiBold,
                    Foreground = h.IsCurrent ? _palette.AccentBrush : _palette.TextSecondary,
                    HorizontalAlignment = HorizontalAlignment.Center
                };

                ContentControl icon = new ContentControl
                {
                    Width = 20,
                    Height = 20,
                    Margin = new Thickness(0, 2, 0, 2),
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                icon.Content = WeatherIconFactory.Create(h.Category, 20);

                TextBlock tempTxt = new TextBlock
                {
                    Text = h.Temperature + "°",
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _palette.TextPrimary,
                    HorizontalAlignment = HorizontalAlignment.Center
                };

                StackPanel rainRow = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 1, 0, 0)
                };
                ContentControl drop = new ContentControl
                {
                    Width = 8.5,
                    Height = 8.5,
                    Margin = new Thickness(0, 1, 2, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                drop.Content = WeatherIconFactory.CreateRaindrop(8.5, _palette.RainBrush);
                TextBlock rainTxt = new TextBlock
                {
                    Text = "%" + h.RainProbability,
                    FontSize = 8.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _palette.RainBrush,
                    VerticalAlignment = VerticalAlignment.Center
                };
                rainRow.Children.Add(drop);
                rainRow.Children.Add(rainTxt);

                col.Children.Add(hourTxt);
                col.Children.Add(icon);
                col.Children.Add(tempTxt);
                col.Children.Add(rainRow);
                card.Child = col;
                _wHourlyPanel.Children.Add(card);
            }
        }

        private void SyncVolumeFromSystem()
        {
            if (_isDraggingSlider) return;
            if ((DateTime.UtcNow - _lastUserVolumeChangeUtc).TotalMilliseconds < 400) return;

            int vol;
            bool muted;
            AudioVolumeController.GetVolumeState(out vol, out muted);
            _isUpdatingSlider = true;
            try
            {
                _ovVolumeSlider.Value = vol;
                _ovVolPctText.Text = muted ? "Sessiz" : ("%" + vol);
                _ovMuteIcon.Text = (muted || vol == 0) ? "\uE74F" : "\uE767";
            }
            finally { _isUpdatingSlider = false; }
        }

        private async Task PollMediaAsync()
        {
            if (IsPreviewRun || _previewSpotifyMode || _isPollingMedia || _userHidden || _hiddenForFullscreen || (_isOccludedByApp && !_isExpanded)) return;
            _isPollingMedia = true;
            try
            {
                MediaTrackInfo info = await MediaService.GetCurrentTrackAsync();
                ApplyMediaInfoToUI(info);
            }
            catch (Exception ex)
            {
                NativeDesktop.AppendErrorLog("PollMediaAsync", ex);
            }
            finally { _isPollingMedia = false; }
        }

        private void ApplyMediaInfoToUI(MediaTrackInfo info)
        {
            if (info == null) return;
            _lastMedia = info;

            if (_ovTrackTitle.Text != info.Title) _ovTrackTitle.Text = info.Title;
            if (_ovTrackArtist.Text != info.Artist) _ovTrackArtist.Text = info.Artist;
            if (_ovSourceLabel.Text != info.SourceName) _ovSourceLabel.Text = info.SourceName;
            string hdrText = info.IsSpotify ? "Spotify" : "Medya";
            if (_ovMediaHdr.Text != hdrText) _ovMediaHdr.Text = hdrText;
            string playGlyph = info.IsPlaying ? "\uE769" : "\uE768";
            if (_ovPlayIcon.Text != playGlyph) _ovPlayIcon.Text = playGlyph;

            bool isSpotifyPlaying = info.IsSpotify && info.IsPlaying;
            if (!isSpotifyPlaying)
            {
                _spotifyThemeManualBypass = false;
            }

            bool shouldUseSpotifyTheme = _settings.SpotifyDynamicTheme && isSpotifyPlaying && !_spotifyThemeManualBypass;
            if (shouldUseSpotifyTheme)
            {
                ApplySpotifyDynamicThemeFromTrack(info);
            }
            else if (_spotifyDynamicActive)
            {
                _spotifyDynamicActive = false;
                ApplyTheme(_basePalette);
            }

            UpdateSpotifyTransportVisuals();
            if (_isExpanded && _activeTab == 0)
            {
                UpdateTimelineUI();
            }

            bool showMediaPill = info.HasMedia && info.IsPlaying;
            if (showMediaPill && _pillMediaTitle.Text != info.Title) _pillMediaTitle.Text = info.Title;
            if (!_volumeToastTimer.IsEnabled)
            {
                if (showMediaPill)
                {
                    if (_collapsedIdlePanel.Visibility != Visibility.Collapsed) _collapsedIdlePanel.Visibility = Visibility.Collapsed;
                    if (_collapsedMediaPanel.Visibility != Visibility.Visible) _collapsedMediaPanel.Visibility = Visibility.Visible;
                    if (!_isExpanded && !_isOccludedByApp && IsVisible && !_eqTimer.IsEnabled) _eqTimer.Start();
                }
                else
                {
                    if (_collapsedMediaPanel.Visibility != Visibility.Collapsed) _collapsedMediaPanel.Visibility = Visibility.Collapsed;
                    if (_collapsedIdlePanel.Visibility != Visibility.Visible) _collapsedIdlePanel.Visibility = Visibility.Visible;
                    if (_eqTimer.IsEnabled) _eqTimer.Stop();
                }
            }
            else if (showMediaPill && _eqTimer.IsEnabled)
            {
                _eqTimer.Stop();
            }

            if (!_isExpanded)
            {
                double desiredW = GetTargetCollapsedWidth();
                if (Math.Abs(_islandBorder.Width - desiredW) > 1.0)
                {
                    _islandBorder.BeginAnimation(WidthProperty, new DoubleAnimation(desiredW, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                }
            }

            UpdateThumbnail(info.ThumbnailBytes);
        }

        private void ApplySpotifyDynamicThemeFromTrack(MediaTrackInfo info)
        {
            if (info.ThumbnailBytes != null && !BytesEqual(_cachedAccentThumbBytes, info.ThumbnailBytes))
            {
                _cachedAccentThumbBytes = info.ThumbnailBytes;
                _cachedSpotifyAccent = ThemeManager.ExtractDominantAccentFromImage(info.ThumbnailBytes);
            }
            else if (info.ThumbnailBytes == null)
            {
                _cachedAccentThumbBytes = null;
                _cachedSpotifyAccent = Color.FromRgb(29, 185, 84);
            }

            string targetSig = "SpotifyDynamic|" + _cachedSpotifyAccent.ToString();
            if (_spotifyDynamicActive && string.Equals(targetSig, _appliedThemeSignature, StringComparison.Ordinal))
            {
                return;
            }

            _spotifyDynamicActive = true;
            ApplyTheme(ThemeManager.BuildSpotifyDynamicPalette(_cachedSpotifyAccent));
        }

        private void UpdateSpotifyTransportVisuals()
        {
            bool shuf = _lastMedia != null && _lastMedia.IsShuffleActive == true;
            _ovShuffleBtn.Background = shuf ? _palette.AccentSoft : _palette.ButtonBackground;
            _ovShuffleBtn.BorderBrush = shuf ? _palette.AccentBrush : _palette.SubCardBorder;
            _ovShuffleIcon.Foreground = shuf ? _palette.AccentBrush : _palette.TextSecondary;

            int rep = _lastMedia != null ? _lastMedia.RepeatMode : 0;
            _ovRepeatIcon.Text = (rep == 2) ? "\uE8ED" : "\uE8EE";
            _ovRepeatBtn.Background = (rep > 0) ? _palette.AccentSoft : _palette.ButtonBackground;
            _ovRepeatBtn.BorderBrush = (rep > 0) ? _palette.AccentBrush : _palette.SubCardBorder;
            _ovRepeatIcon.Foreground = (rep > 0) ? _palette.AccentBrush : _palette.TextSecondary;
        }

        private void UpdateThumbnail(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                if (_lastThumbBytes != null)
                {
                    _lastThumbBytes = null;
                    _ovArtBorder.Background = _palette.AccentBrush;
                    _ovArtBorder.Child = _ovArtIcon;
                    _pillArtBorder.Background = _palette.AccentBrush;
                    _pillArtBorder.Child = _pillArtFallback;
                }
                return;
            }

            if (BytesEqual(_lastThumbBytes, bytes)) return;
            _lastThumbBytes = bytes;

            try
            {
                BitmapImage bmp = new BitmapImage();
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze();
                }

                ImageBrush ib = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
                _ovArtBorder.Background = ib;
                _ovArtBorder.Child = null;
                _pillArtBorder.Background = ib;
                _pillArtBorder.Child = null;
            }
            catch
            {
                _ovArtBorder.Background = _palette.AccentBrush;
                _ovArtBorder.Child = _ovArtIcon;
                _pillArtBorder.Background = _palette.AccentBrush;
                _pillArtBorder.Child = _pillArtFallback;
            }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null) return false;
            if (a.Length != b.Length) return false;
            int step = Math.Max(1, a.Length / 16);
            for (int i = 0; i < a.Length; i += step)
            {
                if (a[i] != b[i]) return false;
            }
            return a[a.Length - 1] == b[b.Length - 1];
        }

        public async Task SyncMicrosoftToDoAsync(bool forceReload)
        {
            if (IsPreviewRun || _isSyncingTodo) return;
            _isSyncingTodo = true;
            try
            {
                if (string.IsNullOrEmpty(_msTodoDbPath))
                {
                    _msTodoDbPath = await Task.Run(delegate() { return MicrosoftToDoService.FindDatabasePath(); });
                }
                string dbPath = _msTodoDbPath;
                DateTime stamp = await Task.Run(delegate() { return MicrosoftToDoService.GetDbStamp(dbPath); });
                if (!forceReload && stamp != DateTime.MinValue && stamp == _lastMsTodoDbStamp)
                {
                    return;
                }
                _lastMsTodoDbStamp = stamp;
                _msTodoResult = await MicrosoftToDoService.LoadTasksAsync();
                RebuildTodos();
            }
            catch (Exception ex)
            {
                NativeDesktop.AppendErrorLog("SyncMicrosoftToDoAsync", ex);
            }
            finally
            {
                _isSyncingTodo = false;
            }
        }

        private void SetTodoFilter(int mode)
        {
            _todoFilterMode = mode;
            _tAddBoxBorder.Visibility = (mode == 2) ? Visibility.Visible : Visibility.Collapsed;
            UpdateTodoFilterStyles();
            RebuildTodos();
        }

        private void UpdateTodoFilterStyles()
        {
            for (int i = 0; i < _tFilterBtns.Length; i++)
            {
                if (i == _todoFilterMode)
                {
                    _tFilterBtns[i].Background = _palette.AccentBrush;
                    _tFilterLbls[i].Foreground = _palette.TextOnAccent;
                }
                else
                {
                    _tFilterBtns[i].Background = Brushes.Transparent;
                    _tFilterLbls[i].Foreground = _palette.TextSecondary;
                }
            }
        }

        private void AddTodoFromInput()
        {
            string text = (_newTodoBox.Text ?? "").Trim();
            if (string.IsNullOrEmpty(text)) return;
            _settings.Todos.Insert(0, new TodoItem(text, false));
            _newTodoBox.Text = "";
            if (_saveSettings != null) _saveSettings();
            RebuildTodos();
        }

        private void ClearCompletedTodos()
        {
            for (int i = _settings.Todos.Count - 1; i >= 0; i--)
            {
                if (_settings.Todos[i].Done) _settings.Todos.RemoveAt(i);
            }
            if (_saveSettings != null) _saveSettings();
            RebuildTodos();
        }

        private void RebuildTodos()
        {
            _tTodoListPanel.Children.Clear();
            _ovTodoPreviewList.Children.Clear();

            bool msAvail = _msTodoResult != null && _msTodoResult.Available;
            _tSyncDot.Fill = msAvail ? _palette.SuccessBrush : _palette.WarningBrush;
            _ovTodoSyncDot.Fill = msAvail ? _palette.SuccessBrush : _palette.WarningBrush;

            // 1. Build Overview Preview from Microsoft To Do (fallback to local if unavailable)
            int activeMsCount = 0;
            int addedPreview = 0;
            if (msAvail)
            {
                for (int i = 0; i < _msTodoResult.Tasks.Count; i++)
                {
                    MsTodoTask mt = _msTodoResult.Tasks[i];
                    if (!mt.IsCompleted)
                    {
                        activeMsCount++;
                        if (addedPreview < 2)
                        {
                            AddOverviewMsTodoPreviewRow(mt);
                            addedPreview++;
                        }
                    }
                }
                _ovTodoHdr.Text = activeMsCount > 0 ? string.Format("MS To Do ({0})", activeMsCount) : "MS To Do";
                if (addedPreview == 0)
                {
                    _ovTodoPreviewList.Children.Add(new TextBlock { Text = "Tüm görevler tamam ✓", FontSize = 10.5, Foreground = _palette.TextMuted });
                }
                _ovTodoFooter.Text = string.Format("Eşitlendi • {0:HH:mm}", _msTodoResult.SyncedAt);
            }
            else
            {
                int localPend = 0;
                for (int i = 0; i < _settings.Todos.Count; i++)
                {
                    if (!_settings.Todos[i].Done)
                    {
                        localPend++;
                        if (addedPreview < 2)
                        {
                            AddOverviewLocalTodoPreviewRow(_settings.Todos[i]);
                            addedPreview++;
                        }
                    }
                }
                _ovTodoHdr.Text = localPend > 0 ? string.Format("Görevler ({0})", localPend) : "Görevler";
                _ovTodoFooter.Text = localPend > 0 ? string.Format("{0} yerel görev", localPend) : "Bekleyen görev yok";
            }

            // 2. Build Tab 3 List based on active filter (0=Günüm, 1=Tümü, 2=Yerel)
            if (_todoFilterMode == 2)
            {
                _tTodoHdr.Text = "Yerel Görevler";
                int pend = 0;
                int done = 0;
                for (int i = 0; i < _settings.Todos.Count; i++)
                {
                    TodoItem item = _settings.Todos[i];
                    if (item.Done) done++;
                    else pend++;
                    _tTodoListPanel.Children.Add(BuildLocalTodoRowCard(item));
                }
                if (_settings.Todos.Count == 0)
                {
                    _tTodoListPanel.Children.Add(BuildEmptyMessage("Henüz yerel görev yok. Yukarıdan ekleyebilirsiniz."));
                }
                _tTodoFooter.Text = pend > 0 ? string.Format("{0} yerel görev kaldı", pend) : "Tüm yerel görevler tamam";
                _tClearDoneBtn.Visibility = done > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                _tTodoHdr.Text = "Microsoft To Do";
                _tClearDoneBtn.Visibility = Visibility.Collapsed;

                if (!msAvail)
                {
                    _tTodoListPanel.Children.Add(BuildEmptyMessage("Microsoft To Do veritabanı bulunamadı. Uygulamayı açıp oturum açın."));
                    _tTodoFooter.Text = "Bağlantı bekleniyor";
                    return;
                }

                int shown = 0;
                int activeShown = 0;
                for (int i = 0; i < _msTodoResult.Tasks.Count; i++)
                {
                    MsTodoTask mt = _msTodoResult.Tasks[i];
                    if (_todoFilterMode == 0 && !mt.IsMyDay) continue;
                    shown++;
                    if (!mt.IsCompleted) activeShown++;
                    _tTodoListPanel.Children.Add(BuildMsTodoRowCard(mt));
                }

                if (shown == 0)
                {
                    string msg = (_todoFilterMode == 0)
                        ? "Bugün ('Günüm') için görev yok. 'Tümü' sekmesine bakabilir veya Microsoft To Do'dan ekleyebilirsiniz."
                        : "Microsoft To Do listenizde henüz görev yok.";
                    _tTodoListPanel.Children.Add(BuildEmptyMessage(msg));
                }
                _tTodoFooter.Text = string.Format("{0} aktif görev • Son eşitleme {1:HH:mm}", activeShown, _msTodoResult.SyncedAt);
            }
        }

        private TextBlock BuildEmptyMessage(string msg)
        {
            return new TextBlock
            {
                Text = msg,
                FontSize = 10.5,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                Foreground = _palette.TextMuted,
                Margin = new Thickness(8, 22, 8, 0)
            };
        }

        private Border BuildMsTodoRowCard(MsTodoTask mt)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 5),
                Background = _palette.InputBackground,
                BorderBrush = _palette.SubCardBorder,
                Cursor = Cursors.Hand,
                ToolTip = "Microsoft To Do içinde düzenlemek için tıklayın"
            };
            card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { LaunchMicrosoftToDo(); };

            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border circle = new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new CornerRadius(7),
                BorderThickness = new Thickness(1.4),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 0, 0)
            };
            if (mt.IsCompleted)
            {
                circle.Background = _palette.SuccessBrush;
                circle.BorderBrush = _palette.SuccessBrush;
                circle.Child = WidgetBase.CreateMdl2Icon("\uE73E", 8, Brushes.White);
            }
            else
            {
                circle.Background = Brushes.Transparent;
                circle.BorderBrush = _palette.AccentBrush;
            }
            Grid.SetColumn(circle, 0);
            row.Children.Add(circle);

            StackPanel mid = new StackPanel { Margin = new Thickness(5, 0, 4, 0) };
            TextBlock subj = new TextBlock
            {
                Text = mt.Subject,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Foreground = mt.IsCompleted ? _palette.TextMuted : _palette.TextPrimary
            };
            if (mt.IsCompleted) subj.TextDecorations = TextDecorations.Strikethrough;
            mid.Children.Add(subj);

            List<string> metaParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(mt.FolderName))
            {
                metaParts.Add(mt.FolderName);
            }
            if (_todoFilterMode == 1 && mt.IsMyDay)
            {
                metaParts.Add("Günüm");
            }
            bool isOverdue;
            string dueLabel = FormatTodoDueDate(mt.DueDate, mt.IsCompleted, out isOverdue);
            if (!string.IsNullOrEmpty(dueLabel))
            {
                metaParts.Add(dueLabel);
            }
            if (metaParts.Count > 0)
            {
                mid.Children.Add(new TextBlock
                {
                    Text = string.Join(" • ", metaParts.ToArray()),
                    FontSize = 9,
                    Foreground = isOverdue ? _palette.DangerBrush : _palette.TextMuted,
                    Margin = new Thickness(0, 1, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            Grid.SetColumn(mid, 1);
            row.Children.Add(mid);

            if (mt.IsImportant)
            {
                TextBlock star = WidgetBase.CreateMdl2Icon("\uE735", 11, _palette.WarningBrush);
                star.VerticalAlignment = VerticalAlignment.Top;
                star.Margin = new Thickness(4, 1, 0, 0);
                Grid.SetColumn(star, 2);
                row.Children.Add(star);
            }

            card.Child = row;
            return card;
        }

        private static string FormatTodoDueDate(string raw, bool isCompleted, out bool isOverdue)
        {
            isOverdue = false;
            if (string.IsNullOrWhiteSpace(raw)) return "";

            DateTime parsed;
            string trimmed = raw.Trim();
            bool hasUtcSuffix = trimmed.EndsWith("Z", StringComparison.OrdinalIgnoreCase);
            DateTimeStyles styles = hasUtcSuffix ? DateTimeStyles.AdjustToUniversal : DateTimeStyles.None;
            if (!DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, styles, out parsed))
            {
                return "";
            }

            DateTime dueDate = hasUtcSuffix ? parsed.ToLocalTime().Date : parsed.Date;
            DateTime today = DateTime.Today;
            if (dueDate < today && !isCompleted)
            {
                isOverdue = true;
            }
            if (dueDate == today) return "Bugün";
            if (dueDate == today.AddDays(1)) return "Yarın";
            return dueDate.ToString("d MMM", CultureInfo.GetCultureInfo("tr-TR"));
        }

        private Border BuildLocalTodoRowCard(TodoItem item)
        {
            Border card = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(7, 5, 5, 5),
                Margin = new Thickness(0, 0, 0, 5),
                Background = _palette.InputBackground,
                BorderBrush = _palette.SubCardBorder
            };
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button chkBtn = BuildLocalTodoCheckButton(item);
            Grid.SetColumn(chkBtn, 0);
            row.Children.Add(chkBtn);

            TextBlock txt = new TextBlock
            {
                Text = item.Text,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 3, 0),
                Foreground = item.Done ? _palette.TextMuted : _palette.TextPrimary
            };
            if (item.Done) txt.TextDecorations = TextDecorations.Strikethrough;
            Grid.SetColumn(txt, 1);
            row.Children.Add(txt);

            TodoItem captured = item;
            TextBlock delIcon = WidgetBase.CreateMdl2Icon("\uE711", 9, _palette.TextMuted);
            Button delBtn = WidgetBase.CreateFlatButton(delIcon, 5, new Thickness(3));
            delBtn.Background = Brushes.Transparent;
            delBtn.BorderBrush = Brushes.Transparent;
            delBtn.ToolTip = "Sil";
            delBtn.MouseEnter += delegate(object s, MouseEventArgs e) { delIcon.Foreground = _palette.DangerBrush; };
            delBtn.MouseLeave += delegate(object s, MouseEventArgs e) { delIcon.Foreground = _palette.TextMuted; };
            delBtn.Click += delegate(object s, RoutedEventArgs e)
            {
                _settings.Todos.Remove(captured);
                if (_saveSettings != null) _saveSettings();
                RebuildTodos();
            };
            Grid.SetColumn(delBtn, 2);
            row.Children.Add(delBtn);

            card.Child = row;
            return card;
        }

        private void AddOverviewMsTodoPreviewRow(MsTodoTask mt)
        {
            Grid r = new Grid { Margin = new Thickness(0, 2, 0, 2), Cursor = Cursors.Hand };
            r.ToolTip = "Microsoft To Do içinde aç";
            r.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs e) { LaunchMicrosoftToDo(); };
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border dot = new Border
            {
                Width = 11,
                Height = 11,
                CornerRadius = new CornerRadius(5.5),
                BorderThickness = new Thickness(1.3),
                BorderBrush = _palette.AccentBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(dot, 0);
            r.Children.Add(dot);

            TextBlock t = new TextBlock
            {
                Text = mt.Subject,
                FontSize = 10.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 2, 0),
                Foreground = _palette.TextPrimary
            };
            Grid.SetColumn(t, 1);
            r.Children.Add(t);

            if (mt.IsImportant)
            {
                TextBlock st = WidgetBase.CreateMdl2Icon("\uE735", 9, _palette.WarningBrush);
                Grid.SetColumn(st, 2);
                r.Children.Add(st);
            }

            _ovTodoPreviewList.Children.Add(r);
        }

        private void AddOverviewLocalTodoPreviewRow(TodoItem item)
        {
            Grid r = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            r.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button chk = BuildLocalTodoCheckButton(item);
            Grid.SetColumn(chk, 0);
            r.Children.Add(chk);

            TextBlock t = new TextBlock
            {
                Text = item.Text,
                FontSize = 10.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 0, 0),
                Foreground = item.Done ? _palette.TextMuted : _palette.TextPrimary
            };
            if (item.Done) t.TextDecorations = TextDecorations.Strikethrough;
            Grid.SetColumn(t, 1);
            r.Children.Add(t);
            _ovTodoPreviewList.Children.Add(r);
        }

        private Button BuildLocalTodoCheckButton(TodoItem item)
        {
            Border visual = new Border
            {
                Width = 15,
                Height = 15,
                CornerRadius = new CornerRadius(7.5),
                BorderThickness = new Thickness(1.4)
            };
            if (item.Done)
            {
                visual.Background = _palette.SuccessBrush;
                visual.BorderBrush = _palette.SuccessBrush;
                visual.Child = WidgetBase.CreateMdl2Icon("\uE73E", 8.5, Brushes.White);
            }
            else
            {
                visual.Background = Brushes.Transparent;
                visual.BorderBrush = _palette.TextMuted;
            }

            Button btn = WidgetBase.CreateFlatButton(visual, 8, new Thickness(0));
            btn.Width = 18;
            btn.Height = 18;
            btn.Background = Brushes.Transparent;
            btn.BorderBrush = Brushes.Transparent;
            TodoItem captured = item;
            btn.Click += delegate(object s, RoutedEventArgs e)
            {
                captured.Done = !captured.Done;
                if (_saveSettings != null) _saveSettings();
                RebuildTodos();
            };
            return btn;
        }

        private void UpdateNotePlaceholderAndCount()
        {
            string t = _noteBox.Text ?? "";
            _notePlaceholder.Visibility = t.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _tNoteCountText.Text = t.Length + " karakter";
        }

        public void ApplyTheme(ThemePalette palette)
        {
            if (palette == null) return;
            string sig = palette.Key + "|" + palette.ShadowColor.ToString();
            if (string.Equals(sig, _appliedThemeSignature, StringComparison.Ordinal))
            {
                return;
            }
            _appliedThemeSignature = sig;
            _palette = palette;

            _islandBorder.Background = palette.CardBackground;
            _islandBorder.BorderBrush = palette.CardBorder;
            _islandHaloBorder.Background = new SolidColorBrush(Color.FromArgb(
                (byte)Math.Min(70, (int)Math.Round(palette.ShadowOpacity * 150.0)),
                palette.ShadowColor.R,
                palette.ShadowColor.G,
                palette.ShadowColor.B));

            // Collapsed Pill
            _pillTempText.Foreground = palette.TextPrimary;
            _pillCityText.Foreground = palette.TextSecondary;
            _pillRainIconHost.Content = WeatherIconFactory.CreateRaindrop(10, palette.RainBrush);
            _pillRainText.Foreground = palette.RainBrush;
            _pillDot.Foreground = palette.TextMuted;
            _pillStatsText.Foreground = palette.TextSecondary;

            if (_lastThumbBytes == null)
            {
                _pillArtBorder.Background = palette.AccentBrush;
                _ovArtBorder.Background = palette.AccentBrush;
            }
            _pillArtFallback.Foreground = palette.TextOnAccent;
            _ovArtIcon.Foreground = palette.TextOnAccent;
            for (int i = 0; i < _eqBars.Length; i++) _eqBars[i].Fill = palette.AccentBrush;
            _pillMediaTitle.Foreground = palette.TextPrimary;
            _pillMediaDot.Foreground = palette.TextMuted;
            _pillMediaTemp.Foreground = palette.TextPrimary;

            _pillVolToastIcon.Foreground = palette.AccentBrush;
            _pillVolToastText.Foreground = palette.TextPrimary;
            _pillVolToastTrack.Background = palette.RingTrack;
            _pillVolToastFill.Background = palette.AccentBrush;

            // Top Header
            _navPillTrack.Background = palette.SubCardBackground;
            _navPillTrack.BorderBrush = palette.SubCardBorder;
            UpdateTabHeaderStyles();

            _themeBtn.Background = palette.ButtonBackground;
            _themeBtn.BorderBrush = palette.SubCardBorder;
            _themeBtn.ToolTip = "Tema: " + palette.DisplayName + " (Değiştirmek için tıkla)";
            _themeIcon.Foreground = palette.TextSecondary;

            _collapseBtn.Background = palette.ButtonBackground;
            _collapseBtn.BorderBrush = palette.SubCardBorder;
            _collapseIcon.Foreground = palette.TextSecondary;
            UpdatePinVisuals();

            // Tab 0: Media
            _ovMediaCard.Background = palette.SubCardBackground;
            _ovMediaCard.BorderBrush = palette.SubCardBorder;
            _ovMediaHdrIcon.Foreground = palette.AccentBrush;
            _ovMediaHdr.Foreground = palette.TextSecondary;
            _ovSourceBadge.Background = palette.AccentSoft;
            _ovSourceLabel.Foreground = palette.AccentBrush;
            _ovTrackTitle.Foreground = palette.TextPrimary;
            _ovTrackArtist.Foreground = palette.TextMuted;

            _ovTimelineTrack.Background = palette.RingTrack;
            _ovTimelineFill.Background = palette.AccentBrush;
            _ovPosText.Foreground = palette.TextMuted;
            _ovDurText.Foreground = palette.TextMuted;

            _ovPrevBtn.Background = palette.ButtonBackground;
            _ovPrevBtn.BorderBrush = palette.SubCardBorder;
            ((TextBlock)_ovPrevBtn.Content).Foreground = palette.TextPrimary;
            _ovPlayBtn.Background = palette.AccentBrush;
            _ovPlayBtn.BorderBrush = palette.AccentBrush;
            _ovPlayIcon.Foreground = palette.TextOnAccent;
            _ovNextBtn.Background = palette.ButtonBackground;
            _ovNextBtn.BorderBrush = palette.SubCardBorder;
            ((TextBlock)_ovNextBtn.Content).Foreground = palette.TextPrimary;
            UpdateSpotifyTransportVisuals();

            _ovVolDivider.BorderBrush = palette.DividerBrush;
            _ovMuteIcon.Foreground = palette.TextPrimary;
            _ovVolPctText.Foreground = palette.TextSecondary;
            _ovVolumeSlider.Resources["AuraSliderTrack"] = palette.RingTrack;
            _ovVolumeSlider.Resources["AuraSliderFill"] = palette.AccentBrush;
            _ovVolumeSlider.Resources["AuraSliderThumbStroke"] = palette.AccentBrush;

            // Tab 0: Weather & System
            _ovWeatherCard.Background = palette.SubCardBackground;
            _ovWeatherCard.BorderBrush = palette.SubCardBorder;
            _ovTempText.Foreground = palette.TextPrimary;
            _ovCondText.Foreground = palette.AccentBrush;
            _ovCityIcon.Foreground = palette.AccentBrush;
            _ovCityText.Foreground = palette.TextPrimary;
            _ovWeatherSubText.Foreground = palette.TextMuted;

            _ovSysCard.Background = palette.SubCardBackground;
            _ovSysCard.BorderBrush = palette.SubCardBorder;
            _ovSysHdr.Foreground = palette.TextSecondary;
            _ovSysDetailLbl.Foreground = palette.AccentBrush;
            for (int i = 0; i < 3; i++)
            {
                _ovBarNames[i].Foreground = palette.TextSecondary;
                _ovBarTracks[i].Background = palette.RingTrack;
                _ovBarPcts[i].Foreground = palette.TextPrimary;
            }
            _ovQuickOptBtn.Background = palette.AccentBrush;
            _ovQuickOptBtn.BorderBrush = palette.AccentBrush;
            _ovQuickOptLbl.Foreground = palette.TextOnAccent;

            // Tab 0: Shortcuts & To Do Preview
            _ovShortcutsCard.Background = palette.SubCardBackground;
            _ovShortcutsCard.BorderBrush = palette.SubCardBorder;
            _ovShortcutsHdr.Foreground = palette.TextSecondary;
            for (int i = 0; i < _ovShortcutTiles.Length; i++)
            {
                _ovShortcutTiles[i].Background = palette.InputBackground;
                _ovShortcutTiles[i].BorderBrush = palette.SubCardBorder;
                _ovShortcutLbls[i].Foreground = palette.TextPrimary;
            }

            _ovTodoCard.Background = palette.SubCardBackground;
            _ovTodoCard.BorderBrush = palette.SubCardBorder;
            _ovTodoHdr.Foreground = palette.TextSecondary;
            _ovTodoAllLbl.Foreground = palette.AccentBrush;
            _ovTodoFooter.Foreground = palette.TextMuted;

            // Tab 1: Weather Full
            _wLeftCard.Background = palette.SubCardBackground;
            _wLeftCard.BorderBrush = palette.SubCardBorder;
            _wRainBadge.Background = palette.RainSoftBrush;
            _wRainBadge.BorderBrush = palette.SubCardBorder;
            _wRainBadgeIcon.Content = WeatherIconFactory.CreateRaindrop(11, palette.RainBrush);
            _wRainBadgeText.Foreground = palette.RainBrush;
            _wMetricsPill.Background = palette.InputBackground;
            _wMetricsPill.BorderBrush = palette.SubCardBorder;
            _wFeelsLabel.Foreground = palette.TextMuted;
            _wFeelsVal.Foreground = palette.TextPrimary;
            _wHumLabel.Foreground = palette.TextMuted;
            _wHumVal.Foreground = palette.TextPrimary;
            _wWindLabel.Foreground = palette.TextMuted;
            _wWindVal.Foreground = palette.TextPrimary;
            _wCitySubPill.Background = palette.InputBackground;
            _wCitySubPill.BorderBrush = palette.SubCardBorder;
            _wFullTempText.Foreground = palette.TextPrimary;
            _wFullCondText.Foreground = palette.AccentBrush;
            _wCityPinIcon.Foreground = palette.AccentBrush;
            _wCityLabel.Foreground = palette.TextPrimary;
            _wWallpaperIcon.Foreground = palette.TextSecondary;
            _wRefreshIcon.Foreground = palette.TextSecondary;
            _wSearchBoxBorder.Background = palette.CardBackground;
            _wSearchBoxBorder.BorderBrush = palette.SubCardBorder;
            _cityInput.Foreground = palette.TextPrimary;
            _cityInput.CaretBrush = palette.AccentBrush;
            _cityPlaceholder.Foreground = palette.TextMuted;
            _wSearchOkBtn.Background = palette.AccentBrush;
            _wSearchOkBtn.BorderBrush = palette.AccentBrush;
            _wSearchCancelBtn.Background = palette.ButtonBackground;
            _wSearchCancelBtn.BorderBrush = palette.SubCardBorder;
            ((TextBlock)_wSearchCancelBtn.Content).Foreground = palette.TextSecondary;

            _wHourlyCard.Background = palette.SubCardBackground;
            _wHourlyCard.BorderBrush = palette.SubCardBorder;
            _wHourlyHdrText.Foreground = palette.TextPrimary;
            _wHourlyLeftBtn.Background = palette.ButtonBackground;
            _wHourlyLeftBtn.BorderBrush = palette.SubCardBorder;
            _wHourlyLeftIcon.Foreground = palette.TextSecondary;
            _wHourlyRightBtn.Background = palette.ButtonBackground;
            _wHourlyRightBtn.BorderBrush = palette.SubCardBorder;
            _wHourlyRightIcon.Foreground = palette.TextSecondary;

            _wDailyCard.Background = palette.SubCardBackground;
            _wDailyCard.BorderBrush = palette.SubCardBorder;
            _wForecastHdrText.Foreground = palette.TextPrimary;
            for (int i = 0; i < 3; i++)
            {
                _wForecastCards[i].Background = palette.InputBackground;
                _wForecastCards[i].BorderBrush = palette.SubCardBorder;
                _wForecastDays[i].Foreground = palette.TextSecondary;
                _wForecastRainIcons[i].Content = WeatherIconFactory.CreateRaindrop(9, palette.RainBrush);
                _wForecastRains[i].Foreground = palette.RainBrush;
                _wForecastMaxTemps[i].Foreground = palette.TextPrimary;
                _wForecastMinTemps[i].Foreground = palette.TextMuted;
            }
            if (_latestWeather != null)
            {
                RebuildHourlyForecastCards();
            }

            // Tab 2: System Full
            _sGaugesCard.Background = palette.SubCardBackground;
            _sGaugesCard.BorderBrush = palette.SubCardBorder;
            _sTelemetryPill.Background = palette.InputBackground;
            _sTelemetryPill.BorderBrush = palette.SubCardBorder;
            _sNetText.Foreground = palette.TextSecondary;
            _sFreeRamText.Foreground = palette.AccentBrush;
            _sUptimeText.Foreground = palette.TextMuted;

            _sActionsCard.Background = palette.SubCardBackground;
            _sActionsCard.BorderBrush = palette.SubCardBorder;
            _sActionsHdr.Foreground = palette.TextPrimary;
            _sTaskMgrBtn.Background = palette.ButtonBackground;
            _sTaskMgrBtn.BorderBrush = palette.SubCardBorder;
            _sTaskMgrIcon.Foreground = palette.AccentBrush;
            _sTaskMgrLbl.Foreground = palette.TextSecondary;
            _sOptAllBtn.Background = palette.AccentBrush;
            _sOptAllBtn.BorderBrush = palette.AccentBrush;
            _sOptAllIcon.Foreground = palette.TextOnAccent;
            _sOptAllLbl.Foreground = palette.TextOnAccent;
            _sOptRamBtn.Background = palette.ButtonBackground;
            _sOptRamBtn.BorderBrush = palette.SubCardBorder;
            _sOptRamLbl.Foreground = palette.TextPrimary;
            _sOptTempBtn.Background = palette.ButtonBackground;
            _sOptTempBtn.BorderBrush = palette.SubCardBorder;
            _sOptTempLbl.Foreground = palette.TextPrimary;
            _sStatusBox.Background = palette.InputBackground;
            _sStatusBox.BorderBrush = palette.SubCardBorder;
            _sStatusText.Foreground = palette.TextMuted;

            // Tab 3: MS To Do + Notes
            _tTodoPanel.Background = palette.SubCardBackground;
            _tTodoPanel.BorderBrush = palette.SubCardBorder;
            _tTodoHdr.Foreground = palette.TextPrimary;
            _tRefreshTodoIcon.Foreground = palette.TextSecondary;
            _tOpenTodoAppIcon.Foreground = palette.AccentBrush;
            _tFilterTrack.Background = palette.InputBackground;
            _tFilterTrack.BorderBrush = palette.SubCardBorder;
            UpdateTodoFilterStyles();
            _tAddBoxBorder.Background = palette.InputBackground;
            _tAddBoxBorder.BorderBrush = palette.SubCardBorder;
            _newTodoBox.Foreground = palette.TextPrimary;
            _newTodoBox.CaretBrush = palette.AccentBrush;
            _newTodoPlaceholder.Foreground = palette.TextMuted;
            _tAddTodoBtn.Background = palette.AccentBrush;
            _tAddTodoBtn.BorderBrush = palette.AccentBrush;
            _tTodoFooter.Foreground = palette.TextMuted;
            _tClearDoneLbl.Foreground = palette.AccentBrush;

            _tNotePanel.Background = palette.SubCardBackground;
            _tNotePanel.BorderBrush = palette.SubCardBorder;
            _tNoteHdr.Foreground = palette.TextPrimary;
            _tNoteCountText.Foreground = palette.TextMuted;
            _tNoteEditorBorder.Background = palette.InputBackground;
            _tNoteEditorBorder.BorderBrush = palette.SubCardBorder;
            _noteBox.Foreground = palette.TextPrimary;
            _noteBox.CaretBrush = palette.AccentBrush;
            _notePlaceholder.Foreground = palette.TextMuted;
            _tQrNoteBtn.Background = palette.ButtonBackground;
            _tQrNoteBtn.BorderBrush = palette.SubCardBorder;
            _tQrNoteLbl.Foreground = palette.AccentBrush;
            _tCopyNoteBtn.Background = palette.ButtonBackground;
            _tCopyNoteBtn.BorderBrush = palette.SubCardBorder;
            _tCopyNoteLbl.Foreground = palette.TextPrimary;
            _tClearNoteBtn.Background = palette.ButtonBackground;
            _tClearNoteBtn.BorderBrush = palette.SubCardBorder;
            _tClearNoteLbl.Foreground = palette.TextSecondary;

            if (_lastStats != null) RenderStatsToUI(_lastStats);
            RebuildTodos();
        }

        private static void OpenUrl(string url)
        {
            StartProcess(url, null);
        }

        public static void LaunchSpotify()
        {
            StartProcess("explorer.exe", StoreSpotifyAumid);
        }

        public static void LaunchMicrosoftToDo()
        {
            StartProcess("ms-to-do://", null);
        }

        private static void LaunchChrome()
        {
            string[] candidates = new string[]
            {
                System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
                System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"),
                System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\Application\chrome.exe")
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) { StartProcess(candidates[i], null); return; }
            }
            OpenUrl("https://www.google.com");
        }

        private static void StartProcess(string target, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(target);
                if (!string.IsNullOrEmpty(args)) psi.Arguments = args;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch
            {
            }
        }
    }
}
