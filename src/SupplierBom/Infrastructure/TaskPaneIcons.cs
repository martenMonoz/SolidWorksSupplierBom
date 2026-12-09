using System;
using System.IO;

namespace SupplierBom.Infrastructure
{
    internal static class TaskPaneIcons
    {
        public static string[] GetPaths() { return GetPaths("TaskPane", "taskpane-icons-v0.6.2"); }

        public static string[] GetEquationPaths() { return GetPaths("Equations", "equations-icons-v0.10.0"); }

        private static string[] GetPaths(string prefix, string folder)
        {
            // Six indexed BMPs for the Task Pane DPI variants. The images travel
            // inside the DLL, so updating the add-in needs no separate asset install.
            int[] sizes = { 20, 32, 40, 64, 96, 128 };
            string directory = Path.Combine(SettingsStore.DirectoryPath, folder);
            Directory.CreateDirectory(directory);
            var paths = new string[sizes.Length];
            for (int i = 0; i < sizes.Length; i++)
            {
                string name = prefix + sizes[i] + ".bmp";
                string path = Path.Combine(directory, name);
                if (!File.Exists(path))
                {
                    string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try
                    {
                        using (var resource = typeof(TaskPaneIcons).Assembly
                            .GetManifestResourceStream("SupplierBom.Assets." + name))
                        {
                            if (resource == null)
                                throw new InvalidOperationException("Het taakvensterpictogram ontbreekt: " + name);
                            using (var output = File.Create(temporary)) resource.CopyTo(output);
                        }
                        try { File.Move(temporary, path); }
                        catch (IOException) when (File.Exists(path)) { }
                    }
                    finally
                    {
                        if (File.Exists(temporary)) File.Delete(temporary);
                    }
                }
                paths[i] = path;
            }
            return paths;
        }
    }
}
