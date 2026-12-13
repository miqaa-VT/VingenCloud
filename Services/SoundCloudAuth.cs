using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VingenCloud.Services;

public sealed record TokenInfo(
    [property: JsonPropertyName("access_token")] string AccessToken,
    [property: JsonPropertyName("refresh_token")] string? RefreshToken,
    [property: JsonPropertyName("expires_in")] int ExpiresIn);

public sealed class SoundCloudAuth
{
    private const string AuthorizeUrl = "https://secure.soundcloud.com/authorize";
    private const string TokenUrl     = "https://secure.soundcloud.com/oauth/token";
    private const int    Port         = 5179;
    private const string RedirectUri  = "http://localhost:5179/callback";

    private static readonly HttpClient Http = new();
    private readonly string _clientId;

    public SoundCloudAuth(string clientId) => _clientId = clientId;

    public async Task<TokenInfo> SignInAsync(CancellationToken ct = default)
    {
        string verifier  = B64Url(RandomNumberGenerator.GetBytes(64));
        string challenge = B64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        string state     = B64Url(RandomNumberGenerator.GetBytes(16));

        string url = $"{AuthorizeUrl}?client_id={_clientId}" +
                     $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}" +
                     $"&response_type=code&code_challenge={challenge}" +
                     $"&code_challenge_method=S256&state={state}";

        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{Port}/callback/");
        listener.Start();
        using var reg = ct.Register(() => listener.Stop());

        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        HttpListenerContext ctx = await listener.GetContextAsync();
        string? code = ctx.Request.QueryString["code"];
        bool ok = code is not null && ctx.Request.QueryString["state"] == state;

        string html = ok
            ? "<html><body style='background:#0b0b0f;color:#ff7a00;font-family:sans-serif'>" +
              "<h2>VingenCloud: вход выполнен. Можно закрыть вкладку.</h2></body></html>"
            : "<h2>Ошибка входа</h2>";

        byte[] page = Encoding.UTF8.GetBytes(html);
        ctx.Response.ContentType = "text/html; charset=utf-8";
        await ctx.Response.OutputStream.WriteAsync(page, ct);
        ctx.Response.Close();

        if (!ok) throw new InvalidOperationException("Не удалось подтвердить вход (state не совпал).");

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"]    = "authorization_code",
            ["client_id"]     = _clientId,
            ["redirect_uri"]  = RedirectUri,
            ["code_verifier"] = verifier,
            ["code"]          = code!
        });

        using HttpResponseMessage resp = await Http.PostAsync(TokenUrl, form, ct);
        resp.EnsureSuccessStatusCode();

        await using Stream stream = await resp.Content.ReadAsStreamAsync(ct);
        return await JsonSerializer.DeserializeAsync<TokenInfo>(stream, cancellationToken: ct)
               ?? throw new InvalidOperationException("Пустой ответ от сервера токенов.");
    }

    private static string B64Url(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
