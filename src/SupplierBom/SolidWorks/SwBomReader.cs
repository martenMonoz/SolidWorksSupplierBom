using System;
using System.Collections.Generic;
using System.IO;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SupplierBom.Core;

namespace SupplierBom.SolidWorks
{
    public sealed class SwBomReader
    {
        private readonly SldWorks application;
        public SwBomReader(SldWorks application) { this.application = application; }

        public BomSnapshot Read(BomOptions options)
        {
            options.Validate();
            var document = application.ActiveDoc as ModelDoc2;
            if (document == null || document.GetType() != (int)swDocumentTypes_e.swDocASSEMBLY)
                throw new InvalidOperationException("Open en activeer eerst een SOLIDWORKS-samenstelling.");
            if (document.IsOpenedViewOnly())
                throw new InvalidOperationException("Open de samenstelling volledig, buiten Large Design Review / alleen-weergeven.");
            string assemblyPath = document.GetPathName();
            if (string.IsNullOrWhiteSpace(assemblyPath))
                throw new InvalidOperationException("Sla de samenstelling eerst op.");

            // All SolidWorks COM calls stay on its UI / STA thread.
            ((AssemblyDoc)document).ResolveAllLightWeightComponents(false);
            var configuration = document.ConfigurationManager.ActiveConfiguration;
            if (configuration == null || configuration.IsSpeedPak())
                throw new InvalidOperationException("Gebruik een volledig geladen configuratie zonder SpeedPak.");
            var root = configuration.GetRootComponent3(true);
            if (root == null)
                throw new InvalidOperationException("De samenstelling is niet volledig beschikbaar. Open deze volledig opgelost.");
            if (root.GetHiddenUnloadedChildrenCount() > 0)
                throw new InvalidOperationException("De samenstelling bevat verborgen, niet geladen onderdelen. Open alle componenten volledig.");

            // Capture the structure BEFORE resolving properties: Get6(false) can temporarily
            // activate other document configurations. Never traverse a changing COM child array.
            int count = 0;
            var nodes = new List<IBomComponent>();
            foreach (Component2 component in ChildArray(root))
                nodes.Add(Capture(component, configuration.Name, true, options, 0, ref count));
            var propertyCache = new Dictionary<string, ComponentData>(StringComparer.Ordinal);
            foreach (SwNode node in nodes) node.SetPropertyContext(options, propertyCache);
            var rows = BomCollector.Collect(nodes, options);
            return new BomSnapshot
            {
                AssemblyName = document.GetTitle(),
                AssemblyPath = assemblyPath,
                Configuration = configuration.Name,
                CapturedAt = DateTimeOffset.Now,
                Type = options.Type,
                Rows = rows
            };
        }

        private static object[] ChildArray(Component2 component)
        {
            return component.GetChildren() as object[] ?? new object[0];
        }

        private static SwNode Capture(Component2 component, string parentConfiguration, bool parentConfigurationActive,
            BomOptions options, int depth, ref int count)
        {
            if (depth > 128 || ++count > 250000)
                throw new InvalidOperationException("De samenstelling is te groot of te diep voor deze versie.");
            var node = new SwNode();
            string name = component.Name2 ?? "(onbekend component)";
            try
            {
                node.Data.Suppressed = component.IsSuppressed();
                if (node.Data.Suppressed) return node;
                node.Data.Envelope = component.IsEnvelope();
                if (node.Data.Envelope && !options.IncludeEnvelopes) return node;
                node.Data.Excluded = IsExcludedFromBom(component, parentConfiguration, parentConfigurationActive);
                if (node.Data.Excluded) return node;

                node.Document = component.GetModelDoc2() as ModelDoc2;
                if (node.Document == null)
                    throw new InvalidOperationException("Het model is niet geladen. Open de samenstelling volledig opgelost.");
                node.Data.DocumentId = node.Document.GetPathName();
                if (string.IsNullOrWhiteSpace(node.Data.DocumentId))
                    throw new InvalidOperationException("Sla dit onderdeel op, of sla het virtuele onderdeel op in de samenstelling.");
                node.Data.FileName = Path.GetFileName(node.Data.DocumentId);
                node.Data.Configuration = component.ReferencedConfiguration;
                node.Data.IsAssembly = node.Document.GetType() == (int)swDocumentTypes_e.swDocASSEMBLY;
                if (node.Data.IsAssembly && options.Type != BomType.TopLevelOnly)
                {
                    var referenced = node.Document.GetConfigurationByName(node.Data.Configuration) as Configuration;
                    if (referenced == null)
                        throw new InvalidOperationException("De gerefereerde configuratie bestaat niet.");
                    if (referenced.IsSpeedPak())
                        node.ChildrenError = "SpeedPak kan niet worden uitgevouwen: " + name;
                    else if (component.GetHiddenUnloadedChildrenCount() > 0)
                        node.ChildrenError = "Niet alle verborgen onderdelen zijn geladen: " + name;
                    else
                    {
                        var active = node.Document.ConfigurationManager.ActiveConfiguration;
                        bool childParentActive = active != null &&
                            string.Equals(active.Name, node.Data.Configuration, StringComparison.Ordinal);
                        foreach (Component2 child in ChildArray(component))
                            node.Nodes.Add(Capture(child, node.Data.Configuration, childParentActive, options, depth + 1, ref count));
                    }
                }
            }
            catch (Exception error)
            {
                // Keep the failure in the tree: a traversed failed node must never
                // disappear silently from a supplier selection or export.
                node.Error = "Component " + name + ": " + error.Message;
            }
            return node;
        }

        // "Exclude from Bill of Materials" geldt per configuratie van de bovenliggende assembly.
        // De opgevraagde configuratie is leidend; de andere twee API-routes zijn alleen betrouwbaar
        // als die configuratie actief is. Zegt één betrouwbare route "uitgesloten", dan is het uitgesloten.
        private static bool IsExcludedFromBom(Component2 component, string parentConfiguration, bool parentConfigurationActive)
        {
            bool determined = false;
            try
            {
                var specified = component.GetExcludeFromBOM2(
                    (int)swInConfigurationOpts_e.swSpecifyConfiguration, new[] { parentConfiguration }) as Array;
                if (specified != null && specified.Length == 1)
                {
                    determined = true;
                    if (Convert.ToBoolean(specified.GetValue(0))) return true;
                }
            }
            catch (Exception) { }
            if (parentConfigurationActive)
            {
                try
                {
                    var current = component.GetExcludeFromBOM2((int)swInConfigurationOpts_e.swThisConfiguration, null);
                    var values = current as Array;
                    if (values != null && values.Length > 0)
                    {
                        determined = true;
                        if (Convert.ToBoolean(values.GetValue(0))) return true;
                    }
                    else if (current is bool)
                    {
                        determined = true;
                        if ((bool)current) return true;
                    }
                }
                catch (Exception) { }
                try
                {
#pragma warning disable 618
                    if (component.ExcludeFromBOM) return true;
#pragma warning restore 618
                    determined = true;
                }
                catch (Exception) { }
            }
            if (!determined)
                throw new InvalidOperationException("Kon niet bepalen of dit onderdeel is uitgesloten van de stuklijst (Exclude from BOM).");
            return false;
        }

        private sealed class SwNode : IBomComponent
        {
            public ComponentData Data = new ComponentData();
            public ModelDoc2 Document;
            public string Error;
            public string ChildrenError;
            public List<SwNode> Nodes = new List<SwNode>();
            private BomOptions options;
            private Dictionary<string, ComponentData> cache;

            public void SetPropertyContext(BomOptions value, Dictionary<string, ComponentData> sharedCache)
            {
                options = value;
                cache = sharedCache;
                foreach (var child in Nodes) child.SetPropertyContext(value, sharedCache);
            }

            public ComponentData Describe()
            {
                if (Data.Suppressed || Data.Excluded || (Data.Envelope && !options.IncludeEnvelopes))
                    return Data;
                if (Error != null) throw new InvalidOperationException(Error);
                // Parts-only traverses assemblies without needing their custom properties.
                if (Data.IsAssembly && options.Type == BomType.PartsOnly) return Data;
                string key = Data.DocumentId.ToUpperInvariant() + "\0" + Data.Configuration;
                ComponentData properties;
                if (!cache.TryGetValue(key, out properties))
                {
                    properties = ReadProperties(Document, Data.Configuration, options);
                    cache.Add(key, properties);
                }
                Data.Supplier = properties.Supplier;
                Data.PartNumber = properties.PartNumber;
                Data.AutoFilled = false;
                // Lege velden aanvullen uit een naam als "Leverancier-artikelnummer".
                FileNameRule.Apply(Data, options);
                Data.Mismatch = FileNameRule.Mismatch(Data, options.KnownSuppliers);
                if (string.IsNullOrWhiteSpace(Data.PartNumber))
                    Data.PartNumber = Path.GetFileNameWithoutExtension(Data.FileName);
                Data.Description = properties.Description;
                Data.Material = properties.Material;
                return Data;
            }

            public IEnumerable<IBomComponent> Children()
            {
                if (ChildrenError != null) throw new InvalidOperationException(ChildrenError);
                return Nodes;
            }
        }

        private static ComponentData ReadProperties(ModelDoc2 document, string config, BomOptions options)
        {
            string originalConfiguration = document.ConfigurationManager.ActiveConfiguration.Name;
            try
            {
                var configured = document.Extension.CustomPropertyManager[config];
                var general = document.Extension.CustomPropertyManager[""];
                return new ComponentData
                {
                    Supplier = ReadProperty(configured, general, options.SupplierProperties),
                    PartNumber = ReadProperty(configured, general, options.PartNumberProperties),
                    Description = ReadProperty(configured, general, options.DescriptionProperties),
                    Material = ReadProperty(configured, general, options.MaterialProperties)
                };
            }
            finally
            {
                string current = document.ConfigurationManager.ActiveConfiguration.Name;
                if (current != originalConfiguration && !document.ShowConfiguration2(originalConfiguration))
                    throw new InvalidOperationException("De oorspronkelijke configuratie van " + document.GetTitle() + " kon niet worden hersteld.");
            }
        }

        internal static string ReadProperty(CustomPropertyManager configured, CustomPropertyManager general, string aliases)
        {
            foreach (var manager in new[] { configured, general })
            {
                if (manager == null) continue;
                foreach (string name in BomOptions.Names(aliases))
                {
                    string raw, resolved;
                    bool wasResolved, linked;
                    int result = manager.Get6(name, false, out raw, out resolved, out wasResolved, out linked);
                    if (result == (int)swCustomInfoGetResult_e.swCustomInfoGetResult_NotPresent) continue;
                    if (result != (int)swCustomInfoGetResult_e.swCustomInfoGetResult_ResolvedValue)
                        throw new InvalidOperationException("Het veld '" + name + "' kon niet actueel worden uitgelezen. Herbouw en sla het model op.");
                    string value = string.IsNullOrWhiteSpace(resolved) ? raw : resolved;
                    if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
                }
            }
            return "";
        }
    }
}
