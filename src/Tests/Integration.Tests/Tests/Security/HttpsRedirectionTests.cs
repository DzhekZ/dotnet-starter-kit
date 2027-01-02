using Integration.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Integration.Tests.Tests.Security;

[Collection(FshCollectionDefinition.Name)]
public sealed class HttpsRedirectionTests(FshWebApplicationFactory factory)
{
    [Theory]
    [InlineData(null, HttpStatusCode.TemporaryRedirect)]
    [InlineData("false", HttpStatusCode.TemporaryRedirect)]
    [InlineData("true", HttpStatusCode.OK)]
    public async Task HttpProbe_Should_Redirect_Unless_ProxyHandlesHttps(string? handledByProxy, HttpStatusCode expected)
    {
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            if (handledByProxy is not null)
            {
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(
                    new Dictionary<string, string?> { ["HttpsRedirection:HandledByProxy"] = handledByProxy }));
            }

            // A known port makes a missing redirect distinguishable from failed port discovery.
            builder.ConfigureServices(services =>
                services.Configure<HttpsRedirectionOptions>(options => options.HttpsPort = 7443));
        });
        using HttpClient client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("http://localhost"),
            AllowAutoRedirect = false
        });

        using HttpResponseMessage response = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(expected);
        if (expected == HttpStatusCode.TemporaryRedirect)
        {
            response.Headers.Location.ShouldBe(new Uri("https://localhost:7443/health/live"));
        }
        else
        {
            response.Headers.Location.ShouldBeNull();
        }
    }
}
