using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;

namespace Ryujinx.Ava.UI.Helpers
{
    // Newtendo's OAuth identity scope is separate from the emulated Switch account.
    internal static class NewtendoAccountClient
    {
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
        private static readonly SemaphoreSlim LoginLock = new(1, 1);
        private static readonly SemaphoreSlim RefreshLock = new(1, 1);
        private static string _accessToken;
        private static string _refreshToken;
        private static string _nexToken;
        private static DateTime _nexRefreshAt;
        private static DateTime _expiresAt;
        private static string _scopes = "";
        public static bool HasSocial => Array.IndexOf(_scopes.Split(' '), "social") >= 0;
        public static bool HasActivity => Array.IndexOf(_scopes.Split(' '), "activity") >= 0;
        private static readonly Lazy<Task> Restoration = new(RestoreSessionAsync);
        private static string _username;
        public static string FriendCode { get; private set; }
        public static string Pid { get; private set; }
        public static event Action SessionChanged;
        public static string Username
        {
            get => _username;
            private set
            {
                if (_username == value) return;
                _username = value;
                SessionChanged?.Invoke();
            }
        }
        public static Task EnsureRestoredAsync() => Restoration.Value;

        public static async Task<bool> IsOnlineAsync(CancellationToken cancellationToken)
        {
            try
            {
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                using HttpResponseMessage response = await Http.GetAsync(new Uri(Server(), "/api/health"), timeout.Token);
                return response.IsSuccessStatusCode;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or InvalidOperationException)
            {
                return false;
            }
        }

        private static void SetTokens(Uri server, JsonElement json)
        {
            _accessToken = json.GetProperty("access_token").GetString();
            _refreshToken = json.GetProperty("refresh_token").GetString();
            if (string.IsNullOrEmpty(_accessToken) || string.IsNullOrEmpty(_refreshToken))
                throw new InvalidOperationException("Invalid Newtendo session.");
            _expiresAt = DateTime.UtcNow.AddSeconds(json.GetProperty("expires_in").GetInt32());
            _scopes = json.TryGetProperty("scope", out JsonElement scope) ? scope.GetString() ?? "" : "";
            _nexToken = json.TryGetProperty("nex_token", out JsonElement nex) ? nex.GetString() : null;
            if (_nexToken != null && !_nexToken.StartsWith("ntn2.", StringComparison.Ordinal)) _nexToken = null;
            _nexRefreshAt = DateTime.UtcNow.AddDays(29);
            NewtendoSessionStore.Save(server.AbsoluteUri, _refreshToken);
            NewtendoSessionStore.SaveNex(server.AbsoluteUri, _nexToken, _nexRefreshAt);
        }

        private static async Task<string> GetIdentityAsync(Uri server, string token, CancellationToken cancel = default)
        {
            using HttpRequestMessage request = new(HttpMethod.Get, new Uri(server, "/api/oauth/userinfo"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using HttpResponseMessage response = await Http.SendAsync(request, cancel);
            response.EnsureSuccessStatusCode();
            using JsonDocument identity = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
            FriendCode = identity.RootElement.TryGetProperty("friend_code", out JsonElement code) ? code.GetString() : null;
            Pid = null;
            if (identity.RootElement.TryGetProperty("pid", out JsonElement pid))
            {
                if (pid.ValueKind == JsonValueKind.Number && pid.TryGetInt64(out long number) && number > 0)
                    Pid = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
                else if (pid.ValueKind == JsonValueKind.String && long.TryParse(pid.GetString(), out long parsed) && parsed > 0)
                    Pid = parsed.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            string username = identity.RootElement.GetProperty("username").GetString();
            NewtendoSessionStore.SaveIdentity(server.AbsoluteUri, username, FriendCode, Pid);
            return username;
        }

        private static async Task<bool> RefreshAsync(Uri server)
        {
            if (string.IsNullOrEmpty(_refreshToken)) return false;
            using HttpResponseMessage response = await Http.PostAsJsonAsync(new Uri(server, "/api/oauth/token"), new
            {
                grant_type = "refresh_token", client_id = "newtendo-emulator", refresh_token = _refreshToken
            });
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                SignOut();
                return false;
            }
            response.EnsureSuccessStatusCode();
            using JsonDocument json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            SetTokens(server, json.RootElement);
            return true;
        }

        private static async Task RestoreSessionAsync()
        {
            try
            {
                Uri server = Server();
                _refreshToken = NewtendoSessionStore.Load(server.AbsoluteUri);
                if (!string.IsNullOrEmpty(_refreshToken))
                {
                    var identity = NewtendoSessionStore.LoadIdentity(server.AbsoluteUri);
                    FriendCode = identity.FriendCode;
                    Pid = identity.Pid;
                    Username = identity.Username;
                    var nex = NewtendoSessionStore.LoadNex(server.AbsoluteUri);
                    _nexToken = nex.Token;
                    _nexRefreshAt = nex.RefreshAt;
                }
                if (await RefreshAsync(server))
                    Username = await GetIdentityAsync(server, _accessToken);
            }
            catch (Exception) { /* Keep the saved session when the server is temporarily unreachable. */ }
        }

        private static string Base64Url(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static Uri Server()
        {
            string value = Environment.GetEnvironmentVariable("NEWTENDO_ACCOUNT_URL") ?? "https://cedkechat.fr";
            if (!Uri.TryCreate(value, UriKind.Absolute, out Uri uri) ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) ||
                !string.IsNullOrEmpty(uri.Fragment) || uri.AbsolutePath != "/" ||
                !(uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback)))
            {
                throw new InvalidOperationException("Set NEWTENDO_ACCOUNT_URL to an HTTPS origin or a loopback HTTP origin.");
            }

            return uri;
        }

        public static async Task<string> SignInAsync()
        {
            await EnsureRestoredAsync();
            if (!await LoginLock.WaitAsync(0))
            {
                throw new InvalidOperationException("A Newtendo sign-in is already in progress.");
            }

            try
            {
                Uri server = Server();
                using CancellationTokenSource timeout = new(TimeSpan.FromMinutes(3));
                CancellationToken cancel = timeout.Token;
                string verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
                string challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
                string state = Base64Url(RandomNumberGenerator.GetBytes(32));

                TcpListener listener = new(IPAddress.Loopback, 0);
                listener.Start();
                try
                {
                    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                    string redirect = $"http://127.0.0.1:{port}/callback";
                    string query = "client_id=newtendo-emulator&response_type=code&scope=identity%20friends%20social%20activity%20reports" +
                        "&redirect_uri=" + Uri.EscapeDataString(redirect) +
                        "&code_challenge=" + challenge + "&code_challenge_method=S256&state=" + state;
                    Uri authorize = new(server, "/api/oauth/authorize?" + query);
                    Process.Start(new ProcessStartInfo(authorize.AbsoluteUri) { UseShellExecute = true });

                    string code = await ReceiveCodeAsync(listener, state, cancel);
                    using HttpResponseMessage response = await Http.PostAsJsonAsync(new Uri(server, "/api/oauth/token"), new
                    {
                        grant_type = "authorization_code",
                        client_id = "newtendo-emulator",
                        redirect_uri = redirect,
                        code,
                        code_verifier = verifier
                    }, cancel);
                    response.EnsureSuccessStatusCode();
                    using JsonDocument tokenJson = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
                    SetTokens(server, tokenJson.RootElement);
                    string username = await GetIdentityAsync(server, _accessToken, cancel);
                    if (string.IsNullOrWhiteSpace(username))
                    {
                        throw new InvalidOperationException("Newtendo returned an invalid identity.");
                    }

                    Username = username;
                    return username;
                }
                finally
                {
                    listener.Stop();
                }
            }
            finally
            {
                LoginLock.Release();
            }
        }

        private static async Task<string> ReceiveCodeAsync(TcpListener listener, string state, CancellationToken cancel)
        {
            while (true)
            {
                using TcpClient client = await listener.AcceptTcpClientAsync(cancel);
                using NetworkStream stream = client.GetStream();
                byte[] buffer = new byte[8192];
                int length = 0;
                while (length < buffer.Length)
                {
                    int count = await stream.ReadAsync(buffer.AsMemory(length, buffer.Length - length), cancel);
                    if (count == 0) break;
                    length += count;
                    if (Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n\r\n")) break;
                }

                string[] line = Encoding.ASCII.GetString(buffer, 0, length).Split('\n')[0].TrimEnd('\r').Split(' ');
                Uri callback = null;
                if (line.Length == 3 && line[0] == "GET" && line[1].StartsWith("/callback?", StringComparison.Ordinal))
                {
                    Uri.TryCreate("http://127.0.0.1" + line[1], UriKind.Absolute, out callback);
                }

                string code = null;
                if (callback != null)
                {
                    foreach (string pair in callback.Query.TrimStart('?').Split('&'))
                    {
                        string[] parts = pair.Split('=', 2);
                        if (parts.Length != 2) continue;
                        if (parts[0] == "code") code = Uri.UnescapeDataString(parts[1]);
                    }
                }

                bool valid = callback != null && !string.IsNullOrEmpty(code) &&
                    Array.Exists(callback.Query.TrimStart('?').Split('&'), pair => pair == "state=" + state);
                string body = valid ? ConnectionCompletedPage : "<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><title>Newtendo</title><p>Invalid callback. Please try signing in again.</p></html>";
                byte[] content = Encoding.UTF8.GetBytes(body);
                byte[] headers = Encoding.ASCII.GetBytes($"HTTP/1.1 {(valid ? "200 OK" : "400 Bad Request")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {content.Length}\r\nConnection: close\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'\r\n\r\n");
                await stream.WriteAsync(headers, cancel);
                await stream.WriteAsync(content, cancel);
                if (valid) return code;
            }
        }

        private const string ConnectionCompletedPage = """
            <!doctype html>
            <html lang="en">
            <head>
              <meta charset="utf-8">
              <meta name="viewport" content="width=device-width, initial-scale=1">
              <title>Connection completed · Newtendo</title>
              <style>
                * { box-sizing: border-box }
                body { margin: 0; min-height: 100vh; display: grid; place-items: center;
                  background: #101514; color: #eef5f1; font-family: system-ui, sans-serif }
                main { width: min(420px, calc(100% - 32px)); padding: 44px 24px;
                  text-align: center; background: #19211e; border: 1px solid #2b3c33;
                  border-radius: 24px; box-shadow: 0 16px 48px #0005 }
                .badge { width: 84px; height: 84px; margin: 0 auto 20px; display: grid;
                  place-items: center; border-radius: 50%; background: #123e29;
                  border: 2px solid #39d77b; color: #53ed91 }
                .brand { font-size: 15px; font-weight: 700; letter-spacing: .12em; color: #a7b9ae }
                h1 { margin: 12px 0 8px; font-size: 28px; color: #53ed91 }
                p { margin: 0; color: #b7c8bd; line-height: 1.5 }
              </style>
            </head>
            <body>
              <main>
                <div class="badge" aria-label="Verified">
                  <svg width="44" height="44" viewBox="0 0 44 44" fill="none" aria-hidden="true">
                    <path d="M10 22l8 8 16-17" stroke="currentColor" stroke-width="5"
                      stroke-linecap="round" stroke-linejoin="round"/>
                  </svg>
                </div>
                <div class="brand">NEWTENDO</div>
                <h1>Connection completed</h1>
                <p>You can close this window and return to Ryujinx.</p>
              </main>
            </body>
            </html>
            """;

        internal sealed record Friend(string Username, string Game, bool Favorite);

        public static async Task<string> GetNexTokenAsync()
        {
            await EnsureRestoredAsync();
            if (!string.IsNullOrEmpty(_nexToken) && DateTime.UtcNow < _nexRefreshAt) return _nexToken;
            JsonElement result = await RequestAsync(HttpMethod.Post, "/api/nex-token");
            string token = result.GetProperty("nex_token").GetString();
            if (string.IsNullOrEmpty(token) || !token.StartsWith("ntn2.", StringComparison.Ordinal))
                throw new InvalidOperationException("The server did not return a signed Newtendo NEX token.");
            _nexToken = token;
            _nexRefreshAt = DateTime.UtcNow.AddDays(29);
            NewtendoSessionStore.SaveNex(Server().AbsoluteUri, token, _nexRefreshAt);
            return token;
        }

        public static async Task<JsonElement> RequestAsync(HttpMethod method, string path, object body = null)
        {
            await EnsureRestoredAsync();
            await RefreshLock.WaitAsync();
            try
            {
                if (_accessToken != null && DateTime.UtcNow >= _expiresAt.AddMinutes(-1))
                    await RefreshAsync(Server());
            }
            finally { RefreshLock.Release(); }
            if (string.IsNullOrEmpty(_accessToken)) throw new InvalidOperationException("Sign in to Newtendo first.");
            using HttpRequestMessage request = new(method, new Uri(Server(), path));
            bool socialOrActivity = path == "/api/friends" || path.StartsWith("/api/friends/", StringComparison.Ordinal) ||
                path.StartsWith("/api/players?", StringComparison.Ordinal) || path == "/api/presence" ||
                path == "/api/history" || path == "/api/reports";
            string bearer = socialOrActivity && _nexToken != null ? await GetNexTokenAsync() : _accessToken;
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            if (body != null) request.Content = JsonContent.Create(body);
            using HttpResponseMessage response = await Http.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                    throw new InvalidOperationException("Sign out and sign in again to grant Newtendo permissions.");
                throw new HttpRequestException("Newtendo returned HTTP " + (int)response.StatusCode + ".");
            }
            using JsonDocument json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.Clone();
        }

        public static async Task<Friend[]> GetFriendsAsync()
        {
            await EnsureRestoredAsync();
            await RefreshLock.WaitAsync();
            try
            {
                if (_accessToken != null && DateTime.UtcNow >= _expiresAt.AddMinutes(-1))
                    await RefreshAsync(Server());
            }
            finally { RefreshLock.Release(); }
            if (string.IsNullOrEmpty(_accessToken))
            {
                throw new InvalidOperationException("Sign in to Newtendo first.");
            }

            using HttpRequestMessage request = new(HttpMethod.Get, new Uri(Server(), "/api/oauth/userinfo"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
            using HttpResponseMessage response = await Http.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                SignOut();
                throw new InvalidOperationException("Your session expired. Sign in again.");
            }
            response.EnsureSuccessStatusCode();
            using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (!document.RootElement.TryGetProperty("friends", out JsonElement friends))
            {
                throw new InvalidOperationException("Sign out and sign in again to allow friend-list access.");
            }

            System.Collections.Generic.List<Friend> result = new();
            foreach (JsonElement friend in friends.EnumerateArray())
            {
                result.Add(new Friend(
                    friend.GetProperty("username").GetString() ?? "",
                    friend.GetProperty("game").GetString() ?? "",
                    friend.GetProperty("favorite").GetBoolean()));
            }
            return result.ToArray();
        }
        public static void OpenPage(bool friends)
        {
            Uri page = new(Server(), friends ? "/account#friends" : "/account");
            Process.Start(new ProcessStartInfo(page.AbsoluteUri) { UseShellExecute = true });
        }
        public static void SignOut()
        {
            _accessToken = null;
            _refreshToken = null;
            _nexToken = null;
            _scopes = "";
            Username = null;
            FriendCode = null;
            Pid = null;
            NewtendoSessionStore.Delete();
        }

        public static async Task SignOutAsync()
        {
            await EnsureRestoredAsync();
            string access = _accessToken;
            string refresh = _refreshToken;
            SignOut();
            try
            {
                if (access != null)
                {
                    using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(3));
                    using HttpRequestMessage presence = new(HttpMethod.Put, new Uri(Server(), "/api/presence"));
                    presence.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
                    presence.Content = JsonContent.Create(new { online = false, game = "" });
                    using HttpResponseMessage ignored = await Http.SendAsync(presence, timeout.Token);
                }
            }
            catch (Exception) { }
            try
            {
                using HttpRequestMessage request = new(HttpMethod.Post, new Uri(Server(), "/api/oauth/revoke"));
                if (access != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
                request.Content = JsonContent.Create(new { refresh_token = refresh });
                using HttpResponseMessage response = await Http.SendAsync(request);
            }
            catch (Exception) { /* Local sign-out remains effective offline. */ }
        }
    }
}
