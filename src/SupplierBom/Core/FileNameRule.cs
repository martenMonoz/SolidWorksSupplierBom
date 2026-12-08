using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SupplierBom.Core
{
    // Herkent bestandsnamen volgens de opbouw "Leverancier-artikelnummer",
    // waarbij de leverancier in de lijst van bekende leveranciers moet staan.
    public static class FileNameRule
    {
        public sealed class Match
        {
            public string Supplier { get; set; }
            public string PartNumber { get; set; }
        }

        // Voorbeelden met leverancier "Blum":
        //   "Blum-71B3550.sldprt"   -> Blum / 71B3550
        //   "blum - 71B-3550"       -> Blum / 71B-3550  (rest mag streepjes bevatten)
        //   "Blumotion-123"         -> geen match (geen streepje direct na de naam)
        //   "Blum-"                 -> geen match (leeg artikelnummer)
        public static Match TryParse(string fileName, IEnumerable<string> suppliers)
        {
            if (string.IsNullOrWhiteSpace(fileName) || suppliers == null) return null;
            string stem = StripExtension(fileName.Trim());
            // Langste naam eerst, zodat "Hettich-NL" voor "Hettich" gaat.
            foreach (string supplier in Clean(suppliers).OrderByDescending(s => s.Length))
            {
                if (stem.Length <= supplier.Length ||
                    !stem.StartsWith(supplier, StringComparison.OrdinalIgnoreCase)) continue;
                string rest = stem.Substring(supplier.Length).TrimStart();
                if (rest.Length < 2 || rest[0] != '-') continue;
                string article = rest.Substring(1).Trim();
                if (article.Length == 0) continue;
                // De schrijfwijze uit de lijst wordt gebruikt, zodat "BLUM" en "Blum" één leverancier blijven.
                return new Match { Supplier = supplier, PartNumber = article };
            }
            return null;
        }

        // Vult alleen lege velden aan. Een ingevulde Custom Property gaat altijd voor.
        // Het artikelnummer uit de naam wordt alleen gebruikt als de leverancier overeenkomt,
        // zodat een artikelnummer nooit aan een andere leverancier wordt gekoppeld.
        public static bool Apply(ComponentData data, BomOptions options)
        {
            if (data == null || options == null || !options.FillFromFileName) return false;
            bool supplierEmpty = string.IsNullOrWhiteSpace(data.Supplier);
            bool articleEmpty = string.IsNullOrWhiteSpace(data.PartNumber);
            if (!supplierEmpty && !articleEmpty) return false;
            var match = TryParse(data.FileName, options.KnownSuppliers);
            if (match == null) return false;
            bool changed = false;
            if (supplierEmpty)
            {
                data.Supplier = match.Supplier;
                changed = true;
            }
            if (articleEmpty && string.Equals(data.Supplier.Trim(), match.Supplier, StringComparison.OrdinalIgnoreCase))
            {
                data.PartNumber = match.PartNumber;
                changed = true;
            }
            if (changed) data.AutoFilled = true;
            return changed;
        }

        public static string[] Clean(IEnumerable<string> suppliers)
        {
            return (suppliers ?? Enumerable.Empty<string>())
                .Select(s => (s ?? "").Trim().TrimEnd('-').Trim())
                .Where(s => s.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        private static string StripExtension(string name)
        {
            string extension = Path.GetExtension(name);
            if (string.Equals(extension, ".sldprt", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".sldasm", StringComparison.OrdinalIgnoreCase))
                return name.Substring(0, name.Length - extension.Length);
            return name;
        }
    }
}
