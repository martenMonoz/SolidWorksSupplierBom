using System;
using System.Collections.Generic;
using System.Linq;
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

        // Wat de gebruiker als uitdrukking typt: een = vooraan (zoals in Excel) wordt weggelaten,
        // en namen tussen aanhalingstekens krijgen de schrijfwijze van een bestaande variabele
        // of maat als die alleen in hoofdletters verschilt ("length" wordt "Length").
        public static string NormalizeExpression(string expression, IEnumerable<string> knownNames)
        {
            string value = (expression ?? "").Trim();
            while (value.StartsWith("=")) value = value.Substring(1).TrimStart();
            var names = (knownNames ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrEmpty(n)).ToList();
            if (names.Count == 0) return value;
            var builder = new StringBuilder();
            int position = 0;
            while (position < value.Length)
            {
                int open = value.IndexOf('"', position);
                int close = open < 0 ? -1 : value.IndexOf('"', open + 1);
                if (close < 0) { builder.Append(value.Substring(position)); break; }
                builder.Append(value, position, open - position + 1);
                string reference = value.Substring(open + 1, close - open - 1);
                if (!names.Contains(reference, StringComparer.Ordinal))
                {
                    string match = names.FirstOrDefault(n => string.Equals(n, reference, StringComparison.OrdinalIgnoreCase));
                    if (match != null) reference = match;
                }
                builder.Append(reference).Append('"');
                position = close + 1;
            }
            return builder.ToString();
        }

        // Namen tussen aanhalingstekens in de uitdrukking die niet als variabele of maat bekend zijn.
        public static List<string> UnknownReferences(string expression, IEnumerable<string> knownNames)
        {
            var names = new HashSet<string>(knownNames ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var unknown = new List<string>();
            string value = expression ?? "";
            int position = 0;
            while (true)
            {
                int open = value.IndexOf('"', position);
                int close = open < 0 ? -1 : value.IndexOf('"', open + 1);
                if (close < 0) break;
                string reference = value.Substring(open + 1, close - open - 1);
                if (!names.Contains(reference) && reference.IndexOf('@') < 0 && !unknown.Contains(reference)) unknown.Add(reference);
                position = close + 1;
            }
            return unknown;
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
