using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using SupplierBom.Core;

namespace SupplierBom.Infrastructure
{
    // Haalt prijzen op de achtergrond op en bewaart ze in %LOCALAPPDATA%\SolidWorksSupplierBom\prices.json.
    // Fouten (geen internet, website onbereikbaar) worden per artikel bewaard en mogen de plugin nooit hinderen.
    internal static class PriceService
    {
        private sealed class CacheFile
        {
            public List<PriceEntry> Entries { get; set; } = new List<PriceEntry>();
            // Per website het zoekadres dat de vorige keer werkte.
            public Dictionary<string, string> SearchPatterns { get; set; } = new Dictionary<string, string>();
            public DateTime PriceListLoadedAt { get; set; }
            public string PriceListSource { get; set; } = "";
        }

        private static readonly object Gate = new object();
        private static CacheFile cache;
        private static readonly HashSet<string> Queue = new HashSet<string>();
        private static readonly Dictionary<string, Tuple<string, string>> QueueItems = new Dictionary<string, Tuple<string, string>>();
        private static readonly HashSet<string> Forced = new HashSet<string>();
        private static Task worker;
        private static bool priceListForced;

        // Wordt aangeroepen vanaf een achtergrondthread; gebruik BeginInvoke in de UI.
        public static event Action Changed;

        public static string CachePath => Path.Combine(SettingsStore.DirectoryPath, "prices.json");

        public static bool Busy
        {
            get { lock (Gate) return Queue.Count > 0 || (worker != null && !worker.IsCompleted); }
        }

        public static string Progress { get; private set; } = "";

        public static PriceEntry Lookup(string supplier, string partNumber)
        {
            lock (Gate)
            {
                EnsureLoaded();
                string key = PriceKey.Of(supplier, partNumber);
                // Een prijs uit de eigen prijslijst gaat voor de website.
                return cache.Entries.FirstOrDefault(e => e.FromPriceList && PriceKey.Of(e.Supplier, e.PartNumber) == key)
                    ?? cache.Entries.FirstOrDefault(e => PriceKey.Of(e.Supplier, e.PartNumber) == key);
            }
        }

        public static void Clear()
        {
            lock (Gate)
            {
                cache = new CacheFile();
                Save();
            }
            Changed?.Invoke();
        }

        // Bij het opstarten: alle eerder gevonden artikelen waarvan de prijs verouderd is, en de prijslijst.
        public static void RefreshOnStartup()
        {
            try
            {
                var options = SettingsStore.Load().Prices;
                if (!options.Enabled || !options.RefreshOnStartup) return;
                List<Tuple<string, string>> known;
                lock (Gate)
                {
                    EnsureLoaded();
                    known = cache.Entries.Where(e => !e.FromPriceList)
                        .Select(e => Tuple.Create(e.Supplier, e.PartNumber)).ToList();
                }
                Request(known, false);
            }
            catch { }
        }

        // Vraagt prijzen aan voor deze artikelen. force = ook als de bewaarde prijs nog geldig is.
        public static void Request(IEnumerable<Tuple<string, string>> items, bool force)
        {
            lock (Gate)
            {
                EnsureLoaded();
                if (force) priceListForced = true;
                foreach (var item in items)
                {
                    if (string.IsNullOrWhiteSpace(item.Item1) || string.IsNullOrWhiteSpace(item.Item2)) continue;
                    string key = PriceKey.Of(item.Item1, item.Item2);
                    Queue.Add(key);
                    QueueItems[key] = item;
                    if (force) Forced.Add(key);
                }
                if (worker == null || worker.IsCompleted)
                    worker = Task.Run(() => WorkAsync());
            }
        }

        private static async Task WorkAsync()
        {
            AppSettings settings;
            try { settings = SettingsStore.Load(); }
            catch { return; }
            var options = settings.Prices;
            if (!options.Enabled) { lock (Gate) { Queue.Clear(); QueueItems.Clear(); Forced.Clear(); } return; }
            List<WebSource> sources;
            try { sources = WebSource.Parse(options.WebSources); }
            catch { sources = new List<WebSource>(); }
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                AllowAutoRedirect = true
            };
            using (var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) })
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd(
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) SupplierBom/1.0");
                client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,text/csv;q=0.9,*/*;q=0.8");
                client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("nl-NL,nl;q=0.9,en;q=0.7");
                await LoadPriceListAsync(client, options).ConfigureAwait(false);
                var lastRequest = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                int done = 0;
                while (true)
                {
                    string key;
                    Tuple<string, string> item;
                    bool force;
                    int remaining;
                    lock (Gate)
                    {
                        key = Queue.FirstOrDefault();
                        // Klaar: een nieuwe aanvraag start daarna een nieuwe ronde.
                        if (key == null) { worker = null; break; }
                        Queue.Remove(key);
                        item = QueueItems[key];
                        QueueItems.Remove(key);
                        force = Forced.Remove(key);
                        remaining = Queue.Count;
                    }
                    var source = WebSource.Find(sources, item.Item1);
                    if (source == null) continue;
                    var existing = Lookup(item.Item1, item.Item2);
                    if (existing != null && existing.FromPriceList) continue;
                    if (!force && existing != null && !existing.IsStale(DateTime.UtcNow, options.MaxAgeDays)) continue;
                    Progress = "Prijzen ophalen bij " + source.Host + " (" + (++done) + ", nog " + remaining + ")...";
                    Changed?.Invoke();
                    var entry = await FetchAsync(client, source, item.Item1, item.Item2, lastRequest).ConfigureAwait(false);
                    lock (Gate)
                    {
                        cache.Entries.RemoveAll(e => !e.FromPriceList && PriceKey.Of(e.Supplier, e.PartNumber) == key);
                        cache.Entries.Add(entry);
                        if (done % 10 == 0) Save();
                    }
                    Changed?.Invoke();
                }
                lock (Gate) Save();
            }
            Progress = "";
            Changed?.Invoke();
        }

        private static async Task LoadPriceListAsync(HttpClient client, PriceOptions options)
        {
            string source = options.PriceList ?? "";
            bool force;
            lock (Gate)
            {
                force = priceListForced;
                priceListForced = false;
                if (source.Length == 0)
                {
                    if (cache.Entries.RemoveAll(e => e.FromPriceList) > 0) Save();
                    return;
                }
                if (!force && cache.PriceListSource == source &&
                    (DateTime.UtcNow - cache.PriceListLoadedAt).TotalHours < 1) return;
            }
            try
            {
                Progress = "Prijslijst inlezen...";
                Changed?.Invoke();
                string text = source.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? await client.GetStringAsync(source).ConfigureAwait(false)
                    : File.ReadAllText(source, Encoding.UTF8);
                var entries = PriceList.Parse(text, DateTime.UtcNow);
                lock (Gate)
                {
                    cache.Entries.RemoveAll(e => e.FromPriceList);
                    cache.Entries.AddRange(entries);
                    cache.PriceListSource = source;
                    cache.PriceListLoadedAt = DateTime.UtcNow;
                    Save();
                }
            }
            catch { /* De bewaarde prijslijst blijft dan gelden. */ }
        }

        private static async Task<PriceEntry> FetchAsync(HttpClient client, WebSource source, string supplier, string partNumber,
            Dictionary<string, DateTime> lastRequest)
        {
            var entry = new PriceEntry
            {
                Supplier = supplier.Trim(), PartNumber = partNumber.Trim(), Source = source.Host, CheckedAt = DateTime.UtcNow
            };
            string preferred;
            lock (Gate) cache.SearchPatterns.TryGetValue(source.Host, out preferred);
            string lastError = "";
            bool anyPage = false;
            foreach (string url in source.SearchUrls(partNumber, preferred))
            {
                var page = await GetAsync(client, url, lastRequest).ConfigureAwait(false);
                if (page.Item1 == null) { lastError = page.Item3; continue; }
                anyPage = true;
                string pattern = source.IsTemplate ? null : WebSource.PatternOf(url, partNumber, source);
                // Stuurt de website door naar een andere pagina (vaak direct het product), dan is het geen zoeklijst.
                bool redirected = !string.Equals(page.Item2.GetLeftPart(UriPartial.Path), new Uri(url).GetLeftPart(UriPartial.Path),
                    StringComparison.OrdinalIgnoreCase);
                bool strict = !redirected && !source.IsTemplate;
                bool mentioned = PricePage.Mentions(page.Item1, partNumber);
                // Een pagina zonder het artikelnummer is geen zoekresultaat (bijv. de homepage): volgend zoekadres.
                if (!mentioned) { lastError = "artikelnummer niet op de pagina"; continue; }
                var result = PricePage.Parse(page.Item1, partNumber, strict);
                if (result != null) return Found(entry, result, page.Item2.ToString(), pattern, source);
                foreach (string link in PricePage.ProductLinks(page.Item1, page.Item2, partNumber, 2))
                {
                    var product = await GetAsync(client, link, lastRequest).ConfigureAwait(false);
                    if (product.Item1 == null || !PricePage.Mentions(product.Item1, partNumber)) continue;
                    var found = PricePage.Parse(product.Item1, partNumber, false);
                    if (found != null) return Found(entry, found, product.Item2.ToString(), pattern, source);
                }
                // Deze zoekpagina bestond wel; andere zoekadressen van dezelfde site leveren meestal hetzelfde op.
                entry.Url = url;
                entry.Error = "geen product met dit artikelnummer en een prijs gevonden";
                if (pattern != null) lock (Gate) cache.SearchPatterns[source.Host] = pattern;
                return entry;
            }
            entry.Error = anyPage ? "de zoekfunctie van de website gaf geen leesbaar resultaat (mogelijk laadt de site zoekresultaten met JavaScript; vul dan een zoeklink met {artikelnummer} in)" : "website niet uitleesbaar (" + lastError + ")";
            return entry;
        }

        private static PriceEntry Found(PriceEntry entry, PricePage.Result result, string url, string pattern, WebSource source)
        {
            entry.Price = result.Price;
            entry.Currency = result.Currency;
            entry.Url = url;
            entry.Error = "";
            if (pattern != null) lock (Gate) cache.SearchPatterns[source.Host] = pattern;
            return entry;
        }

        // Geeft (html, uiteindelijke adres, fout). Eén aanvraag per seconde per website.
        private static async Task<Tuple<string, Uri, string>> GetAsync(HttpClient client, string url,
            Dictionary<string, DateTime> lastRequest)
        {
            try
            {
                var uri = new Uri(url);
                DateTime previous;
                if (lastRequest.TryGetValue(uri.Host, out previous))
                {
                    var wait = TimeSpan.FromSeconds(1) - (DateTime.UtcNow - previous);
                    if (wait > TimeSpan.Zero) await Task.Delay(wait).ConfigureAwait(false);
                }
                lastRequest[uri.Host] = DateTime.UtcNow;
                using (var response = await client.GetAsync(uri, HttpCompletionOption.ResponseContentRead).ConfigureAwait(false))
                {
                    if (!response.IsSuccessStatusCode)
                        return Tuple.Create<string, Uri, string>(null, null, "HTTP " + (int)response.StatusCode);
                    string media = response.Content.Headers.ContentType?.MediaType ?? "";
                    if (media.Length > 0 && media.IndexOf("html", StringComparison.OrdinalIgnoreCase) < 0)
                        return Tuple.Create<string, Uri, string>(null, null, "geen webpagina");
                    string html = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    return Tuple.Create(html, response.RequestMessage.RequestUri, "");
                }
            }
            catch (Exception error)
            {
                return Tuple.Create<string, Uri, string>(null, null, error is TaskCanceledException ? "time-out" : error.Message);
            }
        }

        private static void EnsureLoaded()
        {
            if (cache != null) return;
            try
            {
                cache = File.Exists(CachePath)
                    ? new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<CacheFile>(File.ReadAllText(CachePath, Encoding.UTF8))
                    : null;
            }
            catch { cache = null; }   // een beschadigde cache wordt gewoon opnieuw opgebouwd
            if (cache == null) cache = new CacheFile();
            if (cache.Entries == null) cache.Entries = new List<PriceEntry>();
            if (cache.SearchPatterns == null) cache.SearchPatterns = new Dictionary<string, string>();
        }

        private static void Save()
        {
            try
            {
                Directory.CreateDirectory(SettingsStore.DirectoryPath);
                string temporary = CachePath + ".tmp";
                File.WriteAllText(temporary, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(cache),
                    new UTF8Encoding(false));
                if (File.Exists(CachePath)) File.Replace(temporary, CachePath, null);
                else File.Move(temporary, CachePath);
            }
            catch { }
        }
    }
}
