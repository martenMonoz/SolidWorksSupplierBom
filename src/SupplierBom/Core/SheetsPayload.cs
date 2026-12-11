using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SupplierBom.Core
{
    public static class SheetsPayload
    {
        public const int MaximumPayloadBytes = 1800000;

        public static string Build(BomSnapshot snapshot, IEnumerable<BomRow> selection)
        {
            var rows = selection.ToList();
            bool indented = snapshot.Type == BomType.Indented;
            bool priced = rows.Any(r => r.UnitPrice.HasValue);
            if (rows.Count == 0) throw new InvalidOperationException("De selectie bevat geen artikelen.");
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Overzicht" };
            var sheets = new List<object>();
            var overview = new List<object[]>
            {
                new object[] { "Stuklijst per leverancier", snapshot.AssemblyName },
                new object[] { "Configuratie", snapshot.Configuration },
                new object[] { "Uitgelezen op", snapshot.CapturedAt.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture) },
                new object[] { "BOM-type", BomOptions.TypeLabel(snapshot.Type) },
                new object[] { "Eenheid", indented ? "Aantal per regel = totaal in de hoofdsamenstelling; regels van verschillende niveaus niet optellen" : "Componentinstanties (stuks)" },
                new object[] { "Leverancier", indented ? "Regels" : "Unieke artikelen", indented ? "Totaal onderdelen (exclusief assemblies)" : "Totaal stuks" }
                    .Concat(priced ? new object[] { "Totaalprijs (bekende prijzen)" } : new object[0]).ToArray()
            };
            int sheetId = 1;
            foreach (var group in rows.GroupBy(r => r.Supplier ?? "", StringComparer.OrdinalIgnoreCase)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                string supplier = BomRow.SupplierLabel(group.Key);
                string tabName = UniqueTitle(supplier, usedNames);
                var header = new List<object> { "Leverancier", "Artikelnummer", "Omschrijving", "Configuratie", "Aantal", "Materiaal", "Bestand" };
                if (indented) header.AddRange(new object[] { "Positie", "Bovenliggende positie", "Niveau" });
                if (priced) header.AddRange(new object[] { "Stukprijs", "Totaal", "Valuta", "Prijsbron" });
                var values = new List<object[]> { header.ToArray() };
                foreach (var row in group)
                {
                    var cells = new List<object> { BomRow.SupplierLabel(row.Supplier), row.PartNumber,
                        row.Description, row.Configuration, row.Quantity, row.Material, row.FileName };
                    if (indented) cells.AddRange(new object[] { row.ItemNumber, row.ParentItemNumber, row.Level });
                    if (priced)
                        cells.AddRange(row.UnitPrice.HasValue
                            ? new object[] { row.UnitPrice.Value, row.LineTotal.Value, row.PriceCurrency, row.PriceInfo }
                            : new object[] { "", "", "", row.PriceInfo });
                    values.Add(cells.ToArray());
                }
                sheets.Add(Sheet(sheetId++, tabName, values, 1, 0));
                int missing;
                decimal total = BomPricing.Total(group, indented, out missing);
                overview.Add(priced
                    ? new object[] { supplier, group.Count(), group.Where(r => !indented || !r.IsAssembly).Sum(r => r.Quantity), total }
                    : new object[] { supplier, group.Count(), group.Where(r => !indented || !r.IsAssembly).Sum(r => r.Quantity) });
            }
            sheets.Insert(0, Sheet(0, "Overzicht", overview, 6, 5));
            string title = "Stuklijst - " + snapshot.AssemblyName + " - " +
                snapshot.CapturedAt.ToString("yyyy-MM-dd HH.mm", CultureInfo.InvariantCulture);
            var payload = new
            {
                properties = new { title = Truncate(title, 200), locale = "nl_NL" },
                sheets = sheets
            };
            var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 100 };
            string json = serializer.Serialize(payload);
            if (Encoding.UTF8.GetByteCount(json) > MaximumPayloadBytes)
                throw new InvalidOperationException(
                    "Deze export is groter dan 1,8 MB. Exporteer één leverancier tegelijk. Er is nog geen Google-bestand gemaakt.");
            return json;
        }

        public static string UniqueTitle(string name, ISet<string> used)
        {
            string clean = Regex.Replace(name ?? "", @"[\[\]:*?/\\\x00-\x1F\x7F]", "_").Trim().Trim('\'');
            if (clean.Length == 0) clean = "Leverancier";
            string title = Truncate(clean, 100).Trim('\'');
            int suffix = 2;
            while (!used.Add(title))
            {
                string ending = " (" + suffix++ + ")";
                title = Truncate(clean, 100 - ending.Length) + ending;
            }
            return title;
        }

        private static string Truncate(string value, int length)
        {
            if (value.Length <= length) return value;
            if (char.IsHighSurrogate(value[length - 1])) length--;
            return value.Substring(0, length);
        }

        private static object Sheet(int id, string title, List<object[]> rows, int freezeRows, int headerIndex)
        {
            int columns = rows.Max(r => r.Length);
            var data = rows.Select((row, rowIndex) => new
            {
                values = row.Select(value => Cell(value, rowIndex == headerIndex)).ToArray()
            }).ToArray();
            return new
            {
                properties = new
                {
                    sheetId = id, title = title,
                    gridProperties = new
                    {
                        rowCount = Math.Max(rows.Count, 20), columnCount = columns,
                        frozenRowCount = freezeRows
                    }
                },
                basicFilter = new
                {
                    range = new
                    {
                        sheetId = id, startRowIndex = headerIndex, endRowIndex = rows.Count,
                        startColumnIndex = 0, endColumnIndex = columns
                    }
                },
                data = new[]
                {
                    new
                    {
                        startRow = 0, startColumn = 0, rowData = data,
                        columnMetadata = Enumerable.Range(0, columns)
                            .Select(i => new { pixelSize = i == 2 ? 320 : 190 }).ToArray()
                    }
                }
            };
        }

        private static object Cell(object value, bool header)
        {
            // Explicit stringValue preserves leading zeroes and prevents formula execution.
            object entered = value is int || value is long || value is decimal
                ? (object)new { numberValue = Convert.ToDouble(value, CultureInfo.InvariantCulture) }
                : new { stringValue = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" };
            var format = new Dictionary<string, object>
            {
                ["verticalAlignment"] = "TOP",
                ["wrapStrategy"] = "WRAP"
            };
            if (header)
            {
                format["backgroundColor"] = new { red = 0.08, green = 0.18, blue = 0.28 };
                format["textFormat"] = new { bold = true, foregroundColor = new { red = 1, green = 1, blue = 1 } };
            }
            return new { userEnteredValue = entered, userEnteredFormat = format };
        }
    }
}
