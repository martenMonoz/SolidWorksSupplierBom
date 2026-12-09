using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SupplierBom.Core;
using SupplierBom.SolidWorks;

namespace SupplierBom.UI
{
    // Task Pane-tab met de vergelijkingen (Equations) en globale variabelen van het actieve document.
    // Bewerken gaat via de velden onder de lijst en de knop Toepassen, omdat toetsen als Enter
    // in de Task Pane niet altijd bij een cel in het raster aankomen.
    public sealed class EquationsPanel : UserControl
    {
        private readonly SldWorks application;
        private readonly Label heading = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
        private readonly Label status = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
        private readonly DataGridView grid = new DataGridView();
        private readonly Button refresh = new Button { Text = "Vernieuwen", AutoSize = true };
        private readonly Button addNew = new Button { Text = "Nieuwe variabele", AutoSize = true };
        private readonly Button delete = new Button { Text = "Verwijderen", AutoSize = true, Enabled = false };
        private readonly CheckBox onlyGlobals = new CheckBox { Text = "Alleen globale variabelen", AutoSize = true, Margin = new Padding(3, 7, 3, 3) };
        private readonly TextBox name = new TextBox { Dock = DockStyle.Fill, ReadOnly = true };
        private readonly TextBox expression = new TextBox { Dock = DockStyle.Fill };
        private readonly TextBox comment = new TextBox { Dock = DockStyle.Fill };
        private readonly Button apply = new Button { Text = "Toepassen", AutoSize = true, Enabled = false };
        private readonly Button cancel = new Button { Text = "Annuleren", AutoSize = true, Enabled = false };
        private readonly Timer delay = new Timer { Interval = 400 };
        private ModelDoc2 document;
        private string documentKey;
        private List<SwEquations.Row> rows = new List<SwEquations.Row>();
        private SwEquations.Row editing;      // geselecteerde regel, of null bij een nieuwe variabele
        private bool adding;
        private bool loadingFields;
        private bool dirty;
        private bool attached;
        private bool shutdown;
        private bool refreshQueued;
        private Font italicFont;

        public EquationsPanel(SldWorks application)
        {
            this.application = application;
            Font = new Font("Segoe UI", 9);
            AutoScaleMode = AutoScaleMode.Dpi;
            Size = new Size(360, 680);
            italicFont = new Font(Font, FontStyle.Italic);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(8), ColumnCount = 1, RowCount = 5 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
            heading.Font = new Font(Font, FontStyle.Bold);
            heading.Text = "Open een part of assembly.";
            layout.Controls.Add(heading, 0, 0);

            var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 4) };
            tools.Controls.Add(refresh);
            tools.Controls.Add(addNew);
            tools.Controls.Add(delete);
            tools.Controls.Add(onlyGlobals);
            layout.Controls.Add(tools, 0, 1);

            grid.Dock = DockStyle.Fill;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.AutoGenerateColumns = false;
            grid.RowHeadersVisible = false;
            grid.MultiSelect = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            grid.ScrollBars = ScrollBars.Both;
            grid.BackgroundColor = Color.White;
            grid.BorderStyle = BorderStyle.FixedSingle;
            AddColumn("Naam", 110);
            AddColumn("Uitdrukking", 120);
            AddColumn("Waarde", 70);
            AddColumn("Opmerking", 120);
            AddColumn("Soort", 60);
            layout.Controls.Add(grid, 0, 2);

            var editor = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 4, Margin = new Padding(0, 6, 0, 0) };
            editor.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            AddField(editor, 0, "Naam:", name);
            AddField(editor, 1, "Uitdrukking:", expression);
            AddField(editor, 2, "Opmerking:", comment);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0) };
            buttons.Controls.Add(apply);
            buttons.Controls.Add(cancel);
            editor.Controls.Add(buttons, 1, 3);
            layout.Controls.Add(editor, 0, 3);
            status.Padding = new Padding(0, 6, 0, 0);
            layout.Controls.Add(status, 0, 4);
            Controls.Add(layout);

            var menu = new ContextMenuStrip();
            var suppress = new ToolStripMenuItem("Onderdrukken", null, delegate { ToggleSuppression(); });
            menu.Items.Add(suppress);
            menu.Items.Add("Verwijderen", null, delegate { DeleteSelected(); });
            menu.Items.Add("Kopiëren", null, delegate { CopySelected(); });
            menu.Opening += (sender, e) =>
            {
                var row = SelectedRow();
                if (row == null) { e.Cancel = true; return; }
                suppress.Text = row.Suppressed ? "Activeren (niet meer onderdrukken)" : "Onderdrukken";
            };
            grid.ContextMenuStrip = menu;
            grid.CellMouseDown += (sender, e) =>
            {
                if (e.Button == MouseButtons.Right && e.RowIndex >= 0)
                    grid.CurrentCell = grid.Rows[e.RowIndex].Cells.Cast<DataGridViewCell>().First(c => c.Visible);
            };
            grid.SelectionChanged += delegate { SelectionChanged(); };
            grid.CellFormatting += (sender, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= grid.Rows.Count) return;
                var row = grid.Rows[e.RowIndex].DataBoundItem as SwEquations.Row;
                if (row == null) return;
                if (row.Suppressed) { e.CellStyle.ForeColor = Color.Gray; e.CellStyle.Font = italicFont; }
                else if (!row.Text.Valid) e.CellStyle.ForeColor = Color.Firebrick;
                else if (row.IsGlobal) e.CellStyle.ForeColor = Color.FromArgb(0, 55, 85);
            };

            refresh.Click += delegate { RefreshSafely(); };
            addNew.Click += delegate { StartAdding(); };
            delete.Click += delegate { DeleteSelected(); };
            onlyGlobals.CheckedChanged += delegate { ShowRows(); };
            apply.Click += delegate { ApplyClicked(); };
            cancel.Click += delegate { CancelEditing(); };
            foreach (var box in new[] { name, expression, comment })
            {
                box.TextChanged += delegate { if (!loadingFields) { dirty = true; UpdateEditButtons(); } };
                box.KeyDown += (sender, e) =>
                {
                    if (e.KeyCode == Keys.Enter) { e.Handled = e.SuppressKeyPress = true; ApplyClicked(); }
                    else if (e.KeyCode == Keys.Escape) { e.Handled = e.SuppressKeyPress = true; CancelEditing(); }
                };
            }
            delay.Tick += delegate { delay.Stop(); RefreshSafely(); };
            HandleCreated += delegate { Attach(); QueueRefresh(); };
            UpdateEditButtons();
        }

        private void AddColumn(string property, int width)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = property, HeaderText = property, DataPropertyName = property, Width = width,
                SortMode = DataGridViewColumnSortMode.NotSortable
            });
        }

        private static void AddField(TableLayoutPanel panel, int row, string label, TextBox box)
        {
            panel.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 6, 0) }, 0, row);
            panel.Controls.Add(box, 1, row);
        }

        private void Attach()
        {
            if (attached) return;
            try
            {
                application.ActiveModelDocChangeNotify += OnActiveDocumentChanged;
                attached = true;
            }
            catch { }
        }

        private int OnActiveDocumentChanged()
        {
            delay.Stop();
            delay.Start();
            return 0;
        }

        public void QueueRefresh()
        {
            if (shutdown || IsDisposed || Disposing || refreshQueued || !IsHandleCreated) return;
            refreshQueued = true;
            try
            {
                BeginInvoke((Action)(() =>
                {
                    refreshQueued = false;
                    if (!shutdown && !IsDisposed) RefreshSafely();
                }));
            }
            catch (InvalidOperationException) { refreshQueued = false; }
        }

        private void RefreshSafely()
        {
            try { LoadActiveDocument(); }
            catch (Exception error)
            {
                rows = new List<SwEquations.Row>();
                ShowRows();
                ShowError(error.Message);
            }
        }

        private static string KeyOf(ModelDoc2 model)
        {
            if (model == null) return null;
            try
            {
                string path = model.GetPathName();
                return string.IsNullOrEmpty(path) ? "titel:" + model.GetTitle() : path;
            }
            catch { return null; }
        }

        private void LoadActiveDocument()
        {
            var active = application.ActiveDoc as ModelDoc2;
            string key = KeyOf(active);
            bool sameDocument = key != null && string.Equals(key, documentKey, StringComparison.OrdinalIgnoreCase);
            document = null;
            documentKey = null;
            if (active == null)
            {
                heading.Text = "Open een part of assembly.";
                rows = new List<SwEquations.Row>();
                ClearEditor();
                ShowRows();
                status.Text = "";
                return;
            }
            int type = active.GetType();
            if (type != (int)swDocumentTypes_e.swDocPART && type != (int)swDocumentTypes_e.swDocASSEMBLY)
            {
                heading.Text = active.GetTitle();
                rows = new List<SwEquations.Row>();
                ClearEditor();
                ShowRows();
                status.ForeColor = SystemColors.ControlText;
                status.Text = "Vergelijkingen worden getoond voor parts en assemblies.";
                return;
            }
            document = active;
            documentKey = key;
            string configuration = "";
            try { configuration = ((Configuration)active.GetActiveConfiguration())?.Name ?? ""; } catch { }
            heading.Text = active.GetTitle() + (configuration.Length > 0 ? "  [" + configuration + "]" : "");
            rows = SwEquations.Read(active);
            int keepIndex = -1;
            if (!sameDocument) ClearEditor();
            else if (editing != null)
            {
                var current = rows.FirstOrDefault(r => r.Index == editing.Index && r.Raw == editing.Raw);
                if (current != null) { keepIndex = current.Index; if (dirty) editing = current; }
                else if (dirty) ClearEditor();
            }
            ShowRows(keepIndex);
            int globals = rows.Count(r => r.IsGlobal);
            status.ForeColor = SystemColors.ControlText;
            status.Text = rows.Count == 0
                ? "Geen vergelijkingen in dit document. Klik Nieuwe variabele om er een toe te voegen."
                : rows.Count + " vergelijking(en), waarvan " + globals + " globale variabele(n). Waarden in de eenheden van het document.";
        }

        private void ShowRows(int selectIndex = -1)
        {
            if (selectIndex < 0 && editing != null && !adding) selectIndex = editing.Index;
            var visible = onlyGlobals.Checked ? rows.Where(r => r.IsGlobal).ToList() : rows;
            loadingFields = true;
            try
            {
                grid.DataSource = null;
                grid.DataSource = visible;
                grid.ClearSelection();
                if (selectIndex >= 0)
                {
                    for (int i = 0; i < grid.Rows.Count; i++)
                    {
                        if (((SwEquations.Row)grid.Rows[i].DataBoundItem).Index != selectIndex) continue;
                        grid.CurrentCell = grid.Rows[i].Cells[0];
                        grid.Rows[i].Selected = true;
                        break;
                    }
                }
            }
            finally { loadingFields = false; }
            if (!dirty) SelectionChanged();
            UpdateEditButtons();
        }

        private SwEquations.Row SelectedRow()
        {
            return grid.SelectedRows.Count == 0 ? null : grid.SelectedRows[0].DataBoundItem as SwEquations.Row;
        }

        private void SelectionChanged()
        {
            if (loadingFields) return;
            var row = SelectedRow();
            if (dirty && (adding || editing != null) && row != editing)
            {
                // Niet stilletjes een onafgemaakte wijziging weggooien.
                if (MessageBox.Show(this, "De wijziging in het bewerkveld is nog niet toegepast. Weggooien?", "Vergelijkingen",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    ReselectEditing();
                    return;
                }
            }
            adding = false;
            editing = row;
            LoadFields(row);
        }

        private void ReselectEditing()
        {
            loadingFields = true;
            try
            {
                grid.ClearSelection();
                if (editing == null) return;
                foreach (DataGridViewRow gridRow in grid.Rows)
                {
                    if (gridRow.DataBoundItem != editing) continue;
                    gridRow.Selected = true;
                    break;
                }
            }
            finally { loadingFields = false; }
        }

        private void LoadFields(SwEquations.Row row)
        {
            loadingFields = true;
            try
            {
                name.ReadOnly = true;
                name.Text = row == null ? "" : row.Text.Name;
                expression.Text = row == null ? "" : row.Uitdrukking;
                comment.Text = row == null ? "" : row.Text.Comment;
                dirty = false;
            }
            finally { loadingFields = false; }
            UpdateEditButtons();
        }

        private void ClearEditor()
        {
            adding = false;
            editing = null;
            LoadFields(null);
        }

        private void StartAdding()
        {
            if (document == null) { RefreshSafely(); if (document == null) return; }
            loadingFields = true;
            try
            {
                grid.ClearSelection();
                adding = true;
                editing = null;
                name.ReadOnly = false;
                name.Text = "";
                expression.Text = "";
                comment.Text = "";
                dirty = false;
            }
            finally { loadingFields = false; }
            UpdateEditButtons();
            status.ForeColor = SystemColors.ControlText;
            status.Text = "Vul een naam en een waarde in, bijvoorbeeld Lengte en 500mm, en klik Toepassen.";
            name.Focus();
        }

        private void CancelEditing()
        {
            if (adding) ClearEditor();
            else LoadFields(editing);
        }

        private void UpdateEditButtons()
        {
            bool editable = document != null && (adding || (editing != null && editing.Text.Valid));
            expression.Enabled = comment.Enabled = editable;
            apply.Enabled = editable && (dirty || adding);
            cancel.Enabled = adding || dirty;
            delete.Enabled = document != null && !adding && SelectedRow() != null;
            addNew.Enabled = document != null || application.ActiveDoc != null;
        }

        private bool EnsureSameDocument()
        {
            if (document != null && documentKey != null &&
                string.Equals(KeyOf(application.ActiveDoc as ModelDoc2), documentKey, StringComparison.OrdinalIgnoreCase)) return true;
            ShowError("Een ander document is actief geworden. De lijst is vernieuwd; probeer het opnieuw.");
            RefreshSafely();
            return false;
        }

        private void ApplyClicked()
        {
            if (!apply.Enabled) return;
            if (!EnsureSameDocument()) return;
            var known = rows.Select(r => r.Text.Name).ToList();
            string typed = EquationText.NormalizeExpression(expression.Text, known);
            string problem = EquationText.ValidateExpression(typed);
            if (adding && problem == null) problem = EquationText.ValidateGlobalName(name.Text);
            if (problem != null) { ShowError(problem); return; }
            try
            {
                if (adding)
                {
                    string newName = name.Text.Trim();
                    if (rows.Any(r => r.IsGlobal && string.Equals(r.Text.Name, newName, StringComparison.OrdinalIgnoreCase)))
                    {
                        ShowError("Er bestaat al een globale variabele \"" + newName + "\".");
                        return;
                    }
                    string equation = EquationText.Compose(EquationText.Quote(newName), typed, comment.Text);
                    try { SwEquations.Add(document, equation); }
                    catch (Exception failure) { ShowError(failure.Message + Hint(typed, known)); return; }
                    adding = false;
                    dirty = false;
                    editing = null;
                    RefreshSafely();
                    var added = rows.LastOrDefault(r => string.Equals(r.Text.Name, newName, StringComparison.Ordinal));
                    if (added != null) { editing = added; ShowRows(added.Index); }
                    status.ForeColor = SystemColors.ControlText;
                    status.Text = "\"" + newName + "\" toegevoegd" + Evaluated(added) + ". Sla het document op om dit te bewaren.";
                    return;
                }
                var row = editing;
                string changed = EquationText.Compose(row.Text.Left, typed, comment.Text);
                string result = SwEquations.Change(document, row.Index, row.Raw, changed);
                int select = row.Index;
                dirty = false;
                RefreshSafely();
                ShowRows(select);
                var updated = rows.FirstOrDefault(r => r.Index == select);
                editing = updated;
                LoadFields(updated);
                bool accepted = result != null &&
                    (!string.Equals(result, row.Raw, StringComparison.Ordinal) || string.Equals(changed, row.Raw, StringComparison.Ordinal));
                status.ForeColor = accepted ? SystemColors.ControlText : Color.Firebrick;
                status.Text = accepted
                    ? row.Text.Name + " bijgewerkt" + Evaluated(updated) + ". Sla het document op om dit te bewaren."
                    : "SOLIDWORKS heeft de wijziging niet overgenomen:\n" + changed + Hint(typed, known);
            }
            catch (Exception error) { ShowError(error.Message); }
        }

        private static string Hint(string typed, IEnumerable<string> known)
        {
            var unknown = EquationText.UnknownReferences(typed, known);
            return unknown.Count == 0 ? "" : "\nOnbekende naam: \"" + string.Join("\", \"", unknown) + "\".";
        }

        private static string Evaluated(SwEquations.Row row)
        {
            return row == null || !row.Value.HasValue ? "" : " (waarde " + row.Waarde + ")";
        }

        private void DeleteSelected()
        {
            var row = SelectedRow();
            if (row == null || !EnsureSameDocument()) return;
            string question = "Vergelijking verwijderen?\n\n" + row.Raw +
                (row.IsGlobal ? "\n\nLet op: vergelijkingen die deze globale variabele gebruiken, geven daarna een fout." : "");
            if (MessageBox.Show(this, question, "Vergelijkingen", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            try
            {
                SwEquations.Delete(document, row.Index, row.Raw);
                ClearEditor();
                RefreshSafely();
                status.Text = row.Text.Name + " verwijderd. Sla het document op om dit te bewaren.";
            }
            catch (Exception error) { ShowError(error.Message); }
        }

        private void ToggleSuppression()
        {
            var row = SelectedRow();
            if (row == null || !EnsureSameDocument()) return;
            try
            {
                SwEquations.SetSuppressed(document, row.Index, row.Raw, !row.Suppressed);
                RefreshSafely();
                ShowRows(row.Index);
                status.Text = row.Text.Name + (row.Suppressed ? " weer actief." : " onderdrukt.") + " Sla het document op om dit te bewaren.";
            }
            catch (Exception error) { ShowError(error.Message); }
        }

        private void CopySelected()
        {
            var row = SelectedRow();
            if (row == null) return;
            try { Clipboard.SetText(row.Raw); status.Text = "Vergelijking gekopieerd."; }
            catch (Exception error) { ShowError(error.Message); }
        }

        private void ShowError(string message)
        {
            status.ForeColor = Color.Firebrick;
            status.Text = message;
        }

        public void Shutdown()
        {
            shutdown = true;
            Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                shutdown = true;
                if (attached)
                {
                    try { application.ActiveModelDocChangeNotify -= OnActiveDocumentChanged; } catch { }
                    attached = false;
                }
                delay.Stop();
                delay.Dispose();
                italicFont?.Dispose();
                italicFont = null;
                document = null;
            }
            base.Dispose(disposing);
        }
    }
}
