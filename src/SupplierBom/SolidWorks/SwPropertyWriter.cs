using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SupplierBom.Core;

namespace SupplierBom.SolidWorks
{
    // Schrijft Leverancier en Artikelnummer als algemene Custom Property in onderdelen
    // en assemblies waarvan de naam de opbouw "Leverancier-artikelnummer" heeft.
    // Alleen lege velden worden gevuld; bestaande waarden worden nooit overschreven.
    // De bestanden worden niet opgeslagen: dat doet de gebruiker zelf (Alles opslaan).
    public sealed class SwPropertyWriter
    {
        public sealed class Pending
        {
            public ModelDoc2 Document;
            public string FileName;
            public string Supplier;     // null = niet schrijven
            public string PartNumber;   // null = niet schrijven
            public bool ReadOnly;
        }

        public sealed class Outcome
        {
            public int Written;
            public List<string> Skipped = new List<string>();
            public List<string> Errors = new List<string>();
        }

        private readonly SldWorks application;
        public SwPropertyWriter(SldWorks application) { this.application = application; }

        public List<Pending> Plan(BomOptions options)
        {
            options.Validate();
            if (options.KnownSuppliers.Length == 0)
                throw new InvalidOperationException("Voeg eerst leveranciers toe bij Instellingen > Leveranciers.");
            var document = application.ActiveDoc as ModelDoc2;
            if (document == null)
                throw new InvalidOperationException("Open eerst een onderdeel of samenstelling.");
            if (document.IsOpenedViewOnly())
                throw new InvalidOperationException("Open het bestand volledig, buiten Large Design Review / alleen-weergeven.");
            if (document.GetType() == (int)swDocumentTypes_e.swDocPART)
            {
                // In een part: alleen dit bestand zelf.
                var single = PlanDocument(document, options);
                return single == null ? new List<Pending>() : new List<Pending> { single };
            }
            if (document.GetType() != (int)swDocumentTypes_e.swDocASSEMBLY)
                throw new InvalidOperationException("Open een onderdeel of samenstelling; tekeningen worden niet ondersteund.");
            var assembly = (AssemblyDoc)document;
            assembly.ResolveAllLightWeightComponents(false);

            var documents = new Dictionary<string, ModelDoc2>(StringComparer.OrdinalIgnoreCase);
            AddDocument(documents, document);
            foreach (object item in assembly.GetComponents(false) as object[] ?? new object[0])
            {
                var component = item as Component2;
                if (component == null || component.IsSuppressed()) continue;
                AddDocument(documents, component.GetModelDoc2() as ModelDoc2);
            }

            var plan = new List<Pending>();
            foreach (var pair in documents.OrderBy(p => Path.GetFileName(p.Key), StringComparer.OrdinalIgnoreCase))
            {
                var pending = PlanDocument(pair.Value, options);
                if (pending != null) plan.Add(pending);
            }
            return plan;
        }

        // Bepaalt voor één bestand wat er ingevuld moet worden; null = niets te doen.
        public static Pending PlanDocument(ModelDoc2 model, BomOptions options)
        {
            string path = model.GetPathName();
            if (string.IsNullOrWhiteSpace(path)) return null;      // nog niet opgeslagen: geen bestandsnaam
            var general = model.Extension.CustomPropertyManager[""];
            // Alleen de algemene documentvelden tellen hier: daar wordt ook geschreven.
            var data = new ComponentData
            {
                FileName = Path.GetFileName(path),
                Supplier = SwBomReader.ReadProperty(null, general, options.SupplierProperties),
                PartNumber = SwBomReader.ReadProperty(null, general, options.PartNumberProperties)
            };
            string supplierBefore = data.Supplier, articleBefore = data.PartNumber;
            if (!FileNameRule.Apply(data, new BomOptions
            {
                SupplierProperties = options.SupplierProperties,
                PartNumberProperties = options.PartNumberProperties,
                KnownSuppliers = options.KnownSuppliers,
                FillFromFileName = true
            })) return null;
            return new Pending
            {
                Document = model,
                FileName = data.FileName,
                Supplier = data.Supplier != supplierBefore ? data.Supplier : null,
                PartNumber = data.PartNumber != articleBefore ? data.PartNumber : null,
                ReadOnly = model.IsOpenedReadOnly()
            };
        }

        public Outcome Apply(IEnumerable<Pending> plan, BomOptions options)
        {
            string supplierField = BomOptions.Names(options.SupplierProperties)[0];
            string articleField = BomOptions.Names(options.PartNumberProperties)[0];
            var outcome = new Outcome();
            foreach (var item in plan)
            {
                if (item.ReadOnly)
                {
                    outcome.Skipped.Add(item.FileName + " (alleen-lezen of niet uitgecheckt)");
                    continue;
                }
                try
                {
                    var general = item.Document.Extension.CustomPropertyManager[""];
                    if (item.Supplier != null) Write(general, supplierField, item.Supplier);
                    if (item.PartNumber != null) Write(general, articleField, item.PartNumber);
                    outcome.Written++;
                }
                catch (Exception error)
                {
                    outcome.Errors.Add(item.FileName + ": " + error.Message);
                }
            }
            return outcome;
        }

        private static void AddDocument(Dictionary<string, ModelDoc2> documents, ModelDoc2 model)
        {
            if (model == null) return;
            string path = model.GetPathName();
            if (string.IsNullOrWhiteSpace(path) || documents.ContainsKey(path)) return;
            documents.Add(path, model);
        }

        private static void Write(CustomPropertyManager manager, string name, string value)
        {
            int result = manager.Add3(name, (int)swCustomInfoType_e.swCustomInfoText, value,
                (int)swCustomPropertyAddOption_e.swCustomPropertyReplaceValue);
            if (result != (int)swCustomInfoAddResult_e.swCustomInfoAddResult_AddedOrChanged)
                throw new InvalidOperationException("Het veld '" + name + "' kon niet worden geschreven (code " + result + ").");
        }
    }
}
