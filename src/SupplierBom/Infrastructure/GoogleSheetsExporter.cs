using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SupplierBom.Infrastructure
{
    public sealed class GoogleSheetsExporter
    {
        public async Task<string> ExportAsync(string clientFile, string payload,
            IProgress<string> progress, CancellationToken cancellation)
        {
            var oauth = new GoogleOAuth(clientFile);
            progress.Report("Aanmelden bij Google...");
            string accessToken = await oauth.GetAccessTokenAsync(cancellation).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            progress.Report("Nieuw Google Sheets-bestand maken...");
            // One create request contains the sheets, values and formatting.
            // Do not automatically retry a create: a lost response may hide a successful creation.
            try
            {
                using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(120) })
                using (var request = new HttpRequestMessage(HttpMethod.Post,
                    "https://sheets.googleapis.com/v4/spreadsheets?fields=spreadsheetId,spreadsheetUrl"))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                    request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
                    using (var response = await client.SendAsync(request, cancellation).ConfigureAwait(false))
                    {
                        if (response.StatusCode == HttpStatusCode.Unauthorized)
                        {
                            oauth.ForgetLocalLogin();
                            throw new InvalidOperationException("Google heeft de aanmelding geweigerd. Probeer opnieuw om opnieuw aan te melden.");
                        }
                        if (!response.IsSuccessStatusCode)
                        {
                            int status = (int)response.StatusCode;
                            string message = status == 403
                                ? "Geen toegang tot Google Sheets. Controleer of de Sheets API aanstaat en of je organisatie de app toestaat."
                                : status == 429
                                ? "De Google API-limiet is bereikt. Wacht even voordat je opnieuw exporteert."
                                : "Google Sheets-export mislukt (HTTP " + status + ").";
                            if (status >= 500)
                                message += " Controleer Google Drive vóór een nieuwe poging; het bestand kan toch zijn aangemaakt.";
                            throw new InvalidOperationException(message);
                        }
                        var result = Json.Deserialize(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                        string id = Json.String(result, "spreadsheetId");
                        if (string.IsNullOrWhiteSpace(id))
                            throw new InvalidOperationException("Google heeft geen bestands-id teruggegeven. Controleer eerst je Google Drive.");
                        return "https://docs.google.com/spreadsheets/d/" + Uri.EscapeDataString(id) + "/edit";
                    }
                }
            }
            catch (Exception error) when (error is HttpRequestException || error is OperationCanceledException)
            {
                throw new InvalidOperationException(
                    "De verbinding met Google is onderbroken of geannuleerd. Het bestand kan al zijn aangemaakt. Controleer Google Drive voordat je opnieuw exporteert.", error);
            }
        }
    }
}
