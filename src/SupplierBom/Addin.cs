using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SolidWorks.Interop.swpublished;
using SupplierBom.Infrastructure;
using SupplierBom.SolidWorks;
using SupplierBom.UI;

namespace SupplierBom
{
    [ComVisible(true)]
    [Guid("6B4C9932-54AC-46AC-8252-47E17C273F8C")]
    [InterfaceType(ComInterfaceType.InterfaceIsIDispatch)]
    public interface IAddinCommands
    {
        [DispId(1)] void ShowBom();
        [DispId(2)] int CanShowBom();
        [DispId(3)] void ShowTaskPane();
        [DispId(4)] int CanShowTaskPane();
        [DispId(5)] void ShowEquations();
        [DispId(6)] int CanShowEquations();
    }

    [ComVisible(true)]
    [Guid("9772AB80-2B94-4A78-A5CD-C70C6D831F9E")]
    [ProgId("SupplierBom.SolidWorksAddin")]
    [ClassInterface(ClassInterfaceType.None)]
    [ComDefaultInterface(typeof(IAddinCommands))]
    public sealed class Addin : ISwAddin, IAddinCommands
    {
        private const int LegacyGroupId = 418021;
        private const int GroupId = 418022;
        private const int CommandId = 1;
        private const int TaskPaneCommandId = 2;
        private const int EquationsCommandId = 3;
        private SldWorks application;
        private CommandManager manager;
        private BomForm window;
        private TaskpaneView taskPane;
        private BomPanel taskPanePanel;
        private TaskpaneView equationsPane;
        private EquationsPanel equationsPanel;
        private AutoPropertyFiller autoFiller;

        public bool ConnectToSW(object thisSW, int cookie)
        {
            try
            {
                application = (SldWorks)thisSW;
                if (!application.SetAddinCallbackInfo2(0, this, cookie))
                    throw new InvalidOperationException("SOLIDWORKS kon de menuacties niet registreren.");
                manager = application.GetCommandManager(cookie);
                // A changed command definition gets a new group ID.
                try { manager.RemoveCommandGroup(LegacyGroupId); }
                catch (COMException) { }
                object previousIds;
                bool known = manager.GetGroupDataFromRegistry(GroupId, out previousIds);
                var ids = previousIds as int[];
                bool changed = !known || ids == null || !ids.SequenceEqual(new[] { CommandId, TaskPaneCommandId, EquationsCommandId });
                int errors = 0;
                var group = manager.CreateCommandGroup2(GroupId, "Stuklijst per leverancier",
                    "Stuklijst groeperen en exporteren", "Stuklijst per leverancier", -1, changed, ref errors);
                if (group == null)
                    throw new InvalidOperationException("SOLIDWORKS kon het menu niet maken. Code: " + errors);
                int item = group.AddCommandItem2("Stuklijst openen", -1,
                    "Toon artikelen per leverancier en exporteer naar Google Sheets",
                    "Stuklijst openen", -1, nameof(ShowBom), nameof(CanShowBom), CommandId,
                    (int)swCommandItemType_e.swMenuItem);
                if (item < 0) throw new InvalidOperationException("Het stuklijstmenu kon niet worden toegevoegd.");
                int paneItem = group.AddCommandItem2("Taakvenster tonen", -1,
                    "Toon de leveranciersstuklijst als tab in de Task Pane",
                    "Taakvenster tonen", -1, nameof(ShowTaskPane), nameof(CanShowTaskPane), TaskPaneCommandId,
                    (int)swCommandItemType_e.swMenuItem);
                if (paneItem < 0) throw new InvalidOperationException("Het taakvenstermenu kon niet worden toegevoegd.");
                int equationsItem = group.AddCommandItem2("Vergelijkingen tonen", -1,
                    "Toon de vergelijkingen en globale variabelen als tab in de Task Pane",
                    "Vergelijkingen tonen", -1, nameof(ShowEquations), nameof(CanShowEquations), EquationsCommandId,
                    (int)swCommandItemType_e.swMenuItem);
                if (equationsItem < 0) throw new InvalidOperationException("Het vergelijkingenmenu kon niet worden toegevoegd.");
                group.HasMenu = true;
                group.HasToolbar = false;
                group.Activate();
                try
                {
                    autoFiller = new AutoPropertyFiller(application);
                    autoFiller.Attach();
                }
                catch { autoFiller = null; }   // Automatisch invullen is een extraatje; nooit het laden blokkeren.
                try { EnsureTaskPane(); }
                catch (Exception error)
                {
                    MessageBox.Show("Het taakvenster kon niet worden geladen:\n" + error.Message +
                        "\nOpen Tools > Stuklijst per leverancier > Taakvenster tonen om opnieuw te proberen.",
                        "Taakvenster", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                try { EnsureEquationsPane(); }
                catch (Exception error)
                {
                    MessageBox.Show("De tab Vergelijkingen kon niet worden geladen:\n" + error.Message +
                        "\nOpen Tools > Stuklijst per leverancier > Vergelijkingen tonen om opnieuw te proberen.",
                        "Vergelijkingen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                // Prijzen op de achtergrond bijwerken; SOLIDWORKS wacht hier niet op.
                try { PriceService.RefreshOnStartup(); }
                catch { }
                return true;
            }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, "SupplierBom laden", MessageBoxButtons.OK, MessageBoxIcon.Error);
                DisconnectFromSW();
                return false;
            }
        }

        public bool DisconnectFromSW()
        {
            try
            {
                window?.Shutdown();
            }
            catch { /* Never prevent SolidWorks from unloading an add-in. */ }
            window = null;
            try { autoFiller?.Dispose(); }
            catch { }
            autoFiller = null;
            DeleteTaskPane();
            DeleteEquationsPane();
            try { manager?.RemoveCommandGroup(GroupId); }
            catch { }
            manager = null;
            application = null;
            return true;
        }

        public int CanShowBom()
        {
            try
            {
                var document = application?.ActiveDoc as ModelDoc2;
                return document != null && document.GetType() == (int)swDocumentTypes_e.swDocASSEMBLY ? 1 : 0;
            }
            catch { return 0; }
        }

        public int CanShowTaskPane() { return application == null ? 0 : 1; }

        public void ShowTaskPane()
        {
            try
            {
                EnsureTaskPane();
                taskPane.ShowView();
                taskPanePanel.QueueRefreshForActiveAssembly();
            }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, "Taakvenster openen",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void EnsureTaskPane()
        {
            if (taskPane != null && taskPanePanel != null && !taskPanePanel.IsDisposed) return;
            DeleteTaskPane();
            try
            {
                taskPane = application.CreateTaskpaneView3(TaskPaneIcons.GetPaths(), "Stuklijst per leverancier");
                if (taskPane == null)
                    throw new InvalidOperationException("SOLIDWORKS kon de Task Pane-tab niet maken.");
                taskPanePanel = new BomPanel(application, true) { Dock = DockStyle.Fill };
                taskPanePanel.CreateControl();
                if (!taskPane.DisplayWindowFromHandlex64(taskPanePanel.Handle.ToInt64()))
                    throw new InvalidOperationException("SOLIDWORKS kon de stuklijst niet in de Task Pane plaatsen.");
                taskPane.TaskPaneActivateNotify += OnTaskPaneActivated;
            }
            catch
            {
                DeleteTaskPane();
                throw;
            }
        }

        private int OnTaskPaneActivated()
        {
            taskPanePanel?.QueueRefreshForActiveAssembly();
            return 0;
        }

        private void DeleteTaskPane()
        {
            var oldPane = taskPane;
            var oldPanel = taskPanePanel;
            taskPane = null;
            taskPanePanel = null;
            if (oldPane != null)
            {
                try { oldPane.TaskPaneActivateNotify -= OnTaskPaneActivated; }
                catch { }
            }
            try { oldPanel?.Shutdown(); }
            catch { }
            if (oldPane != null)
            {
                try { oldPane.DeleteView(); }
                catch { }
            }
        }

        public int CanShowEquations() { return application == null ? 0 : 1; }

        public void ShowEquations()
        {
            try
            {
                EnsureEquationsPane();
                equationsPane.ShowView();
                equationsPanel.QueueRefresh();
            }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, "Vergelijkingen tonen", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void EnsureEquationsPane()
        {
            if (equationsPane != null && equationsPanel != null && !equationsPanel.IsDisposed) return;
            DeleteEquationsPane();
            try
            {
                equationsPane = application.CreateTaskpaneView3(TaskPaneIcons.GetEquationPaths(), "Vergelijkingen (Equations)");
                if (equationsPane == null)
                    throw new InvalidOperationException("SOLIDWORKS kon de Task Pane-tab Vergelijkingen niet maken.");
                equationsPanel = new EquationsPanel(application) { Dock = DockStyle.Fill };
                equationsPanel.CreateControl();
                if (!equationsPane.DisplayWindowFromHandlex64(equationsPanel.Handle.ToInt64()))
                    throw new InvalidOperationException("SOLIDWORKS kon de vergelijkingen niet in de Task Pane plaatsen.");
                equationsPane.TaskPaneActivateNotify += OnEquationsPaneActivated;
            }
            catch
            {
                DeleteEquationsPane();
                throw;
            }
        }

        private int OnEquationsPaneActivated()
        {
            equationsPanel?.QueueRefresh();
            return 0;
        }

        private void DeleteEquationsPane()
        {
            var oldPane = equationsPane;
            var oldPanel = equationsPanel;
            equationsPane = null;
            equationsPanel = null;
            if (oldPane != null)
            {
                try { oldPane.TaskPaneActivateNotify -= OnEquationsPaneActivated; }
                catch { }
            }
            try { oldPanel?.Shutdown(); }
            catch { }
            if (oldPane != null)
            {
                try { oldPane.DeleteView(); }
                catch { }
            }
        }

        public void ShowBom()
        {
            try
            {
                if (window == null || window.IsDisposed)
                {
                    window = new BomForm(application);
                    var frame = (Frame)application.Frame();
                    window.Show(new WindowOwner(new IntPtr(frame.GetHWndx64())));
                }
                else
                {
                    window.Show();
                    window.Activate();
                }
            }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, "Stuklijst openen", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private sealed class WindowOwner : IWin32Window
        {
            public WindowOwner(IntPtr handle) { Handle = handle; }
            public IntPtr Handle { get; }
        }

        [ComRegisterFunction]
        public static void Register(Type type)
        {
            using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var key = machine.CreateSubKey(@"SOFTWARE\SOLIDWORKS\Addins\{" + type.GUID + "}"))
            {
                key.SetValue("", 0, RegistryValueKind.DWord);
                key.SetValue("Title", "Stuklijst per leverancier");
                key.SetValue("Description", "Leveranciersstuklijst met Google Sheets-export");
            }
            // Startup remains a per-user choice in Tools > Add-Ins.
        }

        [ComUnregisterFunction]
        public static void Unregister(Type type)
        {
            using (var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                machine.DeleteSubKeyTree(@"SOFTWARE\SOLIDWORKS\Addins\{" + type.GUID + "}", false);
            using (var current = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
                current.DeleteSubKeyTree(@"SOFTWARE\SOLIDWORKS\AddInsStartup\{" + type.GUID + "}", false);
        }
    }
}
