using System;
using System.Diagnostics;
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
    }
}
