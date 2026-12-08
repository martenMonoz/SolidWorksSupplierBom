using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using System.Web.Script.Serialization;

namespace SupplierBom.Infrastructure
{
    // Desktop OAuth with PKCE and a random, loopback-only port.
    // No external packages are loaded into SolidWorks' shared .NET AppDomain.
    public sealed class GoogleOAuth
    {
        public const string Scope = "https://www.googleapis.com/auth/drive.file";
        private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
        private readonly string clientId;
        private readonly string clientSecret;
        private readonly string tokenPath;

        public GoogleOAuth(string clientFile)
        {
            if (string.IsNullOrWhiteSpace(clientFile) || !File.Exists(clientFile))
                throw new InvalidOperationException("Kies bij Instellingen het OAuth-clientbestand van Google (type Desktop-app).");
            var root = Json.Deserialize(File.ReadAllText(clientFile, Encoding.UTF8));
            object installedValue;
            var installed = root.TryGetValue("installed", out installedValue)
                ? installedValue as Dictionary<string, object> : null;
            if (installed == null)
                throw new InvalidOperationException("Dit is geen OAuth-clientbestand voor een Desktop-app. Maak een Desktop-app-client aan in Google Cloud.");
            clientId = Json.String(installed, "client_id");
            clientSecret = Json.String(installed, "client_secret");
            if (!clientId.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal))
                throw new InvalidOperationException("Het Google OAuth-client-id is ongeldig.");
            using (var sha = SHA256.Create())
            {
                string key = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(clientId + "\n" + Scope)))
                    .Replace("-", "").ToLowerInvariant();
                tokenPath = Path.Combine(SettingsStore.DirectoryPath, "tokens", key + ".dpapi");
            }
        }

        public void ForgetLocalLogin()
        {
            if (File.Exists(tokenPath)) File.Delete(tokenPath);
        }

        public async Task<string> GetAccessTokenAsync(CancellationToken cancellation)
        {
            string refreshToken = LoadRefreshToken();
            if (refreshToken != null)
            {
                var result = await RequestTokenAsync(new Dictionary<string, string>
                {
                    ["client_id"] = clientId, ["client_secret"] = clientSecret,
                    ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken
                }, cancellation).ConfigureAwait(false);
                if (Json.String(result, "error") == "invalid_grant")
                    ForgetLocalLogin();
                else
                    return ValidateToken(result);
            }
            return await AuthorizeAsync(cancellation).ConfigureAwait(false);
        }

        private async Task<string> AuthorizeAsync(CancellationToken cancellation)
        {
            string verifier = RandomUrlToken(32);
            string state = RandomUrlToken(32);
            string challenge;
            using (var sha = SHA256.Create())
                challenge = Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            string redirect = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/";
            try
            {
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                {
                    timeout.CancelAfter(TimeSpan.FromMinutes(3));
                    string authorization = "https://accounts.google.com/o/oauth2/v2/auth?" + Query(
                        new Dictionary<string, string>
                        {
                            ["client_id"] = clientId, ["redirect_uri"] = redirect,
                            ["response_type"] = "code", ["scope"] = Scope, ["state"] = state,
                            ["code_challenge"] = challenge, ["code_challenge_method"] = "S256",
                            ["access_type"] = "offline", ["prompt"] = "consent select_account"
                        });
                    Process.Start(new ProcessStartInfo(authorization) { UseShellExecute = true });
                    string code;
                    using (timeout.Token.Register(() => listener.Stop()))
                    {
                        try
                        {
                            code = await WaitForCodeAsync(listener, redirect, state, timeout.Token).ConfigureAwait(false);
                        }
                        catch (Exception error) when (timeout.IsCancellationRequested)
                        {
                            if (cancellation.IsCancellationRequested) throw new OperationCanceledException(cancellation);
                            throw new TimeoutException("Google-aanmelding duurde langer dan drie minuten. Probeer opnieuw.", error);
                        }
                    }
                    var tokens = await RequestTokenAsync(new Dictionary<string, string>
                    {
                        ["client_id"] = clientId, ["client_secret"] = clientSecret,
                        ["redirect_uri"] = redirect, ["code"] = code, ["code_verifier"] = verifier,
                        ["grant_type"] = "authorization_code"
                    }, cancellation).ConfigureAwait(false);
                    string accessToken = ValidateToken(tokens);
                    string refreshToken = Json.String(tokens, "refresh_token");
                    if (refreshToken.Length == 0)
                        throw new InvalidOperationException("Google heeft geen hernieuwbare aanmelding afgegeven. Trek de app-toegang in bij Google en meld opnieuw aan.");
                    SaveRefreshToken(refreshToken);
                    return accessToken;
                }
            }
            finally { listener.Stop(); }
        }

        private static async Task<string> WaitForCodeAsync(TcpListener listener, string redirect,
            string state, CancellationToken cancellation)
        {
            while (true)
            {
                cancellation.ThrowIfCancellationRequested();
                using (var client = await listener.AcceptTcpClientAsync().ConfigureAwait(false))
                using (cancellation.Register(() => client.Close()))
                using (var stream = client.GetStream())
                {
                    string headers = await ReadHeadersAsync(stream, cancellation).ConfigureAwait(false);
                    string[] first = headers.Split(new[] { "\r\n" }, StringSplitOptions.None)[0].Split(' ');
                    Uri uri;
                    if (first.Length < 3 || first[0] != "GET" || !first[1].StartsWith("/", StringComparison.Ordinal)
                        || !Uri.TryCreate(redirect.TrimEnd('/') + first[1], UriKind.Absolute, out uri)
                        || uri.AbsolutePath != "/")
                    {
                        await RespondAsync(stream, false, cancellation).ConfigureAwait(false);
                        continue;
                    }
                    var query = HttpUtility.ParseQueryString(uri.Query);
                    bool valid = ConstantEquals(state, query["state"]);
                    string code = query["code"];
                    bool success = valid && !string.IsNullOrEmpty(code) && query["error"] == null;
                    await RespondAsync(stream, success, cancellation).ConfigureAwait(false);
                    if (!valid) continue;
                    if (query["error"] != null)
                        throw new OperationCanceledException("Google-aanmelding is geweigerd of geannuleerd.");
                    if (success) return code;
                }
            }
        }

        private static async Task<string> ReadHeadersAsync(NetworkStream stream, CancellationToken cancellation)
        {
            var buffer = new byte[1024];
            var text = new StringBuilder();
            while (text.Length < 16384)
            {
                int count = await stream.ReadAsync(buffer, 0, buffer.Length, cancellation).ConfigureAwait(false);
                if (count == 0) break;
                text.Append(Encoding.ASCII.GetString(buffer, 0, count));
                if (text.ToString().Contains("\r\n\r\n")) return text.ToString();
            }
            return "";
        }

        private static async Task RespondAsync(NetworkStream stream, bool success, CancellationToken cancellation)
        {
            string body = "<!doctype html><html lang=\"nl\"><meta charset=\"utf-8\"><title>SupplierBom</title>" +
                "<body><h1>" + (success ? "Aanmelding ontvangen" : "Aanmelding niet voltooid") +
                "</h1><p>Sluit dit venster en keer terug naar SOLIDWORKS.</p></body></html>";
            byte[] content = Encoding.UTF8.GetBytes(body);
            byte[] header = Encoding.ASCII.GetBytes(
                "HTTP/1.1 " + (success ? "200 OK" : "400 Bad Request") +
                "\r\nContent-Type: text/html; charset=utf-8\r\nCache-Control: no-store\r\n" +
                "Content-Security-Policy: default-src 'none'; frame-ancestors 'none'\r\n" +
                "Connection: close\r\nContent-Length: " + content.Length + "\r\n\r\n");
            await stream.WriteAsync(header, 0, header.Length, cancellation).ConfigureAwait(false);
            await stream.WriteAsync(content, 0, content.Length, cancellation).ConfigureAwait(false);
        }

        private static async Task<Dictionary<string, object>> RequestTokenAsync(
            Dictionary<string, string> form, CancellationToken cancellation)
        {
            using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) })
            using (var content = new FormUrlEncodedContent(form))
            using (var response = await client.PostAsync(TokenEndpoint, content, cancellation).ConfigureAwait(false))
            {
                string text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                Dictionary<string, object> value;
                try { value = Json.Deserialize(text); }
                catch (Exception error)
                {
                    throw new InvalidOperationException("Google gaf een onleesbaar antwoord bij de aanmelding.", error);
                }
                if (!response.IsSuccessStatusCode && Json.String(value, "error") != "invalid_grant")
                    throw new InvalidOperationException("Google-aanmelding mislukt (HTTP " +
                        (int)response.StatusCode + "). Controleer het OAuth-project en de toegestane gebruikers.");
                return value;
            }
        }

        private static string ValidateToken(Dictionary<string, object> value)
        {
            string access = Json.String(value, "access_token");
            if (access.Length == 0)
                throw new InvalidOperationException("Google heeft geen geldig toegangstoken afgegeven. Meld opnieuw aan.");
            return access;
        }

        private string LoadRefreshToken()
        {
            if (!File.Exists(tokenPath)) return null;
            try
            {
                byte[] plain = ProtectedData.Unprotect(File.ReadAllBytes(tokenPath), null, DataProtectionScope.CurrentUser);
                string token = Encoding.UTF8.GetString(plain);
                Array.Clear(plain, 0, plain.Length);
                return token.Length == 0 ? null : token;
            }
            catch (CryptographicException)
            {
                ForgetLocalLogin();
                return null;
            }
        }

        private void SaveRefreshToken(string token)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(tokenPath));
            byte[] plain = Encoding.UTF8.GetBytes(token);
            byte[] encrypted;
            try { encrypted = ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser); }
            finally { Array.Clear(plain, 0, plain.Length); }
            string temporary = tokenPath + ".tmp";
            File.WriteAllBytes(temporary, encrypted);
            if (File.Exists(tokenPath)) File.Replace(temporary, tokenPath, null);
            else File.Move(temporary, tokenPath);
        }

        private static string RandomUrlToken(int bytes)
        {
            var value = new byte[bytes];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(value);
            return Base64Url(value);
        }

        private static string Base64Url(byte[] value)
        {
            return Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static bool ConstantEquals(string expected, string actual)
        {
            if (actual == null || expected.Length != actual.Length) return false;
            int difference = 0;
            for (int i = 0; i < expected.Length; i++) difference |= expected[i] ^ actual[i];
            return difference == 0;
        }

        private static string Query(Dictionary<string, string> values)
        {
            var pairs = new List<string>();
            foreach (var pair in values)
                pairs.Add(Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(pair.Value));
            return string.Join("&", pairs);
        }
    }

    internal static class Json
    {
        public static Dictionary<string, object> Deserialize(string value)
        {
            var result = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }
                .DeserializeObject(value) as Dictionary<string, object>;
            if (result == null) throw new InvalidOperationException("Ongeldig JSON-object.");
            return result;
        }

        public static string String(Dictionary<string, object> value, string name)
        {
            object result;
            return value.TryGetValue(name, out result) ? Convert.ToString(result, CultureInfo.InvariantCulture) ?? "" : "";
        }
    }
}
