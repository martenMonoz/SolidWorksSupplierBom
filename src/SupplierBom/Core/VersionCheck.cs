using System;
using System.Linq;

namespace SupplierBom.Core
{
    // Vergelijkt een release-tag van GitHub (bijv. "v0.7.3") met de geïnstalleerde versie (bijv. "0.7.2.0").
    public static class VersionCheck
    {
        public static Version Parse(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string clean = text.Trim().TrimStart('v', 'V');
            var parts = clean.Split('.').Select(p => new string(p.TakeWhile(char.IsDigit).ToArray())).ToList();
            if (parts.Count == 0 || parts.Any(p => p.Length == 0)) return null;
            while (parts.Count < 4) parts.Add("0");
            int[] numbers;
            try { numbers = parts.Take(4).Select(int.Parse).ToArray(); }
            catch (OverflowException) { return null; }
            return new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
        }

        public static bool IsNewer(string releaseTag, string installed)
        {
            var release = Parse(releaseTag);
            var current = Parse(installed);
            return release != null && current != null && release > current;
        }
    }
}
