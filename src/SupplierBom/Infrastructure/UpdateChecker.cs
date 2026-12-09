using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Net.Http;
using System.Threading.Tasks;
using SupplierBom.Core;

namespace SupplierBom.Infrastructure
{
    // Kijkt op GitHub of er een nieuwere release is. Fouten (geen internet, proxy, limiet) worden
    // stil genegeerd: de plugin moet altijd gewoon werken, ook zonder updatecontrole.
    internal static class UpdateChecker
    {
        public const string LatestApi = "https://api.github.com/repos/martenMonoz/SolidWorksSupplierBom/releases/latest";
        public const string LatestPage = "https://github.com/martenMonoz/SolidWorksSupplierBom/releases/latest";

        public sealed class Update
        {
            public string Tag;
            public string DownloadUrl;
        }

        private static Task<Update> pending;

        public static string InstalledVersion
        {
            get
            {
                string location = typeof(UpdateChecker).Assembly.Location;
                return FileVersionInfo.GetVersionInfo(location).FileVersion ?? "0.0.0.0";
            }
        }

        // Eén controle per SOLIDWORKS-sessie; alle panelen delen het resultaat.
        public static Task<Update> CheckAsync()
        {
            return pending ?? (pending = CheckCoreAsync());
        }

        private static async Task<Update> CheckCoreAsync()
        {
            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) })
                {
                    client.DefaultRequestHeaders.UserAgent.ParseAdd("SupplierBom-UpdateCheck");
                    client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
                    string body = await client.GetStringAsync(LatestApi).ConfigureAwait(false);
                    var release = Json.Deserialize(body);
                    string tag = Json.String(release, "tag_name");
                    if (!VersionCheck.IsNewer(tag, InstalledVersion)) return null;
                    string download = LatestPage;
                    object assets;
                    if (release.TryGetValue("assets", out assets) && assets is object[] list)
                    {
                        foreach (var item in list)
                        {
                            var asset = item as System.Collections.Generic.Dictionary<string, object>;
                            if (asset == null) continue;
                            string url = Json.String(asset, "browser_download_url");
                            if (url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) { download = url; break; }
                        }
                    }
                    return new Update { Tag = tag, DownloadUrl = download };
                }
            }
            catch
            {
                return null;
            }
        }
        // Hulpscript: wacht tot SOLIDWORKS dicht is, installeert (één UAC-vraag) en start SOLIDWORKS desgewenst opnieuw.
        private const string HelperScript = @"param([string]$Package, [string]$SolidWorks, [int]$Restart)
$log = Join-Path $Package 'update.log'
function Log($text) { Add-Content -LiteralPath $log -Value ((Get-Date -Format 's') + ' ' + $text) }
Add-Type -AssemblyName System.Windows.Forms
Log 'Wachten tot SOLIDWORKS gesloten is.'
while (Get-Process -Name SLDWORKS -ErrorAction SilentlyContinue) { Start-Sleep -Seconds 2 }
Start-Sleep -Seconds 2
Log 'Installeren.'
$ps = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
$sysnative = Join-Path $env:WINDIR 'Sysnative\WindowsPowerShell\v1.0\powershell.exe'
if (Test-Path -LiteralPath $sysnative) { $ps = $sysnative }
$install = Join-Path $Package 'Install.ps1'
$result = Join-Path $Package 'install-result.txt'
Remove-Item -LiteralPath $result -ErrorAction SilentlyContinue
$elevated = Join-Path $Package 'Installeren-Als-Beheerder.ps1'
try {
    Start-Process -FilePath $ps -Verb RunAs -Wait -WindowStyle Hidden -ArgumentList (""-NoProfile -ExecutionPolicy Bypass -File `""$elevated`"" -Package `""$Package`"""")
} catch {
    Log ('Installatie niet gestart: ' + $_)
    [System.Windows.Forms.MessageBox]::Show('De update is niet geïnstalleerd (geen toestemming gegeven). Klik opnieuw op Update in de plugin, of start INSTALLEREN.cmd in ' + $Package, 'Stuklijst per leverancier') | Out-Null
    exit 1
}
$outcome = if (Test-Path -LiteralPath $result) { (Get-Content -LiteralPath $result -Raw).Trim() } else { 'geen resultaat' }
Log ('Resultaat: ' + $outcome)
if ($outcome -ne 'OK') {
    [System.Windows.Forms.MessageBox]::Show('De update is mislukt: ' + $outcome + [Environment]::NewLine + 'Details: ' + $log, 'Stuklijst per leverancier') | Out-Null
    exit 1
}
if ($Restart -eq 1 -and $SolidWorks -and (Test-Path -LiteralPath $SolidWorks)) { Start-Process -FilePath $SolidWorks }
";

        // Draait als beheerder: voert Install.ps1 uit en schrijft het resultaat weg.
        private const string ElevatedScript = @"param([string]$Package)
$log = Join-Path $Package 'update.log'
$result = Join-Path $Package 'install-result.txt'
try {
    & (Join-Path $Package 'Install.ps1') *>&1 | Out-File -LiteralPath $log -Append -Encoding utf8
    'OK' | Set-Content -LiteralPath $result
} catch {
    $_.ToString() | Set-Content -LiteralPath $result
}
";

        // Downloadt en uitpakt het nieuwe pakket in %LOCALAPPDATA%; geeft de map terug.
        public static async Task<string> DownloadAsync(Update update)
        {
            if (update == null || !update.DownloadUrl.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Er is geen installatiepakket gevonden bij deze release.");
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SolidWorksSupplierBom", "update");
            string folder = Path.Combine(root, update.Tag);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            string zip = Path.Combine(root, update.Tag + ".zip");
            using (var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("SupplierBom-Update");
                byte[] bytes = await client.GetByteArrayAsync(update.DownloadUrl).ConfigureAwait(false);
                File.WriteAllBytes(zip, bytes);
            }
            ZipFile.ExtractToDirectory(zip, folder);
            File.Delete(zip);
            // Soms zit het pakket nog in een eigen submap.
            if (!File.Exists(Path.Combine(folder, "Install.ps1")))
            {
                foreach (string sub in Directory.GetDirectories(folder))
                    if (File.Exists(Path.Combine(sub, "Install.ps1"))) return sub;
                throw new InvalidOperationException("Het gedownloade pakket bevat geen Install.ps1.");
            }
            return folder;
        }

        // Start het hulpscript; dat installeert zodra SOLIDWORKS gesloten is.
        public static void ScheduleInstall(string package, bool restart)
        {
            string script = Path.Combine(package, "Update-Na-Afsluiten.ps1");
            File.WriteAllText(script, HelperScript, new UTF8Encoding(true));
            File.WriteAllText(Path.Combine(package, "Installeren-Als-Beheerder.ps1"), ElevatedScript, new UTF8Encoding(true));
            string solidWorks = "";
            try { solidWorks = Process.GetCurrentProcess().MainModule.FileName; } catch { }
            string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                @"System32\WindowsPowerShell\v1.0\powershell.exe");
            Process.Start(new ProcessStartInfo(ps,
                "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\" -Package \"" + package +
                "\" -SolidWorks \"" + solidWorks + "\" -Restart " + (restart ? "1" : "0"))
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = package
            });
        }
    }
}
