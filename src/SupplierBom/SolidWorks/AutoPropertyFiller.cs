using System;
using System.Collections.Generic;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SupplierBom.Infrastructure;

namespace SupplierBom.SolidWorks
{
    // Vult bij het openen of activeren van een part of assembly automatisch de lege
    // Custom Properties Leverancier en Artikelnummer in, als de bestandsnaam de opbouw
    // "Leverancier-artikelnummer" heeft. Bestaande waarden worden nooit overschreven
    // en het bestand wordt niet opgeslagen.
    internal sealed class AutoPropertyFiller : IDisposable
    {
        private readonly SldWorks application;
        private readonly Timer delay = new Timer { Interval = 300 };
        // Per sessie één poging per bestand, zodat een bewust leeggemaakt veld niet steeds terugkomt.
        private readonly HashSet<string> handled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool attached;

        public AutoPropertyFiller(SldWorks application)
        {
            this.application = application;
            delay.Tick += delegate
            {
                delay.Stop();
                FillActiveDocument();
            };
        }

        public void Attach()
        {
            if (attached) return;
            application.ActiveModelDocChangeNotify += OnActiveDocumentChanged;
            attached = true;
            // Een part dat al open is bij het laden van de add-in ook meenemen.
            delay.Start();
        }

        public void Dispose()
        {
            if (attached)
            {
                try { application.ActiveModelDocChangeNotify -= OnActiveDocumentChanged; }
                catch { }
                attached = false;
            }
            delay.Stop();
            delay.Dispose();
        }

        private int OnActiveDocumentChanged()
        {
            // Even wachten tot SOLIDWORKS klaar is met openen; daarna op de UI-thread verwerken.
            delay.Stop();
            delay.Start();
            return 0;
        }

        private void FillActiveDocument()
        {
            try
            {
                var document = application.ActiveDoc as ModelDoc2;
                if (document == null) return;
                int type = document.GetType();
                if (type != (int)swDocumentTypes_e.swDocPART && type != (int)swDocumentTypes_e.swDocASSEMBLY) return;
                string path = document.GetPathName();
                if (string.IsNullOrWhiteSpace(path) || !handled.Add(path)) return;
                if (document.IsOpenedViewOnly() || document.IsOpenedReadOnly()) return;

                var settings = SettingsStore.Load();
                if (!settings.Bom.FillPropertiesOnOpen || settings.Bom.KnownSuppliers.Length == 0) return;
                var pending = SwPropertyWriter.PlanDocument(document, settings.Bom);
                if (pending == null) return;
                var outcome = new SwPropertyWriter(application).Apply(new[] { pending }, settings.Bom);
                string message = outcome.Written > 0
                    ? "Stuklijst per leverancier: " + Describe(pending) + " ingevuld vanuit de bestandsnaam. Sla het bestand op om dit te bewaren."
                    : "Stuklijst per leverancier: invullen vanuit de bestandsnaam is mislukt. " + string.Join(" ", outcome.Errors);
                StatusBar(message);
            }
            catch (Exception error)
            {
                // Nooit het openen van een bestand hinderen; alleen melden in de statusbalk.
                StatusBar("Stuklijst per leverancier: automatisch invullen overgeslagen (" + error.Message + ")");
            }
        }

        private static string Describe(SwPropertyWriter.Pending pending)
        {
            var parts = new List<string>();
            if (pending.Supplier != null) parts.Add("leverancier " + pending.Supplier);
            if (pending.PartNumber != null) parts.Add("artikelnummer " + pending.PartNumber);
            return string.Join(" en ", parts);
        }

        private void StatusBar(string message)
        {
            try { ((Frame)application.Frame()).SetStatusBarText(message); }
            catch { }
        }
    }
}
