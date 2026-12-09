using System;
using System.Text;

namespace SupplierBom.Core
{
    // Een SOLIDWORKS-vergelijking als tekst: "Linkerkant" = uitdrukking 'opmerking
    // Voorbeelden: "Lengte" = 500mm      "D1@Schets1" = "Lengte" / 2 'halve lengte
    public sealed class EquationText
    {
        public string Left { get; private set; }        // ruwe linkerkant, inclusief aanhalingstekens
        public string Name { get; private set; }        // linkerkant zonder aanhalingstekens
        public string Expression { get; private set; }  // rechterkant zonder opmerking
        public string Comment { get; private set; }     // tekst na de apostrof, of ""
        public bool Valid { get; private set; }         // false als er geen = gevonden is

        public static EquationText Parse(string equation)
        {
            string text = equation ?? "";
            int equals = IndexOutsideQuotes(text, '=', 0);
            if (equals < 0)
                return new EquationText { Left = "", Name = text.Trim(), Expression = "", Comment = "", Valid = false };
            string left = text.Substring(0, equals).Trim();
            string right = text.Substring(equals + 1);
            string comment = "";
            int apostrophe = IndexOutsideQuotes(right, '\'', 0);
            if (apostrophe >= 0)
            {
                comment = right.Substring(apostrophe + 1).Trim();
                right = right.Substring(0, apostrophe);
            }
            return new EquationText
            {
                Left = left,
                Name = Unquote(left),
                Expression = right.Trim(),
                Comment = comment,
                Valid = true
            };
        }

        // Stelt de vergelijking opnieuw samen met de bestaande linkerkant.
        public static string Compose(string left, string expression, string comment)
        {
            var builder = new StringBuilder();
            builder.Append(left.Trim()).Append(" = ").Append((expression ?? "").Trim());
            string note = (comment ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            if (note.Length > 0) builder.Append(" '").Append(note);
            return builder.ToString();
        }

        public static string Quote(string name) { return "\"" + (name ?? "").Trim() + "\""; }

        // Naam van een nieuwe globale variabele: niet leeg, geen aanhalingstekens, = of apostrof.
        public static string ValidateGlobalName(string name)
        {
            string value = (name ?? "").Trim();
            if (value.Length == 0) return "Vul een naam in.";
            if (value.IndexOfAny(new[] { '"', '=', '\'' }) >= 0) return "Een naam mag geen \", = of ' bevatten.";
            if (value.IndexOf('@') >= 0) return "Een globale variabele mag geen @ bevatten (dat is voor maten).";
            return null;
        }

        public static string ValidateExpression(string expression)
        {
            string value = (expression ?? "").Trim();
            if (value.Length == 0) return "Vul een waarde of uitdrukking in.";
            if (IndexOutsideQuotes(value, '\'', 0) >= 0) return "Zet een opmerking in het veld Opmerking, niet in de uitdrukking.";
            int quotes = 0;
            foreach (char c in value) if (c == '"') quotes++;
            if (quotes % 2 != 0) return "De aanhalingstekens in de uitdrukking zijn niet gesloten.";
            return null;
        }

        private static string Unquote(string left)
        {
            string value = left.Trim();
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
                return value.Substring(1, value.Length - 2);
            return value;
        }

        private static int IndexOutsideQuotes(string text, char wanted, int start)
        {
            bool quoted = false;
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '"') quoted = !quoted;
                else if (c == wanted && !quoted) return i;
            }
            return -1;
        }
    }
}
