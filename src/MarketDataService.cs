using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Xml.Linq;
using DovizWidget.Models;

namespace DovizWidget.Services
{
    public class BankDef
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string TableMatch { get; set; }
        public string Slug { get; set; }
    }

    public class MarketDataService : IDisposable
    {
        private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");
        private static readonly CultureInfo InvCulture = CultureInfo.InvariantCulture;

        public static readonly BankDef[] DefaultBanks = new[]
        {
            new BankDef { Id = "ziraat", DisplayName = "Ziraat Bankası", TableMatch = "Ziraat Bankası", Slug = "ziraat-bankasi" },
            new BankDef { Id = "garanti", DisplayName = "Garanti BBVA", TableMatch = "Garanti BBVA", Slug = "garanti-bbva" },
            new BankDef { Id = "akbank", DisplayName = "Akbank", TableMatch = "Akbank", Slug = "akbank" },
            new BankDef { Id = "yapikredi", DisplayName = "Yapı Kredi", TableMatch = "Yapıkredi", Slug = "yapikredi" },
            new BankDef { Id = "vakifbank", DisplayName = "VakıfBank", TableMatch = "Vakıfbank", Slug = "vakifbank" }
        };

        private readonly HttpClient _http;
        private readonly SettingsService _settingsService;
        private DailyHistoryCache _historyCache;
        private readonly object _historyLock = new object();

        // Cached previous-day TCMB rates keyed by today's TCMB date string
        private string _cachedTcmbTodayDate;
        private string _cachedTcmbPrevDate;
        private Dictionary<string, decimal> _cachedTcmbPrevSelling = new Dictionary<string, decimal>();

        // Cached per-bank daily change percentages (refreshed smoothly)
        private readonly Dictionary<string, BankChangeCacheEntry> _bankChangeCache = new Dictionary<string, BankChangeCacheEntry>();

        private class BankChangeCacheEntry
        {
            public decimal? ChangePercent { get; set; }
            public decimal? ChangeAmount { get; set; }
            public string UpdateTime { get; set; }
            public DateTime FetchedAt { get; set; }
        }

        public MarketDataService(SettingsService settingsService)
        {
            _settingsService = settingsService;
            _historyCache = settingsService.LoadHistoryForToday();

            try
            {
                // Tls12 (3072) | Tls13 (12288) if supported by Windows, fallback to Tls12
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            }
            catch
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            }

            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            _http = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(12)
            };
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/128.0.0.0 Safari/537.36");
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "tr-TR,tr;q=0.9,en;q=0.8");
        }

        public async Task<MarketSnapshot> FetchSnapshotAsync(AssetType priorityAsset, bool includeAllBankChanges = false)
        {
            var snapshot = new MarketSnapshot { FetchedAt = DateTime.Now };
            var errors = new List<string>();

            var tUsdSerbest = SafeGetStringAsync("https://kur.doviz.com/serbest-piyasa/amerikan-dolari");
            var tEurSerbest = SafeGetStringAsync("https://kur.doviz.com/serbest-piyasa/euro");
            var tAltinSerbest = SafeGetStringAsync("https://altin.doviz.com/gram-altin");

            var tUsdKapali = SafeGetStringAsync("https://kur.doviz.com/kapalicarsi/amerikan-dolari");
            var tEurKapali = SafeGetStringAsync("https://kur.doviz.com/kapalicarsi/euro");
            var tAltinKapali = SafeGetStringAsync("https://altin.doviz.com/kapalicarsi/gram-altin");

            var tTcmb = SafeGetStringAsync("https://www.tcmb.gov.tr/kurlar/today.xml");

            await Task.WhenAll(tUsdSerbest, tEurSerbest, tAltinSerbest, tUsdKapali, tEurKapali, tAltinKapali, tTcmb).ConfigureAwait(false);

            // 1. Parse Serbest Piyasa + Bank tables from the 3 main pages
            ParseMainPage(tUsdSerbest.Result, AssetType.USD, "https://kur.doviz.com/serbest-piyasa/amerikan-dolari", snapshot, errors);
            ParseMainPage(tEurSerbest.Result, AssetType.EUR, "https://kur.doviz.com/serbest-piyasa/euro", snapshot, errors);
            ParseMainPage(tAltinSerbest.Result, AssetType.ALTIN, "https://altin.doviz.com/gram-altin", snapshot, errors);

            // 2. Parse Kapalicarsi dedicated pages (provides Kapalicarsi intraday range + % change)
            ParseKapalicarsiPage(tUsdKapali.Result, AssetType.USD, "https://kur.doviz.com/kapalicarsi/amerikan-dolari", snapshot);
            ParseKapalicarsiPage(tEurKapali.Result, AssetType.EUR, "https://kur.doviz.com/kapalicarsi/euro", snapshot);
            ParseKapalicarsiPage(tAltinKapali.Result, AssetType.ALTIN, "https://altin.doviz.com/kapalicarsi/gram-altin", snapshot);

            // 3. Fallback to truncgil if Serbest Piyasa failed
            if (!snapshot.Quotes.Any(q => q.SourceId == "serbest" && q.Asset == AssetType.USD && q.IsAvailable))
            {
                await TryTruncgilFallbackAsync(snapshot).ConfigureAwait(false);
            }

            // 4. Parse TCMB XML + yesterday's TCMB XML for change %
            await ParseTcmbAsync(tTcmb.Result, snapshot, errors).ConfigureAwait(false);

            // 5. Enrich 5 banks with daily % change (priority asset or all if requested/stale)
            await EnrichBankChangesAsync(snapshot, priorityAsset, includeAllBankChanges).ConfigureAwait(false);

            // 6. Update intraday history & observed min/max ranges
            UpdateIntradayHistory(snapshot);

            if (errors.Count > 0)
            {
                snapshot.ErrorSummary = string.Join(" | ", errors.Distinct());
            }

            return snapshot;
        }

        public SourceRangeState GetRangeState(string sourceId, AssetType asset)
        {
            string key = sourceId + ":" + asset;
            lock (_historyLock)
            {
                SourceRangeState state;
                if (_historyCache.Ranges.TryGetValue(key, out state) && state != null)
                {
                    return new SourceRangeState
                    {
                        Min = state.Min,
                        Max = state.Max,
                        Ticks = state.Ticks != null ? state.Ticks.ToList() : new List<IntradayTick>()
                    };
                }
            }
            return null;
        }

        private async Task<string> SafeGetStringAsync(string url)
        {
            try
            {
                using (var resp = await _http.GetAsync(url).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode) return null;
                    return await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                }
            }
            catch
            {
                return null;
            }
        }

        private void ParseMainPage(string html, AssetType asset, string url, MarketSnapshot snapshot, List<string> errors)
        {
            if (string.IsNullOrEmpty(html))
            {
                errors.Add(asset + " verisi alınamadı");
                return;
            }

            string key = ExtractMatch(html, "class=\"asset-favorite\"\\s+data-asset-key=\"([^\"]+)\"");
            if (!string.IsNullOrEmpty(key))
            {
                decimal? last = ParseTrDecimal(ExtractSocketAttr(html, key, "s"));
                decimal? bid = ParseTrDecimal(ExtractSocketAttr(html, key, "bid"));
                decimal? ask = ParseTrDecimal(ExtractSocketAttr(html, key, "ask"));
                decimal? chgPct = ParseTrDecimal(ExtractSocketAttr(html, key, "c"));
                decimal? chgAmt = ParseTrDecimal(ExtractSocketAttr(html, key, "a"));
                string ts = ExtractSocketAttr(html, key, "ts");
                decimal? low, high;
                ExtractDailyRange(html, out low, out high);

                snapshot.Quotes.Add(new MarketQuote
                {
                    SourceId = "serbest",
                    SourceName = "Serbest Piyasa",
                    Kind = SourceKind.SerbestPiyasa,
                    Asset = asset,
                    Buy = bid ?? last ?? 0m,
                    Sell = ask ?? last ?? 0m,
                    Last = last ?? ask ?? bid ?? 0m,
                    ChangePercent = chgPct,
                    ChangeAmount = chgAmt,
                    DayLow = low,
                    DayHigh = high,
                    IsObservedRange = false,
                    UpdateTime = ts ?? DateTime.Now.ToString("HH:mm"),
                    DetailUrl = url,
                    IsAvailable = (last ?? ask ?? bid ?? 0m) > 0m
                });
            }

            // Parse rows from the bank/source comparison table
            var rowMatches = Regex.Matches(html, "<tr[^>]*>([\\s\\S]*?)</tr>", RegexOptions.IgnoreCase);
            foreach (Match rm in rowMatches)
            {
                string rowHtml = rm.Groups[1].Value;
                if (!rowHtml.Contains("asset_detail_other_sources_click")) continue;

                // Match Kapalicarsi fallback if dedicated page failed
                if (rowHtml.IndexOf("Kapalıçarşı", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    var kc = ParseTableRow(rowHtml, "kapalicarsi", "Kapalıçarşı", SourceKind.Kapalicarsi, asset);
                    if (kc != null && !snapshot.Quotes.Any(q => q.SourceId == "kapalicarsi" && q.Asset == asset))
                    {
                        snapshot.Quotes.Add(kc);
                    }
                    continue;
                }

                foreach (var bank in DefaultBanks)
                {
                    if (rowHtml.IndexOf(">" + bank.TableMatch, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        Regex.IsMatch(rowHtml, "\\b" + Regex.Escape(bank.TableMatch) + "\\b", RegexOptions.IgnoreCase))
                    {
                        var bq = ParseTableRow(rowHtml, bank.Id, bank.DisplayName, SourceKind.Bank, asset);
                        if (bq != null && !snapshot.Quotes.Any(q => q.SourceId == bank.Id && q.Asset == asset))
                        {
                            snapshot.Quotes.Add(bq);
                        }
                        break;
                    }
                }
            }
        }

        private MarketQuote ParseTableRow(string rowHtml, string sourceId, string sourceName, SourceKind kind, AssetType asset)
        {
            string bidRaw = ExtractMatch(rowHtml, "data-socket-attr=\"bid\"[^>]*>([^<]+)<");
            string askRaw = ExtractMatch(rowHtml, "data-socket-attr=\"ask\"[^>]*>([^<]+)<");
            decimal? bid = ParseTrDecimal(bidRaw);
            decimal? ask = ParseTrDecimal(askRaw);
            if (!bid.HasValue && !ask.HasValue) return null;

            string href = ExtractMatch(rowHtml, "href=\"([^\"]+)\"");
            decimal bVal = bid ?? ask.Value;
            decimal aVal = ask ?? bid.Value;
            return new MarketQuote
            {
                SourceId = sourceId,
                SourceName = sourceName,
                Kind = kind,
                Asset = asset,
                Buy = bVal,
                Sell = aVal,
                Last = aVal,
                UpdateTime = DateTime.Now.ToString("HH:mm"),
                DetailUrl = href,
                IsAvailable = bVal > 0m || aVal > 0m
            };
        }

        private void ParseKapalicarsiPage(string html, AssetType asset, string url, MarketSnapshot snapshot)
        {
            if (string.IsNullOrEmpty(html)) return;
            string key = ExtractMatch(html, "class=\"asset-favorite\"\\s+data-asset-key=\"([^\"]+)\"");
            if (string.IsNullOrEmpty(key)) return;

            decimal? last = ParseTrDecimal(ExtractSocketAttr(html, key, "s"));
            decimal? bid = ParseTrDecimal(ExtractSocketAttr(html, key, "bid"));
            decimal? ask = ParseTrDecimal(ExtractSocketAttr(html, key, "ask"));
            decimal? chgPct = ParseTrDecimal(ExtractSocketAttr(html, key, "c"));
            decimal? chgAmt = ParseTrDecimal(ExtractSocketAttr(html, key, "a"));
            string ts = ExtractSocketAttr(html, key, "ts");
            decimal? low, high;
            ExtractDailyRange(html, out low, out high);

            var existing = snapshot.Quotes.FirstOrDefault(q => q.SourceId == "kapalicarsi" && q.Asset == asset);
            if (existing != null) snapshot.Quotes.Remove(existing);

            snapshot.Quotes.Add(new MarketQuote
            {
                SourceId = "kapalicarsi",
                SourceName = "Kapalıçarşı",
                Kind = SourceKind.Kapalicarsi,
                Asset = asset,
                Buy = bid ?? last ?? 0m,
                Sell = ask ?? last ?? 0m,
                Last = last ?? ask ?? bid ?? 0m,
                ChangePercent = chgPct,
                ChangeAmount = chgAmt,
                DayLow = low,
                DayHigh = high,
                IsObservedRange = false,
                UpdateTime = ts ?? DateTime.Now.ToString("HH:mm"),
                DetailUrl = url,
                IsAvailable = (bid ?? ask ?? last ?? 0m) > 0m
            });
        }

        private async Task ParseTcmbAsync(string xmlRaw, MarketSnapshot snapshot, List<string> errors)
        {
            if (string.IsNullOrEmpty(xmlRaw))
            {
                errors.Add("TCMB verisi alınamadı");
                return;
            }

            try
            {
                var doc = XDocument.Parse(xmlRaw);
                var root = doc.Root;
                if (root == null) return;

                string dateAttr = (string)root.Attribute("Tarih") ?? DateTime.Now.ToString("dd.MM.yyyy");
                string engDateAttr = (string)root.Attribute("Date"); // MM/dd/yyyy
                snapshot.TcmbDateLabel = dateAttr;

                await EnsureTcmbPreviousDayAsync(dateAttr, engDateAttr).ConfigureAwait(false);
                snapshot.TcmbPrevDateLabel = _cachedTcmbPrevDate;

                AddTcmbCurrency(root, "USD", AssetType.USD, dateAttr, snapshot);
                AddTcmbCurrency(root, "EUR", AssetType.EUR, dateAttr, snapshot);

                // TCMB does not publish Gram Altin in today.xml
                snapshot.Quotes.Add(new MarketQuote
                {
                    SourceId = "tcmb",
                    SourceName = "TCMB",
                    Kind = SourceKind.Tcmb,
                    Asset = AssetType.ALTIN,
                    IsAvailable = false,
                    UpdateTime = dateAttr,
                    DetailUrl = "https://www.tcmb.gov.tr/kurlar/today.xml"
                });
            }
            catch
            {
                errors.Add("TCMB XML ayrıştırılamadı");
            }
        }

        private void AddTcmbCurrency(XElement root, string code, AssetType asset, string dateAttr, MarketSnapshot snapshot)
        {
            var cur = root.Elements("Currency").FirstOrDefault(c => string.Equals((string)c.Attribute("Kod"), code, StringComparison.OrdinalIgnoreCase));
            if (cur == null) return;

            decimal buy = ParseInvDecimal((string)cur.Element("ForexBuying")) ?? 0m;
            decimal sell = ParseInvDecimal((string)cur.Element("ForexSelling")) ?? 0m;

            decimal? chgPct = null;
            decimal? chgAmt = null;
            decimal prevSell;
            if (_cachedTcmbPrevSelling.TryGetValue(code, out prevSell) && prevSell > 0m && sell > 0m)
            {
                chgAmt = sell - prevSell;
                chgPct = (chgAmt.Value / prevSell) * 100m;
            }

            snapshot.Quotes.Add(new MarketQuote
            {
                SourceId = "tcmb",
                SourceName = "TCMB",
                Kind = SourceKind.Tcmb,
                Asset = asset,
                Buy = buy,
                Sell = sell,
                Last = sell,
                ChangePercent = chgPct,
                ChangeAmount = chgAmt,
                UpdateTime = dateAttr,
                DetailUrl = "https://www.tcmb.gov.tr/kurlar/today.xml",
                IsAvailable = buy > 0m || sell > 0m
            });
        }

        private async Task EnsureTcmbPreviousDayAsync(string todayTrDate, string todayEngDate)
        {
            if (_cachedTcmbTodayDate == todayTrDate && _cachedTcmbPrevSelling.Count > 0) return;

            DateTime baseDate;
            if (!DateTime.TryParseExact(todayTrDate, "dd.MM.yyyy", InvCulture, DateTimeStyles.None, out baseDate))
            {
                if (!DateTime.TryParseExact(todayEngDate ?? "", "MM/dd/yyyy", InvCulture, DateTimeStyles.None, out baseDate))
                {
                    baseDate = DateTime.Today;
                }
            }

            for (int i = 1; i <= 7; i++)
            {
                DateTime candidate = baseDate.AddDays(-i);
                if (candidate.DayOfWeek == DayOfWeek.Saturday || candidate.DayOfWeek == DayOfWeek.Sunday)
                    continue;

                string url = string.Format(
                    InvCulture,
                    "https://www.tcmb.gov.tr/kurlar/{0:yyyyMM}/{0:ddMMyyyy}.xml",
                    candidate);

                string prevXml = await SafeGetStringAsync(url).ConfigureAwait(false);
                if (string.IsNullOrEmpty(prevXml)) continue;

                try
                {
                    var doc = XDocument.Parse(prevXml);
                    var dict = new Dictionary<string, decimal>();
                    foreach (var code in new[] { "USD", "EUR" })
                    {
                        var cur = doc.Root.Elements("Currency").FirstOrDefault(c => string.Equals((string)c.Attribute("Kod"), code, StringComparison.OrdinalIgnoreCase));
                        if (cur != null)
                        {
                            decimal? s = ParseInvDecimal((string)cur.Element("ForexSelling"));
                            if (s.HasValue && s.Value > 0m) dict[code] = s.Value;
                        }
                    }
                    if (dict.Count > 0)
                    {
                        _cachedTcmbTodayDate = todayTrDate;
                        _cachedTcmbPrevDate = candidate.ToString("dd.MM.yyyy");
                        _cachedTcmbPrevSelling = dict;
                        return;
                    }
                }
                catch
                {
                    // Try earlier business day
                }
            }
        }

        private async Task EnrichBankChangesAsync(MarketSnapshot snapshot, AssetType priorityAsset, bool includeAll)
        {
            var assetsToFetch = includeAll
                ? new[] { AssetType.USD, AssetType.EUR, AssetType.ALTIN }
                : new[] { priorityAsset };

            var tasks = new List<Task>();
            DateTime now = DateTime.Now;

            foreach (var asset in assetsToFetch)
            {
                foreach (var bank in DefaultBanks)
                {
                    string cacheKey = bank.Id + ":" + asset;
                    BankChangeCacheEntry cached;
                    if (_bankChangeCache.TryGetValue(cacheKey, out cached) &&
                        (now - cached.FetchedAt).TotalSeconds < 120)
                    {
                        ApplyBankChange(snapshot, bank.Id, asset, cached);
                        continue;
                    }

                    string url = GetBankAssetUrl(bank.Slug, asset);
                    tasks.Add(FetchAndApplyBankChangeAsync(snapshot, bank.Id, asset, url, cacheKey));
                }
            }

            if (tasks.Count > 0)
            {
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }

            // Apply cached changes for non-priority assets if already fetched earlier
            foreach (var q in snapshot.Quotes.Where(x => x.Kind == SourceKind.Bank))
            {
                if (!q.ChangePercent.HasValue)
                {
                    BankChangeCacheEntry cached;
                    if (_bankChangeCache.TryGetValue(q.SourceId + ":" + q.Asset, out cached))
                    {
                        ApplyBankChange(snapshot, q.SourceId, q.Asset, cached);
                    }
                }
            }
        }

        private async Task FetchAndApplyBankChangeAsync(MarketSnapshot snapshot, string bankId, AssetType asset, string url, string cacheKey)
        {
            string html = await SafeGetStringAsync(url).ConfigureAwait(false);
            if (string.IsNullOrEmpty(html)) return;

            string key = ExtractMatch(html, "class=\"asset-favorite\"\\s+data-asset-key=\"([^\"]+)\"");
            if (string.IsNullOrEmpty(key)) return;

            var entry = new BankChangeCacheEntry
            {
                ChangePercent = ParseTrDecimal(ExtractSocketAttr(html, key, "c")),
                ChangeAmount = ParseTrDecimal(ExtractSocketAttr(html, key, "a")),
                UpdateTime = ExtractSocketAttr(html, key, "ts"),
                FetchedAt = DateTime.Now
            };
            _bankChangeCache[cacheKey] = entry;
            ApplyBankChange(snapshot, bankId, asset, entry);
        }

        private void ApplyBankChange(MarketSnapshot snapshot, string bankId, AssetType asset, BankChangeCacheEntry entry)
        {
            var q = snapshot.Quotes.FirstOrDefault(x => x.SourceId == bankId && x.Asset == asset);
            if (q == null || entry == null) return;
            if (entry.ChangePercent.HasValue) q.ChangePercent = entry.ChangePercent;
            if (entry.ChangeAmount.HasValue) q.ChangeAmount = entry.ChangeAmount;
            if (!string.IsNullOrWhiteSpace(entry.UpdateTime)) q.UpdateTime = entry.UpdateTime;
        }

        private static string GetBankAssetUrl(string slug, AssetType asset)
        {
            switch (asset)
            {
                case AssetType.USD: return "https://kur.doviz.com/" + slug + "/amerikan-dolari";
                case AssetType.EUR: return "https://kur.doviz.com/" + slug + "/euro";
                case AssetType.ALTIN: return "https://altin.doviz.com/" + slug + "/gram-altin";
                default: return "https://kur.doviz.com/" + slug + "/amerikan-dolari";
            }
        }

        private async Task TryTruncgilFallbackAsync(MarketSnapshot snapshot)
        {
            string json = await SafeGetStringAsync("https://finans.truncgil.com/today.json").ConfigureAwait(false);
            if (string.IsNullOrEmpty(json)) return;

            try
            {
                var ser = new JavaScriptSerializer();
                var root = ser.Deserialize<Dictionary<string, object>>(json);
                if (root == null) return;

                string updateDate = root.ContainsKey("Update_Date") ? Convert.ToString(root["Update_Date"]) : DateTime.Now.ToString("HH:mm");
                string timeOnly = updateDate.Length >= 16 ? updateDate.Substring(11, 5) : updateDate;

                AddTruncgilItem(root, "USD", AssetType.USD, timeOnly, snapshot);
                AddTruncgilItem(root, "EUR", AssetType.EUR, timeOnly, snapshot);
                AddTruncgilItem(root, "gram-altin", AssetType.ALTIN, timeOnly, snapshot);
                snapshot.UsedFallback = true;
            }
            catch
            {
                // Ignore fallback failure
            }
        }

        private void AddTruncgilItem(Dictionary<string, object> root, string jsonKey, AssetType asset, string timeOnly, MarketSnapshot snapshot)
        {
            object obj;
            if (!root.TryGetValue(jsonKey, out obj)) return;
            var dict = obj as Dictionary<string, object>;
            if (dict == null) return;

            decimal? buy = dict.ContainsKey("Alış") ? ParseTrDecimal(Convert.ToString(dict["Alış"])) : null;
            decimal? sell = dict.ContainsKey("Satış") ? ParseTrDecimal(Convert.ToString(dict["Satış"])) : null;
            decimal? chg = dict.ContainsKey("Değişim") ? ParseTrDecimal(Convert.ToString(dict["Değişim"])) : null;
            if (!buy.HasValue && !sell.HasValue) return;

            var existing = snapshot.Quotes.FirstOrDefault(q => q.SourceId == "serbest" && q.Asset == asset);
            if (existing != null) snapshot.Quotes.Remove(existing);

            snapshot.Quotes.Add(new MarketQuote
            {
                SourceId = "serbest",
                SourceName = "Serbest Piyasa",
                Kind = SourceKind.SerbestPiyasa,
                Asset = asset,
                Buy = buy ?? sell.Value,
                Sell = sell ?? buy.Value,
                Last = sell ?? buy.Value,
                ChangePercent = chg,
                UpdateTime = timeOnly,
                IsAvailable = true
            });
        }

        private void UpdateIntradayHistory(MarketSnapshot snapshot)
        {
            string todayKey = DateTime.Now.ToString("yyyy-MM-dd");
            string hhmm = DateTime.Now.ToString("HH:mm");

            lock (_historyLock)
            {
                if (_historyCache.DateKey != todayKey)
                {
                    _historyCache = _settingsService.LoadHistoryForToday();
                }

                foreach (var q in snapshot.Quotes)
                {
                    if (!q.IsAvailable || q.DisplayPrice <= 0m) continue;

                    string key = q.SourceId + ":" + q.Asset;
                    SourceRangeState state;
                    if (!_historyCache.Ranges.TryGetValue(key, out state) || state == null)
                    {
                        state = new SourceRangeState
                        {
                            Min = q.DisplayPrice,
                            Max = q.DisplayPrice
                        };
                        _historyCache.Ranges[key] = state;
                    }

                    // Expand observed range with official DayLow/DayHigh if present
                    if (q.DayLow.HasValue && q.DayLow.Value > 0m && q.DayLow.Value < state.Min)
                        state.Min = q.DayLow.Value;
                    if (q.DayHigh.HasValue && q.DayHigh.Value > state.Max)
                        state.Max = q.DayHigh.Value;

                    if (q.DisplayPrice < state.Min || state.Min <= 0m) state.Min = q.DisplayPrice;
                    if (q.DisplayPrice > state.Max) state.Max = q.DisplayPrice;

                    // Fill missing DayLow/DayHigh with observed intraday min/max
                    if (!q.DayLow.HasValue || !q.DayHigh.HasValue)
                    {
                        q.DayLow = state.Min;
                        q.DayHigh = state.Max;
                        q.IsObservedRange = true;
                    }

                    // Fallback ChangePercent from previous day's last cached value if still missing
                    if (!q.ChangePercent.HasValue)
                    {
                        decimal prev;
                        if (_historyCache.PreviousClose.TryGetValue(key, out prev) && prev > 0m)
                        {
                            q.ChangeAmount = q.DisplayPrice - prev;
                            q.ChangePercent = (q.ChangeAmount.Value / prev) * 100m;
                        }
                    }

                    if (state.Ticks == null) state.Ticks = new List<IntradayTick>();
                    var lastTick = state.Ticks.LastOrDefault();
                    if (lastTick == null || lastTick.Time != hhmm || Math.Abs(lastTick.Value - q.DisplayPrice) > 0.00001m)
                    {
                        state.Ticks.Add(new IntradayTick { Time = hhmm, Value = q.DisplayPrice });
                        if (state.Ticks.Count > 240)
                        {
                            state.Ticks.RemoveRange(0, state.Ticks.Count - 240);
                        }
                    }
                }

                _settingsService.SaveHistory(_historyCache);
            }
        }

        private static string ExtractSocketAttr(string html, string socketKey, string attr)
        {
            string pattern = "data-socket-key=\"" + Regex.Escape(socketKey) + "\"\\s+data-socket-attr=\"" + Regex.Escape(attr) + "\"[^>]*>([^<]+)<";
            return ExtractMatch(html, pattern);
        }

        private static void ExtractDailyRange(string html, out decimal? low, out decimal? high)
        {
            low = null;
            high = null;
            int idx = html.IndexOf("Günlük Aralık", StringComparison.Ordinal);
            if (idx < 0) return;
            int len = Math.Min(300, html.Length - idx);
            string sub = Regex.Replace(html.Substring(idx, len), "<[^>]+>", " ");
            var m = Regex.Match(sub, "(\\d[\\d.,]*)\\s*-\\s*(\\d[\\d.,]*)");
            if (m.Success)
            {
                low = ParseTrDecimal(m.Groups[1].Value);
                high = ParseTrDecimal(m.Groups[2].Value);
            }
        }

        private static string ExtractMatch(string input, string pattern)
        {
            if (string.IsNullOrEmpty(input)) return null;
            var m = Regex.Match(input, pattern, RegexOptions.IgnoreCase);
            return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value).Trim() : null;
        }

        private static decimal? ParseTrDecimal(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string cleaned = raw.Replace("%", "").Replace("₺", "").Replace("$", "").Replace("€", "").Trim();
            decimal val;
            if (decimal.TryParse(cleaned, NumberStyles.Any, TrCulture, out val))
                return val;
            if (decimal.TryParse(cleaned, NumberStyles.Any, InvCulture, out val))
                return val;
            return null;
        }

        private static decimal? ParseInvDecimal(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            decimal val;
            if (decimal.TryParse(raw.Trim(), NumberStyles.Any, InvCulture, out val))
                return val;
            return null;
        }

        public void Dispose()
        {
            _http.Dispose();
        }
    }
}
