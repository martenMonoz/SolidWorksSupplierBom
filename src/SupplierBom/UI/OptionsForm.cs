using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using SupplierBom.Core;
using SupplierBom.Infrastructure;

namespace SupplierBom.UI
{
    public sealed class OptionsForm : Form
    {
        private readonly TextBox supplier = new TextBox();
        private readonly TextBox article = new TextBox();
        private readonly TextBox description = new TextBox();
        private readonly TextBox material = new TextBox();
        private readonly TextBox credentials = new TextBox { ReadOnly = true };
        private readonly CheckedListBox columns = new CheckedListBox
        {
            Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false
        };
        private readonly ComboBox bomType = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        private readonly CheckBox envelopes = new CheckBox
        {
            Text = "Envelope-componenten meetellen", AutoSize = true
        };
        private readonly CheckBox fillFromName = new CheckBox
        {
            Text = "Leverancier en artikelnummer automatisch invullen vanuit de bestandsnaam", AutoSize = true
        };
        private readonly CheckBox fillOnOpen = new CheckBox
        {
            Text = "Custom Properties automatisch invullen bij het openen van een part of assembly", AutoSize = true
        };
        // Leveranciers met per leverancier een website voor prijzen.
        private readonly DataGridView knownSuppliers = new DataGridView
        {
            Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = true,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window,
            EditMode = DataGridViewEditMode.EditOnEnter
        };
        private readonly CheckBox pricesEnabled = new CheckBox { Text = "Prijzen tonen en ophalen", AutoSize = true };
        private readonly CheckBox pricesOnStartup = new CheckBox
        {
            Text = "Prijzen op de achtergrond bijwerken bij het opstarten van SOLIDWORKS", AutoSize = true
        };
        private readonly NumericUpDown priceAge = new NumericUpDown { Minimum = 1, Maximum = 365, Width = 70 };
        private readonly TextBox priceList = new TextBox();
        private readonly TextBox newSupplier = new TextBox { Width = 260 };
        public AppSettings Result { get; private set; }

        public OptionsForm(AppSettings current)
        {
            Text = "Instellingen — stuklijst per leverancier";
            Font = new Font("Segoe UI", 9);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(800, 540);
            MinimumSize = new Size(740, 540);
            MinimizeBox = false;
            MaximizeBox = false;
            supplier.Text = current.Bom.SupplierProperties;
            article.Text = current.Bom.PartNumberProperties;
            description.Text = current.Bom.DescriptionProperties;
            material.Text = current.Bom.MaterialProperties;
            foreach (BomType value in Enum.GetValues(typeof(BomType))) bomType.Items.Add(BomOptions.TypeLabel(value));
            bomType.SelectedIndex = (int)current.Bom.Type;
            envelopes.Checked = current.Bom.IncludeEnvelopes;
            credentials.Text = current.GoogleClientFile;
            fillFromName.Checked = current.Bom.FillFromFileName;
            fillOnOpen.Checked = current.Bom.FillPropertiesOnOpen;
            current.Migrate();
            knownSuppliers.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Leverancier", HeaderText = "Leverancier", ReadOnly = true, FillWeight = 30,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            knownSuppliers.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Website", HeaderText = "Website voor prijzen (bijv. www.shop.nl)", FillWeight = 70,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
            List<WebSource> sites;
            try { sites = WebSource.Parse(current.Prices.WebSources); }
            catch { sites = new List<WebSource>(); }
            foreach (string name in FileNameRule.Clean(current.Bom.KnownSuppliers.Concat(sites.Select(x => x.Supplier)).ToArray()))
                AddSupplierRow(name, WebSource.Find(sites, name)?.Site ?? "");
            pricesEnabled.Checked = current.Prices.Enabled;
            pricesOnStartup.Checked = current.Prices.RefreshOnStartup;
            priceAge.Value = Math.Max(1, Math.Min(365, current.Prices.MaxAgeDays));
            priceList.Text = current.Prices.PriceList;
            current.ValidateDisplayColumns();
            foreach (string name in current.DisplayColumns) columns.Items.Add(name, true);
            foreach (string name in AppSettings.DefaultColumns.Except(current.DisplayColumns))
                columns.Items.Add(name, false);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(18),
                ColumnCount = 2, RowCount = 10, AutoScroll = true
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var info = new Label
            {
                Text = "Custom Properties: meerdere veldnamen scheiden met een puntkomma.\n" +
                    "Configuratievelden krijgen voorrang op algemene documentvelden.",
                AutoSize = true, Margin = new Padding(0, 0, 0, 16)
            };
            layout.Controls.Add(info, 0, 0);
            layout.SetColumnSpan(info, 2);
            AddField(layout, 1, "Leverancier", supplier);
            AddField(layout, 2, "Artikelnummer", article);
            AddField(layout, 3, "Omschrijving", description);
            AddField(layout, 4, "Materiaal", material);
            layout.Controls.Add(new Label { Text = "BOM-type", AutoSize = true }, 0, 5);
            layout.Controls.Add(bomType, 1, 5);
            layout.Controls.Add(envelopes, 1, 6);
            AddField(layout, 7, "Google OAuth JSON", credentials);
            var googleActions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            var browse = new Button { Text = "JSON-bestand kiezen...", AutoSize = true };
            browse.Click += delegate
            {
                using (var dialog = new OpenFileDialog { Filter = "Google OAuth-client (*.json)|*.json", CheckFileExists = true })
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK) credentials.Text = dialog.FileName;
                }
            };
            var forget = new Button { Text = "Aanmelding vergeten", AutoSize = true };
            forget.Click += delegate
            {
                try
                {
                    new GoogleOAuth(credentials.Text).ForgetLocalLogin();
                    MessageBox.Show(this, "De lokaal opgeslagen aanmelding is verwijderd. Bij de volgende export meld je opnieuw aan.",
                        "Google-aanmelding", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception error)
                {
                    MessageBox.Show(this, error.Message, "Google-aanmelding", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            googleActions.Controls.Add(browse);
            googleActions.Controls.Add(forget);
            layout.Controls.Add(googleActions, 1, 8);
            var buttons = new FlowLayoutPanel
            {
                AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
                Dock = DockStyle.Bottom, Padding = new Padding(12)
            };
            var save = new Button { Text = "Opslaan", AutoSize = true };
            var cancel = new Button { Text = "Annuleren", DialogResult = DialogResult.Cancel, AutoSize = true };
            save.Click += delegate
            {
                try
                {
                    if (newSupplier.Text.Trim().Length > 0) AddSupplier();
                    knownSuppliers.EndEdit();
                    var names = SupplierRows().Select(r => r.Item1).ToArray();
                    var websites = new List<string>();
                    foreach (var row in SupplierRows().Where(r => r.Item2.Length > 0))
                    {
                        try { websites.Add(WebSource.Line(row.Item1, WebSource.NormalizeSite(row.Item2))); }
                        catch (InvalidOperationException error)
                        {
                            throw new InvalidOperationException("Leverancier " + row.Item1 + ": " + error.Message);
                        }
                    }
                    var result = new AppSettings
                    {
                        PriceColumnsAdded = true,
                        Prices = new PriceOptions
                        {
                            Enabled = pricesEnabled.Checked, RefreshOnStartup = pricesOnStartup.Checked,
                            MaxAgeDays = (int)priceAge.Value, PriceList = priceList.Text.Trim(),
                            WebSources = websites.ToArray()
                        },
                        GoogleClientFile = credentials.Text.Trim(),
                        DisplayColumns = Enumerable.Range(0, columns.Items.Count)
                            .Where(i => columns.GetItemChecked(i)).Select(i => (string)columns.Items[i]).ToArray(),
                        Bom = new BomOptions
                        {
                            SupplierProperties = supplier.Text, PartNumberProperties = article.Text,
                            DescriptionProperties = description.Text, MaterialProperties = material.Text,
                            Type = (BomType)bomType.SelectedIndex, IncludeEnvelopes = envelopes.Checked,
                            FillFromFileName = fillFromName.Checked,
                            FillPropertiesOnOpen = fillOnOpen.Checked,
                            KnownSuppliers = names
                        }
                    };
                    result.Bom.Validate();
                    result.ValidateDisplayColumns();
                    if (result.GoogleClientFile.Length > 0) new GoogleOAuth(result.GoogleClientFile);
                    SettingsStore.Save(result);
                    Result = result;
                    DialogResult = DialogResult.OK;
                    Close();
                }
                catch (Exception error)
                {
                    MessageBox.Show(this, error.Message, "Instellingen", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            buttons.Controls.Add(save);
            buttons.Controls.Add(cancel);
            var tabs = new TabControl { Dock = DockStyle.Fill };
            var sourcesTab = new TabPage("Bronvelden en Google");
            sourcesTab.Controls.Add(layout);
            tabs.TabPages.Add(sourcesTab);
            var columnsTab = new TabPage("Getoonde kolommen");
            var columnLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 3
            };
            columnLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            columnLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            columnLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            columnLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            columnLayout.Controls.Add(new Label
            {
                Text = "Vink de gewenste kolommen aan. Selecteer een kolom en wijzig de volgorde met Omhoog/Omlaag.\n" +
                    "Geldt voor de Task Pane en het losse venster. Google Sheets bevat altijd alle exportvelden.",
                AutoSize = true, Margin = new Padding(0, 0, 0, 12)
            }, 0, 0);
            columnLayout.Controls.Add(columns, 0, 1);
            var orderButtons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            var up = new Button { Text = "Omhoog", AutoSize = true };
            var down = new Button { Text = "Omlaag", AutoSize = true };
            up.Click += delegate { MoveColumn(-1); };
            down.Click += delegate { MoveColumn(1); };
            orderButtons.Controls.Add(up);
            orderButtons.Controls.Add(down);
            columnLayout.Controls.Add(orderButtons, 0, 2);
            columnsTab.Controls.Add(columnLayout);
            tabs.TabPages.Add(columnsTab);
            tabs.TabPages.Add(BuildSuppliersTab());
            tabs.TabPages.Add(BuildPricesTab());
            Controls.Add(tabs);
            Controls.Add(buttons);
            AcceptButton = save;
            CancelButton = cancel;
        }

        private TabPage BuildSuppliersTab()
        {
            var page = new TabPage("Leveranciers");
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 6
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label
            {
                Text = "Heet een onderdeel of assembly 'Leverancier-artikelnummer', bijvoorbeeld 'Blum-71B3550.sldprt',\n" +
                    "en staat die leverancier in deze lijst? Dan worden lege velden automatisch ingevuld.\n" +
                    "Ingevulde Custom Properties gaan altijd voor. Hoofdletters maken niet uit.\n" +
                    "Vul bij Website de webshop in waar de plugin op artikelnummer naar de prijs zoekt (zie tab Prijzen).",
                AutoSize = true, Margin = new Padding(0, 0, 0, 10)
            }, 0, 0);
            fillFromName.Margin = new Padding(0, 0, 0, 4);
            layout.Controls.Add(fillFromName, 0, 1);
            fillOnOpen.Margin = new Padding(0, 0, 0, 10);
            layout.Controls.Add(fillOnOpen, 0, 2);
            var addRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            var add = new Button { Text = "Toevoegen", AutoSize = true };
            addRow.Controls.Add(new Label { Text = "Leverancier:", AutoSize = true, Margin = new Padding(0, 7, 6, 0) });
            addRow.Controls.Add(newSupplier);
            addRow.Controls.Add(add);
            layout.Controls.Add(addRow, 0, 3);
            layout.Controls.Add(knownSuppliers, 0, 4);
            var remove = new Button { Text = "Verwijderen", AutoSize = true };
            var removeRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            removeRow.Controls.Add(remove);
            layout.Controls.Add(removeRow, 0, 5);
            add.Click += delegate { AddSupplier(); };
            newSupplier.KeyDown += (sender, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;   // Enter voegt toe in plaats van het venster op te slaan.
                AddSupplier();
            };
            remove.Click += delegate
            {
                knownSuppliers.EndEdit();
                foreach (DataGridViewRow row in knownSuppliers.SelectedRows.Cast<DataGridViewRow>().ToList())
                    knownSuppliers.Rows.Remove(row);
            };
            knownSuppliers.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Delete && !knownSuppliers.IsCurrentCellInEditMode &&
                    knownSuppliers.CurrentCell?.OwningColumn.Name != "Website") remove.PerformClick();
            };
            page.Controls.Add(layout);
            return page;
        }

        private void AddSupplier()
        {
            // Meerdere tegelijk plakken mag, gescheiden door ; of een nieuwe regel.
            var names = FileNameRule.Clean(newSupplier.Text.Split(new[] { ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries));
            foreach (string name in names)
            {
                bool exists = SupplierRows().Any(x => string.Equals(x.Item1, name, StringComparison.OrdinalIgnoreCase));
                if (!exists) AddSupplierRow(name, "");
            }
            newSupplier.Clear();
            newSupplier.Focus();
        }

        private void AddSupplierRow(string name, string website)
        {
            int index = 0;
            while (index < knownSuppliers.Rows.Count &&
                string.Compare((string)knownSuppliers.Rows[index].Cells[0].Value, name, StringComparison.OrdinalIgnoreCase) < 0)
                index++;
            knownSuppliers.Rows.Insert(index, name, website);
        }

        private List<Tuple<string, string>> SupplierRows()
        {
            return knownSuppliers.Rows.Cast<DataGridViewRow>()
                .Select(r => Tuple.Create(((string)r.Cells[0].Value ?? "").Trim(), ((string)r.Cells[1].Value ?? "").Trim()))
                .Where(r => r.Item1.Length > 0).ToList();
        }

        private TabPage BuildPricesTab()
        {
            var page = new TabPage("Prijzen");
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 2, RowCount = 8, AutoScroll = true
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var info = new Label
            {
                Text = "De stuklijst toont een stukprijs en een totaal per regel. Prijzen komen uit:\n" +
                    "1. je eigen prijslijst hieronder (gaat altijd voor), of\n" +
                    "2. de website die je bij Leveranciers per leverancier invult. De plugin zoekt daar op artikelnummer\n" +
                    "    en leest de prijs uit de productgegevens van de pagina. Werkt het zoeken op een site niet,\n" +
                    "    vul dan een zoeklink in met {artikelnummer}, bijv. https://www.shop.nl/zoeken?q={artikelnummer}.\n" +
                    "Prijzen worden lokaal bewaard en op de achtergrond bijgewerkt; de plugin wacht er nooit op.",
                AutoSize = true, Margin = new Padding(0, 0, 0, 12)
            };
            layout.Controls.Add(info, 0, 0);
            layout.SetColumnSpan(info, 2);
            layout.Controls.Add(pricesEnabled, 0, 1);
            layout.SetColumnSpan(pricesEnabled, 2);
            layout.Controls.Add(pricesOnStartup, 0, 2);
            layout.SetColumnSpan(pricesOnStartup, 2);
            layout.Controls.Add(new Label { Text = "Prijs opnieuw ophalen na", AutoSize = true, Margin = new Padding(0, 10, 8, 4) }, 0, 3);
            var ageRow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            ageRow.Controls.Add(priceAge);
            ageRow.Controls.Add(new Label { Text = "dagen", AutoSize = true, Margin = new Padding(4, 7, 0, 0) });
            layout.Controls.Add(ageRow, 1, 3);
            AddField(layout, 4, "Eigen prijslijst (CSV)", priceList);
            var listActions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
            var browse = new Button { Text = "CSV-bestand kiezen...", AutoSize = true };
            browse.Click += delegate
            {
                using (var dialog = new OpenFileDialog { Filter = "Prijslijst (*.csv;*.txt)|*.csv;*.txt|Alle bestanden|*.*", CheckFileExists = true })
                {
                    if (dialog.ShowDialog(this) == DialogResult.OK) priceList.Text = dialog.FileName;
                }
            };
            var clear = new Button { Text = "Bewaarde prijzen wissen", AutoSize = true };
            clear.Click += delegate
            {
                PriceService.Clear();
                MessageBox.Show(this, "De bewaarde prijzen zijn gewist. Klik in de stuklijst op Prijzen bijwerken.",
                    "Prijzen", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            listActions.Controls.Add(browse);
            listActions.Controls.Add(clear);
            layout.Controls.Add(listActions, 1, 5);
            var csvInfo = new Label
            {
                Text = "Kolommen: Leverancier; Artikelnummer; Prijs (optioneel Valuta en Link). Ook een link naar een\n" +
                    "Google Sheet werkt: Bestand > Delen > Publiceren op internet > CSV, en plak die link hier.",
                AutoSize = true, ForeColor = SystemColors.GrayText
            };
            layout.Controls.Add(csvInfo, 1, 6);
            page.Controls.Add(layout);
            return page;
        }

        private void MoveColumn(int direction)
        {
            int index = columns.SelectedIndex;
            int target = index + direction;
            if (index < 0 || target < 0 || target >= columns.Items.Count) return;
            object item = columns.Items[index];
            bool selected = columns.GetItemChecked(index);
            columns.Items.RemoveAt(index);
            columns.Items.Insert(target, item);
            columns.SetItemChecked(target, selected);
            columns.SelectedIndex = target;
        }

        private static void AddField(TableLayoutPanel layout, int row, string label, TextBox field)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            field.Dock = DockStyle.Fill;
            field.Margin = new Padding(0, 4, 0, 9);
            layout.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 8, 8, 9) }, 0, row);
            layout.Controls.Add(field, 1, row);
        }
    }
}
