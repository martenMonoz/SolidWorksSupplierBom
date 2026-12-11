using System;
using System.Collections.Generic;
using System.Linq;

namespace SupplierBom.Core
{
    public enum BomType
    {
        TopLevelOnly = 0,
        PartsOnly = 1,
        Indented = 2
    }

    public sealed class BomOptions
    {
        public string SupplierProperties { get; set; } = "Leverancier;Supplier;Vendor";
        public string PartNumberProperties { get; set; } = "Artikelnummer;PartNo;PartNumber;Part Number";
        public string DescriptionProperties { get; set; } = "Omschrijving;Description";
        public string MaterialProperties { get; set; } = "Materiaal;Material";
        public BomType Type { get; set; } = BomType.PartsOnly;
        public bool IncludeEnvelopes { get; set; } = false;
        // Bekende leveranciers voor de naamopbouw "Leverancier-artikelnummer".
        public string[] KnownSuppliers { get; set; } = new string[0];
        public bool FillFromFileName { get; set; } = true;
        // Bij het openen of activeren van een part/assembly lege Custom Properties invullen.
        public bool FillPropertiesOnOpen { get; set; } = true;

        public static string[] Names(string text)
        {
            return (text ?? "").Split(';').Select(x => x.Trim())
                .Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public void Validate()
        {
            if (!Enum.IsDefined(typeof(BomType), Type))
                throw new InvalidOperationException("Kies een geldig BOM-type.");
            if (Names(SupplierProperties).Length == 0 || Names(PartNumberProperties).Length == 0)
                throw new InvalidOperationException("Vul ten minste één leveranciersveld en één artikelveld in.");
            KnownSuppliers = FileNameRule.Clean(KnownSuppliers);
        }

        public static string TypeLabel(BomType type)
        {
            switch (type)
            {
                case BomType.TopLevelOnly: return "Top-level only";
                case BomType.PartsOnly: return "Parts only";
                case BomType.Indented: return "Indented";
                default: throw new InvalidOperationException("Onbekend BOM-type.");
            }
        }
    }

    // Instances, rather than distinct documents, form the input to the collector.
    public interface IBomComponent
    {
        ComponentData Describe();
        IEnumerable<IBomComponent> Children();
    }

    public sealed class ComponentData
    {
        public string DocumentId { get; set; } = "";
        public string FileName { get; set; } = "";
        public string Configuration { get; set; } = "";
        public string Supplier { get; set; } = "";
        public string PartNumber { get; set; } = "";
        public string Description { get; set; } = "";
        public string Material { get; set; } = "";
        public bool Suppressed { get; set; }
        public bool Excluded { get; set; }
        public bool Envelope { get; set; }
        public bool IsAssembly { get; set; }
        public bool AutoFilled { get; set; }
        // Niet leeg = ingevulde leverancier/artikelnummer wijkt af van de bestandsnaam.
        public string Mismatch { get; set; } = "";
    }

    public sealed class BomRow
    {
        public string Supplier { get; set; }
        public string PartNumber { get; set; }
        public string Description { get; set; }
        public string Configuration { get; set; }
        public long Quantity { get; set; }
        public string Material { get; set; }
        public string FileName { get; set; }
        public string DocumentId { get; set; }
        public string ItemNumber { get; set; } = "";
        public string ParentItemNumber { get; set; } = "";
        public int Level { get; set; }
        public bool IsAssembly { get; set; }
        public bool AutoFilled { get; set; }
        public string Mismatch { get; set; } = "";
        public bool HasMismatch => !string.IsNullOrEmpty(Mismatch);
        // Niet leeg = dit component kon niet (volledig) worden uitgelezen.
        public string Problem { get; set; } = "";
        public bool HasProblem => !string.IsNullOrEmpty(Problem);
        // Stukprijs uit de prijzencache; leeg als er (nog) geen prijs bekend is.
        public decimal? UnitPrice { get; set; }
        public string PriceCurrency { get; set; } = "";
        public string PriceInfo { get; set; } = "";
        public decimal? LineTotal => UnitPrice.HasValue ? UnitPrice.Value * Quantity : (decimal?)null;

        public static string SupplierLabel(string supplier)
        {
            return string.IsNullOrWhiteSpace(supplier) ? "(Geen leverancier ingevuld)" : supplier;
        }
    }

    public sealed class BomSnapshot
    {
        public string AssemblyName { get; set; }
        public string AssemblyPath { get; set; }
        public string Configuration { get; set; }
        public BomType Type { get; set; } = BomType.PartsOnly;
        public DateTimeOffset CapturedAt { get; set; }
        public List<BomRow> Rows { get; set; } = new List<BomRow>();
        public int MissingSupplierCount => Rows.Count(r => !r.HasProblem && string.IsNullOrWhiteSpace(r.Supplier));
        public int AutoFilledCount => Rows.Count(r => r.AutoFilled);
        public int ProblemCount => Rows.Count(r => r.HasProblem);
        public int MismatchCount => Rows.Count(r => !r.HasProblem && r.HasMismatch);
    }

    public sealed class BomLimitException : InvalidOperationException
    {
        public BomLimitException(string message) : base(message) { }
    }

    public static class BomCollector
    {
        private sealed class RowNode
        {
            public BomRow Row;
            public readonly Dictionary<string, RowNode> Children = new Dictionary<string, RowNode>(StringComparer.Ordinal);
        }

        public static List<BomRow> Collect(IEnumerable<IBomComponent> components, BomOptions options)
        {
            options.Validate();
            var nodes = new Dictionary<string, RowNode>(StringComparer.Ordinal);
            var articles = new Dictionary<string, BomRow>(StringComparer.Ordinal);
            int visited = 0;
            foreach (var component in components)
                Visit(component, options, nodes, articles, 0, ref visited);
            var rows = new List<BomRow>();
            Flatten(nodes, rows, "", 0, options.Type == BomType.Indented);
            return rows;
        }

        private static void Visit(IBomComponent component, BomOptions options,
            Dictionary<string, RowNode> rows, Dictionary<string, BomRow> articles, int depth, ref int visited)
        {
            if (depth > 128 || ++visited > 250000)
                throw new BomLimitException("De samenstelling is te groot of te diep voor deze versie.");
            ComponentData item;
            try { item = component.Describe(); }
            catch (Exception error) when (!(error is BomLimitException))
            {
                // Eén onleesbaar component mag de hele stuklijst niet blokkeren:
                // het verschijnt als probleemregel en telt nergens anders mee.
                AddProblem(rows, error.Message);
                return;
            }
            if (item.Suppressed || item.Excluded || (item.Envelope && !options.IncludeEnvelopes))
                return;
            string supplier = (item.Supplier ?? "").Trim();
            if (item.IsAssembly && options.Type == BomType.PartsOnly)
            {
                VisitChildren(component, item, options, rows, articles, depth, ref visited);
                return;
            }
            if (string.IsNullOrWhiteSpace(item.DocumentId))
                throw new InvalidOperationException("Een component heeft geen unieke documentidentiteit. Sla de samenstelling op.");
            // Never merge different files merely because they share an article number.
            // Configuration names are preserved exactly; Windows paths are case insensitive.
            string key = item.DocumentId.ToUpperInvariant() + "\0" + item.Configuration;
            BomRow definition;
            if (articles.TryGetValue(key, out definition) &&
                (!string.Equals(definition.Supplier, supplier, StringComparison.OrdinalIgnoreCase)
                || definition.PartNumber != (item.PartNumber ?? "").Trim()
                || definition.Description != (item.Description ?? "") || definition.Material != (item.Material ?? "")
                || definition.IsAssembly != item.IsAssembly))
                throw new InvalidOperationException("Tegenstrijdige artikelgegevens voor " + item.FileName + ". Lees de stuklijst opnieuw.");
            RowNode node;
            if (!rows.TryGetValue(key, out node))
            {
                var row = new BomRow
                {
                    Supplier = supplier,
                    PartNumber = (item.PartNumber ?? "").Trim(),
                    Description = item.Description ?? "",
                    Configuration = item.Configuration ?? "",
                    Quantity = 0,
                    Material = item.Material ?? "",
                    FileName = item.FileName ?? "",
                    DocumentId = item.DocumentId,
                    IsAssembly = item.IsAssembly,
                    AutoFilled = item.AutoFilled,
                    Mismatch = item.Mismatch ?? ""
                };
                node = new RowNode { Row = row };
                rows.Add(key, node);
                if (definition == null) articles.Add(key, row);
            }
            node.Row.Quantity = checked(node.Row.Quantity + 1);
            if (item.IsAssembly && options.Type == BomType.Indented)
                VisitChildren(component, item, options, node.Children, articles, depth, ref visited);
        }

        private static void VisitChildren(IBomComponent component, ComponentData item, BomOptions options,
            Dictionary<string, RowNode> rows, Dictionary<string, BomRow> articles, int depth, ref int visited)
        {
            IEnumerable<IBomComponent> children;
            try { children = component.Children().ToList(); }
            catch (Exception error) when (!(error is BomLimitException))
            {
                AddProblem(rows, "Inhoud van " + item.FileName + " niet uitgelezen: " + error.Message);
                return;
            }
            foreach (var child in children)
                Visit(child, options, rows, articles, depth + 1, ref visited);
        }

        private static void AddProblem(Dictionary<string, RowNode> rows, string message)
        {
            // Dezelfde melding (meestal hetzelfde component) wordt opgeteld.
            string key = "\u0001" + message;
            RowNode node;
            if (!rows.TryGetValue(key, out node))
            {
                node = new RowNode
                {
                    Row = new BomRow
                    {
                        Supplier = "", PartNumber = "", Description = message, Configuration = "",
                        Material = "", FileName = "", DocumentId = "", Problem = message
                    }
                };
                rows.Add(key, node);
            }
            node.Row.Quantity = checked(node.Row.Quantity + 1);
        }

        private static void Flatten(Dictionary<string, RowNode> nodes, List<BomRow> rows,
            string parent, int level, bool indented)
        {
            int number = 0;
            foreach (var node in nodes.Values.OrderBy(n => n.Row.HasProblem ? 0 : 1)
                .ThenBy(n => n.Row.Supplier, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n.Row.PartNumber, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n.Row.Configuration, StringComparer.Ordinal)
                .ThenBy(n => n.Row.DocumentId, StringComparer.OrdinalIgnoreCase))
            {
                number++;
                node.Row.ItemNumber = indented ? (parent.Length == 0 ? "" : parent + ".") + number : "";
                node.Row.ParentItemNumber = parent;
                node.Row.Level = level;
                rows.Add(node.Row);
                Flatten(node.Children, rows, node.Row.ItemNumber, level + 1, indented);
            }
        }
    }

    public static class BomSelection
    {
        public static List<BomRow> Matching(BomSnapshot snapshot, string supplier)
        {
            return snapshot.Rows.Where(r => supplier == null ||
                string.Equals(r.Supplier, supplier, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        // Context is for display only. Exports and totals use Matching instead.
        public static List<BomRow> WithAncestors(BomSnapshot snapshot, string supplier)
        {
            var matches = Matching(snapshot, supplier);
            if (snapshot.Type != BomType.Indented || supplier == null) return matches;
            var positions = snapshot.Rows.ToDictionary(r => r.ItemNumber, StringComparer.Ordinal);
            var included = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in matches)
            {
                var current = row;
                while (included.Add(current.ItemNumber) && current.ParentItemNumber.Length > 0)
                    current = positions[current.ParentItemNumber];
            }
            return snapshot.Rows.Where(r => included.Contains(r.ItemNumber)).ToList();
        }
    }
}
