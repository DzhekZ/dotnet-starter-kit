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
            ["DatabaseOptions:ConnectionString"] = "Host=db;Database=fsh;Username=fsh;Password=" + Guid.NewGuid(),
            ["CachingOptions:Redis"] = "redis,password=" + Guid.NewGuid(),
            ["JwtOptions:SigningKey"] = Guid.NewGuid().ToString(),
            ["Storage:Provider"] = "s3",
            ["Storage:S3:Bucket"] = "fsh",
            ["HangfireOptions:UserName"] = "operator",
            ["HangfireOptions:Password"] = Guid.NewGuid().ToString(),
            ["HangfireOptions:Route"] = "/jobs",
            ["AllowedHosts"] = "api.example.com;api2.example.com",
            ["TrustedProxyOptions:ForwardLimit"] = "1",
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
    [InlineData("DatabaseOptions:ConnectionString", "secret=malformed")]
    [InlineData("DatabaseOptions:ConnectionString", "Host=db;Database=db;Username=db;Password=password")]
    [InlineData("DatabaseOptions:ConnectionString", "Host=db;Database=db;Username=db;Password=secret-test-123456;Include Error Detail=true")]
    [InlineData("DatabaseOptions:ConnectionString", "Host=db;Database=db;Username=db;Password=secret-test-123456;Log Parameters=true")]
    [InlineData("CachingOptions:Redis", "secret=invalid")]
    [InlineData("CachingOptions:Redis", "redis")]
    [InlineData("QuotaOptions:Redis", "redis,password=secret")]
    [InlineData("JwtOptions:SigningKey", "secret")]
    [InlineData("JwtOptions:SigningKey", "fsh-dev-only-do-not-use-in-prod-32+chars-min")]
    [InlineData("JwtOptions:SigningKey", "replace-with-a-secret-at-least-32-characters")]
    [InlineData("JwtOptions:SigningKey", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("Seed:DemoPassword", "secret")]
    [InlineData("Seed:DefaultAdminPassword", "secret")]
    [InlineData("HangfireOptions:UserName", " ")]
    [InlineData("HangfireOptions:Password", "Password123!")]
    [InlineData("HangfireOptions:Route", "/")]
    [InlineData("Storage:Provider", "local")]
    [InlineData("Storage:S3:Bucket", "")]
    [InlineData("Storage:S3:ServiceUrl", "http://secret.example.com")]
    [InlineData("Storage:S3:PresignServiceUrl", "http://secret.example.com")]
    [InlineData("Storage:S3:PublicBaseUrl", "https://secret@example.com/bucket")]
    [InlineData("AllowedHosts", "*")]
    [InlineData("AllowedHosts", "api.example.com;*")]
    [InlineData("AllowedHosts", null)]
    [InlineData("TrustedProxyOptions:ForwardLimit", "0")]
    [InlineData("TrustedProxyOptions:KnownProxies:0", "secret")]
    [InlineData("TrustedProxyOptions:KnownProxies:0", "0.0.0.0")]
    [InlineData("TrustedProxyOptions:KnownNetworks:0", "::/0")]
    [InlineData("TrustedProxyOptions:KnownNetworks:0", "0.0.0.0/0")]
    [InlineData("HttpsRedirection:HandledByProxy", "true")]
    [InlineData("SecurityHeadersOptions:ExcludedPaths:0", "/api")]
    [InlineData("RateLimitingOptions:Ip:WindowSeconds", "0")]
    [InlineData("RateLimitingOptions:Auth:PermitLimit", "0")]
    [InlineData("RateLimitingOptions:User:QueueLimit", "-1")]
    [InlineData("RateLimitingOptions:Tenant:PermitLimit", "secret")]
    [InlineData("TrustedProxyOptions:KnownNetworks:0", "::ffff:0.0.0.0/96")]
    [InlineData("ASPNETCORE_DETAILEDERRORS", "1")]
    [InlineData("DetailedErrors", "true")]
    [InlineData("ASPNETCORE_FORWARDEDHEADERS_ENABLED", "true")]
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

    [Fact]
    public void Validate_Should_Accept_ExplicitProxyAndPrivateStorage()
    {
        IConfigurationRoot config = CreateConfiguration();
        config["HttpsRedirection:HandledByProxy"] = "true";
        config["TrustedProxyOptions:KnownNetworks:0"] = "10.1.0.0/24";
        config["Storage:S3:ServiceUrl"] = "http://rustfs:9000";
        config["Storage:S3:AllowComposeRustFS"] = "true";
        config["Storage:S3:PresignServiceUrl"] = "https://files.example.com";
        config["Storage:S3:PublicBaseUrl"] = "https://files.example.com/fsh";
        ProductionSecurity.Validate(config);
    }

    [Theory]
    [InlineData("Storage:S3:AccessKey", "Storage:S3:SecretKey")]
    [InlineData("Storage:S3:SecretKey", "Storage:S3:AccessKey")]
    public void Validate_Should_Reject_IncompleteCredentials(string supplied, string missing)
    {
        IConfigurationRoot config = CreateConfiguration();
        config[supplied] = Guid.NewGuid().ToString();
        Should.Throw<InvalidOperationException>(() => ProductionSecurity.Validate(config)).Message.ShouldContain(missing);
    }

    [Fact]
    public void ValidateMigrator_Should_Require_PrivateBootstrapCredentials()
    {
        IConfigurationRoot config = CreateConfiguration();
        Should.Throw<InvalidOperationException>(() => ProductionSecurity.ValidateMigrator(config, "seed-demo", false));
        Should.Throw<InvalidOperationException>(() => ProductionSecurity.ValidateMigrator(config, "seed", true));
        config["Seed:RootAdminEmail"] = "owner@example.com";
        config["Seed:DefaultAdminPassword"] = "123Pa$$word!";
        Should.Throw<InvalidOperationException>(() => ProductionSecurity.ValidateMigrator(config, "seed", true));
        config["Seed:DefaultAdminPassword"] = Guid.NewGuid().ToString();
        ProductionSecurity.ValidateMigrator(config, "apply", true);
        config["Seed:RootAdminEmail"] = "admin@root.com";
        Should.Throw<InvalidOperationException>(() => ProductionSecurity.RootEmail(config));
        config["Seed:RootAdminEmail"] = "owner@example.com";
        ProductionSecurity.RootEmail(config).ShouldBe("owner@example.com");
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(404)]
    [InlineData(500)]
    public async Task TryHandleAsync_Should_Hide_Diagnostics(int status)
    {
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        using var body = new MemoryStream();
        context.Response.Body = body;
        var handler = new ProductionExceptionHandler();
        Exception exception = status switch
        {
            400 => new Microsoft.AspNetCore.Http.BadHttpRequestException("secret"),
            401 => new UnauthorizedAccessException("secret"),
            404 => new KeyNotFoundException("secret"),
            _ => new InvalidOperationException("secret")
        };
        (await handler.TryHandleAsync(context, exception, TestContext.Current.CancellationToken)).ShouldBeTrue();
        context.Response.StatusCode.ShouldBe(status);
        System.Text.Encoding.UTF8.GetString(body.ToArray()).ShouldNotContain("secret");
    }
}