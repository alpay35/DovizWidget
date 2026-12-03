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

    public class MarketSnapshot
    {
        public DateTime FetchedAt { get; set; }
        public List<MarketQuote> Quotes { get; set; }
        public string TcmbDateLabel { get; set; }
        public string TcmbPrevDateLabel { get; set; }
        public bool UsedFallback { get; set; }
        public string ErrorSummary { get; set; }

        public MarketSnapshot()
        {
            Quotes = new List<MarketQuote>();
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

        public WidgetSettings()
        {
            PinMode = "Normal";
            RefreshSeconds = 30;
            SelectedAsset = "USD";
            SelectedSourceId = "serbest";
            IsDetailExpanded = true;
            Opacity = 0.96;
        }
    }
}
