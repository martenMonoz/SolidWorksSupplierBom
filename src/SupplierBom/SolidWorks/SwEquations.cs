using System;
using System.Collections.Generic;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SupplierBom.Core;

namespace SupplierBom.SolidWorks
{
    // Leest en wijzigt de vergelijkingen (Equations) en globale variabelen van een document
    // via de EquationMgr van SOLIDWORKS.
    internal static class SwEquations
    {
        public sealed class Row
        {
            public int Index { get; set; }
            public string Raw { get; set; }
            public EquationText Text { get; set; }
            public bool IsGlobal { get; set; }
            public bool Suppressed { get; set; }
            public double? Value { get; set; }
            public string Naam { get { return Text.Name; } }
            public string Uitdrukking { get { return Text.Valid ? Text.Expression : Raw; } }
            public string Waarde { get { return Value.HasValue ? Value.Value.ToString("0.######") : ""; } }
            public string Opmerking { get { return Text.Comment; } }
            public string Soort { get { return IsGlobal ? "Globaal" : (Text.Name.IndexOf('@') >= 0 ? "Maat" : "Overig"); } }
        }

        public static EquationMgr Manager(ModelDoc2 document)
        {
            var manager = document?.GetEquationMgr() as EquationMgr;
            if (manager == null) throw new InvalidOperationException("Dit document heeft geen vergelijkingen (Equations).");
            return manager;
        }

        public static List<Row> Read(ModelDoc2 document)
        {
            var manager = Manager(document);
            var rows = new List<Row>();
            int count = manager.GetCount();
            for (int i = 0; i < count; i++)
            {
                string raw = manager.get_Equation(i) ?? "";
                var row = new Row { Index = i, Raw = raw, Text = EquationText.Parse(raw) };
                try { row.IsGlobal = manager.get_GlobalVariable(i); } catch { }
                try { row.Suppressed = manager.get_Suppression(i); } catch { }
                try { row.Value = manager.get_Value(i); } catch { }
                rows.Add(row);
            }
            return rows;
        }

        // Past de vergelijking op positie index aan, maar alleen als die nog dezelfde tekst
        // heeft als bij het inlezen. Zo wordt nooit een andere regel overschreven.
        public static string Change(ModelDoc2 document, int index, string expected, string equation)
        {
            var manager = Manager(document);
            EnsureUnchanged(manager, index, expected);
            manager.set_Equation(index, equation);
            return Finish(document, manager, index);
        }

        public static string Add(ModelDoc2 document, string equation)
        {
            var manager = Manager(document);
            int before = manager.GetCount();
            int all = (int)swInConfigurationOpts_e.swAllConfiguration;
            // -1 betekent "achteraan"; lukt dat niet, dan expliciet op de laatste positie,
            // en als laatste de oudere aanroep (gebruikt de huidige configuratie-instelling).
            int index = Try(() => manager.Add3(-1, equation, true, all, null));
            if (index < 0 && manager.GetCount() == before) index = Try(() => manager.Add3(before, equation, true, all, null));
            if (index < 0 && manager.GetCount() == before) index = Try(() => manager.Add2(before, equation, true));
            if (index < 0 && manager.GetCount() > before) index = manager.GetCount() - 1;
            if (index < 0)
                throw new InvalidOperationException("SOLIDWORKS heeft de vergelijking niet toegevoegd:\n" + equation);
            return Finish(document, manager, index);
        }

        public static void Delete(ModelDoc2 document, int index, string expected)
        {
            var manager = Manager(document);
            EnsureUnchanged(manager, index, expected);
            int result = manager.Delete(index);
            if (result < 0) throw new InvalidOperationException("SOLIDWORKS kon de vergelijking niet verwijderen.");
            Rebuild(document, manager);
        }

        public static void SetSuppressed(ModelDoc2 document, int index, string expected, bool suppressed)
        {
            var manager = Manager(document);
            EnsureUnchanged(manager, index, expected);
            manager.set_Suppression(index, suppressed);
            Rebuild(document, manager);
        }

        private static int Try(Func<int> add)
        {
            try { return add(); }
            catch { return -1; }
        }

        private static void EnsureUnchanged(EquationMgr manager, int index, string expected)
        {
            if (index < 0 || index >= manager.GetCount() || !string.Equals(manager.get_Equation(index), expected, StringComparison.Ordinal))
                throw new InvalidOperationException("De vergelijkingen zijn intussen gewijzigd. Klik Vernieuwen en probeer het opnieuw.");
        }

        private static string Finish(ModelDoc2 document, EquationMgr manager, int index)
        {
            Rebuild(document, manager);
            // Teruglezen: wat SOLIDWORKS ervan gemaakt heeft (bijvoorbeeld eenheden toegevoegd).
            try { return manager.get_Equation(index); }
            catch { return null; }
        }

        private static void Rebuild(ModelDoc2 document, EquationMgr manager)
        {
            try { manager.EvaluateAll(); } catch { }
            try { document.EditRebuild3(); } catch { }
            try { document.GraphicsRedraw2(); } catch { }
        }
    }
}
