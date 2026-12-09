using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SupplierBom.Core;

namespace SupplierBom.SolidWorks
{
    // Schrijft Leverancier en Artikelnummer als Custom Property in onderdelen en assemblies
    // waarvan de naam de opbouw "Leverancier-artikelnummer" heeft.
    // Bestaan er al (lege) velden met een van de ingestelde namen, bijvoorbeeld Vendor en PartNo
    // per configuratie uit een Custom Properties-sjabloon, dan worden precies die gevuld.
    // Alleen als zo'n veld nergens bestaat, wordt een algemeen veld met de eerste naam aangemaakt.
    // Bestaande waarden worden nooit overschreven; de bestanden worden niet opgeslagen.
    public sealed class SwPropertyWriter
    {
        public sealed class Slot
        {
            public string Configuration;   // "" = algemeen (tabblad Custom)
            public string Name;
            public string Value;
            public string OldValue;         // null = veld was leeg; anders wordt een afwijkende waarde gecorrigeerd
            public bool IsCorrection => OldValue != null;
            public override string ToString()
            {
                return Name + (Configuration.Length == 0 ? "" : " (" + Configuration + ")") + ": " +
                    (IsCorrection ? "'" + OldValue + "' → " : "") + Value;
            }
        }

        public sealed class Pending
        {
            public ModelDoc2 Document;
            public string FileName;
            public string Supplier;     // null = niet geschreven
            public string PartNumber;   // null = niet geschreven
            public List<Slot> Slots = new List<Slot>();
            public bool ReadOnly;
        }

        public sealed class Outcome
        {
            public int Written;
            public List<Pending> WrittenItems = new List<Pending>();
            public List<string> Skipped = new List<string>();
            public List<string> Errors = new List<string>();
        }

        private readonly SldWorks application;
        public SwPropertyWriter(SldWorks application) { this.application = application; }

        public List<Pending> Plan(BomOptions options, bool correct = false)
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
                var single = PlanDocument(document, options, correct);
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
                var pending = PlanDocument(pair.Value, options, correct);
                if (pending != null) plan.Add(pending);
            }
            return plan;
        }

        // Bepaalt voor één bestand wat er ingevuld moet worden; null = niets te doen.
        // correct = ook ingevulde waarden die afwijken van de bestandsnaam opnemen (als correctie).
        public static Pending PlanDocument(ModelDoc2 model, BomOptions options, bool correct = false)
        {
            string path = model.GetPathName();
            if (string.IsNullOrWhiteSpace(path)) return null;      // nog niet opgeslagen: geen bestandsnaam
            string fileName = Path.GetFileName(path);
            var match = FileNameRule.TryParse(fileName, options.KnownSuppliers);
            if (match == null) return null;

            var managers = new List<KeyValuePair<string, CustomPropertyManager>>
            {
                new KeyValuePair<string, CustomPropertyManager>("", model.Extension.CustomPropertyManager[""])
            };
            foreach (string configuration in model.GetConfigurationNames() as string[] ?? new string[0])
                if (!string.IsNullOrWhiteSpace(configuration))
                    managers.Add(new KeyValuePair<string, CustomPropertyManager>(
                        configuration, model.Extension.CustomPropertyManager[configuration]));

            var supplierNames = BomOptions.Names(options.SupplierProperties);
            var articleNames = BomOptions.Names(options.PartNumberProperties);
            string currentSupplier = FirstValue(managers, supplierNames);

            var pending = new Pending { Document = model, FileName = fileName, ReadOnly = model.IsOpenedReadOnly() };
            // Leverancier: lege velden aanvullen als er nog geen leverancier is of als die gelijk is aan de naam.
            bool supplierAgrees = correct || currentSupplier.Length == 0 ||
                string.Equals(currentSupplier, match.Supplier, StringComparison.OrdinalIgnoreCase);
            if (supplierAgrees && AddSlots(pending.Slots, managers, supplierNames, match.Supplier, correct))
                pending.Supplier = match.Supplier;
            // Artikelnummer alleen bij dezelfde leverancier, zodat het nooit aan een andere leverancier hangt.
            if (supplierAgrees && AddSlots(pending.Slots, managers, articleNames, match.PartNumber, correct))
                pending.PartNumber = match.PartNumber;
            return pending.Slots.Count == 0 ? null : pending;
        }

        // Vult bestaande lege velden met een van de namen; bestaat er geen enkel veld met die namen
        // en ook nergens een waarde, dan wordt een algemeen veld met de eerste naam aangemaakt.
        private static bool AddSlots(List<Slot> slots, List<KeyValuePair<string, CustomPropertyManager>> managers,
            string[] names, string value, bool correct)
        {
            bool exists = false, filled = false;
            int before = slots.Count;
            foreach (var pair in managers)
            {
                foreach (string name in ExistingNames(pair.Value, names))
                {
                    exists = true;
                    string current = ReadValue(pair.Value, name);
                    if (current.Length == 0)
                        slots.Add(new Slot { Configuration = pair.Key, Name = name, Value = value });
                    else
                    {
                        filled = true;
                        if (correct && !string.Equals(current, value, StringComparison.OrdinalIgnoreCase))
                            slots.Add(new Slot { Configuration = pair.Key, Name = name, Value = value, OldValue = current });
                    }
                }
            }
            if (!exists && !filled)
                slots.Add(new Slot { Configuration = "", Name = names[0], Value = value });
            return slots.Count > before;
        }

        private static string FirstValue(List<KeyValuePair<string, CustomPropertyManager>> managers, string[] names)
        {
            foreach (var pair in managers)
                foreach (string name in ExistingNames(pair.Value, names))
                {
                    string value = ReadValue(pair.Value, name);
                    if (value.Length > 0) return value;
                }
            return "";
        }

        // Namen zoals ze in het bestand staan (hoofdletters kunnen afwijken van de instellingen).
        private static IEnumerable<string> ExistingNames(CustomPropertyManager manager, string[] wanted)
        {
            if (manager == null) yield break;
            var present = manager.GetNames() as object[] ?? new object[0];
            foreach (object item in present)
            {
                string name = item as string;
                if (name != null && wanted.Contains(name, StringComparer.OrdinalIgnoreCase)) yield return name;
            }
        }

        private static string ReadValue(CustomPropertyManager manager, string name)
        {
            string raw, resolved;
            bool wasResolved, linked;
            manager.Get6(name, false, out raw, out resolved, out wasResolved, out linked);
            string value = string.IsNullOrWhiteSpace(resolved) ? raw : resolved;
            return (value ?? "").Trim();
        }

        public Outcome Apply(IEnumerable<Pending> plan, BomOptions options)
        {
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
                    foreach (var slot in item.Slots)
                        Write(item.Document.Extension.CustomPropertyManager[slot.Configuration], slot.Name, slot.Value);
                    item.Document.SetSaveFlag();
                    outcome.Written++;
                    outcome.WrittenItems.Add(item);
                }
                catch (Exception error)
                {
                    outcome.Errors.Add(item.FileName + ": " + error.Message);
                }
            }
            if (outcome.Written > 0) RebuildActive();
            return outcome;
        }

        // Net na het openen leest het Custom Properties-paneel van SOLIDWORKS de waarden pas
        // opnieuw na een herbouw (Ctrl+B). Dat doet de plugin nu zelf, alleen voor het actieve document.
        private void RebuildActive()
        {
            try
            {
                var active = application?.ActiveDoc as ModelDoc2;
                if (active == null) return;
                active.EditRebuild3();
                active.GraphicsRedraw2();
            }
            catch { }
        }

        // Slaat de bijgewerkte bestanden op; geeft per mislukt bestand een regel terug.
        public static List<string> Save(IEnumerable<Pending> items)
        {
            var errors = new List<string>();
            foreach (var item in items)
            {
                try
                {
                    int error = 0, warning = 0;
                    bool saved = item.Document.Save3((int)swSaveAsOptions_e.swSaveAsOptions_Silent, ref error, ref warning);
                    if (!saved) errors.Add(item.FileName + " (foutcode " + error + ")");
                }
                catch (Exception failure)
                {
                    errors.Add(item.FileName + ": " + failure.Message);
                }
            }
            return errors;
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
