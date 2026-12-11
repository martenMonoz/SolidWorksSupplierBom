using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using SupplierBom.Core;

namespace SupplierBom.Infrastructure
{
    public sealed class AppSettings
    {
        public static readonly string[] DefaultColumns =
            { "Artikelnummer", "Aantal", "Omschrijving", "Leverancier", "Stukprijs", "Totaal", "Configuratie", "Materiaal", "Bestand" };
        public static readonly string[] PriceColumns = { "Stukprijs", "Totaal" };
        public BomOptions Bom { get; set; } = new BomOptions();
        public string GoogleClientFile { get; set; } = "";
        public string[] DisplayColumns { get; set; } = (string[])DefaultColumns.Clone();
        public PriceOptions Prices { get; set; } = new PriceOptions();
        // false in instellingen van vóór 0.11.0: dan worden de prijskolommen eenmalig zichtbaar gemaakt.
        public bool PriceColumnsAdded { get; set; }

        public void Migrate()
        {
            if (Prices == null) Prices = new PriceOptions();
            if (PriceColumnsAdded || DisplayColumns == null) { PriceColumnsAdded = true; return; }
            var columns = DisplayColumns.ToList();
            int after = columns.IndexOf("Leverancier");
            foreach (string name in PriceColumns.Reverse())
                if (!columns.Contains(name)) columns.Insert(after >= 0 ? after + 1 : columns.Count, name);
            DisplayColumns = columns.ToArray();
            PriceColumnsAdded = true;
        }

        public void ValidateDisplayColumns()
        {
            if (DisplayColumns == null) DisplayColumns = (string[])DefaultColumns.Clone();
            if (DisplayColumns.Length == 0 || DisplayColumns.Any(c => !DefaultColumns.Contains(c)) ||
                DisplayColumns.Distinct().Count() != DisplayColumns.Length)
                throw new InvalidOperationException("Kies minimaal één geldige kolom; elke kolom mag maar één keer voorkomen.");
        }
    }

    public static class SettingsStore
    {
        public static string DirectoryPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SolidWorksSupplierBom");

        public static AppSettings Load()
        {
            string path = Path.Combine(DirectoryPath, "settings.json");
            if (!File.Exists(path)) return new AppSettings();
            var settings = new JavaScriptSerializer().Deserialize<AppSettings>(File.ReadAllText(path, Encoding.UTF8));
            if (settings == null || settings.Bom == null)
                throw new InvalidOperationException("De instellingen zijn beschadigd: " + path);
            settings.Migrate();
            settings.ValidateDisplayColumns();
            try { settings.Prices.Validate(); }
            catch { settings.Prices.WebSources = new string[0]; }   // een kapotte prijsbron mag het laden niet blokkeren
            settings.Bom.Validate();
            return settings;
        }

        public static void Save(AppSettings settings)
        {
            settings.Migrate();
            settings.Prices.Validate();
            settings.Bom.Validate();
            settings.ValidateDisplayColumns();
            Directory.CreateDirectory(DirectoryPath);
            string path = Path.Combine(DirectoryPath, "settings.json");
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, new JavaScriptSerializer().Serialize(settings), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
    }
}
