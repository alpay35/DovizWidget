using System;
using System.Collections.Generic;

namespace DovizWidget.Models
{
    public enum AssetType
    {
        USD,
        EUR,
        ALTIN
    }

    public enum SourceKind
    {
        SerbestPiyasa,
        Kapalicarsi,
        Tcmb,
        Bank
    }

    public enum PinMode
    {
        Normal,
        Topmost,
        Desktop
    }

    public class MarketQuote
    {
        public string SourceId { get; set; }
        public string SourceName { get; set; }
        public SourceKind Kind { get; set; }
        public AssetType Asset { get; set; }

        public decimal Buy { get; set; }
        public decimal Sell { get; set; }
        public decimal Last { get; set; }

        public decimal? ChangePercent { get; set; }
        public decimal? ChangeAmount { get; set; }

        public decimal? DayLow { get; set; }
        public decimal? DayHigh { get; set; }
        public bool IsObservedRange { get; set; }

        public string UpdateTime { get; set; }
        public string DetailUrl { get; set; }
        public bool IsAvailable { get; set; }

        public decimal Spread
        {
            get { return Sell > 0 && Buy > 0 ? Sell - Buy : 0m; }
        }

        public decimal SpreadPercent
        {
            get { return Buy > 0 && Sell >= Buy ? ((Sell - Buy) / Buy) * 100m : 0m; }
        }

        public decimal DisplayPrice
        {
            get
            {
                if (Last > 0) return Last;
                if (Sell > 0 && Buy > 0) return (Buy + Sell) / 2m;
                return Sell > 0 ? Sell : Buy;
            }
        }

        public double RangeProgress
        {
            get
            {
                if (!DayLow.HasValue || !DayHigh.HasValue) return 0.5;
                decimal span = DayHigh.Value - DayLow.Value;
                if (span <= 0m) return 0.5;
                double pos = (double)((DisplayPrice - DayLow.Value) / span);
                if (pos < 0.0) return 0.0;
                if (pos > 1.0) return 1.0;
                return pos;
            }
        }
    }

    public class NewsItem
    {
        public string Title { get; set; }
        public string Source { get; set; }
        public string Url { get; set; }
        public DateTime PublishedAt { get; set; }
        public string TimeLabel { get; set; }
    }

    public class MarketSnapshot
    {
        public DateTime FetchedAt { get; set; }
        public List<MarketQuote> Quotes { get; set; }
        public List<NewsItem> News { get; set; }
        public string TcmbDateLabel { get; set; }
        public string TcmbPrevDateLabel { get; set; }
        public bool UsedFallback { get; set; }
        public string ErrorSummary { get; set; }

        public MarketSnapshot()
        {
            Quotes = new List<MarketQuote>();
            News = new List<NewsItem>();
        }
    }

    public class IntradayTick
    {
        public string Time { get; set; }
        public decimal Value { get; set; }
    }

    public class SourceRangeState
    {
        public decimal Min { get; set; }
        public decimal Max { get; set; }
        public List<IntradayTick> Ticks { get; set; }

        public SourceRangeState()
        {
            Ticks = new List<IntradayTick>();
        }
    }

    public class DailyHistoryCache
    {
        public string DateKey { get; set; }
        public Dictionary<string, SourceRangeState> Ranges { get; set; }
        public Dictionary<string, decimal> PreviousClose { get; set; }

        public DailyHistoryCache()
        {
            Ranges = new Dictionary<string, SourceRangeState>();
            PreviousClose = new Dictionary<string, decimal>();
        }
    }

    public class WallpaperSettings
    {
        public bool Enabled { get; set; }
        public string BackgroundMode { get; set; }
        public string CustomImagePath { get; set; }
        public string OriginalWallpaperPath { get; set; }
        public string OriginalBackupFile { get; set; }
        public string PositionPreset { get; set; }
        public double PositionXPercent { get; set; }
        public double PositionYPercent { get; set; }
        public int ScalePercent { get; set; }
        public int PanelOpacityPercent { get; set; }
        public int UpdateIntervalSeconds { get; set; }

        // Content toggles
        public bool ShowUsd { get; set; }
        public bool ShowEur { get; set; }
        public bool ShowAltin { get; set; }
        public bool ShowSerbest { get; set; }
        public bool ShowKapalicarsi { get; set; }
        public bool ShowTcmb { get; set; }
        public bool ShowBanks { get; set; }
        public List<string> EnabledBankIds { get; set; }
        public bool ShowChangePercent { get; set; }
        public bool ShowDayRange { get; set; }
        public bool ShowBidAsk { get; set; }
        public bool ShowTimestamp { get; set; }
        public bool ShowNews { get; set; }
        public int NewsCount { get; set; }
        public string NewsCategory { get; set; }

        public WallpaperSettings()
        {
            Enabled = false;
            BackgroundMode = "CurrentWallpaper";
            PositionPreset = "TopRight";
            PositionXPercent = 100.0;
            PositionYPercent = 0.0;
            ScalePercent = 100;
            PanelOpacityPercent = 84;
            UpdateIntervalSeconds = 60;

            ShowUsd = true;
            ShowEur = true;
            ShowAltin = true;
            ShowSerbest = true;
            ShowKapalicarsi = true;
            ShowTcmb = true;
            ShowBanks = true;
            EnabledBankIds = new List<string> { "ziraat", "garanti", "akbank", "yapikredi", "vakifbank" };
            ShowChangePercent = true;
            ShowDayRange = true;
            ShowBidAsk = true;
            ShowTimestamp = true;
            ShowNews = true;
            NewsCount = 4;
            NewsCategory = "Top";
        }

        public void Normalize()
        {
            if (string.IsNullOrWhiteSpace(BackgroundMode)) BackgroundMode = "CurrentWallpaper";
            if (string.IsNullOrWhiteSpace(PositionPreset)) PositionPreset = "TopRight";
            if (PositionXPercent < 0.0 || PositionXPercent > 100.0) PositionXPercent = 100.0;
            if (PositionYPercent < 0.0 || PositionYPercent > 100.0) PositionYPercent = 0.0;
            if (ScalePercent < 60 || ScalePercent > 170) ScalePercent = 100;
            if (PanelOpacityPercent < 20 || PanelOpacityPercent > 98) PanelOpacityPercent = 84;
            if (UpdateIntervalSeconds < 30 || UpdateIntervalSeconds > 3600) UpdateIntervalSeconds = 60;
            if (NewsCount < 2 || NewsCount > 8) NewsCount = 4;
            if (string.IsNullOrWhiteSpace(NewsCategory)) NewsCategory = "Top";
            if (EnabledBankIds == null)
            {
                EnabledBankIds = new List<string> { "ziraat", "garanti", "akbank", "yapikredi", "vakifbank" };
            }
        }
    }

    public class WidgetSettings
    {
        public double Left { get; set; }
        public double Top { get; set; }
        public bool HasPosition { get; set; }
        public string PinMode { get; set; }
        public int RefreshSeconds { get; set; }
        public string SelectedAsset { get; set; }
        public string SelectedSourceId { get; set; }
        public bool IsDetailExpanded { get; set; }
        public double Opacity { get; set; }
        public string NewsCategory { get; set; }
        public WallpaperSettings Wallpaper { get; set; }

        public WidgetSettings()
        {
            PinMode = "Normal";
            RefreshSeconds = 30;
            SelectedAsset = "USD";
            SelectedSourceId = "serbest";
            IsDetailExpanded = true;
            Opacity = 0.96;
            NewsCategory = "Top";
            Wallpaper = new WallpaperSettings();
        }
    }
}
