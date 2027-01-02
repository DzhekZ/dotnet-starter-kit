using Integration.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Integration.Tests.Tests.Authorization;

[Collection(FshCollectionDefinition.Name)]
public sealed class RouteAccessTests(FshWebApplicationFactory factory)
{
    [Fact]
    public void Routes_Should_DeclareAccess_AndMatchPublicInventory()
    {
        const string identity = "/api/v{version:apiVersion}/identity";
        string[] expected =
        [
            "GET /",
            "GET /health/live",
            "GET /health/ready",
            "GET /api/v1/sse/stream",
            $"GET {identity}/confirm-email",
            $"POST {identity}/forgot-password",
            $"POST {identity}/reset-password",
            $"POST {identity}/self-register",
            $"POST {identity}/token/issue",
            $"POST {identity}/token/refresh"
        ];

        var anonymous = new List<string>();
        var missing = new List<string>();
        var source = factory.Services.GetRequiredService<EndpointDataSource>();
        foreach (var route in source.Endpoints.OfType<RouteEndpoint>())
        {
            string path = "/" + route.RoutePattern.RawText?.TrimStart('/');
            var methods = route.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods;
            // AllowAnonymous overrides authorization inherited from a route group.
            if (route.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            {
                foreach (string method in methods is { Count: > 0 } ? methods : ["*"])
                {
                    anonymous.Add($"{method} {path}");
                }
            }
            else if (route.Metadata.GetMetadata<IAuthorizeData>() is null &&
                     route.Metadata.GetMetadata<AuthorizationPolicy>() is null)
            {
                missing.Add(path);
            }
        }

        missing.ShouldBeEmpty();
        anonymous.Order(StringComparer.Ordinal).ShouldBe(expected.Order(StringComparer.Ordinal));
    }
}
