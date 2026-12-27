using FSH.Starter.Api;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Xunit;

namespace Architecture.Tests;

public sealed class ProductionSecurityTests
{
    private static IConfigurationRoot CreateConfiguration() =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CorsOptions:AllowAll"] = "false",
            ["SecurityHeadersOptions:Enabled"] = "true",
            ["RateLimitingOptions:Enabled"] = "true",
            ["OpenApiOptions:Enabled"] = "false",
            ["CorsOptions:AllowedOrigins:0"] = "https://admin.example.com",
            ["FrontendOptions:DefaultOrigin"] = "https://app.example.com:8443",
        }).Build();

    [Fact]
    public void Validate_Should_Accept_SeparateOrigins_When_HttpsIsUsed()
    {
        ProductionSecurity.Validate(CreateConfiguration());
    }

    [Theory]
    [InlineData("CorsOptions:AllowAll", "true")]
    [InlineData("CorsOptions:AllowAll", null)]
    [InlineData("SecurityHeadersOptions:Enabled", "false")]
    [InlineData("RateLimitingOptions:Enabled", "false")]
    [InlineData("OpenApiOptions:Enabled", "true")]
    [InlineData("FrontendOptions:DefaultOrigin", null)]
    [InlineData("FrontendOptions:DefaultOrigin", "http://app.example.com")]
    [InlineData("FrontendOptions:DefaultOrigin", "https://user:secret@app.example.com")]
    [InlineData("FrontendOptions:AllowedOrigins:0", "https://localhost:5173")]
    [InlineData("FrontendOptions:AllowedOrigins:0", "https://app.example.com/reset")]
    [InlineData("CorsOptions:AllowedOrigins:1", "http://admin.example.com")]
    [InlineData("CorsOptions:AllowedOrigins:1", "https://[::1]")]
    [InlineData("CorsOptions:AllowedOrigins:1", "*")]
    public void Validate_Should_ReportSetting_When_ProductionConfigurationIsUnsafe(string key, string? value)
    {
        IConfigurationRoot config = CreateConfiguration();
        config[key] = value;

        var error = Should.Throw<InvalidOperationException>(() => ProductionSecurity.Validate(config));

        error.Message.ShouldContain(key);
        error.Message.ShouldNotContain("secret");
    }
}
