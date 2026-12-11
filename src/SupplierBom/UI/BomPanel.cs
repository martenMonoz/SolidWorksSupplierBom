using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SupplierBom.Core;
using SupplierBom.Infrastructure;
using SupplierBom.SolidWorks;

namespace SupplierBom.UI
{
    public sealed class BomPanel : UserControl
    {
        private static readonly SemaphoreSlim ExportGate = new SemaphoreSlim(1, 1);
        private readonly SldWorks application;
        private AppSettings settings;
        private BomSnapshot snapshot;
        private readonly Label heading = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
        private readonly Label status = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
        private readonly ComboBox supplier = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 290 };
        private readonly ComboBox bomType = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
        private readonly DataGridView grid = new DataGridView();
        private readonly Button refresh = new Button { Text = "Stuklijst vernieuwen", AutoSize = true };
        private readonly Button update = new Button { AutoSize = true, Visible = false, BackColor = Color.FromArgb(255, 236, 179), UseVisualStyleBackColor = false };
        private UpdateChecker.Update available;
        private bool updateScheduled;
        private readonly Button options = new Button { Text = "Instellingen", AutoSize = true };
        private readonly Button fillProperties = new Button { Text = "Invullen vanuit bestandsnaam", AutoSize = true };
        private readonly Button prices = new Button { Text = "Prijzen bijwerken", AutoSize = true };
        private readonly Action pricesChanged;
        private bool priceRefreshQueued;
        private readonly Button export = new Button { Text = "Selectie naar Google Sheets", AutoSize = true, Enabled = false };
        private readonly Button cancelExport = new Button { Text = "Export annuleren", AutoSize = true, Enabled = false };
        private readonly Button copy = new Button { Text = "Kopiëren", AutoSize = true, Enabled = false };
        private readonly Button openFile = new Button { Text = "Openen", AutoSize = true, Enabled = false };
        private readonly Button link = new Button { Text = "Laatste export openen", AutoSize = true, Visible = false };
        private string lastUrl;
        private Font italicFont;
        private int lastClickRow = -1;
        private DateTime lastClickTime = DateTime.MinValue;
        private DateTime lastOpen = DateTime.MinValue;
        private CancellationTokenSource exportCancellation;
        private bool busy;
        private bool shutdown;
        private bool refreshQueued;
        private bool updatingBomType;

        public BomPanel(SldWorks application, bool compact)
        {
            this.application = application;
            settings = SettingsStore.Load();
            foreach (BomType value in Enum.GetValues(typeof(BomType))) bomType.Items.Add(BomOptions.TypeLabel(value));
            bomType.SelectedIndex = (int)settings.Bom.Type;
            Font = new Font("Segoe UI", 9);
            AutoScaleMode = AutoScaleMode.Dpi;
            Size = new Size(compact ? 360 : 1180, 680);
            if (compact) refresh.Text = "Vernieuwen";
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(compact ? 8 : 18),
                ColumnCount = 1, RowCount = 5
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, compact ? 130 : 90));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            heading.Font = new Font(Font, FontStyle.Bold);
            heading.Text = "Open een samenstelling en vernieuw de stuklijst.";
            layout.Controls.Add(heading, 0, 0);
            var filters = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 3,
                Margin = new Padding(0, 0, 0, 6)
            };
            filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            filters.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            filters.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            filters.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var tools = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0)
            };
            tools.Controls.Add(refresh);
            tools.Controls.Add(options);
            tools.Controls.Add(fillProperties);
            tools.Controls.Add(prices);
            tools.Controls.Add(update);
            filters.Controls.Add(tools, 0, 0);
            var supplierFilter = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1,
                Margin = new Padding(0)
            };
            supplierFilter.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            supplierFilter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            supplierFilter.Controls.Add(new Label
            {
                Text = "Leverancier:", AutoSize = true, Margin = new Padding(3, 7, 8, 4)
            }, 0, 0);
            supplier.Dock = DockStyle.Fill;
            supplierFilter.Controls.Add(supplier, 1, 0);
            filters.Controls.Add(supplierFilter, 0, 1);
            var typeFilter = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0)
            };
            typeFilter.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            typeFilter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            typeFilter.Controls.Add(new Label
            {
                Text = "BOM-type:", AutoSize = true, Margin = new Padding(3, 7, 8, 4)
            }, 0, 0);
            typeFilter.Controls.Add(bomType, 1, 0);
            filters.Controls.Add(typeFilter, 0, 2);
            layout.Controls.Add(filters, 0, 1);

            grid.Dock = DockStyle.Fill;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AutoGenerateColumns = false;
            grid.RowHeadersVisible = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.AutoSizeColumnsMode = compact ? DataGridViewAutoSizeColumnsMode.None : DataGridViewAutoSizeColumnsMode.Fill;
            grid.ScrollBars = ScrollBars.Both;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
            AddColumn("Positie", "Positie", 9, 80);
            if (compact)
            {
                AddColumn("Artikelnummer", "Artikelnummer", 17, 130);
                AddColumn("Aantal", "Aantal", 7, 60);
                AddColumn("Omschrijving", "Omschrijving", 28, 240);
                AddColumn("Leverancier", "Leverancier", 20, 170);
                AddPriceColumns();
                AddColumn("Configuratie", "Configuratie", 16, 140);
                AddColumn("Materiaal", "Materiaal", 14, 140);
                AddColumn("Bestand", "Bestand", 22, 190);
            }
            else
            {
                AddColumn("Leverancier", "Leverancier", 20, 170);
                AddColumn("Artikelnummer", "Artikelnummer", 17, 130);
                AddColumn("Omschrijving", "Omschrijving", 28, 240);
                AddColumn("Configuratie", "Configuratie", 16, 140);
                AddColumn("Aantal", "Aantal", 7, 60);
                AddPriceColumns();
                AddColumn("Materiaal", "Materiaal", 14, 140);
                AddColumn("Bestand", "Bestand", 22, 190);
            }
            ApplyColumnSettings();
            layout.Controls.Add(grid, 0, 2);
            status.Padding = new Padding(0, 10, 0, 0);
            layout.Controls.Add(status, 0, 3);
            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoSize = true, WrapContents = true,
                Margin = new Padding(0)
            };
            actions.Controls.Add(export);
            actions.Controls.Add(copy);
            actions.Controls.Add(openFile);
            actions.Controls.Add(cancelExport);
            actions.Controls.Add(link);
            layout.Controls.Add(actions, 0, 4);
            Controls.Add(layout);

            refresh.Click += delegate { RefreshSafely(); };
            supplier.SelectedIndexChanged += delegate { ShowSelection(); };
            bomType.SelectedIndexChanged += delegate
            {
                if (updatingBomType || busy || bomType.SelectedIndex < 0) return;
                try
                {
                    var updated = SettingsStore.Load();
                    updated.Bom.Type = (BomType)bomType.SelectedIndex;
                    SettingsStore.Save(updated);
                    settings = updated;
                    ApplyColumnSettings();
                    RefreshForActiveAssembly();
                }
                catch (Exception error)
                {
                    snapshot = null;
                    grid.DataSource = null;
                    export.Enabled = false;
                    ApplyColumnSettings();
                    ShowError(error.Message);
                }
            };
            options.Click += delegate
            {
                try
                {
                    settings = SettingsStore.Load();
                    using (var dialog = new OptionsForm(settings))
                    {
                        if (dialog.ShowDialog(this) == DialogResult.OK)
                        {
                            settings = dialog.Result;
                            ApplyColumnSettings();
                            snapshot = null;
                            grid.DataSource = null;
                            supplier.Items.Clear();
                            export.Enabled = false;
                            status.Text = "Instellingen opgeslagen. Vernieuw de stuklijst.";
                        }
                    }
                }
                catch (Exception error) { ShowError(error.Message); }
            };
            fillProperties.Click += delegate { FillPropertiesClicked(); };
            prices.Click += delegate { RequestPrices(true); };
            pricesChanged = () =>
            {
                // Komt van een achtergrondthread; bundelen zodat het raster niet bij elk artikel opnieuw opbouwt.
                if (shutdown || IsDisposed || !IsHandleCreated || priceRefreshQueued) return;
                priceRefreshQueued = true;
                try
                {
                    BeginInvoke((Action)(async () =>
                    {
                        await System.Threading.Tasks.Task.Delay(400);
                        priceRefreshQueued = false;
                        if (shutdown || IsDisposed || busy || snapshot == null) return;
                        BomPricing.Apply(snapshot.Rows, PriceService.Lookup);
                        int top = grid.FirstDisplayedScrollingRowIndex;
                        int current = grid.CurrentCell?.RowIndex ?? -1;
                        int column = grid.FirstDisplayedScrollingColumnIndex;
                        ShowSelection();
                        try
                        {
                            if (current >= 0 && current < grid.Rows.Count)
                                grid.CurrentCell = grid.Rows[current].Cells.Cast<DataGridViewCell>().First(c => c.Visible);
                            if (top >= 0 && top < grid.Rows.Count) grid.FirstDisplayedScrollingRowIndex = top;
                            if (column >= 0 && column < grid.Columns.Count && grid.Columns[column].Visible)
                                grid.FirstDisplayedScrollingColumnIndex = column;
                        }
                        catch (InvalidOperationException) { }
                    }));
                }
                catch (InvalidOperationException) { priceRefreshQueued = false; }
            };
            PriceService.Changed += pricesChanged;
            copy.Click += delegate { CopyClicked(); };
            // Dubbelklik zelf herkennen: in de Task Pane (een geleend SOLIDWORKS-venster)
            // komt een echte dubbelklik niet altijd bij het raster aan.
            grid.CellMouseDown += (sender, e) =>
            {
                if (e.Button != MouseButtons.Left || e.RowIndex < 0) return;
                var now = DateTime.UtcNow;
                bool second = e.RowIndex == lastClickRow &&
                    (now - lastClickTime).TotalMilliseconds <= SystemInformation.DoubleClickTime;
                lastClickRow = e.RowIndex;
                lastClickTime = second ? DateTime.MinValue : now;
                if (second) OpenRowDocument(e.RowIndex);
            };
            grid.CellMouseDown += (sender, e) =>
            {
                // Rechtermuisknop selecteert eerst de regel, daarna opent het menu.
                if (e.Button == MouseButtons.Right && e.RowIndex >= 0)
                    grid.CurrentCell = grid.Rows[e.RowIndex].Cells.Cast<DataGridViewCell>().First(c => c.Visible);
            };
            grid.KeyDown += (sender, e) =>
            {
                if (e.KeyCode != Keys.Enter || grid.CurrentRow == null) return;
                e.Handled = true;
                OpenRowDocument(grid.CurrentRow.Index);
            };
            var menu = new ContextMenuStrip();
            menu.Items.Add("Bestand openen in SOLIDWORKS", null, delegate { OpenSelected(); });
            menu.Items.Add("Kopiëren", null, delegate { CopyClicked(); });
            grid.ContextMenuStrip = menu;
            openFile.Click += delegate { OpenSelected(); };
            export.Click += ExportClicked;
            cancelExport.Click += delegate { exportCancellation?.Cancel(); };
            update.Click += UpdateClicked;
            HandleCreated += delegate { CheckForUpdate(); };
            link.Click += delegate
            {
                try { Process.Start(new ProcessStartInfo(lastUrl) { UseShellExecute = true }); }
                catch (Exception error) { ShowError(error.Message); }
            };
        }

        private async void CheckForUpdate()
        {
            try
            {
                var found = await UpdateChecker.CheckAsync();
                if (found == null || shutdown || IsDisposed) return;
                available = found;
                update.Text = "Update naar " + found.Tag;
                update.Visible = true;
            }
            catch { }   // een mislukte updatecontrole mag de plugin nooit hinderen
        }

        private async void UpdateClicked(object sender, EventArgs e)
        {
            if (available == null || updateScheduled) return;
            string package;
            update.Enabled = false;
            update.Text = "Update downloaden...";
            try { package = await UpdateChecker.DownloadAsync(available); }
            catch (Exception error)
            {
                update.Enabled = true;
                update.Text = "Update naar " + available.Tag;
                var choice = MessageBox.Show(this, "De update kon niet automatisch worden gedownload:\n" + error.Message +
                    "\n\nDe downloadpagina openen?", "Update", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (choice == DialogResult.Yes)
                    try { Process.Start(new ProcessStartInfo(UpdateChecker.LatestPage) { UseShellExecute = true }); } catch { }
                return;
            }
            var answer = MessageBox.Show(this,
                "Versie " + available.Tag + " is gedownload en klaar om te installeren.\n\n" +
                "Ja: SOLIDWORKS nu afsluiten (je krijgt de vraag om je werk op te slaan). De update wordt geïnstalleerd en SOLIDWORKS start opnieuw.\n\n" +
                "Nee: de update installeren zodra je SOLIDWORKS later zelf afsluit.\n\n" +
                "Windows vraagt bij het installeren eenmalig om toestemming (beheerdersrechten).",
                "Update", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel)
            {
                update.Enabled = true;
                update.Text = "Update naar " + available.Tag;
                return;
            }
            try
            {
                UpdateChecker.ScheduleInstall(package, answer == DialogResult.Yes);
                updateScheduled = true;
                update.Text = "Update wordt geïnstalleerd na afsluiten";
                if (answer == DialogResult.Yes)
                    BeginInvoke((Action)(() =>
                    {
                        try { Process.GetCurrentProcess().CloseMainWindow(); } catch { }
                    }));
            }
            catch (Exception error)
            {
                update.Enabled = true;
                update.Text = "Update naar " + available.Tag;
                ShowError("De update kon niet worden klaargezet: " + error.Message);
            }
        }

        public bool TryClose()
        {
            if (!busy) return true;
            exportCancellation?.Cancel();
            status.Text = "Export wordt geannuleerd. Sluit het venster zodra de aanvraag is afgerond.";
            return false;
        }

        public void Shutdown()
        {
            shutdown = true;
            exportCancellation?.Cancel();
            Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                PriceService.Changed -= pricesChanged;
                shutdown = true;
                exportCancellation?.Cancel();
            }
            base.Dispose(disposing);
        }

        public void QueueRefreshForActiveAssembly()
        {
            if (shutdown || IsDisposed || Disposing || busy || refreshQueued || !IsHandleCreated) return;
            refreshQueued = true;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    refreshQueued = false;
                    if (!shutdown && !IsDisposed && !busy) RefreshForActiveAssembly();
                }));
            }
            catch (InvalidOperationException) { refreshQueued = false; }
        }

        public void RefreshForActiveAssembly()
        {
            if (shutdown || IsDisposed || busy) return;
            try
            {
                var document = application.ActiveDoc as ModelDoc2;
                bool isAssembly = document != null && document.GetType() == (int)swDocumentTypes_e.swDocASSEMBLY;
                // Vernieuwen heeft alleen zin bij een samenstelling.
                refresh.Visible = isAssembly;
                if (isAssembly)
                {
                    RefreshSafely();
                    return;
                }
                snapshot = null;
                grid.DataSource = null;
                supplier.Items.Clear();
                export.Enabled = false;
                heading.Text = "Stuklijst per leverancier";
                status.Text = document != null && document.GetType() == (int)swDocumentTypes_e.swDocPART
                    ? "Je zit in een part. Leverancier en artikelnummer worden bij het openen automatisch ingevuld " +
                      "vanuit de bestandsnaam; of klik op Invullen vanuit bestandsnaam.\nOpen een samenstelling voor de stuklijst."
                    : "Open een opgeslagen samenstelling en klik op Vernieuwen.";
            }
            catch (Exception error) { ShowError(error.Message); }
        }

        private void AddPriceColumns()
        {
            AddColumn("Stukprijs", "Stukprijs", 9, 80);
            AddColumn("Totaal", "Totaal", 9, 85);
            grid.Columns["Stukprijs"].DefaultCellStyle.Alignment = DataGridViewContentAlignment.TopRight;
            grid.Columns["Totaal"].DefaultCellStyle.Alignment = DataGridViewContentAlignment.TopRight;
        }

        // Vraagt prijzen op de achtergrond aan voor de huidige stuklijst. force = ook geldige prijzen opnieuw ophalen.
        private void RequestPrices(bool force)
        {
            try
            {
                if (!settings.Prices.Enabled)
                {
                    if (force) ShowError("Prijzen staan uit. Zet ze aan bij Instellingen > Prijzen.");
                    return;
                }
                if (snapshot == null)
                {
                    if (force) ShowError("Open een samenstelling en vernieuw eerst de stuklijst.");
                    return;
                }
                var items = snapshot.Rows.Where(r => !r.HasProblem && r.PartNumber.Length > 0 && r.Supplier.Length > 0)
                    .Select(r => Tuple.Create(r.Supplier, r.PartNumber)).ToList();
                if (force && WebSource.Parse(settings.Prices.WebSources).Count == 0 && settings.Prices.PriceList.Length == 0)
                {
                    ShowError("Er is nog geen prijsbron. Vul bij Instellingen > Leveranciers per leverancier een website in, " +
                        "of kies een eigen prijslijst bij Instellingen > Prijzen.");
                    return;
                }
                PriceService.Request(items, force);
                if (force) status.Text = "Prijzen worden op de achtergrond opgehaald...";
            }
            catch (Exception error) { ShowError(error.Message); }
        }

        private void AddColumn(string name, string property, float weight, int width)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = name, HeaderText = name, DataPropertyName = property, FillWeight = weight,
                Width = width, MinimumWidth = 45,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                DefaultCellStyle = new DataGridViewCellStyle { WrapMode = DataGridViewTriState.True }
            });
        }

        private void ApplyColumnSettings()
        {
            settings.ValidateDisplayColumns();
            updatingBomType = true;
            try { bomType.SelectedIndex = (int)settings.Bom.Type; }
            finally { updatingBomType = false; }
            grid.Columns["Positie"].DisplayIndex = 0;
            grid.Columns["Positie"].Visible = settings.Bom.Type == BomType.Indented;
            string[] ordered = settings.DisplayColumns.Concat(
                AppSettings.DefaultColumns.Except(settings.DisplayColumns)).ToArray();
            for (int i = 0; i < ordered.Length; i++)
                grid.Columns[ordered[i]].DisplayIndex = i + 1;
            foreach (DataGridViewColumn column in grid.Columns)
                if (column.Name != "Positie") column.Visible = settings.DisplayColumns.Contains(column.Name) &&
                    (settings.Prices.Enabled || !AppSettings.PriceColumns.Contains(column.Name));
            prices.Visible = settings.Prices.Enabled;
        }

        private void RefreshSafely()
        {
            try { ReadBom((supplier.SelectedItem as SupplierOption)?.Key); }
            catch (Exception error)
            {
                snapshot = null;
                grid.DataSource = null;
                export.Enabled = false;
                status.Text = "Stuklijst niet beschikbaar.";
                ShowError(error.Message);
            }
        }

        private void ReadBom(string selectedKey)
        {
            UseWaitCursor = true;
            try
            {
                settings = SettingsStore.Load();
                ApplyColumnSettings();
                var fresh = new SwBomReader(application).Read(settings.Bom);
                BomPricing.Apply(fresh.Rows, PriceService.Lookup);
                snapshot = fresh;
                heading.Text = fresh.AssemblyName + "   |   Configuratie: " + fresh.Configuration +
                    "\nBOM-type: " + BomOptions.TypeLabel(fresh.Type);
                supplier.Items.Clear();
                supplier.Items.Add(new SupplierOption(null, "Alle leveranciers"));
                foreach (string value in fresh.Rows.Select(r => r.Supplier).Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(s => s, StringComparer.OrdinalIgnoreCase))
                    supplier.Items.Add(new SupplierOption(value, BomRow.SupplierLabel(value)));
                int index = 0;
                for (int i = 1; i < supplier.Items.Count; i++)
                    if (string.Equals(((SupplierOption)supplier.Items[i]).Key, selectedKey, StringComparison.OrdinalIgnoreCase))
                        index = i;
                supplier.SelectedIndex = index;
                export.Enabled = !busy && fresh.Rows.Count > 0;
                copy.Enabled = openFile.Enabled = fresh.Rows.Count > 0;
                ShowSelection();
                RequestPrices(false);   // ontbrekende of verouderde prijzen op de achtergrond
            }
            finally { UseWaitCursor = false; }
        }

        private List<BomRow> SelectedRows(string key)
        {
            return snapshot == null ? new List<BomRow>() : BomSelection.Matching(snapshot, key);
        }

        private void ShowSelection()
        {
            string key = (supplier.SelectedItem as SupplierOption)?.Key;
            var selection = SelectedRows(key);
            var displayed = snapshot == null ? selection : BomSelection.WithAncestors(snapshot, key);
            var selected = new HashSet<BomRow>(selection);
            grid.DataSource = displayed.Select(row => new
            {
                Positie = row.ItemNumber,
                Leverancier = row.HasProblem ? "⚠ Niet uitgelezen" : BomRow.SupplierLabel(row.Supplier),
                Artikelnummer = row.PartNumber,
                Omschrijving = row.Description + (selected.Contains(row) ? "" : " (structuur)"), Configuratie = row.Configuration,
                Aantal = selected.Contains(row) ? (long?)row.Quantity : null, Materiaal = row.Material, Bestand = row.FileName,
                Stukprijs = row.UnitPrice.HasValue ? PriceText.Format(row.UnitPrice, row.PriceCurrency)
                    : row.PriceInfo.Length > 0 ? "–" : "",
                Totaal = selected.Contains(row) ? PriceText.Format(row.LineTotal, row.PriceCurrency) : ""
            }).ToList();
            for (int i = 0; i < displayed.Count && i < grid.Rows.Count; i++)
            {
                grid.Rows[i].Cells["Artikelnummer"].Style.Padding = new Padding(Math.Min(displayed[i].Level, 12) * 12, 0, 0, 0);
                bool context = !selected.Contains(displayed[i]);
                grid.Rows[i].DefaultCellStyle.ForeColor = context ? Color.Gray : grid.DefaultCellStyle.ForeColor;
                if (displayed[i].HasProblem)
                {
                    grid.Rows[i].DefaultCellStyle.BackColor = Color.FromArgb(253, 228, 228);
                    grid.Rows[i].DefaultCellStyle.ForeColor = Color.FromArgb(150, 20, 20);
                    foreach (DataGridViewCell cell in grid.Rows[i].Cells)
                        cell.ToolTipText = "Niet meegeteld en niet geëxporteerd. Open de samenstelling volledig opgelost, " +
                            "herbouw en sla op, en klik dan op Vernieuwen.\n\n" + displayed[i].Problem;
                    continue;
                }
                if (displayed[i].HasMismatch && !context)
                {
                    // Oranje = ingevulde waarde past niet bij de bestandsnaam (vaak een gekopieerd part).
                    grid.Rows[i].DefaultCellStyle.BackColor = Color.FromArgb(255, 235, 205);
                    foreach (DataGridViewCell cell in grid.Rows[i].Cells)
                        cell.ToolTipText = displayed[i].Mismatch +
                            "\nCorrigeer met Invullen vanuit bestandsnaam, of dubbelklik om het bestand te openen.";
                    continue;
                }
                if (displayed[i].AutoFilled)
                {
                    // Cursief = waarde komt uit de bestandsnaam, niet uit een Custom Property.
                    var italic = italicFont ?? (italicFont = new Font(grid.Font, FontStyle.Italic));
                    grid.Rows[i].Cells["Leverancier"].Style.Font = italic;
                    grid.Rows[i].Cells["Artikelnummer"].Style.Font = italic;
                }
                foreach (DataGridViewCell cell in grid.Rows[i].Cells)
                    cell.ToolTipText = context
                        ? "Bovenliggende assembly als structuur. Niet opgenomen in de leveranciersselectie of export." : "";
                if (!context)
                {
                    string info = displayed[i].PriceInfo.Length > 0 ? displayed[i].PriceInfo
                        : "Nog geen prijs. Vul bij Instellingen > Leveranciers een website in en klik Prijzen bijwerken.";
                    grid.Rows[i].Cells["Stukprijs"].ToolTipText = info;
                    grid.Rows[i].Cells["Totaal"].ToolTipText = info;
                }
            }
            if (!busy)
            {
                var counted = selection.Where(r => !r.HasProblem).ToList();
                status.Text = (snapshot != null && snapshot.Type == BomType.Indented
                    ? counted.Count + " geselecteerde regels. Aantal = totaal in de hoofdsamenstelling. Grijs = structuur, niet geëxporteerd."
                    : counted.Count + " unieke artikelen · " + counted.Sum(r => r.Quantity) +
                        " stuks. Elke export maakt een nieuw Google Sheets-bestand.");
                if (snapshot != null && settings.Prices.Enabled)
                {
                    int missing;
                    decimal total = BomPricing.Total(selection, snapshot.Type == BomType.Indented, out missing);
                    if (total > 0 || PriceService.Busy)
                        status.Text += "\nTotaalprijs: " + PriceText.Format(total, "EUR") +
                            (missing > 0 ? " (" + missing + " artikelen zonder prijs)" : "");
                    if (PriceService.Busy && PriceService.Progress.Length > 0) status.Text += "\n" + PriceService.Progress;
                }
                if (snapshot != null && snapshot.ProblemCount > 0)
                    status.Text += "\n⚠ " + snapshot.ProblemCount + " componenten konden niet worden uitgelezen (rood, wijs aan voor de reden).";
                if (snapshot != null && snapshot.MismatchCount > 0)
                    status.Text += "\n⚠ " + snapshot.MismatchCount +
                        " artikelen wijken af van hun bestandsnaam (oranje). Corrigeer met Invullen vanuit bestandsnaam.";
                if (snapshot != null && snapshot.AutoFilledCount > 0)
                    status.Text += "\n" + snapshot.AutoFilledCount + " artikelen aangevuld uit de bestandsnaam (cursief).";
                if (snapshot != null && snapshot.MissingSupplierCount > 0)
                    status.Text += "\nLet op: " + snapshot.MissingSupplierCount +
                        " artikelen zonder leverancier. Dubbelklik op een regel om het bestand te openen.";
            }
        }

        private async void ExportClicked(object sender, EventArgs e)
        {
            if (busy || snapshot == null) return;
            string key = (supplier.SelectedItem as SupplierOption)?.Key;
            var previous = snapshot;
            busy = true;
            SetBusy(true);
            var cancellation = new CancellationTokenSource();
            exportCancellation = cancellation;
            bool ownsExportGate = false;
            try
            {
                status.Text = ExportGate.CurrentCount == 0
                    ? "Wachten op de export in het andere stuklijstvenster..."
                    : "Export voorbereiden...";
                await ExportGate.WaitAsync(cancellation.Token);
                ownsExportGate = true;
                if (shutdown || IsDisposed) return;
                // Read again immediately before export, while still on the SolidWorks STA thread.
                ReadBom(key);
                if (!string.Equals(previous.AssemblyPath, snapshot.AssemblyPath, StringComparison.OrdinalIgnoreCase)
                    || previous.Configuration != snapshot.Configuration || previous.Type != snapshot.Type)
                    throw new InvalidOperationException("De actieve samenstelling, configuratie of het BOM-type is veranderd. De nieuwe stuklijst staat nu in beeld. Controleer deze en exporteer opnieuw.");
                var exportRows = SelectedRows(key).Where(r => !r.HasProblem).ToList();
                int problems = SelectedRows(key).Count(r => r.HasProblem);
                if (problems > 0 && MessageBox.Show(this,
                    problems + " componenten konden niet worden uitgelezen en staan niet in de export.\n" +
                    "De aantallen in de export kunnen daardoor te laag zijn. Toch exporteren?",
                    "Stuklijst per leverancier", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                {
                    status.Text = "Export geannuleerd.";
                    return;
                }
                string payload = SheetsPayload.Build(snapshot, exportRows);
                var progress = new Progress<string>(message => { if (!IsDisposed) status.Text = message; });
                string url = await new GoogleSheetsExporter().ExportAsync(
                    settings.GoogleClientFile, payload, progress, cancellation.Token);
                if (shutdown || IsDisposed) return;
                lastUrl = url;
                link.Visible = true;
                status.Text = "Export voltooid. Open het bestand via 'Laatste export openen'.";
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed) status.Text = "Google-aanmelding of export geannuleerd.";
            }
            catch (Exception error)
            {
                if (!IsDisposed)
                {
                    status.Text = "Export niet bevestigd.";
                    ShowError(error.Message);
                }
            }
            finally
            {
                if (ownsExportGate) ExportGate.Release();
                cancellation.Dispose();
                if (ReferenceEquals(exportCancellation, cancellation)) exportCancellation = null;
                busy = false;
                if (!IsDisposed) SetBusy(false);
            }
        }

        private void CopyClicked()
        {
            if (snapshot == null) return;
            try
            {
                string key = (supplier.SelectedItem as SupplierOption)?.Key;
                var rows = SelectedRows(key).Where(r => !r.HasProblem).ToList();
                var columns = settings.DisplayColumns
                    .Where(c => settings.Prices.Enabled || !AppSettings.PriceColumns.Contains(c)).ToList();
                if (snapshot.Type == BomType.Indented) columns.Insert(0, "Positie");
                var text = new System.Text.StringBuilder();
                text.AppendLine(string.Join("\t", columns));
                foreach (var row in rows)
                    text.AppendLine(string.Join("\t", columns.Select(c => Cell(row, c))));
                Clipboard.SetText(text.ToString());
                status.Text = rows.Count + " regels gekopieerd. Plak ze in een mail, Excel of Google Sheets.";
            }
            catch (Exception error) { ShowError("Kopiëren mislukt: " + error.Message); }
        }

        private static string Cell(BomRow row, string column)
        {
            string value;
            switch (column)
            {
                case "Positie": value = row.ItemNumber; break;
                case "Artikelnummer": value = row.PartNumber; break;
                case "Aantal": value = row.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture); break;
                case "Omschrijving": value = row.Description; break;
                case "Leverancier": value = BomRow.SupplierLabel(row.Supplier); break;
                case "Configuratie": value = row.Configuration; break;
                case "Materiaal": value = row.Material; break;
                case "Bestand": value = row.FileName; break;
                case "Stukprijs": value = PriceText.Format(row.UnitPrice, row.PriceCurrency); break;
                case "Totaal": value = PriceText.Format(row.LineTotal, row.PriceCurrency); break;
                default: value = ""; break;
            }
            // Tabs en regeleinden zouden de kolommen verschuiven.
            return (value ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        private void OpenSelected()
        {
            if (grid.CurrentRow == null)
            {
                ShowError("Selecteer eerst een regel in de stuklijst.");
                return;
            }
            OpenRowDocument(grid.CurrentRow.Index);
        }

        private void OpenRowDocument(int index)
        {
            if (snapshot == null || busy) return;
            if ((DateTime.UtcNow - lastOpen).TotalMilliseconds < 800) return;   // geen dubbele opdracht
            lastOpen = DateTime.UtcNow;
            string key = (supplier.SelectedItem as SupplierOption)?.Key;
            var displayed = BomSelection.WithAncestors(snapshot, key);
            if (index >= displayed.Count) return;
            var row = displayed[index];
            if (string.IsNullOrWhiteSpace(row.DocumentId))
            {
                ShowError(row.HasProblem
                    ? "Deze rode regel hoort niet bij één bestand. Wijs de regel aan voor de reden."
                    : "Bij deze regel is geen bestand bekend.");
                return;
            }
            try
            {
                status.Text = "Openen: " + row.FileName + "...";
                int type = row.IsAssembly ? (int)swDocumentTypes_e.swDocASSEMBLY : (int)swDocumentTypes_e.swDocPART;
                int errors = 0, warnings = 0;
                // Het bestand is meestal al geladen als deel van de samenstelling, maar zonder eigen venster.
                // OpenDoc6 geeft dan alleen het document terug; ActivateDoc3 maakt het venster zichtbaar.
                var opened = application.OpenDoc6(row.DocumentId, type, (int)swOpenDocOptions_e.swOpenDocOptions_Silent,
                    row.Configuration, ref errors, ref warnings) as ModelDoc2;
                if (opened == null)
                {
                    ShowError("Het bestand kon niet worden geopend (foutcode " + errors + "):\n" + row.DocumentId);
                    return;
                }
                int activateErrors = 0;
                object window = application.ActivateDoc3(row.DocumentId, false,
                    (int)swRebuildOnActivation_e.swDontRebuildActiveDoc, ref activateErrors);
                if (window == null)
                    window = application.ActivateDoc3(opened.GetTitle(), false,
                        (int)swRebuildOnActivation_e.swDontRebuildActiveDoc, ref activateErrors);
                if (window == null)
                    ShowError("Het bestand is geladen maar SOLIDWORKS opende geen venster (code " + activateErrors + "):\n" + row.DocumentId);
                else
                    status.Text = row.FileName + " geopend. Ga terug naar de samenstelling en klik Vernieuwen na wijzigingen.";
            }
            catch (Exception error) { ShowError(error.Message); }
        }

        private void FillPropertiesClicked()
        {
            if (busy) return;
            try
            {
                settings = SettingsStore.Load();
                var writer = new SwPropertyWriter(application);
                List<SwPropertyWriter.Pending> plan;
                UseWaitCursor = true;
                try { plan = writer.Plan(settings.Bom, true); }
                finally { UseWaitCursor = false; }
                if (plan.Count == 0)
                {
                    MessageBox.Show(this,
                        "Er zijn geen lege of afwijkende velden gevonden bij bestanden met een naam als 'Leverancier-artikelnummer'.\n\n" +
                        "Controleer de leverancierslijst bij Instellingen > Leveranciers.",
                        "Invullen vanuit bestandsnaam", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                var lines = plan.Take(15).Select(p => "• " + p.FileName + "  →  " +
                    string.Join(", ", p.Slots.Select(x => x.ToString())) + (p.ReadOnly ? "  (alleen-lezen, wordt overgeslagen)" : ""));
                string list = string.Join("\n", lines) + (plan.Count > 15 ? "\n… en " + (plan.Count - 15) + " meer." : "");
                int corrections = plan.Sum(p => p.Slots.Count(x => x.IsCorrection));
                if (corrections == 0)
                {
                    string message = plan.Count + " bestanden krijgen een ingevulde Custom Property:\n\n" + list +
                        "\n\nAlleen lege velden worden gevuld; bestaande waarden blijven staan. Doorgaan?";
                    if (MessageBox.Show(this, message, "Invullen vanuit bestandsnaam",
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                }
                else
                {
                    string message = plan.Count + " bestanden krijgen een ingevulde of gecorrigeerde Custom Property:\n\n" + list +
                        "\n\n" + corrections + " velden hebben nu een waarde die afwijkt van de bestandsnaam (oud → nieuw).\n\n" +
                        "Ja: lege velden invullen én afwijkende waarden corrigeren.\n" +
                        "Nee: alleen lege velden invullen.\n" +
                        "Annuleren: niets wijzigen.";
                    var choice = MessageBox.Show(this, message, "Invullen vanuit bestandsnaam",
                        MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                    if (choice == DialogResult.Cancel) return;
                    if (choice == DialogResult.No)
                    {
                        foreach (var p in plan) p.Slots.RemoveAll(x => x.IsCorrection);
                        plan = plan.Where(p => p.Slots.Count > 0).ToList();
                        if (plan.Count == 0) return;
                    }
                }
                var outcome = writer.Apply(plan, settings.Bom);
                string report = outcome.Written + " bestanden bijgewerkt.";
                if (outcome.Written > 0)
                {
                    var answer = MessageBox.Show(this,
                        outcome.Written + " bestanden zijn bijgewerkt. Wil je ze nu opslaan?",
                        "Invullen vanuit bestandsnaam", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (answer == DialogResult.Yes)
                    {
                        List<string> saveErrors;
                        UseWaitCursor = true;
                        try { saveErrors = SwPropertyWriter.Save(outcome.WrittenItems); }
                        finally { UseWaitCursor = false; }
                        report += "\n" + (outcome.Written - saveErrors.Count) + " bestanden opgeslagen.";
                        if (saveErrors.Count > 0)
                            outcome.Errors.Add("Niet opgeslagen: " + string.Join(", ", saveErrors.Take(10)));
                    }
                    else report += "\nNiet opgeslagen. Sla ze later op met Bestand > Alles opslaan.";
                }
                if (outcome.Skipped.Count > 0)
                    report += "\n\nOvergeslagen:\n" + string.Join("\n", outcome.Skipped.Take(10));
                if (outcome.Errors.Count > 0)
                    report += "\n\nFouten:\n" + string.Join("\n", outcome.Errors.Take(10));
                MessageBox.Show(this, report, "Invullen vanuit bestandsnaam", MessageBoxButtons.OK,
                    outcome.Errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
                RefreshForActiveAssembly();   // in een part geen melding over een samenstelling
            }
            catch (Exception error) { ShowError(error.Message); }
        }

        private void SetBusy(bool value)
        {
            fillProperties.Enabled = prices.Enabled = !value;
            refresh.Enabled = options.Enabled = supplier.Enabled = bomType.Enabled = !value;
            export.Enabled = !value && snapshot != null && snapshot.Rows.Count > 0;
            cancelExport.Enabled = value;
        }

        private void ShowError(string message)
        {
            MessageBox.Show(this, message, "Stuklijst per leverancier", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private sealed class SupplierOption
        {
            public SupplierOption(string key, string label) { Key = key; Label = label; }
            public string Key { get; }
            public string Label { get; }
            public override string ToString() { return Label; }
        }
    }
}
