using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DovizWidget.Models;
using DovizWidget.Services;
using Microsoft.Win32;

namespace DovizWidget.UI
{
    public partial class WidgetWindow
    {
        private bool _suppressSettingsEvents = false;

        private Image _wpPreviewImage;
        private TextBlock _wpStatusText;
        private CheckBox _wpAutoEnableCheck;

        private Slider _wpPosXSlider;
        private Slider _wpPosYSlider;
        private TextBlock _wpPosXLabel;
        private TextBlock _wpPosYLabel;
        private Dictionary<string, Button> _presetButtons = new Dictionary<string, Button>();

        private Slider _wpScaleSlider;
        private TextBlock _wpScaleLabel;
        private Slider _wpOpacitySlider;
        private TextBlock _wpOpacityLabel;
        private Dictionary<string, Button> _bgModeButtons = new Dictionary<string, Button>();
        private Dictionary<int, Button> _wpIntervalButtons = new Dictionary<int, Button>();

        private CheckBox _chkShowBanks;
        private WrapPanel _bankChecksWrap;
        private Dictionary<string, Button> _wpNewsCatButtons = new Dictionary<string, Button>();
        private Dictionary<int, Button> _wpNewsCountButtons = new Dictionary<int, Button>();

        private Dictionary<int, Button> _widgetRefreshButtons = new Dictionary<int, Button>();
        private Dictionary<PinMode, Button> _widgetPinButtons = new Dictionary<PinMode, Button>();

        private UIElement BuildTabBar()
        {
            var bar = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(170, 17, 25, 42)),
                BorderBrush = new SolidColorBrush(BorderSubtleColor),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(3),
                Margin = new Thickness(0, 0, 0, 9)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _tabRatesBtn = CreateTabButton("📊 Canlı Kurlar", (s, e) => SwitchTab(false));
            Grid.SetColumn(_tabRatesBtn, 0);
            grid.Children.Add(_tabRatesBtn);

            _tabSettingsBtn = CreateTabButton("🖼 Duvar Kağıdı & Ayarlar", (s, e) => SwitchTab(true));
            Grid.SetColumn(_tabSettingsBtn, 2);
            grid.Children.Add(_tabSettingsBtn);

            bar.Child = grid;
            UpdateTabButtonStyles();
            return bar;
        }

        private Button CreateTabButton(string text, RoutedEventHandler onClick)
        {
            var btn = CreateHeaderButton(text, text, onClick);
            btn.Width = double.NaN;
            btn.Height = 26;
            btn.FontSize = 11;
            btn.FontWeight = FontWeights.SemiBold;
            btn.BorderThickness = new Thickness(0);
            return btn;
        }

        private void SwitchTab(bool settingsActive)
        {
            _isSettingsTabActive = settingsActive;
            _ratesTabScroll.Visibility = settingsActive ? Visibility.Collapsed : Visibility.Visible;
            _settingsTabScroll.Visibility = settingsActive ? Visibility.Visible : Visibility.Collapsed;
            UpdateTabButtonStyles();

            if (settingsActive)
            {
                SyncSettingsControls();
                UpdateWallpaperPreview();
            }
        }

        private void UpdateTabButtonStyles()
        {
            if (_tabRatesBtn == null || _tabSettingsBtn == null) return;
            _tabRatesBtn.Background = !_isSettingsTabActive
                ? new SolidColorBrush(Color.FromArgb(220, 30, 58, 102))
                : Brushes.Transparent;
            _tabRatesBtn.Foreground = new SolidColorBrush(!_isSettingsTabActive ? TextPrimaryColor : TextSecondaryColor);

            _tabSettingsBtn.Background = _isSettingsTabActive
                ? new SolidColorBrush(Color.FromArgb(220, 30, 58, 102))
                : Brushes.Transparent;
            _tabSettingsBtn.Foreground = new SolidColorBrush(_isSettingsTabActive ? TextPrimaryColor : TextSecondaryColor);
        }

        private ScrollViewer BuildSettingsTab()
        {
            var scroll = new ScrollViewer
            {
                MaxHeight = 525,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 4, 0)
            };

            var root = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };

            // 1. Live Preview + Primary Actions
            var previewCard = CreateSettingsCard("DUVAR KAĞIDI ÖNİZLEME & DURUM");
            var prevStack = (StackPanel)previewCard.Child;

            var prevFrame = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromRgb(8, 12, 22)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(80, 56, 189, 248)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(3),
                Margin = new Thickness(0, 0, 0, 7),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _wpPreviewImage = new Image
            {
                Width = 376,
                Height = 211,
                Stretch = Stretch.Uniform
            };
            prevFrame.Child = _wpPreviewImage;
            prevStack.Children.Add(prevFrame);

            _wpStatusText = new TextBlock
            {
                Text = "Duvar kağıdı modu hazır.",
                Foreground = new SolidColorBrush(TextSecondaryColor),
                FontSize = 10,
                Margin = new Thickness(0, 0, 0, 6)
            };
            prevStack.Children.Add(_wpStatusText);

            _wpAutoEnableCheck = CreateStyledCheckBox("Duvar kağıdını kurlarla otomatik güncelle", _settings.Wallpaper.Enabled, (isChecked) =>
            {
                _settings.Wallpaper.Enabled = isChecked;
                _settingsService.SaveSettings(_settings);
                if (isChecked)
                {
                    _wallpaperTimer.Interval = TimeSpan.FromSeconds(_settings.Wallpaper.UpdateIntervalSeconds);
                    _wallpaperTimer.Start();
                    Dispatcher.InvokeAsync(async () => await ApplyWallpaperNowAsync(true));
                }
                else
                {
                    _wallpaperTimer.Stop();
                    UpdateWallpaperStatusLabel();
                }
            });
            _wpAutoEnableCheck.Margin = new Thickness(0, 0, 0, 7);
            prevStack.Children.Add(_wpAutoEnableCheck);

            var actionGrid = new Grid();
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            actionGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var applyBtn = CreatePillActionButton("🖼 Duvar Kağıdına Uygula", Color.FromArgb(220, 14, 116, 144), TextPrimaryColor, async (s, e) =>
            {
                await ApplyWallpaperNowAsync(true);
            });
            Grid.SetColumn(applyBtn, 0);
            actionGrid.Children.Add(applyBtn);

            var restoreBtn = CreatePillActionButton("↩ Orijinale Dön", Color.FromArgb(180, 51, 65, 85), TextPrimaryColor, (s, e) =>
            {
                RestoreOriginalWallpaperNow();
            });
            Grid.SetColumn(restoreBtn, 2);
            actionGrid.Children.Add(restoreBtn);
            prevStack.Children.Add(actionGrid);

            var trayHideBtn = CreatePillActionButton("👁 Pencereyi Tepsiye Gizle (Sadece Duvar Kağıdında Çalış)", Color.FromArgb(140, 30, 41, 59), TextSecondaryColor, (s, e) => Hide());
            trayHideBtn.Margin = new Thickness(0, 5, 0, 0);
            prevStack.Children.Add(trayHideBtn);

            root.Children.Add(previewCard);

            // 2. Konum Ayarlari
            var posCard = CreateSettingsCard("KONUM AYARLARI");
            var posStack = (StackPanel)posCard.Child;

            var presetGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            presetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            presetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            presetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            presetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            presetGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            presetGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            presetGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(4) });
            presetGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            AddPresetButton(presetGrid, 0, 0, "TopLeft", "Sol Üst", 0.0, 0.0);
            AddPresetButton(presetGrid, 0, 2, "TopCenter", "Üst Orta", 50.0, 0.0);
            AddPresetButton(presetGrid, 0, 4, "TopRight", "Sağ Üst", 100.0, 0.0);
            AddPresetButton(presetGrid, 2, 0, "BottomLeft", "Sol Alt", 0.0, 100.0);
            AddPresetButton(presetGrid, 2, 2, "BottomCenter", "Alt Orta", 50.0, 100.0);
            AddPresetButton(presetGrid, 2, 4, "BottomRight", "Sağ Alt", 100.0, 100.0);
            posStack.Children.Add(presetGrid);

            posStack.Children.Add(CreateSliderRow("Yatay Konum (X)", 0, 100, _settings.Wallpaper.PositionXPercent, out _wpPosXSlider, out _wpPosXLabel, (val) =>
            {
                _settings.Wallpaper.PositionPreset = "Custom";
                _settings.Wallpaper.PositionXPercent = Math.Round(val);
                _wpPosXLabel.Text = "%" + (int)_settings.Wallpaper.PositionXPercent;
                OnWallpaperVisualSettingChanged();
            }));

            posStack.Children.Add(CreateSliderRow("Dikey Konum (Y)", 0, 100, _settings.Wallpaper.PositionYPercent, out _wpPosYSlider, out _wpPosYLabel, (val) =>
            {
                _settings.Wallpaper.PositionPreset = "Custom";
                _settings.Wallpaper.PositionYPercent = Math.Round(val);
                _wpPosYLabel.Text = "%" + (int)_settings.Wallpaper.PositionYPercent;
                OnWallpaperVisualSettingChanged();
            }));

            root.Children.Add(posCard);

            // 3. Boyut & Arka Plan
            var sizeCard = CreateSettingsCard("BOYUT, ŞEFFAFLIK & ARKA PLAN");
            var sizeStack = (StackPanel)sizeCard.Child;

            sizeStack.Children.Add(CreateSliderRow("Panel Boyutu (Ölçek)", 65, 160, _settings.Wallpaper.ScalePercent, out _wpScaleSlider, out _wpScaleLabel, (val) =>
            {
                _settings.Wallpaper.ScalePercent = (int)Math.Round(val);
                _wpScaleLabel.Text = "%" + _settings.Wallpaper.ScalePercent;
                OnWallpaperVisualSettingChanged();
            }));

            sizeStack.Children.Add(CreateSliderRow("Panel Opaklığı", 25, 96, _settings.Wallpaper.PanelOpacityPercent, out _wpOpacitySlider, out _wpOpacityLabel, (val) =>
            {
                _settings.Wallpaper.PanelOpacityPercent = (int)Math.Round(val);
                _wpOpacityLabel.Text = "%" + _settings.Wallpaper.PanelOpacityPercent;
                OnWallpaperVisualSettingChanged();
            }));

            sizeStack.Children.Add(new TextBlock
            {
                Text = "Arka Plan Görseli",
                Foreground = new SolidColorBrush(TextSecondaryColor),
                FontSize = 10,
                Margin = new Thickness(0, 4, 0, 4)
            });

            var bgGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            bgGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bgGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            bgGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bgGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            bgGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            AddBgModeButton(bgGrid, 0, "CurrentWallpaper", "Mevcut Duvar Kağıdım");
            AddBgModeButton(bgGrid, 2, "DarkGradient", "Koyu Finans");
            AddBgModeButton(bgGrid, 4, "CustomImage", "Görsel Seç...");
            sizeStack.Children.Add(bgGrid);

            sizeStack.Children.Add(new TextBlock
            {
                Text = "Duvar Kağıdı Güncelleme Aralığı",
                Foreground = new SolidColorBrush(TextSecondaryColor),
                FontSize = 10,
                Margin = new Thickness(0, 0, 0, 4)
            });

            var intGrid = new Grid();
            int[] wpIntervals = new[] { 30, 60, 120, 300 };
            for (int i = 0; i < wpIntervals.Length; i++)
            {
                if (i > 0) intGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
                intGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                int sec = wpIntervals[i];
                string lbl = sec < 60 ? sec + " sn" : (sec / 60) + " dk";
                var btn = CreateChoiceButton(lbl, (s, e) =>
                {
                    _settings.Wallpaper.UpdateIntervalSeconds = sec;
                    _settingsService.SaveSettings(_settings);
                    _wallpaperTimer.Interval = TimeSpan.FromSeconds(sec);
                    UpdateChoiceButtonHighlights();
                    UpdateWallpaperStatusLabel();
                });
                Grid.SetColumn(btn, i * 2);
                intGrid.Children.Add(btn);
                _wpIntervalButtons[sec] = btn;
            }
            sizeStack.Children.Add(intGrid);

            root.Children.Add(sizeCard);

            // 4. Icerik Secimi
            var contentCard = CreateSettingsCard("DUVAR KAĞIDI İÇERİĞİ");
            var contentStack = (StackPanel)contentCard.Child;

            contentStack.Children.Add(CreateSectionSubLabel("Varlıklar"));
            var assetWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            assetWrap.Children.Add(CreateInlineCheck("USD", _settings.Wallpaper.ShowUsd, v => { _settings.Wallpaper.ShowUsd = v; OnWallpaperVisualSettingChanged(); }));
            assetWrap.Children.Add(CreateInlineCheck("EUR", _settings.Wallpaper.ShowEur, v => { _settings.Wallpaper.ShowEur = v; OnWallpaperVisualSettingChanged(); }));
            assetWrap.Children.Add(CreateInlineCheck("Gram Altın", _settings.Wallpaper.ShowAltin, v => { _settings.Wallpaper.ShowAltin = v; OnWallpaperVisualSettingChanged(); }));
            contentStack.Children.Add(assetWrap);

            contentStack.Children.Add(CreateSectionSubLabel("Piyasalar"));
            var marketWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            marketWrap.Children.Add(CreateInlineCheck("Serbest Piyasa", _settings.Wallpaper.ShowSerbest, v => { _settings.Wallpaper.ShowSerbest = v; OnWallpaperVisualSettingChanged(); }));
            marketWrap.Children.Add(CreateInlineCheck("Kapalıçarşı", _settings.Wallpaper.ShowKapalicarsi, v => { _settings.Wallpaper.ShowKapalicarsi = v; OnWallpaperVisualSettingChanged(); }));
            marketWrap.Children.Add(CreateInlineCheck("TCMB", _settings.Wallpaper.ShowTcmb, v => { _settings.Wallpaper.ShowTcmb = v; OnWallpaperVisualSettingChanged(); }));
            contentStack.Children.Add(marketWrap);

            contentStack.Children.Add(CreateSectionSubLabel("Bankalar"));
            _chkShowBanks = CreateStyledCheckBox("Banka kurlarını göster", _settings.Wallpaper.ShowBanks, v =>
            {
                _settings.Wallpaper.ShowBanks = v;
                _bankChecksWrap.IsEnabled = v;
                _bankChecksWrap.Opacity = v ? 1.0 : 0.45;
                OnWallpaperVisualSettingChanged();
            });
            _chkShowBanks.Margin = new Thickness(0, 0, 0, 4);
            contentStack.Children.Add(_chkShowBanks);

            _bankChecksWrap = new WrapPanel
            {
                Margin = new Thickness(14, 0, 0, 6),
                IsEnabled = _settings.Wallpaper.ShowBanks,
                Opacity = _settings.Wallpaper.ShowBanks ? 1.0 : 0.45
            };
            foreach (var b in MarketDataService.DefaultBanks)
            {
                string bankId = b.Id;
                bool isOn = _settings.Wallpaper.EnabledBankIds != null && _settings.Wallpaper.EnabledBankIds.Contains(bankId);
                _bankChecksWrap.Children.Add(CreateInlineCheck(b.DisplayName, isOn, v =>
                {
                    if (_settings.Wallpaper.EnabledBankIds == null)
                        _settings.Wallpaper.EnabledBankIds = new List<string>();
                    if (v && !_settings.Wallpaper.EnabledBankIds.Contains(bankId))
                        _settings.Wallpaper.EnabledBankIds.Add(bankId);
                    else if (!v)
                        _settings.Wallpaper.EnabledBankIds.Remove(bankId);
                    OnWallpaperVisualSettingChanged();
                }));
            }
            contentStack.Children.Add(_bankChecksWrap);

            contentStack.Children.Add(CreateSectionSubLabel("Gösterilecek Detaylar"));
            var detailWrap = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            detailWrap.Children.Add(CreateInlineCheck("Düne Göre %", _settings.Wallpaper.ShowChangePercent, v => { _settings.Wallpaper.ShowChangePercent = v; OnWallpaperVisualSettingChanged(); }));
            detailWrap.Children.Add(CreateInlineCheck("Gün İçi Aralık", _settings.Wallpaper.ShowDayRange, v => { _settings.Wallpaper.ShowDayRange = v; OnWallpaperVisualSettingChanged(); }));
            detailWrap.Children.Add(CreateInlineCheck("Alış / Satış", _settings.Wallpaper.ShowBidAsk, v => { _settings.Wallpaper.ShowBidAsk = v; OnWallpaperVisualSettingChanged(); }));
            detailWrap.Children.Add(CreateInlineCheck("Saat Bilgisi", _settings.Wallpaper.ShowTimestamp, v => { _settings.Wallpaper.ShowTimestamp = v; OnWallpaperVisualSettingChanged(); }));
            contentStack.Children.Add(detailWrap);

            contentStack.Children.Add(CreateSectionSubLabel("Google Haberler"));
            var newsChk = CreateStyledCheckBox("Son dakika haberlerini duvar kağıdında göster", _settings.Wallpaper.ShowNews, v =>
            {
                _settings.Wallpaper.ShowNews = v;
                OnWallpaperVisualSettingChanged();
            });
            newsChk.Margin = new Thickness(0, 0, 0, 5);
            contentStack.Children.Add(newsChk);

            var newsCatGrid = new Grid { Margin = new Thickness(0, 0, 0, 5) };
            newsCatGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            newsCatGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            newsCatGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            newsCatGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            newsCatGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            AddWpNewsCatButton(newsCatGrid, 0, "Top", "Gündem");
            AddWpNewsCatButton(newsCatGrid, 2, "Economy", "Ekonomi");
            AddWpNewsCatButton(newsCatGrid, 4, "Breaking", "Son Dakika");
            contentStack.Children.Add(newsCatGrid);

            var newsCountGrid = new Grid();
            int[] counts = new[] { 3, 4, 5, 6 };
            for (int i = 0; i < counts.Length; i++)
            {
                if (i > 0) newsCountGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
                newsCountGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                int cnt = counts[i];
                var btn = CreateChoiceButton(cnt + " Haber", (s, e) =>
                {
                    _settings.Wallpaper.NewsCount = cnt;
                    OnWallpaperVisualSettingChanged();
                });
                Grid.SetColumn(btn, i * 2);
                newsCountGrid.Children.Add(btn);
                _wpNewsCountButtons[cnt] = btn;
            }
            contentStack.Children.Add(newsCountGrid);

            root.Children.Add(contentCard);

            // 5. Genel Widget Ayarlari
            var genCard = CreateSettingsCard("GENEL WİDGET AYARLARI");
            var genStack = (StackPanel)genCard.Child;

            genStack.Children.Add(CreateSectionSubLabel("Kur Verisi Yenileme Sıklığı"));
            var wrGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            int[] wrIntervals = new[] { 15, 30, 60, 300 };
            for (int i = 0; i < wrIntervals.Length; i++)
            {
                if (i > 0) wrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
                wrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                int sec = wrIntervals[i];
                string lbl = sec < 60 ? sec + " sn" : (sec / 60) + " dk";
                var btn = CreateChoiceButton(lbl, (s, e) =>
                {
                    _settings.RefreshSeconds = sec;
                    _settingsService.SaveSettings(_settings);
                    _refreshTimer.Interval = TimeSpan.FromSeconds(sec);
                    UpdateChoiceButtonHighlights();
                });
                Grid.SetColumn(btn, i * 2);
                wrGrid.Children.Add(btn);
                _widgetRefreshButtons[sec] = btn;
            }
            genStack.Children.Add(wrGrid);

            genStack.Children.Add(CreateSectionSubLabel("Widget Pencere Konum Modu"));
            var pinGrid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            pinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            pinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            pinGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            AddPinModeChoice(pinGrid, 0, PinMode.Normal, "Normal");
            AddPinModeChoice(pinGrid, 2, PinMode.Topmost, "Her Zaman Üstte");
            AddPinModeChoice(pinGrid, 4, PinMode.Desktop, "Masaüstü Katmanı");
            genStack.Children.Add(pinGrid);

            bool startup = _settingsService.IsStartupEnabled();
            var startupChk = CreateStyledCheckBox("Windows açılışında otomatik başlat", startup, v =>
            {
                string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                _settingsService.SetStartupEnabled(v, exePath);
            });
            startupChk.Margin = new Thickness(0, 0, 0, 8);
            genStack.Children.Add(startupChk);

            var exitBtn = CreatePillActionButton("Uygulamadan Çık", Color.FromArgb(160, 159, 18, 57), TextPrimaryColor, (s, e) => ExitApp());
            genStack.Children.Add(exitBtn);

            root.Children.Add(genCard);

            scroll.Content = root;
            return scroll;
        }

        private Border CreateSettingsCard(string title)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(200, 19, 27, 44)),
                BorderBrush = new SolidColorBrush(BorderSubtleColor),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 9, 10, 9),
                Margin = new Thickness(0, 0, 0, 8)
            };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = new SolidColorBrush(UsdAccent),
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 0, 0, 7)
            });
            card.Child = stack;
            return card;
        }

        private static TextBlock CreateSectionSubLabel(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = new SolidColorBrush(TextSecondaryColor),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 2, 0, 4)
            };
        }

        private CheckBox CreateStyledCheckBox(string label, bool isChecked, Action<bool> onChanged)
        {
            var chk = new CheckBox
            {
                Content = label,
                IsChecked = isChecked,
                Foreground = new SolidColorBrush(TextPrimaryColor),
                FontSize = 11,
                Cursor = Cursors.Hand,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            chk.Checked += (s, e) => { if (!_suppressSettingsEvents) onChanged(true); };
            chk.Unchecked += (s, e) => { if (!_suppressSettingsEvents) onChanged(false); };
            return chk;
        }

        private CheckBox CreateInlineCheck(string label, bool isChecked, Action<bool> onChanged)
        {
            var chk = CreateStyledCheckBox(label, isChecked, onChanged);
            chk.Margin = new Thickness(0, 0, 12, 4);
            chk.FontSize = 10.5;
            return chk;
        }

        private Button CreatePillActionButton(string text, Color bgColor, Color fgColor, RoutedEventHandler onClick)
        {
            var btn = CreateHeaderButton(text, text, onClick);
            btn.Width = double.NaN;
            btn.Height = 27;
            btn.Padding = new Thickness(8, 3, 8, 3);
            btn.FontSize = 10.5;
            btn.FontWeight = FontWeights.SemiBold;
            btn.Background = new SolidColorBrush(bgColor);
            btn.Foreground = new SolidColorBrush(fgColor);
            return btn;
        }

        private Button CreateChoiceButton(string text, RoutedEventHandler onClick)
        {
            var btn = CreateHeaderButton(text, text, onClick);
            btn.Width = double.NaN;
            btn.Height = 24;
            btn.Padding = new Thickness(5, 2, 5, 2);
            btn.FontSize = 10;
            return btn;
        }

        private void AddPresetButton(Grid grid, int row, int col, string presetKey, string label, double xPct, double yPct)
        {
            var btn = CreateChoiceButton(label, (s, e) =>
            {
                _settings.Wallpaper.PositionPreset = presetKey;
                _settings.Wallpaper.PositionXPercent = xPct;
                _settings.Wallpaper.PositionYPercent = yPct;

                _suppressSettingsEvents = true;
                _wpPosXSlider.Value = xPct;
                _wpPosYSlider.Value = yPct;
                _wpPosXLabel.Text = "%" + (int)xPct;
                _wpPosYLabel.Text = "%" + (int)yPct;
                _suppressSettingsEvents = false;

                OnWallpaperVisualSettingChanged();
            });
            Grid.SetRow(btn, row);
            Grid.SetColumn(btn, col);
            grid.Children.Add(btn);
            _presetButtons[presetKey] = btn;
        }

        private void AddBgModeButton(Grid grid, int col, string modeKey, string label)
        {
            var btn = CreateChoiceButton(label, (s, e) =>
            {
                if (modeKey == "CustomImage")
                {
                    var dlg = new OpenFileDialog
                    {
                        Title = "Arka Plan Görseli Seç",
                        Filter = "Görsel Dosyaları (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp"
                    };
                    if (dlg.ShowDialog(this) == true)
                    {
                        _settings.Wallpaper.BackgroundMode = "CustomImage";
                        _settings.Wallpaper.CustomImagePath = dlg.FileName;
                        OnWallpaperVisualSettingChanged();
                    }
                }
                else
                {
                    _settings.Wallpaper.BackgroundMode = modeKey;
                    OnWallpaperVisualSettingChanged();
                }
            });
            Grid.SetColumn(btn, col);
            grid.Children.Add(btn);
            _bgModeButtons[modeKey] = btn;
        }

        private void AddWpNewsCatButton(Grid grid, int col, string catKey, string label)
        {
            var btn = CreateChoiceButton(label, async (s, e) =>
            {
                _settings.Wallpaper.NewsCategory = catKey;
                OnWallpaperVisualSettingChanged();
                await RefreshNewsOnlyAsync(catKey);
            });
            Grid.SetColumn(btn, col);
            grid.Children.Add(btn);
            _wpNewsCatButtons[catKey] = btn;
        }

        private void AddPinModeChoice(Grid grid, int col, PinMode mode, string label)
        {
            var btn = CreateChoiceButton(label, (s, e) =>
            {
                SetPinMode(mode);
                UpdateChoiceButtonHighlights();
            });
            Grid.SetColumn(btn, col);
            grid.Children.Add(btn);
            _widgetPinButtons[mode] = btn;
        }

        private UIElement CreateSliderRow(string title, double min, double max, double initial, out Slider slider, out TextBlock valueLabel, Action<double> onValueChanged)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            top.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = new SolidColorBrush(TextSecondaryColor),
                FontSize = 10
            });

            valueLabel = new TextBlock
            {
                Text = "%" + (int)Math.Round(initial),
                Foreground = new SolidColorBrush(UsdAccent),
                FontSize = 10,
                FontWeight = FontWeights.Bold
            };
            Grid.SetColumn(valueLabel, 1);
            top.Children.Add(valueLabel);
            panel.Children.Add(top);

            slider = new Slider
            {
                Minimum = min,
                Maximum = max,
                Value = initial,
                IsSnapToTickEnabled = true,
                TickFrequency = 1,
                Margin = new Thickness(0, 2, 0, 0),
                Cursor = Cursors.Hand
            };
            slider.ValueChanged += (s, e) =>
            {
                if (!_suppressSettingsEvents)
                {
                    onValueChanged(e.NewValue);
                }
            };
            panel.Children.Add(slider);
            return panel;
        }

        private void SyncSettingsControls()
        {
            _suppressSettingsEvents = true;
            try
            {
                var ws = _settings.Wallpaper;
                _wpAutoEnableCheck.IsChecked = ws.Enabled;
                _wpPosXSlider.Value = ws.PositionXPercent;
                _wpPosYSlider.Value = ws.PositionYPercent;
                _wpPosXLabel.Text = "%" + (int)Math.Round(ws.PositionXPercent);
                _wpPosYLabel.Text = "%" + (int)Math.Round(ws.PositionYPercent);
                _wpScaleSlider.Value = ws.ScalePercent;
                _wpScaleLabel.Text = "%" + ws.ScalePercent;
                _wpOpacitySlider.Value = ws.PanelOpacityPercent;
                _wpOpacityLabel.Text = "%" + ws.PanelOpacityPercent;
            }
            finally
            {
                _suppressSettingsEvents = false;
            }

            UpdateChoiceButtonHighlights();
            UpdateWallpaperStatusLabel();
        }

        private void UpdateChoiceButtonHighlights()
        {
            var ws = _settings.Wallpaper;
            foreach (var kv in _presetButtons)
            {
                bool active = string.Equals(kv.Key, ws.PositionPreset, StringComparison.OrdinalIgnoreCase);
                StyleChoiceButton(kv.Value, active);
            }
            foreach (var kv in _bgModeButtons)
            {
                bool active = string.Equals(kv.Key, ws.BackgroundMode, StringComparison.OrdinalIgnoreCase);
                StyleChoiceButton(kv.Value, active);
            }
            foreach (var kv in _wpIntervalButtons)
            {
                StyleChoiceButton(kv.Value, kv.Key == ws.UpdateIntervalSeconds);
            }
            foreach (var kv in _widgetRefreshButtons)
            {
                StyleChoiceButton(kv.Value, kv.Key == _settings.RefreshSeconds);
            }
            foreach (var kv in _widgetPinButtons)
            {
                StyleChoiceButton(kv.Value, kv.Key == _pinMode);
            }
            foreach (var kv in _wpNewsCatButtons)
            {
                StyleChoiceButton(kv.Value, string.Equals(kv.Key, ws.NewsCategory, StringComparison.OrdinalIgnoreCase));
            }
            foreach (var kv in _wpNewsCountButtons)
            {
                StyleChoiceButton(kv.Value, kv.Key == ws.NewsCount);
            }
        }

        private static void StyleChoiceButton(Button btn, bool active)
        {
            btn.Background = new SolidColorBrush(active
                ? Color.FromArgb(220, 30, 64, 118)
                : Color.FromArgb(140, 30, 41, 59));
            btn.BorderBrush = new SolidColorBrush(active
                ? UsdAccent
                : Color.FromArgb(60, 148, 163, 184));
            btn.Foreground = new SolidColorBrush(active ? TextPrimaryColor : TextSecondaryColor);
        }

        private void OnWallpaperVisualSettingChanged()
        {
            _settingsService.SaveSettings(_settings);
            UpdateChoiceButtonHighlights();
            UpdateWallpaperPreview();
            if (_settings.Wallpaper != null && _settings.Wallpaper.Enabled && _wallpaperDebounceTimer != null)
            {
                _wallpaperDebounceTimer.Stop();
                _wallpaperDebounceTimer.Start();
            }
        }

        private void UpdateWallpaperPreview()
        {
            if (_wpPreviewImage == null) return;
            try
            {
                _wpPreviewImage.Source = _wallpaperService.RenderPreviewImage(_snapshot, _settings.Wallpaper, 376, 211);
            }
            catch
            {
                // Ignore transient preview render error
            }
        }

        private void UpdateWallpaperStatusLabel()
        {
            if (_wpStatusText == null) return;
            if (_settings.Wallpaper.Enabled)
            {
                string lastStr = _lastWallpaperAppliedAt == DateTime.MinValue
                    ? "Bekleniyor"
                    : _lastWallpaperAppliedAt.ToString("HH:mm:ss");
                _wpStatusText.Text = string.Format(TrCulture,
                    "Duvar Kağıdı Modu: Aktif ({0} sn) · Son uygulama: {1}",
                    _settings.Wallpaper.UpdateIntervalSeconds, lastStr);
                _wpStatusText.Foreground = new SolidColorBrush(GreenColor);
            }
            else
            {
                _wpStatusText.Text = "Duvar Kağıdı Modu: Kapalı (Önizlemeyi ayarlayıp 'Uygula'ya basın)";
                _wpStatusText.Foreground = new SolidColorBrush(TextSecondaryColor);
            }
        }

        private async Task ApplyWallpaperNowAsync(bool enableAuto)
        {
            if (enableAuto)
            {
                _settings.Wallpaper.Enabled = true;
                if (_wallpaperTimer != null)
                {
                    _wallpaperTimer.Interval = TimeSpan.FromSeconds(_settings.Wallpaper.UpdateIntervalSeconds);
                    if (!_wallpaperTimer.IsEnabled) _wallpaperTimer.Start();
                }
                if (_wpAutoEnableCheck != null)
                {
                    _suppressSettingsEvents = true;
                    _wpAutoEnableCheck.IsChecked = true;
                    _suppressSettingsEvents = false;
                }
            }
            _settingsService.SaveSettings(_settings);

            string err = null;
            var snap = _snapshot;
            var ws = _settings.Wallpaper;
            bool ok = await Task.Run(() => _wallpaperService.ApplyWallpaper(snap, ws, out err));

            if (ok)
            {
                _lastWallpaperAppliedAt = DateTime.Now;
                _settingsService.SaveSettings(_settings);
                _footerStatusText.Text = "Duvar kağıdı güncellendi (" + _lastWallpaperAppliedAt.ToString("HH:mm:ss") + ")";
            }
            else
            {
                _footerStatusText.Text = "Duvar kağıdı hatası: " + (err ?? "Bilinmeyen hata");
            }

            UpdateWallpaperStatusLabel();
            UpdateWallpaperPreview();
        }

        private void RestoreOriginalWallpaperNow()
        {
            _settings.Wallpaper.Enabled = false;
            if (_wallpaperTimer != null) _wallpaperTimer.Stop();
            if (_wpAutoEnableCheck != null)
            {
                _suppressSettingsEvents = true;
                _wpAutoEnableCheck.IsChecked = false;
                _suppressSettingsEvents = false;
            }
            _settingsService.SaveSettings(_settings);

            bool ok = _wallpaperService.RestoreOriginalWallpaper(_settings.Wallpaper);
            _footerStatusText.Text = ok
                ? "Orijinal duvar kağıdı geri yüklendi."
                : "Kayıtlı orijinal duvar kağıdı bulunamadı veya zaten aktif.";
            UpdateWallpaperStatusLabel();
            UpdateWallpaperPreview();
        }
    }
}
