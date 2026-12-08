using System.Drawing;
using System.Windows.Forms;
using SolidWorks.Interop.sldworks;

namespace SupplierBom.UI
{
    public sealed class BomForm : Form
    {
        private readonly BomPanel panel;
        private bool shutdown;

        public BomForm(SldWorks application)
        {
            Text = "Stuklijst per leverancier";
            Font = new Font("Segoe UI", 9);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1180, 680);
            MinimumSize = new Size(1000, 560);
            panel = new BomPanel(application, false) { Dock = DockStyle.Fill };
            Controls.Add(panel);
            Shown += delegate { panel.RefreshForActiveAssembly(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!shutdown && !panel.TryClose()) e.Cancel = true;
            };
        }

        public void Shutdown()
        {
            shutdown = true;
            panel.Shutdown();
            Close();
            Dispose();
        }
    }
}
