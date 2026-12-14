using Microsoft.Win32;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

class License(IFiles files)
{
    static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(8) };
    static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
#if DEBUG && LOCAL_PLAYTEST
    static readonly string Name = "playtest-" + Hash(AppConfig.LicensePublicKey) + ".dat";
    static bool Allowed(Uri uri) => uri.Scheme == "http" && uri.Host == "127.0.0.1";
#else
    const string Name = "license.dat";
    static bool Allowed(Uri uri) => uri.Scheme == "https";
#endif
    public async Task<string> Check(string? key)
    {
        string? saved = key == null ? files.Read(Name) : null;
        if (saved == "null") saved = null;
        if (saved == null && key == null) throw new Skip("Enter your MK key to get started.");
        if (!Uri.TryCreate(AppConfig.LicenseServerUrl, UriKind.Absolute, out var url) || !Allowed(url) || string.IsNullOrEmpty(AppConfig.LicensePublicKey))
            throw new IOException("License server not configured. Contact MK.");
        var guid = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null) as string;
        if (!Guid.TryParse(guid, out _)) throw new IOException("Windows PC identifier unavailable.");
        var hwid = Hash(guid);
        var keyHash = saved == null ? null : JsonSerializer.Deserialize<Token>(saved)!.Verify(AppConfig.LicensePublicKey, hwid);
        try
        {
            using var r = saved == null ? await Client.PostAsJsonAsync(new Uri(url, "/activate"), new { key, hwid }) :
                await Client.PostAsJsonAsync(new Uri(url, "/check"), new { keyHash, hwid });
            var body = await r.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            if (!r.IsSuccessStatusCode)
            {
                var err = doc.RootElement.GetProperty("error").GetString();
                if (saved != null && err is "revoked" or "used" or "invalid") files.Save(Name, "null");
                throw new IOException(err switch
                {
                    "used" => "Key already used on another PC.",
                    "invalid" => "Invalid key. Check it and try again.",
                    "revoked" => "Key revoked. Contact MK.",
                    "limited" => "Too many attempts. Wait a minute.",
                    _ => "License service unavailable."
                });
            }
            if (saved == null)
            {
                if (JsonSerializer.Deserialize<Token>(body)!.Verify(AppConfig.LicensePublicKey, hwid) != Hash(key!)) throw new IOException("Invalid token.");
                files.Save(Name, body);
            }
            else if (!doc.RootElement.GetProperty("ok").GetBoolean()) throw new IOException("Verification failed.");
            return "License verified";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            if (saved != null) return "Offline · signed license verified";
            throw new IOException("No internet or server unreachable. Try again.");
        }
    }
}
