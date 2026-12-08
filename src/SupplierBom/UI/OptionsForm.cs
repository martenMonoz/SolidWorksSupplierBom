using System;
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
        private readonly ListBox knownSuppliers = new ListBox
        {
            Dock = DockStyle.Fill, IntegralHeight = false, Sorted = true, SelectionMode = SelectionMode.MultiExtended
        };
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
            foreach (string name in FileNameRule.Clean(current.Bom.KnownSuppliers)) knownSuppliers.Items.Add(name);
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
                    var result = new AppSettings
                    {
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
                            KnownSuppliers = knownSuppliers.Items.Cast<string>().ToArray()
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
                    "Ingevulde Custom Properties gaan altijd voor. Hoofdletters maken niet uit.",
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
                foreach (object item in knownSuppliers.SelectedItems.Cast<object>().ToList())
                    knownSuppliers.Items.Remove(item);
            };
            knownSuppliers.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Delete) remove.PerformClick();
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
                bool exists = knownSuppliers.Items.Cast<string>()
                    .Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));
                if (!exists) knownSuppliers.Items.Add(name);
            }
            newSupplier.Clear();
            newSupplier.Focus();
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
