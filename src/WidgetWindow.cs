using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using DovizWidget.Models;
using DovizWidget.Services;
using Forms = System.Windows.Forms;

namespace DovizWidget.UI
{
    public partial class WidgetWindow : Window
    {
        private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");

        // Win32 constants for desktop widget pinning & Win+D resilience
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WM_WINDOWPOSCHANGING = 0x0046;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        // Colors
        private static readonly Color BgDarkColor = Color.FromArgb(242, 13, 18, 30);
        private static readonly Color CardBgColor = Color.FromArgb(210, 22, 30, 48);
        private static readonly Color CardHoverColor = Color.FromArgb(230, 30, 41, 66);
        private static readonly Color BorderSubtleColor = Color.FromArgb(55, 148, 163, 184);
        private static readonly Color TextPrimaryColor = Color.FromRgb(241, 245, 249);
        private static readonly Color TextSecondaryColor = Color.FromRgb(148, 163, 184);
        private static readonly Color TextMutedColor = Color.FromRgb(100, 116, 139);
        private static readonly Color GreenColor = Color.FromRgb(16, 185, 129);
        private static readonly Color RedColor = Color.FromRgb(244, 63, 94);
        private static readonly Color UsdAccent = Color.FromRgb(56, 189, 248);
        private static readonly Color EurAccent = Color.FromRgb(129, 140, 248);
        private static readonly Color GoldAccent = Color.FromRgb(245, 158, 11);

        private readonly SettingsService _settingsService;
        private readonly MarketDataService _marketService;
        private readonly NewsService _newsService;
        private readonly WallpaperService _wallpaperService;
        private readonly WidgetSettings _settings;
        private readonly DispatcherTimer _refreshTimer;
        private readonly DispatcherTimer _wallpaperTimer;
        private readonly DispatcherTimer _wallpaperDebounceTimer;

        private MarketSnapshot _snapshot;
        private AssetType _selectedAsset = AssetType.USD;
        private string _selectedSourceId = "serbest";
        private PinMode _pinMode = PinMode.Normal;
        private bool _isDetailExpanded = true;
        private bool _isRefreshing = false;
        private bool _isExiting = false;
        private bool _isSettingsTabActive = false;
        private DateTime _lastWallpaperAppliedAt = DateTime.MinValue;

        // Tab containers
        private Button _tabRatesBtn;
        private Button _tabSettingsBtn;
        private StackPanel _ratesTabPanel;
        private ScrollViewer _ratesTabScroll;
        private ScrollViewer _settingsTabScroll;

        // UI Elements
        private Border _rootBorder;
        private Ellipse _statusDot;
        private TextBlock _updateTimeText;
        private Button _pinBtn;
        private Button _refreshBtn;
        private Dictionary<AssetType, Border> _heroBorders = new Dictionary<AssetType, Border>();
        private Dictionary<AssetType, TextBlock> _heroPriceTexts = new Dictionary<AssetType, TextBlock>();
        private Dictionary<AssetType, TextBlock> _heroBidAskTexts = new Dictionary<AssetType, TextBlock>();
        private Dictionary<AssetType, Border> _heroBadgeBorders = new Dictionary<AssetType, Border>();
        private Dictionary<AssetType, TextBlock> _heroBadgeTexts = new Dictionary<AssetType, TextBlock>();
        private Dictionary<AssetType, TextBlock> _heroHintTexts = new Dictionary<AssetType, TextBlock>();

        private TextBlock _quickKapaliText;
        private TextBlock _quickTcmbText;
        private Border _quickKapaliPill;
        private Border _quickTcmbPill;

        private Border _detailDrawer;
        private TextBlock _detailTitleText;
        private TextBlock _detailSourceBadgeText;
        private TextBlock _detailChangeBigText;
        private Border _detailChangePill;
        private TextBlock _detailPrevCloseText;
        private TextBlock _detailBidAskSpreadText;
        private TextBlock _rangeTypeBadge;
        private TextBlock _rangeMinText;
        private TextBlock _rangePosText;
        private TextBlock _rangeMaxText;
        private Canvas _rangeBarCanvas;
        private Border _rangeMarker;
        private TextBlock _refRangeHintText;
        private Canvas _sparklineCanvas;
        private TextBlock _sparklineInfoText;

        private StackPanel _sourcesListPanel;
        private StackPanel _newsListPanel;
        private Dictionary<string, Button> _newsCatButtons = new Dictionary<string, Button>();
        private TextBlock _footerStatusText;

        private Forms.NotifyIcon _trayIcon;
        private System.Drawing.Icon _trayDrawingIcon;

        public WidgetWindow()
        {
            _settingsService = new SettingsService();
            _settings = _settingsService.LoadSettings();
            _marketService = new MarketDataService(_settingsService);
            _newsService = new NewsService();
            _wallpaperService = new WallpaperService(_settingsService.AppDataDir);
            _wallpaperService.CaptureOriginalWallpaperIfNeeded(_settings.Wallpaper);
            _settingsService.SaveSettings(_settings);

            // Keep Windows Startup path aligned with the latest running executable if Startup is enabled
            if (_settingsService.IsStartupEnabled())
            {
                string currentExe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                _settingsService.SetStartupEnabled(true, currentExe);
            }

            ParseInitialSettings();
            InitializeWindow();
            BuildUi();
            InitializeTrayIcon();

            _refreshTimer = new DispatcherTimer();
            _refreshTimer.Interval = TimeSpan.FromSeconds(_settings.RefreshSeconds);
            _refreshTimer.Tick += async (s, e) => await RefreshDataAsync(false);

            _wallpaperTimer = new DispatcherTimer();
            _wallpaperTimer.Interval = TimeSpan.FromSeconds(_settings.Wallpaper.UpdateIntervalSeconds);
            _wallpaperTimer.Tick += async (s, e) => await OnWallpaperTimerTickAsync();

            _wallpaperDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            _wallpaperDebounceTimer.Tick += async (s, e) =>
            {
                _wallpaperDebounceTimer.Stop();
                if (_settings.Wallpaper != null && _settings.Wallpaper.Enabled && _snapshot != null)
                {
                    await ApplyWallpaperNowAsync(false);
                }
            };

            Loaded += async (s, e) =>
            {
                ApplyPinMode();
                await RefreshDataAsync(true);
                _refreshTimer.Start();
                if (_settings.Wallpaper != null && _settings.Wallpaper.Enabled)
                {
                    _wallpaperTimer.Start();
                }
            };

            SourceInitialized += OnSourceInitialized;
            LocationChanged += OnLocationChanged;
            Closing += OnWindowClosing;
        }

        private void ParseInitialSettings()
        {
            AssetType asset;
            if (Enum.TryParse(_settings.SelectedAsset, true, out asset))
                _selectedAsset = asset;

            if (!string.IsNullOrWhiteSpace(_settings.SelectedSourceId))
                _selectedSourceId = _settings.SelectedSourceId;

            PinMode pm;
            if (Enum.TryParse(_settings.PinMode, true, out pm))
                _pinMode = pm;

            _isDetailExpanded = _settings.IsDetailExpanded;
        }

        private void InitializeWindow()
        {
            Title = "Döviz & Altın Widget";
            Width = 444;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Icon = IconHelper.CreateWpfWindowIcon();

            Rect workArea = SystemParameters.WorkArea;
            if (_settings.HasPosition &&
                _settings.Left >= workArea.Left - 100 &&
                _settings.Left <= workArea.Right - 80 &&
                _settings.Top >= workArea.Top - 40 &&
                _settings.Top <= workArea.Bottom - 80)
            {
                Left = _settings.Left;
                Top = _settings.Top;
            }
            else
            {
                Left = workArea.Right - Width - 20;
                Top = workArea.Top + 24;
            }
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);

            HwndSource source = HwndSource.FromHwnd(hwnd);
            if (source != null)
            {
                source.AddHook(WndProc);
            }
            ApplyPinMode();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_WINDOWPOSCHANGING && _pinMode == PinMode.Desktop)
            {
                WINDOWPOS pos = (WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(WINDOWPOS));
                pos.hwndInsertAfter = HWND_BOTTOM;
                pos.flags &= ~SWP_NOZORDER;
                Marshal.StructureToPtr(pos, lParam, true);
            }
            return IntPtr.Zero;
        }

        private void OnLocationChanged(object sender, EventArgs e)
        {
            if (!IsLoaded) return;
            _settings.Left = Left;
            _settings.Top = Top;
            _settings.HasPosition = true;
            _settingsService.SaveSettings(_settings);
        }

        private static bool IsInteractiveControl(DependencyObject dep)
        {
            while (dep != null)
            {
                if (dep is Slider || dep is ScrollBar || dep is ButtonBase || dep is TextBoxBase)
                    return true;
                dep = VisualTreeHelper.GetParent(dep);
            }
            return false;
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_isExiting)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            if (_refreshTimer != null) _refreshTimer.Stop();
            if (_wallpaperTimer != null) _wallpaperTimer.Stop();
            if (_wallpaperDebounceTimer != null) _wallpaperDebounceTimer.Stop();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            if (_trayDrawingIcon != null) _trayDrawingIcon.Dispose();
            _marketService.Dispose();
            _newsService.Dispose();
        }

        private void BuildUi()
        {
            var outerGrid = new Grid { Margin = new Thickness(8) };

            _rootBorder = new Border
            {
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(BgDarkColor),
                BorderBrush = new SolidColorBrush(BorderSubtleColor),
                BorderThickness = new Thickness(1),
                Opacity = _settings.Opacity,
                Padding = new Thickness(14, 12, 14, 12),
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 18,
                    ShadowDepth = 4,
                    Opacity = 0.55
                }
            };

            _rootBorder.MouseLeftButtonDown += (s, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed && !IsInteractiveControl(e.OriginalSource as DependencyObject))
                {
                    try { DragMove(); } catch { }
                }
            };

            var mainStack = new StackPanel();
            mainStack.Children.Add(BuildHeaderBar());
            mainStack.Children.Add(BuildTabBar());

            _ratesTabPanel = new StackPanel();
            _ratesTabPanel.Children.Add(BuildHeroCardsRow());
            _ratesTabPanel.Children.Add(BuildQuickMarketStrip());
            _ratesTabPanel.Children.Add(BuildDetailDrawer());
            _ratesTabPanel.Children.Add(BuildSourcesSection());
            _ratesTabPanel.Children.Add(BuildNewsSection());

            _ratesTabScroll = new ScrollViewer
            {
                MaxHeight = Math.Max(420, SystemParameters.WorkArea.Height - 96),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _ratesTabPanel
            };
            mainStack.Children.Add(_ratesTabScroll);

            _settingsTabScroll = BuildSettingsTab();
            _settingsTabScroll.Visibility = Visibility.Collapsed;
            mainStack.Children.Add(_settingsTabScroll);

            mainStack.Children.Add(BuildFooterBar());

            _rootBorder.Child = mainStack;
            outerGrid.Children.Add(_rootBorder);
            Content = outerGrid;
        }

        private UIElement BuildHeaderBar()
        {
            var header = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusDot = new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = new SolidColorBrush(GreenColor),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            left.Children.Add(_statusDot);

            left.Children.Add(new TextBlock
            {
                Text = "CANLI DÖVİZ & ALTIN",
                Foreground = new SolidColorBrush(TextPrimaryColor),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });

            _updateTimeText = new TextBlock
            {
                Text = "--:--",
                Foreground = new SolidColorBrush(TextSecondaryColor),
                FontSize = 11,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            left.Children.Add(_updateTimeText);
            header.Children.Add(left);

            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            _pinBtn = CreateHeaderButton("📌 Normal", "Sabitleme modunu değiştir (Normal / Üstte / Masaüstü)", (s, e) => CyclePinMode());
            _pinBtn.Width = double.NaN;
            _pinBtn.Padding = new Thickness(7, 3, 7, 3);
            _pinBtn.FontSize = 10.5;
            right.Children.Add(_pinBtn);

            _refreshBtn = CreateHeaderButton("↻", "Kurları şimdi yenile", async (s, e) => await RefreshDataAsync(true));
            _refreshBtn.Margin = new Thickness(4, 0, 0, 0);
            right.Children.Add(_refreshBtn);

            var gearBtn = CreateHeaderButton("⚙", "Ayarlar & Duvar Kağıdı sekmesini aç", (s, e) => SwitchTab(!_isSettingsTabActive));
            gearBtn.Margin = new Thickness(4, 0, 0, 0);
            right.Children.Add(gearBtn);

            var minBtn = CreateHeaderButton("—", "Sistem tepsisine gizle", (s, e) => Hide());
            minBtn.Margin = new Thickness(4, 0, 0, 0);
            right.Children.Add(minBtn);

            Grid.SetColumn(right, 1);
            header.Children.Add(right);
            return header;
        }

        private Button CreateHeaderButton(string text, string tooltip, RoutedEventHandler onClick)
        {
            var btn = new Button
            {
                Content = text,
                ToolTip = tooltip,
                Width = 24,
                Height = 22,
                Foreground = new SolidColorBrush(TextSecondaryColor),
                Background = new SolidColorBrush(Color.FromArgb(140, 30, 41, 59)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(60, 148, 163, 184)),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
                FontSize = 11.5,
                Padding = new Thickness(0)
            };
            var template = new ControlTemplate(typeof(Button));
            var borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.Name = "bd";
            borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            borderFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            borderFactory.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            borderFactory.AppendChild(cp);
            template.VisualTree = borderFactory;
            btn.Template = template;
            btn.Click += onClick;
            return btn;
        }

        private UIElement BuildHeroCardsRow()
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var cUsd = CreateHeroCard(AssetType.USD, "USD / TL", "$", UsdAccent);
            Grid.SetColumn(cUsd, 0);
            grid.Children.Add(cUsd);

            var cEur = CreateHeroCard(AssetType.EUR, "EUR / TL", "€", EurAccent);
            Grid.SetColumn(cEur, 2);
            grid.Children.Add(cEur);

            var cAltin = CreateHeroCard(AssetType.ALTIN, "GRAM ALTIN", "gr", GoldAccent);
            Grid.SetColumn(cAltin, 4);
            grid.Children.Add(cAltin);

            return grid;
        }

        private Border CreateHeroCard(AssetType asset, string label, string unitBadge, Color accent)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(CardBgColor),
                BorderBrush = new SolidColorBrush(BorderSubtleColor),
                BorderThickness = new Thickness(1.2),
                Padding = new Thickness(9, 8, 9, 8),
                Cursor = Cursors.Hand,
                ToolTip = "Gün içi hareket aralığını ve kaynak detaylarını görmek için tıklayın"
            };

            var stack = new StackPanel();

            // Top row: label + change badge
            var topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleTb = new TextBlock
            {
                Text = label,
                Foreground = new SolidColorBrush(accent),
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            topGrid.Children.Add(titleTb);

            var badgeBorder = new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Color.FromArgb(35, 148, 163, 184)),
                Padding = new Thickness(5, 1, 5, 1),
                VerticalAlignment = VerticalAlignment.Center
            };
            var badgeText = new TextBlock
            {
                Text = "--",
                Foreground = new SolidColorBrush(TextSecondaryColor),
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold
            };
            badgeBorder.Child = badgeText;
            Grid.SetColumn(badgeBorder, 1);
            topGrid.Children.Add(badgeBorder);
            stack.Children.Add(topGrid);

            // Big price
            var priceTb = new TextBlock
            {
                Text = "--,-- ₺",
                Foreground = new SolidColorBrush(TextPrimaryColor),
                FontSize = 16.5,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 4, 0, 2)
            };
            stack.Children.Add(priceTb);

            // Bid/Ask + detail chevron
            var bottomGrid = new Grid();
            bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bottomGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var bidAskTb = new TextBlock
            {
                Text = "A: -- / S: --",
                Foreground = new SolidColorBrush(TextMutedColor),
                FontSize = 9.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            bottomGrid.Children.Add(bidAskTb);

            var hintTb = new TextBlock
            {
                Text = "▾",
                Foreground = new SolidColorBrush(TextSecondaryColor),
                FontSize = 10,
                Margin = new Thickness(3, 0, 0, 0)
            };
            Grid.SetColumn(hintTb, 1);
            bottomGrid.Children.Add(hintTb);

            stack.Children.Add(bottomGrid);
            card.Child = stack;

            card.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                OnHeroCardClicked(asset);
            };
            card.MouseEnter += (s, e) =>
            {
                if (_selectedAsset != asset)
                    card.Background = new SolidColorBrush(CardHoverColor);
            };
            card.MouseLeave += (s, e) => UpdateHeroSelectionVisuals();

            _heroBorders[asset] = card;
            _heroPriceTexts[asset] = priceTb;
            _heroBidAskTexts[asset] = bidAskTb;
            _heroBadgeBorders[asset] = badgeBorder;
            _heroBadgeTexts[asset] = badgeText;
            _heroHintTexts[asset] = hintTb;

            return card;
        }

        private UIElement BuildQuickMarketStrip()
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _quickKapaliPill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(165, 22, 30, 48)),
                BorderBrush = new SolidColorBrush(BorderSubtleColor),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 5, 8, 5),
                Cursor = Cursors.Hand,
                ToolTip = "Kapalıçarşı gün içi aralığını görmek için tıklayın"
            };
            _quickKapaliText = new TextBlock
            {
                Text = "Kapalıçarşı: --",
                Foreground = new SolidColorBrush(TextSecondaryColor),
                FontSize = 10.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _quickKapaliPill.Child = _quickKapaliText;
            _quickKapaliPill.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                SelectSource("kapalicarsi", true);
            };
            Grid.SetColumn(_quickKapaliPill, 0);
            grid.Children.Add(_quickKapaliPill);

            _quickTcmbPill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(165, 22, 30, 48)),
                BorderBrush = new SolidColorBrush(BorderSubtleColor),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 5, 8, 5),
                Cursor = Cursors.Hand,
                ToolTip = "TCMB resmi kur detayını görmek için tıklayın"
            };
            _quickTcmbText = new TextBlock
            {
                Text = "TCMB: --",
                Foreground = new SolidColorBrush(TextSecondaryColor),
                FontSize = 10.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _quickTcmbPill.Child = _quickTcmbText;
            _quickTcmbPill.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                SelectSource("tcmb", true);
            };
            Grid.SetColumn(_quickTcmbPill, 2);
            grid.Children.Add(_quickTcmbPill);

            return grid;
        }

        private UIElement BuildDetailDrawer()
        {
            _detailDrawer = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(Color.FromArgb(225, 17, 25, 42)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, 56, 189, 248)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 0, 0, 8),
                Visibility = _isDetailExpanded ? Visibility.Visible : Visibility.Collapsed
            };

            var stack = new StackPanel();

            // Header row
            var topGrid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _detailTitleText = new TextBlock
            {
                Text = "USD / TRY · Serbest Piyasa",
                Foreground = new SolidColorBrush(TextPrimaryColor),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            topGrid.Children.Add(_detailTitleText);

            var rightPill = new Border
            {
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Color.FromArgb(40, 56, 189, 248)),
                Padding = new Thickness(6, 2, 6, 2)
            };
            _detailSourceBadgeText = new TextBlock
            {
                Text = "GÜN İÇİ DETAY",
                Foreground = new SolidColorBrush(UsdAccent),
                FontSize = 9.5,
                FontWeight = FontWeights.Bold
            };
            rightPill.Child = _detailSourceBadgeText;
            Grid.SetColumn(rightPill, 1);
            topGrid.Children.Add(rightPill);
            stack.Children.Add(topGrid);

            // Change vs yesterday + Bid/Ask/Spread row
            var midGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            midGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _detailChangePill = new Border
            {
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromArgb(40, 16, 185, 129)),
                Padding = new Thickness(7, 3, 7, 3),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _detailChangeBigText = new TextBlock
            {
                Text = "Düne Göre: --",
                Foreground = new SolidColorBrush(GreenColor),
                FontSize = 11,
                FontWeight = FontWeights.Bold
            };
            _detailChangePill.Child = _detailChangeBigText;
            midGrid.Children.Add(_detailChangePill);

            var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _detailPrevCloseText = new TextBlock
            {
                Text = "Dünkü Kapanış: --",
                Foreground = new SolidColorBrush(TextSecondaryColor),
                FontSize = 10
            };
            _detailBidAskSpreadText = new TextBlock
            {
                Text = "Alış: -- · Satış: -- · Makas: --",
                Foreground = new SolidColorBrush(TextMutedColor),
                FontSize = 9.8
            };
            infoStack.Children.Add(_detailPrevCloseText);
            infoStack.Children.Add(_detailBidAskSpreadText);
            Grid.SetColumn(infoStack, 1);
            midGrid.Children.Add(infoStack);
            stack.Children.Add(midGrid);

            // Intraday Range Header
            var rangeHead = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            rangeHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rangeHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            rangeHead.Children.Add(new TextBlock
            {
                Text = "Gün İçi Hareket Aralığı",
                Foreground = new SolidColorBrush(TextSecondaryColor),
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold
            });

            _rangeTypeBadge = new TextBlock
            {
                Text = "Resmi Aralık",
                Foreground = new SolidColorBrush(TextMutedColor),
                FontSize = 9.5
            };
            Grid.SetColumn(_rangeTypeBadge, 1);
            rangeHead.Children.Add(_rangeTypeBadge);
            stack.Children.Add(rangeHead);

            // Range Track + Marker
            _rangeBarCanvas = new Canvas { Height = 16, Margin = new Thickness(0, 1, 0, 2) };
            var trackBg = new Border
            {
                Width = 398,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = new LinearGradientBrush(
                    new GradientStopCollection
                    {
                        new GradientStop(RedColor, 0.0),
                        new GradientStop(GoldAccent, 0.5),
                        new GradientStop(GreenColor, 1.0)
                    }, 0)
            };
            Canvas.SetTop(trackBg, 5);
            Canvas.SetLeft(trackBg, 0);
            _rangeBarCanvas.Children.Add(trackBg);

            _rangeMarker = new Border
            {
                Width = 12,
                Height = 12,
                CornerRadius = new CornerRadius(6),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                BorderThickness = new Thickness(2)
            };
            Canvas.SetTop(_rangeMarker, 2);
            Canvas.SetLeft(_rangeMarker, 193);
            _rangeBarCanvas.Children.Add(_rangeMarker);
            stack.Children.Add(_rangeBarCanvas);

            // Min / Pos / Max labels
            var rangeLabels = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            rangeLabels.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rangeLabels.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rangeLabels.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _rangeMinText = new TextBlock
            {
                Text = "Min: --",
                Foreground = new SolidColorBrush(RedColor),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold
            };
            rangeLabels.Children.Add(_rangeMinText);

            _rangePosText = new TextBlock
            {
                Text = "--",
                Foreground = new SolidColorBrush(TextSecondaryColor),
                FontSize = 9.5,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetColumn(_rangePosText, 1);
            rangeLabels.Children.Add(_rangePosText);

            _rangeMaxText = new TextBlock
            {
                Text = "Max: --",
                Foreground = new SolidColorBrush(GreenColor),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold
            };
            Grid.SetColumn(_rangeMaxText, 2);
            rangeLabels.Children.Add(_rangeMaxText);
            stack.Children.Add(rangeLabels);

            _refRangeHintText = new TextBlock
            {
                Text = "",
                Foreground = new SolidColorBrush(TextMutedColor),
                FontSize = 9.5,
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 4)
            };
            stack.Children.Add(_refRangeHintText);

            // Mini Intraday Sparkline Box
            var sparkContainer = new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(Color.FromArgb(140, 11, 16, 28)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(40, 148, 163, 184)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(0, 2, 0, 0)
            };
            var sparkStack = new StackPanel();
            _sparklineCanvas = new Canvas { Height = 38, Width = 384, ClipToBounds = true };
            sparkStack.Children.Add(_sparklineCanvas);
            _sparklineInfoText = new TextBlock
            {
                Text = "Gün içi seyir kaydediliyor...",
                Foreground = new SolidColorBrush(TextMutedColor),
                FontSize = 9,
                Margin = new Thickness(0, 2, 0, 0)
            };
            sparkStack.Children.Add(_sparklineInfoText);
            sparkContainer.Child = sparkStack;
            stack.Children.Add(sparkContainer);

            _detailDrawer.Child = stack;
            return _detailDrawer;
        }

        private UIElement BuildSourcesSection()
        {
            var container = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(Color.FromArgb(185, 19, 27, 44)),
                BorderBrush = new SolidColorBrush(BorderSubtleColor),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 7, 8, 7),
                Margin = new Thickness(0, 0, 0, 6)
            };

            var stack = new StackPanel();

            // Table Header
            var head = new Grid { Margin = new Thickness(4, 0, 4, 5) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(126) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });

            AddHeaderCol(head, 0, "PİYASA / BANKA", HorizontalAlignment.Left);
            AddHeaderCol(head, 1, "ALIŞ", HorizontalAlignment.Right);
            AddHeaderCol(head, 2, "SATIŞ", HorizontalAlignment.Right);
            AddHeaderCol(head, 3, "MAKAS", HorizontalAlignment.Right);
            AddHeaderCol(head, 4, "DÜN %", HorizontalAlignment.Right);

            stack.Children.Add(head);

            _sourcesListPanel = new StackPanel();
            stack.Children.Add(_sourcesListPanel);

            container.Child = stack;
            return container;
        }

        private static void AddHeaderCol(Grid g, int col, string text, HorizontalAlignment align)
        {
            var tb = new TextBlock
            {
                Text = text,
                Foreground = new SolidColorBrush(TextMutedColor),
                FontSize = 9,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = align
            };
            Grid.SetColumn(tb, col);
            g.Children.Add(tb);
        }

        private UIElement BuildNewsSection()
        {
            var container = new Border
            {
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(Color.FromArgb(185, 19, 27, 44)),
                BorderBrush = new SolidColorBrush(BorderSubtleColor),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 7, 8, 7),
                Margin = new Thickness(0, 0, 0, 6)
            };

            var stack = new StackPanel();

            var head = new Grid { Margin = new Thickness(4, 0, 2, 5) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            head.Children.Add(new TextBlock
            {
                Text = "📰 GOOGLE SON DAKİKA",
                Foreground = new SolidColorBrush(GoldAccent),
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            });

            var catPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            AddNewsCategoryPill(catPanel, "Top", "Gündem");
            AddNewsCategoryPill(catPanel, "Economy", "Ekonomi");
            AddNewsCategoryPill(catPanel, "Breaking", "Son Dakika");
            Grid.SetColumn(catPanel, 1);
            head.Children.Add(catPanel);
            stack.Children.Add(head);

            _newsListPanel = new StackPanel();
            _newsListPanel.Children.Add(new TextBlock
            {
                Text = "Google Haberler yükleniyor...",
                Foreground = new SolidColorBrush(TextMutedColor),
                FontSize = 10,
                Margin = new Thickness(4, 2, 4, 2)
            });
            stack.Children.Add(_newsListPanel);

            container.Child = stack;
            UpdateNewsCategoryButtonStyles();
            return container;
        }

        private void AddNewsCategoryPill(StackPanel parent, string catKey, string label)
        {
            var btn = CreateHeaderButton(label, label + " haberleri", async (s, e) =>
            {
                _settings.NewsCategory = catKey;
                _settingsService.SaveSettings(_settings);
                UpdateNewsCategoryButtonStyles();
                await RefreshNewsOnlyAsync(catKey);
            });
            btn.Width = double.NaN;
            btn.Height = 18;
            btn.Padding = new Thickness(6, 1, 6, 1);
            btn.FontSize = 9;
            btn.Margin = new Thickness(3, 0, 0, 0);
            parent.Children.Add(btn);
            _newsCatButtons[catKey] = btn;
        }

        private void UpdateNewsCategoryButtonStyles()
        {
            string cur = string.IsNullOrWhiteSpace(_settings.NewsCategory) ? "Top" : _settings.NewsCategory;
            foreach (var kv in _newsCatButtons)
            {
                bool active = string.Equals(kv.Key, cur, StringComparison.OrdinalIgnoreCase);
                kv.Value.Background = new SolidColorBrush(active
                    ? Color.FromArgb(200, 120, 75, 12)
                    : Color.FromArgb(120, 30, 41, 59));
                kv.Value.BorderBrush = new SolidColorBrush(active
                    ? GoldAccent
                    : Color.FromArgb(50, 148, 163, 184));
                kv.Value.Foreground = new SolidColorBrush(active ? TextPrimaryColor : TextSecondaryColor);
            }
        }

        private async Task RefreshNewsOnlyAsync(string category)
        {
            var items = await _newsService.FetchNewsAsync(category, 8);
            if (_snapshot != null && items != null && items.Count > 0)
            {
                _snapshot.News = items;
                RenderNewsList();
                if (_isSettingsTabActive) UpdateWallpaperPreview();
            }
        }

        private void RenderNewsList()
        {
            if (_newsListPanel == null) return;
            _newsListPanel.Children.Clear();

            var items = (_snapshot != null && _snapshot.News != null) ? _snapshot.News : null;
            if (items == null || items.Count == 0)
            {
                _newsListPanel.Children.Add(new TextBlock
                {
                    Text = "Şu an haber alınamadı.",
                    Foreground = new SolidColorBrush(TextMutedColor),
                    FontSize = 10,
                    Margin = new Thickness(4, 2, 4, 2)
                });
                return;
            }

            int limit = Math.Min(4, items.Count);
            for (int i = 0; i < limit; i++)
            {
                var item = items[i];
                var row = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Background = Brushes.Transparent,
                    Padding = new Thickness(5, 3, 5, 3),
                    Margin = new Thickness(0, 1, 0, 1),
                    Cursor = Cursors.Hand,
                    ToolTip = item.Title + "\n(" + item.Source + " · " + item.TimeLabel + ")\nHaberin tamamını açmak için tıklayın"
                };

                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var dot = new Ellipse
                {
                    Width = 5,
                    Height = 5,
                    Fill = new SolidColorBrush(i == 0 ? GoldAccent : UsdAccent),
                    Margin = new Thickness(0, 5, 6, 0),
                    VerticalAlignment = VerticalAlignment.Top
                };
                g.Children.Add(dot);

                var titleTb = new TextBlock
                {
                    Text = item.Title,
                    Foreground = new SolidColorBrush(TextPrimaryColor),
                    FontSize = 10.5,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(titleTb, 1);
                g.Children.Add(titleTb);

                var metaTb = new TextBlock
                {
                    Text = item.Source + " · " + item.TimeLabel,
                    Foreground = new SolidColorBrush(TextMutedColor),
                    FontSize = 9,
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(metaTb, 2);
                g.Children.Add(metaTb);

                string targetUrl = item.Url;
                row.MouseLeftButtonUp += (s, e) =>
                {
                    e.Handled = true;
                    if (!string.IsNullOrWhiteSpace(targetUrl))
                    {
                        try { Process.Start(new ProcessStartInfo(targetUrl) { UseShellExecute = true }); } catch { }
                    }
                };
                row.MouseEnter += (s, e) => row.Background = new SolidColorBrush(Color.FromArgb(40, 148, 163, 184));
                row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;

                row.Child = g;
                _newsListPanel.Children.Add(row);
            }
        }

        private UIElement BuildFooterBar()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _footerStatusText = new TextBlock
            {
                Text = "Veriler yükleniyor...",
                Foreground = new SolidColorBrush(TextMutedColor),
                FontSize = 9.5,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            grid.Children.Add(_footerStatusText);

            var hint = new TextBlock
            {
                Text = "Satıra tıkla → Gün içi aralık",
                Foreground = new SolidColorBrush(TextMutedColor),
                FontSize = 9.5
            };
            Grid.SetColumn(hint, 1);
            grid.Children.Add(hint);

            return grid;
        }

        private void OnHeroCardClicked(AssetType asset)
        {
            if (_selectedAsset == asset)
            {
                _isDetailExpanded = !_isDetailExpanded;
            }
            else
            {
                _selectedAsset = asset;
                _isDetailExpanded = true;
            }
            _settings.SelectedAsset = _selectedAsset.ToString();
            _settings.IsDetailExpanded = _isDetailExpanded;
            _settingsService.SaveSettings(_settings);

            _detailDrawer.Visibility = _isDetailExpanded ? Visibility.Visible : Visibility.Collapsed;
            RenderSnapshot();
        }

        private void SelectSource(string sourceId, bool ensureExpanded)
        {
            _selectedSourceId = sourceId;
            if (ensureExpanded) _isDetailExpanded = true;
            _settings.SelectedSourceId = _selectedSourceId;
            _settings.IsDetailExpanded = _isDetailExpanded;
            _settingsService.SaveSettings(_settings);

            _detailDrawer.Visibility = _isDetailExpanded ? Visibility.Visible : Visibility.Collapsed;
            RenderSnapshot();
        }

        private async Task RefreshDataAsync(bool includeAllBankChanges)
        {
            if (_isRefreshing) return;
            _isRefreshing = true;
            _refreshBtn.IsEnabled = false;
            _statusDot.Fill = new SolidColorBrush(GoldAccent);
            _footerStatusText.Text = "Canlı veriler güncelleniyor...";

            try
            {
                bool needAllBanks = includeAllBankChanges ||
                    (_settings.Wallpaper != null && _settings.Wallpaper.Enabled && _settings.Wallpaper.ShowBanks && _settings.Wallpaper.ShowChangePercent);
                var prevNews = _snapshot != null ? _snapshot.News : null;
                string newsCat = (_isSettingsTabActive && _settings.Wallpaper != null)
                    ? _settings.Wallpaper.NewsCategory
                    : _settings.NewsCategory;
                var marketTask = _marketService.FetchSnapshotAsync(_selectedAsset, needAllBanks);
                var newsTask = _newsService.FetchNewsAsync(newsCat, 8);
                await Task.WhenAll(marketTask, newsTask);

                var snap = marketTask.Result;
                if (newsTask.Result != null && newsTask.Result.Count > 0)
                    snap.News = newsTask.Result;
                else if (prevNews != null)
                    snap.News = prevNews;

                _snapshot = snap;
                RenderSnapshot();
                UpdateTrayTooltip();

                if (_settings.Wallpaper != null && _settings.Wallpaper.Enabled)
                {
                    if ((DateTime.Now - _lastWallpaperAppliedAt).TotalSeconds >= (_settings.Wallpaper.UpdateIntervalSeconds - 3))
                    {
                        await ApplyWallpaperNowAsync(false);
                    }
                }

                _statusDot.Fill = new SolidColorBrush(string.IsNullOrEmpty(snap.ErrorSummary) ? GreenColor : GoldAccent);
                _updateTimeText.Text = snap.FetchedAt.ToString("HH:mm:ss");
                string wpTag = (_settings.Wallpaper != null && _settings.Wallpaper.Enabled) ? " · Duvar Kağıdı: Açık" : "";
                _footerStatusText.Text = string.IsNullOrEmpty(snap.ErrorSummary)
                    ? "8 kaynak güncel · " + _settings.RefreshSeconds + " sn" + wpTag
                    : "Kısmi uyarı: " + snap.ErrorSummary;
            }
            catch (Exception ex)
            {
                _statusDot.Fill = new SolidColorBrush(RedColor);
                _footerStatusText.Text = "Bağlantı hatası: " + ex.Message;
            }
            finally
            {
                _refreshBtn.IsEnabled = true;
                _isRefreshing = false;
            }
        }

        private async Task OnWallpaperTimerTickAsync()
        {
            if (_settings.Wallpaper == null || !_settings.Wallpaper.Enabled)
            {
                _wallpaperTimer.Stop();
                return;
            }

            // Refresh live data if stale (> 20s) before rendering wallpaper
            if (_snapshot == null || (DateTime.Now - _snapshot.FetchedAt).TotalSeconds >= 20)
            {
                await RefreshDataAsync(false);
            }
            else if ((DateTime.Now - _lastWallpaperAppliedAt).TotalSeconds >= (_settings.Wallpaper.UpdateIntervalSeconds - 3))
            {
                await ApplyWallpaperNowAsync(false);
            }
        }

        private void RenderSnapshot()
        {
            UpdateHeroSelectionVisuals();
            if (_snapshot == null) return;

            // 1. Update 3 Hero Cards (Serbest Piyasa primary)
            foreach (AssetType asset in Enum.GetValues(typeof(AssetType)))
            {
                var q = FindQuote("serbest", asset);
                if (q != null && q.IsAvailable)
                {
                    _heroPriceTexts[asset].Text = FormatPrice(q.DisplayPrice, asset) + " ₺";
                    _heroBidAskTexts[asset].Text = string.Format(TrCulture, "A: {0} / S: {1}",
                        FormatCompact(q.Buy, asset), FormatCompact(q.Sell, asset));
                    ApplyChangeBadge(_heroBadgeBorders[asset], _heroBadgeTexts[asset], q.ChangePercent);
                }
                else
                {
                    _heroPriceTexts[asset].Text = "--,-- ₺";
                    _heroBidAskTexts[asset].Text = "Veri bekleniyor";
                    ApplyChangeBadge(_heroBadgeBorders[asset], _heroBadgeTexts[asset], null);
                }
            }

            // 2. Quick Kapalicarsi & TCMB strip for active asset
            var qKc = FindQuote("kapalicarsi", _selectedAsset);
            if (qKc != null && qKc.IsAvailable)
            {
                _quickKapaliText.Text = string.Format(TrCulture, "Kapalıçarşı: {0} / {1} ({2})",
                    FormatCompact(qKc.Buy, _selectedAsset),
                    FormatCompact(qKc.Sell, _selectedAsset),
                    FormatChangeShort(qKc.ChangePercent));
            }
            else
            {
                _quickKapaliText.Text = "Kapalıçarşı: Veri yok";
            }

            var qTcmb = FindQuote("tcmb", _selectedAsset);
            if (qTcmb != null && qTcmb.IsAvailable)
            {
                _quickTcmbText.Text = string.Format(TrCulture, "TCMB: {0} / {1} ({2})",
                    FormatCompact(qTcmb.Buy, _selectedAsset),
                    FormatCompact(qTcmb.Sell, _selectedAsset),
                    FormatChangeShort(qTcmb.ChangePercent));
            }
            else
            {
                _quickTcmbText.Text = _selectedAsset == AssetType.ALTIN
                    ? "TCMB: Resmi gram altın kuru yok"
                    : "TCMB: Veri yok";
            }

            // 3. Detail Drawer
            RenderDetailDrawer();

            // 4. Sources Comparison Table
            RenderSourcesList();

            // 5. Google Breaking News
            RenderNewsList();

            // 6. Refresh live wallpaper preview if settings tab is open
            if (_isSettingsTabActive)
            {
                UpdateWallpaperPreview();
            }
        }

        private void UpdateHeroSelectionVisuals()
        {
            foreach (AssetType asset in Enum.GetValues(typeof(AssetType)))
            {
                Border b = _heroBorders[asset];
                bool active = (asset == _selectedAsset);
                Color accent = GetAssetAccent(asset);
                b.BorderBrush = active
                    ? new SolidColorBrush(accent)
                    : new SolidColorBrush(BorderSubtleColor);
                b.Background = active
                    ? new SolidColorBrush(Color.FromArgb(235, 28, 40, 64))
                    : new SolidColorBrush(CardBgColor);
                _heroHintTexts[asset].Text = (active && _isDetailExpanded) ? "▴" : "▾";
                _heroHintTexts[asset].Foreground = active
                    ? new SolidColorBrush(accent)
                    : new SolidColorBrush(TextMutedColor);
            }
        }

        private void RenderDetailDrawer()
        {
            if (!_isDetailExpanded) return;

            var q = FindQuote(_selectedSourceId, _selectedAsset);
            if (q == null || !q.IsAvailable)
            {
                q = FindQuote("serbest", _selectedAsset);
            }
            if (q == null) return;

            Color accent = GetAssetAccent(_selectedAsset);
            _detailDrawer.BorderBrush = new SolidColorBrush(Color.FromArgb(110, accent.R, accent.G, accent.B));
            _detailTitleText.Text = GetAssetDisplayName(_selectedAsset) + " · " + q.SourceName;
            _detailSourceBadgeText.Text = string.IsNullOrEmpty(q.UpdateTime) ? "GÜN İÇİ" : "SAAT " + q.UpdateTime;
            _detailSourceBadgeText.Foreground = new SolidColorBrush(accent);

            // Change pill
            if (q.ChangePercent.HasValue)
            {
                decimal pct = q.ChangePercent.Value;
                bool up = pct > 0m;
                bool down = pct < 0m;
                Color c = up ? GreenColor : (down ? RedColor : TextSecondaryColor);
                _detailChangePill.Background = new SolidColorBrush(Color.FromArgb(38, c.R, c.G, c.B));
                _detailChangeBigText.Foreground = new SolidColorBrush(c);

                string arrow = up ? "▲ +" : (down ? "▼ " : "• ");
                string amtStr = "";
                if (q.ChangeAmount.HasValue)
                {
                    amtStr = string.Format(TrCulture, " ({0}{1} ₺)",
                        q.ChangeAmount.Value >= 0 ? "+" : "",
                        FormatPrice(q.ChangeAmount.Value, _selectedAsset));
                }
                _detailChangeBigText.Text = string.Format(TrCulture, "Düne Göre: {0}%{1:N2}{2}", arrow, pct, amtStr);

                decimal prevClose = q.DisplayPrice / (1m + (pct / 100m));
                if (q.Kind == SourceKind.Tcmb && !string.IsNullOrEmpty(_snapshot.TcmbPrevDateLabel))
                {
                    _detailPrevCloseText.Text = string.Format(TrCulture, "Önceki İş Günü ({0}): {1} ₺",
                        _snapshot.TcmbPrevDateLabel, FormatPrice(prevClose, _selectedAsset));
                }
                else
                {
                    _detailPrevCloseText.Text = string.Format(TrCulture, "Dünkü Kapanış (Ref): {0} ₺",
                        FormatPrice(prevClose, _selectedAsset));
                }
            }
            else
            {
                _detailChangePill.Background = new SolidColorBrush(Color.FromArgb(35, 148, 163, 184));
                _detailChangeBigText.Foreground = new SolidColorBrush(TextSecondaryColor);
                _detailChangeBigText.Text = "Düne Göre: --";
                _detailPrevCloseText.Text = "Dünkü Kapanış: Hesaplanıyor";
            }

            _detailBidAskSpreadText.Text = string.Format(TrCulture, "Alış: {0} ₺ · Satış: {1} ₺ · Makas: {2} ₺ (%{3:N2})",
                FormatPrice(q.Buy, _selectedAsset),
                FormatPrice(q.Sell, _selectedAsset),
                FormatPrice(q.Spread, _selectedAsset),
                q.SpreadPercent);

            // Intraday Range
            decimal low = q.DayLow ?? q.DisplayPrice;
            decimal high = q.DayHigh ?? q.DisplayPrice;
            decimal span = high - low;
            decimal spanPct = low > 0m ? (span / low) * 100m : 0m;

            _rangeTypeBadge.Text = q.IsObservedRange ? "Gözlemlenen Gün İçi Aralık" : "Resmi Gün İçi Aralık";
            _rangeMinText.Text = "En Düşük: " + FormatPrice(low, _selectedAsset) + " ₺";
            _rangeMaxText.Text = "En Yüksek: " + FormatPrice(high, _selectedAsset) + " ₺";
            _rangePosText.Text = span > 0m
                ? string.Format(TrCulture, "%{0:N0} · Bant: {1} ₺ (%{2:N2})", q.RangeProgress * 100.0, FormatPrice(span, _selectedAsset), spanPct)
                : "Gün içi bant sabit (tek nokta)";

            double trackWidth = 398.0;
            double markerX = q.RangeProgress * (trackWidth - 12.0);
            Canvas.SetLeft(_rangeMarker, markerX);

            // If viewing a bank or TCMB (observed range), also show Serbest Piyasa official range as benchmark
            var serbestRef = FindQuote("serbest", _selectedAsset);
            if (q.IsObservedRange && serbestRef != null && serbestRef.DayLow.HasValue && serbestRef.DayHigh.HasValue)
            {
                _refRangeHintText.Visibility = Visibility.Visible;
                _refRangeHintText.Text = string.Format(TrCulture,
                    "Serbest Piyasa Resmi Günlük Aralık: {0} ₺ – {1} ₺",
                    FormatPrice(serbestRef.DayLow.Value, _selectedAsset),
                    FormatPrice(serbestRef.DayHigh.Value, _selectedAsset));
            }
            else
            {
                _refRangeHintText.Visibility = Visibility.Collapsed;
            }

            // Sparkline
            RenderSparkline(q, accent);
        }

        private void RenderSparkline(MarketQuote q, Color accent)
        {
            _sparklineCanvas.Children.Clear();
            var state = _marketService.GetRangeState(q.SourceId, q.Asset);
            var ticks = (state != null && state.Ticks != null) ? state.Ticks : new List<IntradayTick>();

            if (ticks.Count < 2)
            {
                var line = new Line
                {
                    X1 = 0,
                    X2 = 384,
                    Y1 = 19,
                    Y2 = 19,
                    Stroke = new SolidColorBrush(Color.FromArgb(120, accent.R, accent.G, accent.B)),
                    StrokeThickness = 1.5,
                    StrokeDashArray = new DoubleCollection { 4, 3 }
                };
                _sparklineCanvas.Children.Add(line);
                var dot = new Ellipse { Width = 6, Height = 6, Fill = new SolidColorBrush(accent) };
                Canvas.SetLeft(dot, 376);
                Canvas.SetTop(dot, 16);
                _sparklineCanvas.Children.Add(dot);

                _sparklineInfoText.Text = string.Format(TrCulture,
                    "Gün içi grafik kaydı başlatıldı ({0} · {1} ₺)",
                    ticks.Count == 1 ? ticks[0].Time : DateTime.Now.ToString("HH:mm"),
                    FormatPrice(q.DisplayPrice, q.Asset));
                return;
            }

            decimal minV = ticks.Min(t => t.Value);
            decimal maxV = ticks.Max(t => t.Value);
            decimal vSpan = maxV - minV;

            double w = 384.0;
            double h = 34.0;
            double topPad = 2.0;

            var poly = new Polyline
            {
                Stroke = new SolidColorBrush(accent),
                StrokeThickness = 1.8,
                StrokeLineJoin = PenLineJoin.Round
            };
            var area = new Polygon
            {
                Fill = new LinearGradientBrush(
                    Color.FromArgb(75, accent.R, accent.G, accent.B),
                    Color.FromArgb(5, accent.R, accent.G, accent.B),
                    90)
            };

            area.Points.Add(new Point(0, h + topPad));
            for (int i = 0; i < ticks.Count; i++)
            {
                double x = (double)i / (ticks.Count - 1) * w;
                double norm = vSpan > 0m ? (double)((ticks[i].Value - minV) / vSpan) : 0.5;
                double y = topPad + (1.0 - norm) * (h - 4.0);
                var pt = new Point(x, y);
                poly.Points.Add(pt);
                area.Points.Add(pt);
            }
            area.Points.Add(new Point(w, h + topPad));

            _sparklineCanvas.Children.Add(area);
            _sparklineCanvas.Children.Add(poly);

            var lastPt = poly.Points[poly.Points.Count - 1];
            var endDot = new Ellipse { Width = 6, Height = 6, Fill = Brushes.White, Stroke = new SolidColorBrush(accent), StrokeThickness = 1.5 };
            Canvas.SetLeft(endDot, Math.Max(0, lastPt.X - 3));
            Canvas.SetTop(endDot, Math.Max(0, lastPt.Y - 3));
            _sparklineCanvas.Children.Add(endDot);

            _sparklineInfoText.Text = string.Format(TrCulture,
                "Bugün {0} – {1} arası {2} veri noktası (Gözlenen: {3} – {4} ₺)",
                ticks[0].Time,
                ticks[ticks.Count - 1].Time,
                ticks.Count,
                FormatPrice(minV, q.Asset),
                FormatPrice(maxV, q.Asset));
        }

        private void RenderSourcesList()
        {
            _sourcesListPanel.Children.Clear();
            if (_snapshot == null) return;

            var orderedIds = new[] { "serbest", "kapalicarsi", "tcmb", "ziraat", "garanti", "akbank", "yapikredi", "vakifbank" };
            var quotes = orderedIds
                .Select(id => FindQuote(id, _selectedAsset))
                .Where(q => q != null)
                .ToList();

            // Best buy (highest) and best sell (lowest) among available sources for highlight
            var available = quotes.Where(q => q.IsAvailable && q.Buy > 0m && q.Sell > 0m).ToList();
            decimal bestBuy = available.Count > 0 ? available.Max(q => q.Buy) : -1m;
            decimal bestSell = available.Count > 0 ? available.Min(q => q.Sell) : -1m;

            foreach (var q in quotes)
            {
                bool isSelected = string.Equals(q.SourceId, _selectedSourceId, StringComparison.OrdinalIgnoreCase);

                var rowBorder = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Background = isSelected
                        ? new SolidColorBrush(Color.FromArgb(55, 56, 189, 248))
                        : Brushes.Transparent,
                    BorderBrush = isSelected
                        ? new SolidColorBrush(Color.FromArgb(110, 56, 189, 248))
                        : Brushes.Transparent,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(5, 4, 5, 4),
                    Margin = new Thickness(0, 1, 0, 1),
                    Cursor = q.IsAvailable ? Cursors.Hand : Cursors.Arrow
                };

                var rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(126) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });

                // Name + type tag
                var namePanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var tagColor = GetSourceTagColor(q.Kind);
                namePanel.Children.Add(new Border
                {
                    Width = 3,
                    Height = 12,
                    CornerRadius = new CornerRadius(1.5),
                    Background = new SolidColorBrush(tagColor),
                    Margin = new Thickness(0, 0, 6, 0)
                });
                namePanel.Children.Add(new TextBlock
                {
                    Text = q.SourceName,
                    Foreground = new SolidColorBrush(q.IsAvailable ? TextPrimaryColor : TextMutedColor),
                    FontSize = 11,
                    FontWeight = isSelected ? FontWeights.Bold : FontWeights.Medium,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                rowGrid.Children.Add(namePanel);

                if (q.IsAvailable)
                {
                    bool isBestBuy = (q.Buy == bestBuy && bestBuy > 0m);
                    bool isBestSell = (q.Sell == bestSell && bestSell > 0m);

                    var buyTb = new TextBlock
                    {
                        Text = FormatCompact(q.Buy, _selectedAsset),
                        Foreground = new SolidColorBrush(isBestBuy ? GreenColor : TextPrimaryColor),
                        FontSize = 11,
                        FontWeight = isBestBuy ? FontWeights.Bold : FontWeights.Normal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(buyTb, 1);
                    rowGrid.Children.Add(buyTb);

                    var sellTb = new TextBlock
                    {
                        Text = FormatCompact(q.Sell, _selectedAsset),
                        Foreground = new SolidColorBrush(isBestSell ? UsdAccent : TextPrimaryColor),
                        FontSize = 11,
                        FontWeight = isBestSell ? FontWeights.Bold : FontWeights.Normal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(sellTb, 2);
                    rowGrid.Children.Add(sellTb);

                    var spreadTb = new TextBlock
                    {
                        Text = string.Format(TrCulture, "%{0:N2}", q.SpreadPercent),
                        Foreground = new SolidColorBrush(TextMutedColor),
                        FontSize = 10,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(spreadTb, 3);
                    rowGrid.Children.Add(spreadTb);

                    var chgTb = new TextBlock
                    {
                        Text = FormatChangeShort(q.ChangePercent),
                        Foreground = new SolidColorBrush(GetChangeColor(q.ChangePercent)),
                        FontSize = 10.5,
                        FontWeight = FontWeights.SemiBold,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(chgTb, 4);
                    rowGrid.Children.Add(chgTb);

                    string capturedId = q.SourceId;
                    rowBorder.MouseLeftButtonUp += (s, e) =>
                    {
                        e.Handled = true;
                        SelectSource(capturedId, true);
                    };
                    rowBorder.MouseEnter += (s, e) =>
                    {
                        if (!string.Equals(_selectedSourceId, capturedId, StringComparison.OrdinalIgnoreCase))
                            rowBorder.Background = new SolidColorBrush(Color.FromArgb(40, 148, 163, 184));
                    };
                    rowBorder.MouseLeave += (s, e) =>
                    {
                        if (!string.Equals(_selectedSourceId, capturedId, StringComparison.OrdinalIgnoreCase))
                            rowBorder.Background = Brushes.Transparent;
                    };
                }
                else
                {
                    var naTb = new TextBlock
                    {
                        Text = _selectedAsset == AssetType.ALTIN && q.Kind == SourceKind.Tcmb
                            ? "Resmi gram altın yok"
                            : "Veri alınamadı",
                        Foreground = new SolidColorBrush(TextMutedColor),
                        FontSize = 10,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(naTb, 1);
                    Grid.SetColumnSpan(naTb, 4);
                    rowGrid.Children.Add(naTb);
                }

                rowBorder.Child = rowGrid;
                _sourcesListPanel.Children.Add(rowBorder);
            }
        }

        private MarketQuote FindQuote(string sourceId, AssetType asset)
        {
            if (_snapshot == null || _snapshot.Quotes == null) return null;
            return _snapshot.Quotes.FirstOrDefault(q =>
                string.Equals(q.SourceId, sourceId, StringComparison.OrdinalIgnoreCase) && q.Asset == asset);
        }

        private void CyclePinMode()
        {
            if (_pinMode == PinMode.Normal) _pinMode = PinMode.Topmost;
            else if (_pinMode == PinMode.Topmost) _pinMode = PinMode.Desktop;
            else _pinMode = PinMode.Normal;

            _settings.PinMode = _pinMode.ToString();
            _settingsService.SaveSettings(_settings);
            ApplyPinMode();
        }

        private void SetPinMode(PinMode mode)
        {
            _pinMode = mode;
            _settings.PinMode = mode.ToString();
            _settingsService.SaveSettings(_settings);
            ApplyPinMode();
        }

        private void ApplyPinMode()
        {
            if (_pinMode == PinMode.Topmost)
            {
                Topmost = true;
                _pinBtn.Content = "📌 Üstte";
                _pinBtn.Foreground = new SolidColorBrush(UsdAccent);
            }
            else if (_pinMode == PinMode.Desktop)
            {
                Topmost = false;
                _pinBtn.Content = "🖥 Masaüstü";
                _pinBtn.Foreground = new SolidColorBrush(GoldAccent);
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd != IntPtr.Zero)
                {
                    SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
            }
            else
            {
                Topmost = false;
                _pinBtn.Content = "📌 Normal";
                _pinBtn.Foreground = new SolidColorBrush(TextSecondaryColor);
            }
        }

        private void ShowSettingsMenu(Button anchor)
        {
            var menu = new ContextMenu();

            // Refresh intervals
            var refreshItem = new MenuItem { Header = "Yenileme Sıklığı" };
            foreach (int sec in new[] { 15, 30, 60, 300 })
            {
                int captured = sec;
                string label = sec < 60 ? sec + " saniye" : (sec / 60) + " dakika";
                var sub = new MenuItem { Header = label, IsChecked = (_settings.RefreshSeconds == sec) };
                sub.Click += (s, e) =>
                {
                    _settings.RefreshSeconds = captured;
                    _settingsService.SaveSettings(_settings);
                    _refreshTimer.Interval = TimeSpan.FromSeconds(captured);
                    if (_snapshot != null)
                        _footerStatusText.Text = "8 kaynak güncel · Otomatik: " + captured + " sn";
                };
                refreshItem.Items.Add(sub);
            }
            menu.Items.Add(refreshItem);

            // Opacity
            var opacityItem = new MenuItem { Header = "Widget Şeffaflığı" };
            foreach (double op in new[] { 1.0, 0.96, 0.88, 0.78 })
            {
                double captured = op;
                var sub = new MenuItem { Header = "%" + Math.Round(op * 100), IsChecked = Math.Abs(_settings.Opacity - op) < 0.02 };
                sub.Click += (s, e) =>
                {
                    _settings.Opacity = captured;
                    _rootBorder.Opacity = captured;
                    _settingsService.SaveSettings(_settings);
                };
                opacityItem.Items.Add(sub);
            }
            menu.Items.Add(opacityItem);

            // Pin modes
            var pinMenu = new MenuItem { Header = "Görünüm / Sabitleme" };
            var mNormal = new MenuItem { Header = "Normal Pencere", IsChecked = _pinMode == PinMode.Normal };
            mNormal.Click += (s, e) => SetPinMode(PinMode.Normal);
            var mTop = new MenuItem { Header = "Her Zaman Üstte", IsChecked = _pinMode == PinMode.Topmost };
            mTop.Click += (s, e) => SetPinMode(PinMode.Topmost);
            var mDesk = new MenuItem { Header = "Masaüstüne Sabitle", IsChecked = _pinMode == PinMode.Desktop };
            mDesk.Click += (s, e) => SetPinMode(PinMode.Desktop);
            pinMenu.Items.Add(mNormal);
            pinMenu.Items.Add(mTop);
            pinMenu.Items.Add(mDesk);
            menu.Items.Add(pinMenu);

            // Windows Startup
            bool startupEnabled = _settingsService.IsStartupEnabled();
            var startupItem = new MenuItem { Header = "Windows ile Başlat", IsChecked = startupEnabled };
            startupItem.Click += (s, e) =>
            {
                string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                _settingsService.SetStartupEnabled(!startupEnabled, exePath);
            };
            menu.Items.Add(startupItem);

            menu.Items.Add(new Separator());

            var hideItem = new MenuItem { Header = "Sistem Tepsisine Gizle" };
            hideItem.Click += (s, e) => Hide();
            menu.Items.Add(hideItem);

            var exitItem = new MenuItem { Header = "Çıkış" };
            exitItem.Click += (s, e) => ExitApp();
            menu.Items.Add(exitItem);

            menu.PlacementTarget = anchor;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        private void InitializeTrayIcon()
        {
            _trayDrawingIcon = IconHelper.CreateTrayIcon();
            _trayIcon = new Forms.NotifyIcon
            {
                Icon = _trayDrawingIcon,
                Text = "Döviz & Altın Widget",
                Visible = true
            };

            var ctx = new Forms.ContextMenuStrip();
            ctx.Items.Add("Göster / Gizle", null, (s, e) => ToggleVisibility());
            ctx.Items.Add("Duvar Kağıdı & Ayarlar", null, (s, e) => Dispatcher.Invoke(() =>
            {
                if (!IsVisible) ToggleVisibility();
                SwitchTab(true);
            }));
            ctx.Items.Add("Şimdi Yenile", null, async (s, e) => await Dispatcher.InvokeAsync(async () => await RefreshDataAsync(true)));
            ctx.Items.Add(new Forms.ToolStripSeparator());
            ctx.Items.Add("Duvar Kağıdını Şimdi Güncelle", null, async (s, e) => await Dispatcher.InvokeAsync(async () => await ApplyWallpaperNowAsync(true)));
            ctx.Items.Add("Orijinal Duvar Kağıdına Dön", null, (s, e) => Dispatcher.Invoke(RestoreOriginalWallpaperNow));
            ctx.Items.Add(new Forms.ToolStripSeparator());
            ctx.Items.Add("Normal Mod", null, (s, e) => Dispatcher.Invoke(() => SetPinMode(PinMode.Normal)));
            ctx.Items.Add("Her Zaman Üstte", null, (s, e) => Dispatcher.Invoke(() => SetPinMode(PinMode.Topmost)));
            ctx.Items.Add("Masaüstüne Sabitle", null, (s, e) => Dispatcher.Invoke(() => SetPinMode(PinMode.Desktop)));
            ctx.Items.Add(new Forms.ToolStripSeparator());
            ctx.Items.Add("Çıkış", null, (s, e) => Dispatcher.Invoke(ExitApp));

            _trayIcon.ContextMenuStrip = ctx;
            _trayIcon.DoubleClick += (s, e) => Dispatcher.Invoke(ToggleVisibility);
        }

        private void ToggleVisibility()
        {
            if (IsVisible)
            {
                Hide();
            }
            else
            {
                Show();
                WindowState = WindowState.Normal;
                Activate();
                ApplyPinMode();
            }
        }

        private void ExitApp()
        {
            _isExiting = true;
            Close();
            Application.Current.Shutdown();
        }

        private void UpdateTrayTooltip()
        {
            if (_trayIcon == null || _snapshot == null) return;
            var u = FindQuote("serbest", AssetType.USD);
            var e = FindQuote("serbest", AssetType.EUR);
            var a = FindQuote("serbest", AssetType.ALTIN);
            string txt = string.Format(TrCulture, "USD: {0} | EUR: {1} | Altın: {2}",
                u != null && u.IsAvailable ? FormatCompact(u.DisplayPrice, AssetType.USD) : "--",
                e != null && e.IsAvailable ? FormatCompact(e.DisplayPrice, AssetType.EUR) : "--",
                a != null && a.IsAvailable ? FormatCompact(a.DisplayPrice, AssetType.ALTIN) : "--");
            if (txt.Length > 63) txt = txt.Substring(0, 63);
            _trayIcon.Text = txt;
        }

        private static void ApplyChangeBadge(Border border, TextBlock text, decimal? changePct)
        {
            if (!changePct.HasValue)
            {
                border.Background = new SolidColorBrush(Color.FromArgb(35, 148, 163, 184));
                text.Foreground = new SolidColorBrush(TextSecondaryColor);
                text.Text = "--";
                return;
            }

            decimal val = changePct.Value;
            Color c = val > 0m ? GreenColor : (val < 0m ? RedColor : TextSecondaryColor);
            string arrow = val > 0m ? "▲ " : (val < 0m ? "▼ " : "");
            border.Background = new SolidColorBrush(Color.FromArgb(38, c.R, c.G, c.B));
            text.Foreground = new SolidColorBrush(c);
            text.Text = string.Format(TrCulture, "{0}%{1:N2}", arrow, val);
        }

        private static Color GetChangeColor(decimal? changePct)
        {
            if (!changePct.HasValue) return TextMutedColor;
            if (changePct.Value > 0m) return GreenColor;
            if (changePct.Value < 0m) return RedColor;
            return TextSecondaryColor;
        }

        private static Color GetAssetAccent(AssetType asset)
        {
            switch (asset)
            {
                case AssetType.USD: return UsdAccent;
                case AssetType.EUR: return EurAccent;
                case AssetType.ALTIN: return GoldAccent;
                default: return UsdAccent;
            }
        }

        private static string GetAssetDisplayName(AssetType asset)
        {
            switch (asset)
            {
                case AssetType.USD: return "USD / TRY";
                case AssetType.EUR: return "EUR / TRY";
                case AssetType.ALTIN: return "GRAM ALTIN / TRY";
                default: return asset.ToString();
            }
        }

        private static Color GetSourceTagColor(SourceKind kind)
        {
            switch (kind)
            {
                case SourceKind.SerbestPiyasa: return UsdAccent;
                case SourceKind.Kapalicarsi: return GoldAccent;
                case SourceKind.Tcmb: return Color.FromRgb(192, 132, 252);
                case SourceKind.Bank: return GreenColor;
                default: return TextSecondaryColor;
            }
        }

        private static string FormatPrice(decimal val, AssetType asset)
        {
            return asset == AssetType.ALTIN
                ? val.ToString("N2", TrCulture)
                : val.ToString("N4", TrCulture);
        }

        private static string FormatCompact(decimal val, AssetType asset)
        {
            return asset == AssetType.ALTIN
                ? val.ToString("N2", TrCulture)
                : val.ToString("N4", TrCulture);
        }

        private static string FormatChangeShort(decimal? changePct)
        {
            if (!changePct.HasValue) return "--";
            decimal v = changePct.Value;
            string prefix = v > 0m ? "+" : "";
            return string.Format(TrCulture, "{0}%{1:N2}", prefix, v);
        }
    }
}
