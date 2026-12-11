using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SupplierBom.Core
{
    // Instellingen voor prijzen. Staat in Core zodat de tests er zonder SOLIDWORKS bij kunnen.
    public sealed class PriceOptions
    {
        public bool Enabled { get; set; } = true;
        public bool RefreshOnStartup { get; set; } = true;
        // Na zoveel dagen wordt een prijs opnieuw opgehaald.
        public int MaxAgeDays { get; set; } = 7;
        // Eigen prijslijst: een CSV-bestand of een http(s)-link naar een CSV (bijv. een gepubliceerde Google Sheet).
        public string PriceList { get; set; } = "";
        // Per leverancier een website, als "Leverancier = www.shop.nl" (of een zoeklink met {artikelnummer}).
        public string[] WebSources { get; set; } = new string[0];

        public void Validate()
        {
            if (MaxAgeDays < 1 || MaxAgeDays > 365)
                throw new InvalidOperationException("Kies voor de geldigheid van prijzen 1 tot 365 dagen.");
            WebSources = (WebSources ?? new string[0]).Select(x => (x ?? "").Trim()).Where(x => x.Length > 0).ToArray();
            WebSource.Parse(WebSources);   // gooit een leesbare fout bij een ongeldige regel
            PriceList = (PriceList ?? "").Trim();
        }
    }

    public sealed class PriceEntry
    {
        public string Supplier { get; set; } = "";
        public string PartNumber { get; set; } = "";
        public decimal? Price { get; set; }
        public string Currency { get; set; } = "EUR";
        // "Prijslijst" of de naam van de website.
        public string Source { get; set; } = "";
        public string Url { get; set; } = "";
        // UTC; ook gezet als er geen prijs is gevonden, zodat niet bij elke start opnieuw wordt gezocht.
        public DateTime CheckedAt { get; set; }
        public string Error { get; set; } = "";
        [ScriptIgnore] public bool Found => Price.HasValue;
        [ScriptIgnore] public bool FromPriceList => Source == PriceList.SourceName;

        public bool IsStale(DateTime nowUtc, int maxAgeDays)
        {
            // Niet gevonden: na hooguit een dag opnieuw proberen.
            double days = Found ? maxAgeDays : Math.Min(1, maxAgeDays);
            return (nowUtc - CheckedAt).TotalDays >= days;
        }
    }

    public static class PriceKey
    {
        public static string Of(string supplier, string partNumber)
        {
            return (supplier ?? "").Trim().ToUpperInvariant() + "\u0001" + (partNumber ?? "").Trim().ToUpperInvariant();
        }
    }

    // Prijsbron per leverancier. Een website ("www.shop.nl") wordt doorzocht op het artikelnummer;
    // een link met {artikelnummer} wordt rechtstreeks geopend.
    public sealed class WebSource
    {
        public const string Placeholder = "{artikelnummer}";
        public string Supplier { get; private set; }
        public string Site { get; private set; }

        public bool IsTemplate => Site.IndexOf(Placeholder, StringComparison.OrdinalIgnoreCase) >= 0;

        public Uri Root => new Uri(new Uri(Fill(Site, "x")).GetLeftPart(UriPartial.Authority) + "/");

        public string Host => new Uri(Fill(Site, "x")).Host;

        // Gangbare zoekadressen van webshopsystemen (Shopify, Lightspeed, Magento, WooCommerce, eigen shops).
        public static readonly string[] SearchPatterns =
        {
            "search?q=" + Placeholder,
            "zoeken?q=" + Placeholder,
            "catalogsearch/result/?q=" + Placeholder,
            "?s=" + Placeholder + "&post_type=product",
            "search/" + Placeholder + "/",
            "zoeken/" + Placeholder,
            "search?query=" + Placeholder,
            "zoeken?query=" + Placeholder
        };

        public IEnumerable<string> SearchUrls(string partNumber, string preferredPattern)
        {
            if (IsTemplate)
            {
                yield return Fill(Site, partNumber);
                yield break;
            }
            string root = Root.ToString();
            var patterns = SearchPatterns.ToList();
            if (preferredPattern != null && patterns.Remove(preferredPattern)) patterns.Insert(0, preferredPattern);
            foreach (string pattern in patterns) yield return Fill(root + pattern, partNumber);
        }

        public static string PatternOf(string url, string partNumber, WebSource source)
        {
            return SearchPatterns.FirstOrDefault(p => Fill(source.Root + p, partNumber) == url);
        }

        private static string Fill(string template, string partNumber)
        {
            string value = Uri.EscapeDataString((partNumber ?? "").Trim());
            return Regex.Replace(template, Regex.Escape(Placeholder), m => value, RegexOptions.IgnoreCase);
        }

        public static string NormalizeSite(string text)
        {
            string site = (text ?? "").Trim();
            if (site.Length == 0) return "";
            if (!Regex.IsMatch(site, "^https?://", RegexOptions.IgnoreCase)) site = "https://" + site;
            Uri uri;
            if (!Uri.TryCreate(Fill(site, "x"), UriKind.Absolute, out uri) || uri.Host.IndexOf('.') < 0 ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
                throw new InvalidOperationException("Website '" + text + "' niet herkend. Vul bijvoorbeeld www.shop.nl in, " +
                    "of een zoeklink met " + Placeholder + ".");
            return site;
        }

        // Regels "Leverancier = website".
        public static List<WebSource> Parse(IEnumerable<string> lines)
        {
            var result = new List<WebSource>();
            foreach (string raw in lines ?? new string[0])
            {
                string line = (raw ?? "").Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int split = line.IndexOf('=');
                if (split <= 0)
                    throw new InvalidOperationException("Prijsbron niet herkend: '" + line + "'. Gebruik: Leverancier = www.shop.nl");
                string supplier = line.Substring(0, split).Trim();
                string site = line.Substring(split + 1).Trim();
                if (site.Length == 0) continue;
                if (result.Any(s => string.Equals(s.Supplier, supplier, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Leverancier '" + supplier + "' heeft meer dan één website.");
                result.Add(new WebSource { Supplier = supplier, Site = NormalizeSite(site) });
            }
            return result;
        }

        public static string Line(string supplier, string site)
        {
            return supplier.Trim() + " = " + site.Trim();
        }

        public static WebSource Find(IEnumerable<WebSource> sources, string supplier)
        {
            return sources.FirstOrDefault(s => string.Equals(s.Supplier, (supplier ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
        }
    }

    public static class PriceText
    {
        private static readonly CultureInfo Dutch = CultureInfo.GetCultureInfo("nl-NL");

        // Leest "12,50", "€ 1.234,56", "1,234.56", "12.5" en "12".
        public static bool TryParseAmount(string text, out decimal value)
        {
            value = 0;
            string clean = Regex.Replace(text ?? "", @"[^\d,.\-]", "");
            if (clean.Length == 0 || !clean.Any(char.IsDigit)) return false;
            int comma = clean.LastIndexOf(','), dot = clean.LastIndexOf('.');
            string normal;
            if (comma >= 0 && dot >= 0)
                normal = comma > dot ? clean.Replace(".", "").Replace(',', '.') : clean.Replace(",", "");
            else if (comma >= 0)
                // Eén komma met 3 cijfers erachter en meer dan één komma is een duizendtal; anders decimaal.
                normal = clean.Count(c => c == ',') > 1 ? clean.Replace(",", "") : clean.Replace(',', '.');
            else if (clean.Count(c => c == '.') > 1)
                normal = clean.Replace(".", "");
            else
                normal = clean;
            return decimal.TryParse(normal, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out value) && value >= 0;
        }

        public static string Format(decimal? value, string currency)
        {
            if (!value.HasValue) return "";
            string symbol = string.IsNullOrEmpty(currency) || currency.Equals("EUR", StringComparison.OrdinalIgnoreCase)
                ? "€" : currency.ToUpperInvariant();
            return symbol + " " + value.Value.ToString("N2", Dutch);
        }
    }

    // Eigen prijslijst als CSV: Leverancier;Artikelnummer;Prijs[;Valuta][;Link]. Scheidingsteken ; , of tab.
    public static class PriceList
    {
        public const string SourceName = "Prijslijst";

        public static List<PriceEntry> Parse(string text, DateTime nowUtc)
        {
            var lines = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
                .Where(l => l.Trim().Length > 0).ToList();
            var result = new List<PriceEntry>();
            if (lines.Count == 0) return result;
            char separator = new[] { '\t', ';', ',' }.OrderByDescending(c => Split(lines[0], c).Count).First();
            var first = Split(lines[0], separator).Select(x => x.Trim().ToLowerInvariant()).ToList();
            int supplier = Column(first, "leverancier", "supplier", "vendor");
            int article = Column(first, "artikelnummer", "artikel", "partno", "partnumber", "part number", "sku");
            int price = Column(first, "prijs", "price", "stukprijs");
            int currency = Column(first, "valuta", "currency");
            int link = Column(first, "link", "url");
            bool header = supplier >= 0 && article >= 0 && price >= 0;
            if (!header) { supplier = 0; article = 1; price = 2; currency = 3; link = 4; }
            foreach (string line in lines.Skip(header ? 1 : 0))
            {
                var cells = Split(line, separator);
                decimal amount;
                if (cells.Count <= Math.Max(Math.Max(supplier, article), price) ||
                    cells[article].Trim().Length == 0 || !PriceText.TryParseAmount(cells[price], out amount))
                    continue;
                string code = currency >= 0 && currency < cells.Count ? cells[currency].Trim().ToUpperInvariant() : "";
                result.Add(new PriceEntry
                {
                    Supplier = cells[supplier].Trim(),
                    PartNumber = cells[article].Trim(),
                    Price = amount,
                    Currency = Regex.IsMatch(code, "^[A-Z]{3}$") ? code : "EUR",
                    Url = link >= 0 && link < cells.Count ? cells[link].Trim() : "",
                    Source = SourceName,
                    CheckedAt = nowUtc
                });
            }
            return result;
        }

        private static int Column(List<string> header, params string[] names)
        {
            return header.FindIndex(h => names.Contains(h));
        }

        // CSV met aanhalingstekens ("a;b" en "" binnen een veld).
        private static List<string> Split(string line, char separator)
        {
            var cells = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quoted)
                {
                    if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
                    else if (c == '"') quoted = false;
                    else cell.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == separator) { cells.Add(cell.ToString()); cell.Clear(); }
                else cell.Append(c);
            }
            cells.Add(cell.ToString());
            return cells;
        }
    }

    // Haalt een prijs uit een productpagina via de standaard productgegevens (schema.org) die webshops
    // voor Google publiceren: JSON-LD, microdata of Open Graph-meta.
    public static class PricePage
    {
        public sealed class Result
        {
            public decimal Price;
            public string Currency = "EUR";
        }

        private sealed class Candidate
        {
            public decimal Price;
            public string Currency;
            public string Identifiers;   // sku, mpn, name, productID
        }

        // searchPage: een zoekresultaat met mogelijk meerdere producten; dan alleen een product
        // gebruiken waarvan sku/mpn/naam het artikelnummer bevat.
        public static Result Parse(string html, string partNumber, bool searchPage)
        {
            var candidates = new List<Candidate>();
            foreach (Match script in Regex.Matches(html ?? "",
                @"<script[^>]*type\s*=\s*[""']application/ld\+json[""'][^>]*>(.*?)</script>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                object data;
                try { data = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(
                    WebUtility.HtmlDecode(script.Groups[1].Value.Trim())); }
                catch { continue; }
                Walk(data, null, candidates, 0);
            }
            var chosen = Choose(candidates, partNumber, searchPage);
            if (chosen != null) return new Result { Price = chosen.Price, Currency = chosen.Currency ?? "EUR" };

            // Geen JSON-LD: alleen een eenduidige meta-prijs gebruiken.
            var metas = new List<Candidate>();
            foreach (Match meta in Regex.Matches(html ?? "", @"<meta\b[^>]*>", RegexOptions.IgnoreCase))
            {
                string tag = meta.Value;
                string name = Attribute(tag, "itemprop") ?? Attribute(tag, "property") ?? Attribute(tag, "name") ?? "";
                if (!Regex.IsMatch(name, @"^(price|product:price:amount|og:price:amount)$", RegexOptions.IgnoreCase)) continue;
                decimal amount;
                if (PriceText.TryParseAmount(Attribute(tag, "content"), out amount))
                    metas.Add(new Candidate { Price = amount, Currency = MetaCurrency(html) });
            }
            var distinct = metas.Select(m => m.Price).Distinct().ToList();
            if (distinct.Count == 1 && !searchPage) return new Result { Price = distinct[0], Currency = metas[0].Currency ?? "EUR" };
            return null;
        }

        private static Candidate Choose(List<Candidate> candidates, string partNumber, bool searchPage)
        {
            if (candidates.Count == 0) return null;
            string wanted = Normalize(partNumber);
            if (wanted.Length > 0)
            {
                var exact = candidates.Where(c => c.Identifiers.Split('\n').Any(x => Normalize(x) == wanted)).ToList();
                if (exact.Count > 0) return exact.OrderBy(c => c.Price).First();
                var contains = candidates.Where(c => Normalize(c.Identifiers).Contains(wanted)).ToList();
                if (contains.Select(c => c.Price).Distinct().Count() == 1) return contains[0];
            }
            // Eén product op de pagina (een productpagina, geen zoeklijst).
            if (searchPage) return null;
            return candidates.Select(c => c.Price).Distinct().Count() == 1 ? candidates[0] : null;
        }

        private static void Walk(object node, Dictionary<string, object> product, List<Candidate> found, int depth)
        {
            if (depth > 20 || node == null) return;
            var list = node as object[];
            if (list != null)
            {
                foreach (var item in list) Walk(item, product, found, depth + 1);
                return;
            }
            var map = node as Dictionary<string, object>;
            if (map == null) return;
            string type = TypeOf(map);
            if (type.Contains("product")) product = map;
            if (type.Contains("offer") || (product != null && (map.ContainsKey("price") || map.ContainsKey("lowPrice"))))
            {
                decimal amount;
                string text = Text(map, "price") ?? Text(map, "lowPrice");
                if (text == null && map.ContainsKey("priceSpecification"))
                {
                    var spec = map["priceSpecification"] as Dictionary<string, object>;
                    var specs = map["priceSpecification"] as object[];
                    if (spec == null && specs != null) spec = specs.OfType<Dictionary<string, object>>().FirstOrDefault();
                    if (spec != null) text = Text(spec, "price");
                }
                if (text != null && PriceText.TryParseAmount(text, out amount) && amount > 0)
                {
                    var ids = new[] { "sku", "mpn", "productID", "gtin13", "name" }
                        .SelectMany(k => new[] { Text(map, k), product == null ? null : Text(product, k) })
                        .Where(x => !string.IsNullOrWhiteSpace(x));
                    found.Add(new Candidate
                    {
                        Price = amount,
                        Currency = (Text(map, "priceCurrency") ?? "EUR").ToUpperInvariant(),
                        Identifiers = string.Join("\n", ids)
                    });
                    return;
                }
            }
            foreach (var value in map.Values) Walk(value, product, found, depth + 1);
        }

        private static string TypeOf(Dictionary<string, object> map)
        {
            object type;
            if (!map.TryGetValue("@type", out type)) return "";
            var many = type as object[];
            return (many != null ? string.Join(" ", many) : Convert.ToString(type, CultureInfo.InvariantCulture) ?? "").ToLowerInvariant();
        }

        private static string Text(Dictionary<string, object> map, string key)
        {
            object value;
            if (!map.TryGetValue(key, out value) || value == null || value is Dictionary<string, object> || value is object[]) return null;
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        // Links op een zoekpagina naar productpagina's waarvan de link of linktekst het artikelnummer bevat.
        public static List<string> ProductLinks(string html, Uri page, string partNumber, int maximum)
        {
            string wanted = Normalize(partNumber);
            var result = new List<string>();
            if (wanted.Length < 3 || page == null) return result;
            foreach (Match a in Regex.Matches(html ?? "", @"<a\b([^>]*)>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                string href = Attribute(a.Groups[1].Value, "href");
                if (string.IsNullOrWhiteSpace(href) || href.StartsWith("#") ||
                    href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
                    href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) continue;
                Uri target;
                if (!Uri.TryCreate(page, href, out target) || !string.Equals(target.Host, page.Host, StringComparison.OrdinalIgnoreCase))
                    continue;
                string text = Regex.Replace(a.Groups[2].Value, "<[^>]+>", " ");
                bool matches = Normalize(Uri.UnescapeDataString(target.AbsolutePath)).Contains(wanted) ||
                    Normalize(WebUtility.HtmlDecode(text)).Contains(wanted);
                // Zoek- en filterlinks overslaan: die bevatten het artikelnummer alleen als zoekterm.
                if (!matches || target.Query.IndexOf(Uri.EscapeDataString(partNumber.Trim()), StringComparison.OrdinalIgnoreCase) >= 0 ||
                    Regex.IsMatch(target.AbsolutePath, @"/(search|zoeken|catalogsearch)\b", RegexOptions.IgnoreCase))
                    continue;
                string url = target.GetLeftPart(UriPartial.Query);
                if (!result.Contains(url)) result.Add(url);
                if (result.Count >= maximum) break;
            }
            return result;
        }

        public static bool Mentions(string html, string partNumber)
        {
            string wanted = Normalize(partNumber);
            return wanted.Length > 0 && Normalize(Regex.Replace(html ?? "", "<[^>]+>", " ")).Contains(wanted);
        }

        private static string Normalize(string value)
        {
            return Regex.Replace(value ?? "", @"[\s\-\./_]", "").ToUpperInvariant();
        }

        private static string Attribute(string tag, string name)
        {
            var m = Regex.Match(tag, @"\b" + Regex.Escape(name) + @"\s*=\s*(""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase);
            return m.Success ? WebUtility.HtmlDecode(m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value) : null;
        }

        private static string MetaCurrency(string html)
        {
            var m = Regex.Match(html ?? "", @"<meta\b[^>]*(priceCurrency|product:price:currency)[^>]*>", RegexOptions.IgnoreCase);
            string value = m.Success ? Attribute(m.Value, "content") : null;
            return value != null && Regex.IsMatch(value.Trim(), "^[A-Za-z]{3}$") ? value.Trim().ToUpperInvariant() : "EUR";
        }
    }

    public static class BomPricing
    {
        public static void Apply(IEnumerable<BomRow> rows, Func<string, string, PriceEntry> lookup)
        {
            foreach (var row in rows)
            {
                var entry = row.HasProblem || string.IsNullOrWhiteSpace(row.PartNumber) ? null : lookup(row.Supplier, row.PartNumber);
                row.UnitPrice = entry != null && entry.Found ? entry.Price : null;
                row.PriceCurrency = entry != null && entry.Found ? entry.Currency : "";
                row.PriceInfo = entry == null ? "" : Describe(entry);
            }
        }

        public static string Describe(PriceEntry entry)
        {
            string when = entry.CheckedAt == default(DateTime) ? "" :
                " op " + entry.CheckedAt.ToLocalTime().ToString("d-M-yyyy HH:mm", CultureInfo.InvariantCulture);
            if (!entry.Found)
                return "Geen prijs gevonden bij " + entry.Source + when + (entry.Error.Length > 0 ? ": " + entry.Error : "") +
                    (entry.Url.Length > 0 ? "\n" + entry.Url : "");
            return "Prijs uit " + entry.Source + when + (entry.Url.Length > 0 ? "\n" + entry.Url : "");
        }

        // Totaal van de selectie. Bij Indented tellen alleen onderdelen, zodat een assembly en
        // haar onderdelen niet dubbel worden geteld.
        public static decimal Total(IEnumerable<BomRow> rows, bool indented, out int missing)
        {
            var counted = rows.Where(r => !r.HasProblem && (!indented || !r.IsAssembly)).ToList();
            missing = counted.Count(r => !r.UnitPrice.HasValue);
            return counted.Where(r => r.UnitPrice.HasValue).Sum(r => r.UnitPrice.Value * r.Quantity);
        }
    }
}
