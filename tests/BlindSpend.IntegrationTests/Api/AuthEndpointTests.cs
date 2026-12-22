using System.Net;
using System.Net.Http.Json;
using BlindSpend.Api.Contracts;
using BlindSpend.Api.Security;
using BlindSpend.IntegrationTests.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BlindSpend.IntegrationTests.Api;

[Collection(PostgresCollection.Name)]
public class AuthEndpointTests(ApiFixture api, PostgresFixture postgres) : IClassFixture<ApiFixture>
{
    private const string Password = "a long test passphrase";

    // The database is shared: each test uses its own email.
    private readonly string _email = $"user-{Guid.NewGuid():N}@example.com";

    [Fact]
    public async Task Register_NewEmail_OpensASession()
    {
        using var session = api.CreateSession();

        using var response = await session.PostAsync("/api/auth/register", new CredentialsRequest(_email, Password));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await (await session.GetAsync("/api/auth/me")).Content.ReadFromJsonAsync<CurrentUserResponse>();
        Assert.Equal(_email, me!.Email);
    }

    [Fact]
    public async Task Register_NewEmail_SetsAProtectedCookie()
    {
        using var session = api.CreateSession();

        using var response = await session.PostAsync("/api/auth/register", new CredentialsRequest(_email, Password));

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.StartsWith(AuthenticationSetup.CookieName + "=", cookie);
        Assert.Contains("; httponly", cookie);
        Assert.Contains("; secure", cookie);
        Assert.Contains("; samesite=strict", cookie);
        Assert.DoesNotContain("expires=", cookie); // closed with the browser
    }

    [Fact]
    public async Task Register_NewEmail_NeverStoresThePassword()
    {
        using var session = api.CreateSession();

        using var response = await session.PostAsync("/api/auth/register", new CredentialsRequest(_email, Password));

        await using var context = postgres.CreateContext();
        var user = await context.Users.SingleAsync(u => u.Email == _email);
        Assert.False(string.IsNullOrEmpty(user.PasswordHash));
        Assert.DoesNotContain(Password, user.PasswordHash);
    }

    [Fact]
    public async Task Register_EmailAlreadyUsed_Returns400WithOneMessage()
    {
        await RegisterAsync();
        using var session = api.CreateSession();

        using var response = await session.PostAsync(
            "/api/auth/register", new CredentialsRequest(_email.ToUpperInvariant(), Password));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Single(problem!.Errors["Email"]);
        Assert.Null(session.Cookie);
    }

    [Theory]
    [InlineData("not-an-email", Password, "Email")]
    [InlineData("", Password, "Email")]
    [InlineData("someone@example.com", "too short", "Password")]
    [InlineData("someone@example.com", "", "Password")]
    public async Task Register_InvalidCredentials_Returns400OnTheField(string email, string password, string field)
    {
        using var session = api.CreateSession();

        using var response = await session.PostAsync("/api/auth/register", new CredentialsRequest(email, password));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.Equal([field], problem!.Errors.Keys);
    }

    [Fact]
    public async Task Login_CorrectPassword_GivesAccessToTheApi()
    {
        await RegisterAsync();
        using var session = api.CreateSession();

        using var response = await session.PostAsync("/api/auth/login", new CredentialsRequest(_email, Password));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync("/api/categories")).StatusCode);
    }

    [Fact]
    public async Task Login_WrongPasswordOrUnknownEmail_GivesTheSameAnswer()
    {
        await RegisterAsync();
        using var session = api.CreateSession();

        using var wrongPassword = await session.PostAsync(
            "/api/auth/login", new CredentialsRequest(_email, "not the right one"));
        using var unknownEmail = await session.PostAsync(
            "/api/auth/login", new CredentialsRequest("nobody-" + _email, Password));

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        var first = await wrongPassword.Content.ReadFromJsonAsync<ProblemDetails>();
        var second = await unknownEmail.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal(first!.Title, second!.Title);
        Assert.Null(session.Cookie);
    }

    [Fact]
    public async Task Login_TooManyFailures_LocksTheAccountEvenWithTheRightPassword()
    {
        await RegisterAsync();
        using var session = api.CreateSession();
        for (var i = 0; i < AuthenticationSetup.MaxFailedAttempts; i++)
        {
            using var _ = await session.PostAsync("/api/auth/login", new CredentialsRequest(_email, "not the right one"));
        }

        using var response = await session.PostAsync("/api/auth/login", new CredentialsRequest(_email, Password));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(session.Cookie);
    }

    [Fact]
    public async Task Logout_OpenSession_RemovesTheCookie()
    {
        using var session = api.CreateSession();
        using var registered = await session.PostAsync("/api/auth/register", new CredentialsRequest(_email, Password));

        using var response = await session.PostAsync("/api/auth/logout");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Null(session.Cookie);
        Assert.Equal(HttpStatusCode.Unauthorized, (await session.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Me_ForgedCookie_Returns401()
    {
        using var session = api.CreateSession();
        session.Cookie = $"{AuthenticationSetup.CookieName}=forged";

        using var response = await session.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task StateChangingRequest_WithoutCsrfHeader_Returns400AndDoesNothing()
    {
        using var session = api.CreateSession();
        using var registered = await session.PostAsync("/api/auth/register", new CredentialsRequest(_email, Password));

        using var response = await session.SendAsync(HttpMethod.Post, "/api/auth/logout", csrfHeader: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public void CredentialsRequest_ToString_NeverShowsThePassword()
    {
        var text = new CredentialsRequest(_email, Password).ToString();

        Assert.DoesNotContain(Password, text);
        Assert.DoesNotContain(_email, text);
    }

    private async Task RegisterAsync()
    {
        using var session = api.CreateSession();
        using var response = await session.PostAsync("/api/auth/register", new CredentialsRequest(_email, Password));
        response.EnsureSuccessStatusCode();
    }
}
