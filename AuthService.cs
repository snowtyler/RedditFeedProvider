using System;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using RestSharp;
using RestSharp.Authenticators;
using Windows.Security.Credentials;

namespace RedditFeedProvider
{
    public class AuthService
    {
        // TODO: Replace with your actual Reddit App Client ID
        private const string ClientId = "YOUR_CLIENT_ID_HERE";
        private const string RedirectUri = "http://localhost:8080/";
        private const string CredentialsResourceName = "RedditFeedProviderAuth";

        public async Task<bool> AuthenticateAsync()
        {
            var codeVerifier = GenerateCodeVerifier();
            var codeChallenge = GenerateCodeChallenge(codeVerifier);
            var state = Guid.NewGuid().ToString("N"); // CSRF protection
            
            // 1. Launch Loopback Listener
            using var listener = new HttpListener();
            listener.Prefixes.Add(RedirectUri);
            listener.Start();

            // 2. Launch Browser for Authorization
            string authUrl = $"https://www.reddit.com/api/v1/authorize?" +
                             $"client_id={ClientId}&" +
                             $"response_type=code&" +
                             $"state={state}&" +
                             $"redirect_uri={Uri.EscapeDataString(RedirectUri)}&" +
                             $"duration=permanent&" +
                             $"scope={Uri.EscapeDataString("read identity")}&" +
                             $"code_challenge={codeChallenge}&" +
                             $"code_challenge_method=S256";

            Process.Start(new ProcessStartInfo
            {
                FileName = authUrl,
                UseShellExecute = true
            });

            // 3. Wait for the redirect and catch the code
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (HttpListenerException)
            {
                return false;
            }

            var request = context.Request;
            var response = context.Response;
            var code = request.QueryString["code"];
            var returnedState = request.QueryString["state"];
            var error = request.QueryString["error"];

            // Send HTML response back to browser
            string responseHtml = "<html><body style='font-family: sans-serif; text-align: center; margin-top: 50px;'>" +
                                  "<h1>Authentication successful</h1>" +
                                  "<p>You may close this window and return to the application.</p>" +
                                  "</body></html>";

            if (!string.IsNullOrEmpty(error) || state != returnedState)
            {
                responseHtml = "<html><body style='font-family: sans-serif; text-align: center; margin-top: 50px; color: red;'>" +
                               "<h1>Authentication failed</h1>" +
                               "<p>An error occurred or state mismatch. You may close this window.</p>" +
                               "</body></html>";
            }

            byte[] buffer = Encoding.UTF8.GetBytes(responseHtml);
            response.ContentLength64 = buffer.Length;
            await response.OutputStream.WriteAsync(buffer, 0, buffer.Length);
            response.OutputStream.Close();
            
            // Shut down the listener immediately
            listener.Stop();

            if (string.IsNullOrEmpty(code) || state != returnedState)
            {
                return false;
            }

            // 4. Token Exchange
            return await ExchangeCodeForTokensAsync(code, codeVerifier);
        }

        private async Task<bool> ExchangeCodeForTokensAsync(string code, string verifier)
        {
            var options = new RestClientOptions("https://www.reddit.com/api/v1/access_token")
            {
                // Reddit requires Basic Auth for installed apps, using Client ID as username and empty password
                Authenticator = new HttpBasicAuthenticator(ClientId, string.Empty) 
            };
            using var client = new RestClient(options);
            
            var request = new RestRequest("");
            request.AddParameter("grant_type", "authorization_code");
            request.AddParameter("code", code);
            request.AddParameter("redirect_uri", RedirectUri);
            request.AddParameter("code_verifier", verifier);

            var response = await client.PostAsync(request);

            if (!response.IsSuccessful || string.IsNullOrEmpty(response.Content))
            {
                return false;
            }

            using var jsonDocument = JsonDocument.Parse(response.Content);
            var root = jsonDocument.RootElement;

            if (root.TryGetProperty("access_token", out var accessTokenElem) && 
                root.TryGetProperty("refresh_token", out var refreshTokenElem))
            {
                StoreTokens(accessTokenElem.GetString(), refreshTokenElem.GetString());
                return true;
            }

            return false;
        }

        private void StoreTokens(string accessToken, string refreshToken)
        {
            var vault = new PasswordVault();
            // Store Access Token
            vault.Add(new PasswordCredential(CredentialsResourceName, "access_token", accessToken));
            // Store Refresh Token
            vault.Add(new PasswordCredential(CredentialsResourceName, "refresh_token", refreshToken));
        }

        public (string AccessToken, string RefreshToken)? GetStoredTokens()
        {
            try
            {
                var vault = new PasswordVault();
                var accessCred = vault.Retrieve(CredentialsResourceName, "access_token");
                var refreshCred = vault.Retrieve(CredentialsResourceName, "refresh_token");
                
                accessCred.RetrievePassword();
                refreshCred.RetrievePassword();

                return (accessCred.Password, refreshCred.Password);
            }
            catch (Exception)
            {
                // Vault throws if credentials are not found
                return null;
            }
        }

        public void ClearTokens()
        {
            try
            {
                var vault = new PasswordVault();
                var credentials = vault.FindAllByResource(CredentialsResourceName);
                foreach (var cred in credentials)
                {
                    vault.Remove(cred);
                }
            }
            catch (Exception)
            {
                // Ignore if nothing found to delete
            }
        }

        private static string GenerateCodeVerifier()
        {
            // Between 43 and 128 characters
            const int length = 64;
            const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-._~";
            var verifier = new char[length];
            var randomBytes = new byte[length];
            
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(randomBytes);
            }

            for (int i = 0; i < length; i++)
            {
                verifier[i] = chars[randomBytes[i] % chars.Length];
            }

            return new string(verifier);
        }

        private static string GenerateCodeChallenge(string verifier)
        {
            var bytes = Encoding.ASCII.GetBytes(verifier);
            using var sha256 = SHA256.Create();
            var hashedBytes = sha256.ComputeHash(bytes);
            
            // Base64Url encoding
            return Convert.ToBase64String(hashedBytes)
                .Replace("+", "-")
                .Replace("/", "_")
                .TrimEnd('=');
        }
    }
}
