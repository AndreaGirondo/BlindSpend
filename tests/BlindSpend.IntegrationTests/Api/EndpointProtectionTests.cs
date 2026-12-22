using System.Net;
using BlindSpend.IntegrationTests.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;

namespace BlindSpend.IntegrationTests.Api;

[Collection(PostgresCollection.Name)]
public class EndpointProtectionTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    // The only public routes. Adding one here must be a deliberate choice.
    private static readonly string[] PublicRoutes = ["POST api/auth/login", "POST api/auth/register"];

    [Fact]
    public void Endpoints_AllowAnonymous_OnlyOnSignInRoutes()
    {
        var anonymous = api.Endpoints
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(Describe)
            .Order();

        Assert.Equal(PublicRoutes, anonymous);
    }

    [Fact]
    public async Task Endpoints_WithoutSession_AllReturn401()
    {
        var isProtected = api.Endpoints.Where(e => !PublicRoutes.Contains(Describe(e))).ToList();
        using var session = api.CreateSession();

        var open = new List<string>();
        foreach (var endpoint in isProtected)
        {
            var path = "/" + endpoint.RoutePattern.RawText!.Replace("{id:guid}", Guid.NewGuid().ToString());
            using var response = await session.SendAsync(new HttpMethod(Method(endpoint)), path);
            if (response.StatusCode != HttpStatusCode.Unauthorized)
            {
                open.Add($"{Describe(endpoint)} -> {(int)response.StatusCode}");
            }
        }

        Assert.NotEmpty(isProtected);
        Assert.Empty(open);
    }

    private static string Describe(RouteEndpoint endpoint) => $"{Method(endpoint)} {endpoint.RoutePattern.RawText}";

    private static string Method(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetRequiredMetadata<HttpMethodMetadata>().HttpMethods.Single();
}
