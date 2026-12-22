using System.Net.Http.Json;
using BlindSpend.Api.Security;

namespace BlindSpend.IntegrationTests.Api;

// One browser: keeps the session cookie between requests. Done by hand because the cookie is Secure
// and .NET's CookieContainer, unlike browsers, never sends a Secure cookie to http://localhost.
public sealed class ApiSession(Uri baseAddress) : IDisposable
{
    private readonly HttpClient _client = new(new HttpClientHandler { UseCookies = false }) { BaseAddress = baseAddress };

    public string? Cookie { get; set; }

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, object? body = null, bool csrfHeader = true)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (csrfHeader)
        {
            request.Headers.Add(CsrfHeaderMiddleware.HeaderName, "1");
        }

        if (Cookie is not null)
        {
            request.Headers.Add("Cookie", Cookie);
        }

        var response = await _client.SendAsync(request);

        if (response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            var cookie = values.Single().Split(';')[0];
            Cookie = cookie.EndsWith('=') ? null : cookie; // an empty value means "delete the cookie"
        }

        return response;
    }

    public Task<HttpResponseMessage> GetAsync(string path) => SendAsync(HttpMethod.Get, path);

    public Task<HttpResponseMessage> PostAsync(string path, object? body = null) => SendAsync(HttpMethod.Post, path, body);

    public void Dispose() => _client.Dispose();
}
