using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;
using SupplierBom.Core;

internal static class Program
{
    private static int failures;
    private static int tests;
    private static int Main()
    {
        Run("Repeated subassemblies multiply instance counts", () =>
        {
            var bolt = Part("bolt", "Fasteners");
            var sub = Assembly("", bolt, bolt, bolt);
            var rows = BomCollector.Collect(new[] { sub, sub }, new BomOptions());
            Equal(1, rows.Count);
            Equal(6L, rows[0].Quantity);
        });
        Run("Top-level lists assemblies without visiting their children", () =>
        {
            var sub = Assembly("Drives", Part("motor", "Other"));
            sub.FailOnChildren = true;
            var rows = BomCollector.Collect(new[] { sub, sub }, new BomOptions { Type = BomType.TopLevelOnly });
            Equal(1, rows.Count);
            Equal(2L, rows[0].Quantity);
            Equal("Drives", rows[0].Supplier);
        });
        Run("Parts mode unfolds a purchased assembly", () =>
        {
            var rows = BomCollector.Collect(new[] { Assembly("Drives", Part("motor", "Other")) },
                new BomOptions { Type = BomType.PartsOnly });
            Equal("motor", rows.Single().PartNumber);
        });
        Run("Suppression and BOM exclusion remove entire branches", () =>
        {
            var excluded = Assembly("", Part("ignore", "A"));
            excluded.Data.Excluded = true;
            excluded.FailOnChildren = true;
            var suppressed = Part("suppressed", "A");
            suppressed.Data.Suppressed = true;
            Equal(0, BomCollector.Collect(new[] { excluded, suppressed }, new BomOptions()).Count);
        });
        Run("Parts-only counts a supplier across all levels and other suppliers' assemblies", () =>
        {
            var bolt = Part("bolt", "A");
            var inner = NamedAssembly("inner", "Other", bolt, bolt);
            var outer = NamedAssembly("outer", "A", inner, inner);
            var rows = BomCollector.Collect(new[] { bolt, outer, outer }, new BomOptions());
            var selection = BomSelection.Matching(Snapshot(rows.ToArray()), "a");
            Equal(1, selection.Count);
            Equal(9L, selection[0].Quantity);
            Equal(false, selection[0].IsAssembly);
        });
        Run("Top-level includes supplierless subassemblies and direct parts", () =>
        {
            var sub = Assembly("", Part("hidden", "A"));
            sub.FailOnChildren = true;
            var rows = BomCollector.Collect(new[] { sub, Part("direct", "A") },
                new BomOptions { Type = BomType.TopLevelOnly });
            Equal(2, rows.Count);
            Equal(true, rows.Any(r => r.IsAssembly));
            Equal(false, rows.Any(r => r.PartNumber == "hidden"));
        });
        Run("Indented groups repeated siblings and retains total child quantities", () =>
        {
            var bolt = Part("bolt", "A");
            var sub = Assembly("B", bolt, bolt, bolt);
            var rows = BomCollector.Collect(new[] { sub, sub }, new BomOptions { Type = BomType.Indented });
            Equal(2, rows.Count);
            Equal("1", rows[0].ItemNumber);
            Equal("1.1", rows[1].ItemNumber);
            Equal("1", rows[1].ParentItemNumber);
            Equal(1, rows[1].Level);
            Equal(2L, rows[0].Quantity);
            Equal(6L, rows[1].Quantity);
        });
        Run("Indented keeps the same part under different parent branches separate", () =>
        {
            var bolt = Part("bolt", "A");
            var a = NamedAssembly("left", "B", bolt, bolt);
            var b = NamedAssembly("right", "B", bolt);
            var rows = BomCollector.Collect(new[] { a, b }, new BomOptions { Type = BomType.Indented });
            Equal(4, rows.Count);
            Equal("1.1", rows[1].ItemNumber);
            Equal("2.1", rows[3].ItemNumber);
            Equal(2L, rows[1].Quantity);
            Equal(1L, rows[3].Quantity);
        });
        Run("Indented supplier filter adds ancestors only as display context", () =>
        {
            var sub = NamedAssembly("outer", "B", NamedAssembly("inner", "C", Part("bolt", "A")));
            var snapshot = Snapshot(BomCollector.Collect(new[] { sub },
                new BomOptions { Type = BomType.Indented }).ToArray());
            snapshot.Type = BomType.Indented;
            Equal(1, BomSelection.Matching(snapshot, "A").Count);
            Equal(3, BomSelection.WithAncestors(snapshot, "A").Count);
            Equal(0, BomSelection.WithAncestors(snapshot, "Absent").Count);
            var json = new JavaScriptSerializer().DeserializeObject(SheetsPayload.Build(snapshot,
                BomSelection.Matching(snapshot, "A"))) as Dictionary<string, object>;
            Equal(2, ((object[])json["sheets"]).Length);
            var sheet = (Dictionary<string, object>)((object[])json["sheets"])[1];
            var data = (Dictionary<string, object>)((object[])sheet["data"])[0];
            var output = (object[])data["rowData"];
            Equal(2, output.Length); // Header + matching part, no context assemblies.
            var values = (object[])((Dictionary<string, object>)output[1])["values"];
            Equal(10, values.Length);
            var position = (Dictionary<string, object>)((Dictionary<string, object>)values[7])["userEnteredValue"];
            Equal("1.1.1", position["stringValue"]);
        });
        Run("Indented excludes BOM-excluded branches without counting their descendants", () =>
        {
            var sub = NamedAssembly("excluded", "B", Part("hidden", "A"));
            sub.Data.Excluded = true;
            sub.FailOnChildren = true;
            Equal(0, BomCollector.Collect(new[] { sub }, new BomOptions { Type = BomType.Indented }).Count);
        });
        Run("Indented rejects inconsistent shared part metadata across parent branches", () =>
        {
            Throws(() => BomCollector.Collect(new[] {
                NamedAssembly("left", "B", Part("bolt", "A")),
                NamedAssembly("right", "B", Part("bolt", "Different"))
            }, new BomOptions { Type = BomType.Indented }));
        });
        Run("Indented shows unreadable child content as a problem row under its assembly", () =>
        {
            var sub = Assembly("B", Part("bolt", "A"));
            sub.FailOnChildren = true;
            var rows = BomCollector.Collect(new[] { sub }, new BomOptions { Type = BomType.Indented });
            Equal(2, rows.Count);
            Equal(true, rows[1].HasProblem);
            Equal("1.1", rows[1].ItemNumber);
            Equal(false, rows.Any(r => r.PartNumber == "bolt"));
        });
        Run("Old options default to parts-only even when purchased assemblies was enabled", () =>
        {
            var options = new JavaScriptSerializer().Deserialize<BomOptions>("{\"PurchasedAssemblies\":true}");
            Equal(BomType.PartsOnly, options.Type);
            Equal("bolt", BomCollector.Collect(new[] { Assembly("B", Part("bolt", "A")) }, options).Single().PartNumber);
        });
        Run("Invalid BOM type is rejected", () =>
        {
            Throws(() => new BomOptions { Type = (BomType)100 }.Validate());
        });
        Run("Envelopes are optional", () =>
        {
            var envelope = Part("envelope", "A");
            envelope.Data.Envelope = true;
            Equal(0, BomCollector.Collect(new[] { envelope }, new BomOptions()).Count);
            Equal(1, BomCollector.Collect(new[] { envelope }, new BomOptions { IncludeEnvelopes = true }).Count);
        });
        Run("Configurations remain separate", () =>
        {
            var small = Part("bolt", "A");
            var big = Part("bolt", "A");
            small.Data.Configuration = "M6";
            big.Data.Configuration = "M8";
            Equal(2, BomCollector.Collect(new[] { small, big }, new BomOptions()).Count);
        });
        Run("Different files with equal article numbers remain separate", () =>
        {
            var a = Part("one", "A");
            var b = Part("two", "A");
            a.Data.PartNumber = b.Data.PartNumber = "00123";
            Equal(2, BomCollector.Collect(new[] { a, b }, new BomOptions()).Count);
        });
        Run("Missing supplier remains visible", () =>
        {
            var rows = BomCollector.Collect(new[] { Part("unknown", "") }, new BomOptions());
            Equal(1, rows.Count);
            Equal("", rows[0].Supplier);
        });
        Run("Unreadable branch becomes a problem row; the rest of the BOM stays usable", () =>
        {
            var sub = Assembly("", Part("hidden", "A"));
            sub.FailOnChildren = true;
            var rows = BomCollector.Collect(new[] { Part("ok", "A"), sub, sub }, new BomOptions());
            Equal(2, rows.Count);
            Equal(true, rows[0].HasProblem);
            Equal(2L, rows[0].Quantity);
            Equal("ok", rows[1].PartNumber);
            Equal(1, Snapshot(rows.ToArray()).ProblemCount);
        });
        Run("A component that cannot be described becomes a problem row", () =>
        {
            var broken = Part("broken", "A");
            broken.FailOnDescribe = true;
            var rows = BomCollector.Collect(new[] { broken, Part("ok", "A") }, new BomOptions());
            Equal(2, rows.Count);
            Equal("Unreadable component", rows[0].Problem);
            Equal("", rows[0].Supplier);
        });
        Run("Conflicting properties for one file/configuration fail", () =>
        {
            Throws(() => BomCollector.Collect(new[] { Part("bolt", "A"), Part("bolt", "B") }, new BomOptions()));
        });
        Run("Paths compare without case; configuration spelling is preserved", () =>
        {
            var a = Part("bolt", "A");
            var b = Part("bolt", "A");
            b.Data.DocumentId = b.Data.DocumentId.ToUpperInvariant();
            Equal(2L, BomCollector.Collect(new[] { a, b }, new BomOptions()).Single().Quantity);
        });
        Run("Field aliases are trimmed, ordered and deduplicated", () =>
        {
            Equal("Leverancier|Supplier", string.Join("|", BomOptions.Names(" Leverancier; Supplier;leverancier;; ")));
            Throws(() => new BomOptions { SupplierProperties = " ; " }.Validate());
        });
        Run("Tab titles sanitize characters and reserve overview", () =>
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Overzicht" };
            Equal("Overzicht (2)", SheetsPayload.UniqueTitle("Overzicht", used));
            Equal("A_B", SheetsPayload.UniqueTitle("A/B", used));
            Equal("A_B (2)", SheetsPayload.UniqueTitle("A?B", used));
            string title = SheetsPayload.UniqueTitle(new string('x', 99) + char.ConvertFromUtf32(0x1F527), used);
            Equal(99, title.Length);
            Equal(false, char.IsHighSurrogate(title[title.Length - 1]));
        });
        Run("Text stays literal and quantities stay numeric in Google payload", () =>
        {
            var row = Row("A", "00123");
            row.Description = "=IMPORTXML(\"https://example.invalid\",\"x\")";
            var payload = new JavaScriptSerializer().DeserializeObject(
                SheetsPayload.Build(Snapshot(row), new[] { row })) as Dictionary<string, object>;
            var sheets = (object[])payload["sheets"];
            Equal(2, sheets.Length);
            var sheet = (Dictionary<string, object>)sheets[1];
            var data = (Dictionary<string, object>)((object[])sheet["data"])[0];
            var values = (object[])((Dictionary<string, object>)((object[])data["rowData"])[1])["values"];
            var article = (Dictionary<string, object>)((Dictionary<string, object>)values[1])["userEnteredValue"];
            var description = (Dictionary<string, object>)((Dictionary<string, object>)values[2])["userEnteredValue"];
            var quantity = (Dictionary<string, object>)((Dictionary<string, object>)values[4])["userEnteredValue"];
            Equal("00123", article["stringValue"]);
            Equal(row.Description, description["stringValue"]);
            Equal(false, description.ContainsKey("formulaValue"));
            Equal(3, Convert.ToInt32(quantity["numberValue"]));
        });
        Run("Unknown supplier receives a tab; colliding names stay unique", () =>
        {
            var rows = new[] { Row("", "A"), Row("Overzicht", "B"), Row("A/B", "C"), Row("A?B", "D") };
            var payload = new JavaScriptSerializer().DeserializeObject(SheetsPayload.Build(Snapshot(rows), rows))
                as Dictionary<string, object>;
            var sheets = ((object[])payload["sheets"]).Cast<Dictionary<string, object>>().ToList();
            var titles = sheets.Select(s => (string)((Dictionary<string, object>)s["properties"])["title"]).ToList();
            Equal(5, titles.Count);
            Equal(5, titles.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        });
        Run("Empty or oversized exports fail before any network request", () =>
        {
            var row = Row("A", "001");
            Throws(() => SheetsPayload.Build(Snapshot(row), new BomRow[0]));
            row.Description = new string('x', SheetsPayload.MaximumPayloadBytes);
            Throws(() => SheetsPayload.Build(Snapshot(row), new[] { row }));
        });
        Run("File name rule recognises Leverancier-artikelnummer", () =>
        {
            var suppliers = new[] { "Blum", "Hettich" };
            var m = FileNameRule.TryParse("Blum-71B3550.SLDPRT", suppliers);
            Equal("Blum", m.Supplier);
            Equal("71B3550", m.PartNumber);
            m = FileNameRule.TryParse("hettich - 9.071.234-01.sldasm", suppliers);
            Equal("Hettich", m.Supplier);
            Equal("9.071.234-01", m.PartNumber);
        });
        Run("File name rule rejects unknown suppliers, missing dash and empty article", () =>
        {
            var suppliers = new[] { "Blum" };
            Equal(true, FileNameRule.TryParse("Grass-123.sldprt", suppliers) == null);
            Equal(true, FileNameRule.TryParse("Blumotion-123.sldprt", suppliers) == null);
            Equal(true, FileNameRule.TryParse("Blum 123.sldprt", suppliers) == null);
            Equal(true, FileNameRule.TryParse("Blum-.sldprt", suppliers) == null);
            Equal(true, FileNameRule.TryParse("Blum-123.sldprt", new string[0]) == null);
        });
        Run("File name rule prefers the longest supplier name", () =>
        {
            var m = FileNameRule.TryParse("Hettich-NL-555.sldprt", new[] { "Hettich", "Hettich-NL" });
            Equal("Hettich-NL", m.Supplier);
            Equal("555", m.PartNumber);
        });
        Run("File name rule only fills empty fields and never mixes suppliers", () =>
        {
            var options = new BomOptions { KnownSuppliers = new[] { "Blum" } };
            var empty = new ComponentData { FileName = "Blum-71B.sldprt" };
            Equal(true, FileNameRule.Apply(empty, options));
            Equal("Blum", empty.Supplier);
            Equal("71B", empty.PartNumber);
            Equal(true, empty.AutoFilled);
            var filled = new ComponentData { FileName = "Blum-71B.sldprt", Supplier = "Blum", PartNumber = "X" };
            Equal(false, FileNameRule.Apply(filled, options));
            Equal("X", filled.PartNumber);
            var other = new ComponentData { FileName = "Blum-71B.sldprt", Supplier = "Grass" };
            Equal(false, FileNameRule.Apply(other, options));
            Equal("", other.PartNumber);
            var off = new ComponentData { FileName = "Blum-71B.sldprt" };
            Equal(false, FileNameRule.Apply(off, new BomOptions { KnownSuppliers = new[] { "Blum" }, FillFromFileName = false }));
        });
        Run("Old settings without a supplier list still load", () =>
        {
            var options = new JavaScriptSerializer().Deserialize<BomOptions>("{\"Type\":1}");
            options.Validate();
            Equal(0, options.KnownSuppliers.Length);
            Equal(true, options.FillFromFileName);
            var cleaned = new BomOptions { KnownSuppliers = new[] { " Blum ", "blum", "", "Hettich-" } };
            cleaned.Validate();
            Equal("Blum|Hettich", string.Join("|", cleaned.KnownSuppliers));
        });
        Run("Auto-filled rows are counted in the snapshot", () =>
        {
            var part = Part("Blum-71B", "Blum");
            part.Data.AutoFilled = true;
            var rows = BomCollector.Collect(new[] { part, Part("bolt", "A") }, new BomOptions());
            Equal(1, Snapshot(rows.ToArray()).AutoFilledCount);
        });
        Run("A filled article number that differs from the file name is reported", () =>
        {
            var suppliers = new[] { "Alux" };
            Equal(true, FileNameRule.Mismatch(new ComponentData { FileName = "Alux-3030x590.sldprt", Supplier = "Alux", PartNumber = "3030x100" }, suppliers).Length > 0);
            Equal("", FileNameRule.Mismatch(new ComponentData { FileName = "Alux-3030x590.sldprt", Supplier = "Alux", PartNumber = "3030X590" }, suppliers));
            Equal("", FileNameRule.Mismatch(new ComponentData { FileName = "Alux-3030x590.sldprt", Supplier = "", PartNumber = "" }, suppliers));
            Equal("", FileNameRule.Mismatch(new ComponentData { FileName = "Bracket.sldprt", Supplier = "Alux", PartNumber = "3030x100" }, suppliers));
            Equal(true, FileNameRule.Mismatch(new ComponentData { FileName = "Alux-3030x590.sldprt", Supplier = "Item", PartNumber = "3030x590" }, suppliers).Length > 0);
        });
        Run("Mismatches are carried into BOM rows", () =>
        {
            var part = Part("3030x100", "Alux");
            part.Data.Mismatch = "differs";
            var rows = BomCollector.Collect(new[] { part }, new BomOptions());
            Equal("differs", rows.Single().Mismatch);
        });
        Run("Release tags are compared with the installed version", () =>
        {
            Equal(true, VersionCheck.IsNewer("v0.7.3", "0.7.2.0"));
            Equal(true, VersionCheck.IsNewer("v0.10.0", "0.9.9.0"));
            Equal(false, VersionCheck.IsNewer("v0.7.2", "0.7.2.0"));
            Equal(false, VersionCheck.IsNewer("v0.7.1", "0.7.2.0"));
            Equal(false, VersionCheck.IsNewer("latest", "0.7.2.0"));
            Equal(false, VersionCheck.IsNewer("", "0.7.2.0"));
        });
        Run("Equations are split into name, expression and comment", () =>
        {
            var global = EquationText.Parse("\"Lengte\" = 500mm 'totale lengte");
            Equal(true, global.Valid);
            Equal("\"Lengte\"", global.Left);
            Equal("Lengte", global.Name);
            Equal("500mm", global.Expression);
            Equal("totale lengte", global.Comment);
            var dimension = EquationText.Parse("\"D1@Schets1\"= \"Lengte\" / 2");
            Equal("D1@Schets1", dimension.Name);
            Equal("\"Lengte\" / 2", dimension.Expression);
            Equal("", dimension.Comment);
            var conditional = EquationText.Parse("\"A\" = IIF ( \"B\" = 1 , 2 , 3 )");
            Equal("A", conditional.Name);
            Equal("IIF ( \"B\" = 1 , 2 , 3 )", conditional.Expression);
            var quotedEquals = EquationText.Parse("\"x=y\" = 3");
            Equal("x=y", quotedEquals.Name);
            Equal("3", quotedEquals.Expression);
            Equal(false, EquationText.Parse("zonder isteken").Valid);
        });
        Run("Equations are composed with the original left side", () =>
        {
            Equal("\"D1@Schets1\" = \"Lengte\" / 2", EquationText.Compose("\"D1@Schets1\"", " \"Lengte\" / 2 ", ""));
            Equal("\"Lengte\" = 600mm 'nieuw", EquationText.Compose(EquationText.Quote(" Lengte "), "600mm", "nieuw\n"));
            var roundTrip = EquationText.Parse(EquationText.Compose("\"A\"", "2", "noot"));
            Equal("2", roundTrip.Expression);
            Equal("noot", roundTrip.Comment);
        });
        Run("New global names and expressions are validated", () =>
        {
            Equal(null, EquationText.ValidateGlobalName("Breedte kast"));
            Equal(true, EquationText.ValidateGlobalName("") != null);
            Equal(true, EquationText.ValidateGlobalName("a\"b") != null);
            Equal(true, EquationText.ValidateGlobalName("D1@Schets1") != null);
            Equal(null, EquationText.ValidateExpression("\"Lengte\" * 2"));
            Equal(true, EquationText.ValidateExpression(" ") != null);
            Equal(true, EquationText.ValidateExpression("\"Lengte * 2") != null);
            Equal(true, EquationText.ValidateExpression("2 'noot") != null);
        });
        Run("Typed expressions lose a leading = and get the known name casing", () =>
        {
            var known = new[] { "Length", "D1@Schets1" };
            Equal("(\"Length\"/2)-50", EquationText.NormalizeExpression("=(\"length\"/2)-50", known));
            Equal("\"D1@Schets1\" * 2", EquationText.NormalizeExpression(" == \"d1@schets1\" * 2", known));
            Equal("\"Onbekend\" + 1", EquationText.NormalizeExpression("\"Onbekend\" + 1", known));
            Equal("\"verlenging\" = (\"Length\"/2)-50 '-",
                EquationText.Compose(EquationText.Quote("verlenging"), EquationText.NormalizeExpression("=(\"length\"/2)-50", known), "-"));
            Equal(1, EquationText.UnknownReferences("\"Onbekend\" + \"length\" + \"D2@Schets1\"", known).Count);
        });
        Run("Price amounts in Dutch and English notation are read", () =>
        {
            decimal v;
            Equal(true, PriceText.TryParseAmount("€ 1.234,56", out v)); Equal(1234.56m, v);
            Equal(true, PriceText.TryParseAmount("1,234.56", out v)); Equal(1234.56m, v);
            Equal(true, PriceText.TryParseAmount("12,50", out v)); Equal(12.50m, v);
            Equal(true, PriceText.TryParseAmount("12.5", out v)); Equal(12.5m, v);
            Equal(true, PriceText.TryParseAmount("7", out v)); Equal(7m, v);
            Equal(false, PriceText.TryParseAmount("op aanvraag", out v));
        });
        Run("A supplier website becomes search links; a link with {artikelnummer} is used as is", () =>
        {
            var sources = WebSource.Parse(new[] { "Blum = www.shop.nl", "Hettich = https://h.nl/zoek?q={artikelnummer}&x=1" });
            var blum = WebSource.Find(sources, "blum");
            Equal("www.shop.nl", blum.Host);
            var urls = blum.SearchUrls("71B 3550", null).ToList();
            Equal("https://www.shop.nl/search?q=71B%203550", urls[0]);
            Equal(WebSource.SearchPatterns.Length, urls.Count);
            Equal("https://www.shop.nl/catalogsearch/result/?q=71B%203550",
                blum.SearchUrls("71B 3550", "catalogsearch/result/?q={artikelnummer}").First());
            var hettich = WebSource.Find(sources, "Hettich");
            Equal("https://h.nl/zoek?q=9.071&x=1", hettich.SearchUrls("9.071", null).Single());
            Throws(() => WebSource.Parse(new[] { "Blum = geen site" }));
            Throws(() => WebSource.Parse(new[] { "Blum = a.nl", "blum = b.nl" }));
        });
        Run("JSON-LD product price is read from a product page", () =>
        {
            string html = "<html><script type=\"application/ld+json\">{\"@context\":\"https://schema.org\",\"@type\":\"Product\"," +
                "\"name\":\"Scharnier\",\"sku\":\"71B3550\",\"offers\":{\"@type\":\"Offer\",\"price\":\"4.95\",\"priceCurrency\":\"EUR\"}}</script></html>";
            var result = PricePage.Parse(html, "71B3550", false);
            Equal(4.95m, result.Price);
            Equal("EUR", result.Currency);
        });
        Run("A search page only yields the product whose sku matches", () =>
        {
            string html = "<script type='application/ld+json'>[{\"@type\":\"Product\",\"sku\":\"71B3590\",\"offers\":{\"price\":3.10}}," +
                "{\"@type\":\"Product\",\"sku\":\"71B-3550\",\"offers\":[{\"@type\":\"Offer\",\"price\":4.95}]}]</script>";
            Equal(4.95m, PricePage.Parse(html, "71B3550", true).Price);
            Equal(null, PricePage.Parse(html, "99999", true));
            string single = "<script type='application/ld+json'>{\"@type\":\"Product\",\"sku\":\"X1\",\"offers\":{\"price\":3}}</script>";
            Equal(null, PricePage.Parse(single, "71B3550", true));
            Equal(3m, PricePage.Parse(single, "71B3550", false).Price);
        });
        Run("Meta price is used only on a product page", () =>
        {
            string html = "<meta property=\"product:price:amount\" content=\"12,50\"><meta property=\"product:price:currency\" content=\"EUR\">";
            Equal(12.50m, PricePage.Parse(html, "A1", false).Price);
            Equal(null, PricePage.Parse(html, "A1", true));
        });
        Run("Product links on a search page are found by article number", () =>
        {
            string html = "<a href=\"/scharnier-71b3550.html\">Scharnier</a><a href=\"/search?q=71B3550&page=2\">volgende</a>" +
                "<a href=\"https://elders.nl/71b3550\">extern</a><a href=\"/p/123\">Blum 71B 3550 scharnier</a><a href=\"/p/999\">iets anders</a>";
            var links = PricePage.ProductLinks(html, new Uri("https://www.shop.nl/search?q=71B3550"), "71B3550", 5);
            Equal(2, links.Count);
            Equal("https://www.shop.nl/scharnier-71b3550.html", links[0]);
            Equal("https://www.shop.nl/p/123", links[1]);
        });
        Run("Own price list CSV with header, quotes and comma decimals", () =>
        {
            var now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            var list = PriceList.Parse("Artikelnummer;Leverancier;Prijs;Valuta\n71B3550;Blum;\"4,95\";EUR\n;Blum;1\nX;Hettich;n.v.t.\n", now);
            Equal(1, list.Count);
            Equal("Blum", list[0].Supplier);
            Equal(4.95m, list[0].Price);
            Equal(true, list[0].FromPriceList);
            var plain = PriceList.Parse("Hettich,9.071.234,\"1,234.50\"", now);
            Equal(1234.50m, plain.Single().Price);
        });
        Run("Prices are stale after the chosen days; missing prices are retried after a day", () =>
        {
            var now = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
            var found = new PriceEntry { Price = 1, CheckedAt = now.AddDays(-3) };
            Equal(false, found.IsStale(now, 7));
            Equal(true, found.IsStale(now, 2));
            Equal(true, new PriceEntry { CheckedAt = now.AddHours(-25) }.IsStale(now, 7));
        });
        Run("Prices fill rows and totals skip assemblies in Indented", () =>
        {
            var part = Row("Blum", "71B3550");
            var assembly = Row("Blum", "KAST");
            assembly.IsAssembly = true;
            assembly.Quantity = 1;
            var unknown = Row("Blum", "ONBEKEND");
            BomPricing.Apply(new[] { part, assembly, unknown }, (s, a) =>
                a == "ONBEKEND" ? null : new PriceEntry { Supplier = s, PartNumber = a, Price = a == "KAST" ? 100m : 2.5m, Source = "x" });
            Equal(7.5m, part.LineTotal.Value);
            int missing;
            Equal(7.5m, BomPricing.Total(new[] { part, assembly, unknown }, true, out missing));
            Equal(1, missing);
            Equal(107.5m, BomPricing.Total(new[] { part, assembly, unknown }, false, out missing));
            Equal("€ 1.234,50", PriceText.Format(1234.5m, "EUR"));
        });
        Run("Google export adds price columns only when prices are known", () =>
        {
            var row = Row("Blum", "71B3550");
            var plain = SheetsPayload.Build(Snapshot(row), new[] { row });
            Equal(false, plain.Contains("Stukprijs"));
            row.UnitPrice = 2.5m;
            row.PriceCurrency = "EUR";
            var payload = new JavaScriptSerializer().DeserializeObject(SheetsPayload.Build(Snapshot(row), new[] { row }))
                as Dictionary<string, object>;
            var sheet = (Dictionary<string, object>)((object[])payload["sheets"])[1];
            var data = (Dictionary<string, object>)((object[])sheet["data"])[0];
            var values = (object[])((Dictionary<string, object>)((object[])data["rowData"])[1])["values"];
            var total = (Dictionary<string, object>)((Dictionary<string, object>)values[8])["userEnteredValue"];
            Equal(7.5, Convert.ToDouble(total["numberValue"]));
        });
        Console.WriteLine(tests + " tests; " + failures + " failed.");
        return failures == 0 ? 0 : 1;
    }

    private static void Run(string name, Action action)
    {
        tests++;
        try { action(); Console.WriteLine("PASS " + name); }
        catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception("Expected " + expected + ", got " + actual);
    }

    private static void Throws(Action action)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Expected InvalidOperationException.");
    }

    private static Fake Part(string id, string supplier)
    {
        return new Fake { Data = new ComponentData
        {
            DocumentId = @"C:\cad\" + id + ".sldprt", FileName = id + ".sldprt",
            Configuration = "Default", Supplier = supplier, PartNumber = id
        }};
    }

    private static Fake Assembly(string supplier, params Fake[] children)
    {
        return new Fake
        {
            Data = new ComponentData { DocumentId = @"C:\cad\sub.sldasm", FileName = "sub.sldasm",
                Configuration = "Default", PartNumber = "sub", Supplier = supplier, IsAssembly = true },
            Items = children
        };
    }

    private static Fake NamedAssembly(string id, string supplier, params Fake[] children)
    {
        var result = Assembly(supplier, children);
        result.Data.DocumentId = @"C:\cad\" + id + ".sldasm";
        result.Data.FileName = id + ".sldasm";
        result.Data.PartNumber = id;
        return result;
    }

    private static BomRow Row(string supplier, string article)
    {
        return new BomRow { Supplier = supplier, PartNumber = article, Description = "Description",
            Configuration = "Default", Quantity = 3, Material = "Steel", FileName = "test.sldprt", DocumentId = "test" };
    }

    private static BomSnapshot Snapshot(params BomRow[] rows)
    {
        return new BomSnapshot { AssemblyName = "Test.sldasm", Configuration = "Default",
            CapturedAt = new DateTimeOffset(2026, 10, 29, 12, 0, 0, TimeSpan.FromHours(1)), Rows = rows.ToList() };
    }

    private sealed class Fake : IBomComponent
    {
        public ComponentData Data;
        public Fake[] Items = new Fake[0];
        public bool FailOnChildren;
        public bool FailOnDescribe;
        public ComponentData Describe()
        {
            if (FailOnDescribe) throw new InvalidOperationException("Unreadable component");
            return Data;
        }
        public IEnumerable<IBomComponent> Children()
        {
            if (FailOnChildren) throw new InvalidOperationException("Missing children");
            return Items;
        }
    }
}
