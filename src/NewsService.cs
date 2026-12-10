using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using DovizWidget.Models;

namespace DovizWidget.Services
{
    public class NewsService : IDisposable
    {
        private readonly HttpClient _http;

        public NewsService()
        {
            try
            {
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
                Timeout = TimeSpan.FromSeconds(10)
            };
            _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/128.0.0.0 Safari/537.36");
            _http.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "tr-TR,tr;q=0.9");
        }

        public static string GetFeedUrl(string category)
        {
            if (string.Equals(category, "Economy", StringComparison.OrdinalIgnoreCase))
            {
                return "https://news.google.com/rss/headlines/section/topic/BUSINESS?hl=tr&gl=TR&ceid=TR:tr";
            }
            if (string.Equals(category, "Breaking", StringComparison.OrdinalIgnoreCase))
            {
                return "https://news.google.com/rss/search?q=son+dakika&hl=tr&gl=TR&ceid=TR:tr";
            }
            return "https://news.google.com/rss?hl=tr&gl=TR&ceid=TR:tr";
        }

        public static string GetCategoryDisplayTitle(string category)
        {
            if (string.Equals(category, "Economy", StringComparison.OrdinalIgnoreCase))
                return "GOOGLE EKONOMİ HABERLERİ";
            if (string.Equals(category, "Breaking", StringComparison.OrdinalIgnoreCase))
                return "GOOGLE SON DAKİKA HABERLERİ";
            return "GOOGLE HABERLER · GÜNDEM";
        }

        public async Task<List<NewsItem>> FetchNewsAsync(string category, int maxItems = 10)
        {
            var result = new List<NewsItem>();
            string url = GetFeedUrl(category);

            try
            {
                using (var resp = await _http.GetAsync(url).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode) return result;
                    byte[] bytes = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    string xmlRaw = Encoding.UTF8.GetString(bytes);
                    if (string.IsNullOrWhiteSpace(xmlRaw)) return result;

                    var doc = XDocument.Parse(xmlRaw);
                    var channel = doc.Root != null ? doc.Root.Element("channel") : null;
                    if (channel == null) return result;

                    foreach (var item in channel.Elements("item"))
                    {
                        string rawTitle = WebUtility.HtmlDecode((string)item.Element("title") ?? "").Trim();
                        string link = ((string)item.Element("link") ?? "").Trim();
                        string pubRaw = ((string)item.Element("pubDate") ?? "").Trim();
                        var sourceEl = item.Element("source");
                        string source = sourceEl != null ? WebUtility.HtmlDecode(sourceEl.Value ?? "").Trim() : "";

                        if (string.IsNullOrWhiteSpace(rawTitle)) continue;

                        string cleanTitle = rawTitle;
                        if (!string.IsNullOrEmpty(source))
                        {
                            string suffix = " - " + source;
                            if (cleanTitle.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                            {
                                cleanTitle = cleanTitle.Substring(0, cleanTitle.Length - suffix.Length).Trim();
                            }
                        }
                        else
                        {
                            int dashIdx = cleanTitle.LastIndexOf(" - ", StringComparison.Ordinal);
                            if (dashIdx > 20)
                            {
                                source = cleanTitle.Substring(dashIdx + 3).Trim();
                                cleanTitle = cleanTitle.Substring(0, dashIdx).Trim();
                            }
                        }

                        DateTimeOffset dto;
                        DateTime localDt = DateTime.Now;
                        if (DateTimeOffset.TryParse(pubRaw, CultureInfo.InvariantCulture, DateTimeStyles.None, out dto))
                        {
                            localDt = dto.ToLocalTime().DateTime;
                        }

                        string timeLbl = localDt.Date == DateTime.Today
                            ? localDt.ToString("HH:mm")
                            : localDt.ToString("dd.MM HH:mm");

                        result.Add(new NewsItem
                        {
                            Title = cleanTitle,
                            Source = string.IsNullOrEmpty(source) ? "Google Haberler" : source,
                            Url = link,
                            PublishedAt = localDt,
                            TimeLabel = timeLbl
                        });
                    }
                }
            }
            catch
            {
                // Return empty list on transient error; caller can retain previous news
            }

            return result
                .OrderByDescending(n => n.PublishedAt)
                .Take(maxItems)
                .ToList();
        }

        public void Dispose()
        {
            _http.Dispose();
        }
    }
}
