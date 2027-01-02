using System.Net;
using System.Net.Mail;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Configuration;
using Npgsql;
using StackExchange.Redis;

[assembly: InternalsVisibleTo("Architecture.Tests")]

namespace FSH.Starter.Api;

internal static class ProductionSecurity
{
    private static void Require(bool valid, string key)
    {
        if (!valid)
        {
            throw new InvalidOperationException($"Invalid Production setting '{key}'.");
        }
    }

    private static readonly string[] SampleMarkers =
        ["replace-with", "dev-only", "placeholder", "changeme", "password123", "123Pa$$word"];

    private static bool IsSecret(string? value) =>
        value is { Length: >= 16 } && value.Distinct().Count() >= 8
        && !SampleMarkers.Any(marker => value.Contains(marker, StringComparison.OrdinalIgnoreCase));

    internal static void ValidateMigrator(IConfiguration config, string command, bool seed)
    {
        Require(command != "seed-demo", "seed-demo");
        if (seed || config["Seed:RootAdminEmail"] is not null)
        {
            _ = RootEmail(config);
        }
        ValidateDatabase(config);
        Require(string.IsNullOrEmpty(config["Seed:DemoPassword"]), "Seed:DemoPassword");
        string? password = config["Seed:DefaultAdminPassword"];
        Require((!seed && password is null) || IsSecret(password), "Seed:DefaultAdminPassword");
    }

    internal static string RootEmail(IConfiguration config)
    {
        string? email = config["Seed:RootAdminEmail"];
        Require(MailAddress.TryCreate(email, out MailAddress? address) && address.Address == email
            && !string.Equals(email, "admin@root.com", StringComparison.OrdinalIgnoreCase), "Seed:RootAdminEmail");
        return email!;
    }

    private static void ValidateDatabase(IConfiguration config)
    {
        const string key = "DatabaseOptions:ConnectionString";
        try
        {
            var db = new NpgsqlConnectionStringBuilder(config[key] ?? "");
            Require(!string.IsNullOrWhiteSpace(db.Host) && !string.IsNullOrWhiteSpace(db.Database)
                && !string.IsNullOrWhiteSpace(db.Username) && IsSecret(db.Password)
                && !db.IncludeErrorDetail && !db.LogParameters, key);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
        {
            throw new InvalidOperationException($"Invalid Production setting '{key}'.");
        }
    }

    private static void ValidateRedis(IConfiguration config, string key)
    {
        try
        {
            ConfigurationOptions redis = ConfigurationOptions.Parse(config[key] ?? "");
            Require(redis.EndPoints.Count > 0 && IsSecret(redis.Password), key);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException)
        {
            throw new InvalidOperationException($"Invalid Production setting '{key}'.");
        }
    }

    internal static void Validate(IConfiguration config)
    {
        ValidateDatabase(config);
        ValidateRedis(config, "CachingOptions:Redis");
        if (!string.IsNullOrEmpty(config["QuotaOptions:Redis"]))
        {
            ValidateRedis(config, "QuotaOptions:Redis");
        }

        string? jwt = config["JwtOptions:SigningKey"];
        Require(jwt is { Length: >= 32 } && jwt.All(c => c is >= '!' and <= '~') && IsSecret(jwt), "JwtOptions:SigningKey");
        Require(string.IsNullOrEmpty(config["Seed:DefaultAdminPassword"]), "Seed:DefaultAdminPassword");
        Require(string.IsNullOrEmpty(config["Seed:DemoPassword"]), "Seed:DemoPassword");
        Require(config["HangfireOptions:UserName"]?.Trim().Length >= 3, "HangfireOptions:UserName");
        Require(IsSecret(config["HangfireOptions:Password"]), "HangfireOptions:Password");
        string? route = config["HangfireOptions:Route"];
        Require(route is { Length: > 1 } && route[0] == '/'
            && route[1..].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'), "HangfireOptions:Route");

        RequireFlag(config, "CorsOptions:AllowAll", false);
        RequireFlag(config, "SecurityHeadersOptions:Enabled", true);
        RequireFlag(config, "RateLimitingOptions:Enabled", true);
        RequireFlag(config, "OpenApiOptions:Enabled", false);
        foreach (IConfigurationSection path in config.GetSection("SecurityHeadersOptions:ExcludedPaths").GetChildren())
        {
            Require(path.Value is "/scalar" or "/openapi", path.Path);
        }

        foreach (string policy in new[] { "Tenant", "User", "Ip", "Auth" })
        {
            string prefix = $"RateLimitingOptions:{policy}:";
            foreach (string name in new[] { "PermitLimit", "WindowSeconds", "QueueLimit" })
            {
                string key = prefix + name;
                Require(config[key] is null || int.TryParse(config[key], out int value)
                    && value >= (name == "QueueLimit" ? 0 : 1), key);
            }
        }

        foreach (string key in new[] { "DetailedErrors", "ASPNETCORE_DETAILEDERRORS", "ForwardedHeaders_Enabled", "ASPNETCORE_FORWARDEDHEADERS_ENABLED" })
        {
            Require(config[key] is null || bool.TryParse(config[key], out bool enabled) && !enabled, key);
        }

        Require(config.GetSection("CorsOptions:AllowedOrigins").GetChildren().Any(), "CorsOptions:AllowedOrigins");
        RequireOrigin(config.GetSection("FrontendOptions:DefaultOrigin"));
        foreach (string key in new[] { "CorsOptions:AllowedOrigins", "FrontendOptions:AllowedOrigins" })
        {
            foreach (IConfigurationSection origin in config.GetSection(key).GetChildren())
            {
                RequireOrigin(origin);
            }
        }

        ValidateNetwork(config);
        ValidateStorage(config);
    }

    private static void ValidateNetwork(IConfiguration config)
    {
        Require(config["AllowedHosts"]?.Split(';').All(host =>
            Uri.CheckHostName(host) is UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6
            && !host.Contains('*', StringComparison.Ordinal)) == true, "AllowedHosts");
        const string prefix = "TrustedProxyOptions:";
        Require(int.TryParse(config[prefix + "ForwardLimit"], out int limit) && limit >= 1, prefix + "ForwardLimit");
        bool configured = false;
        foreach (IConfigurationSection proxy in config.GetSection(prefix + "KnownProxies").GetChildren())
        {
            Require(IPAddress.TryParse(proxy.Value, out IPAddress? ip)
                && !ip.MapToIPv6().Equals(IPAddress.Any.MapToIPv6()) && !ip.Equals(IPAddress.IPv6Any), proxy.Path);
            configured = true;
        }

        foreach (IConfigurationSection subnet in config.GetSection(prefix + "KnownNetworks").GetChildren())
        {
            Require(System.Net.IPNetwork.TryParse(subnet.Value, out var network) && network.PrefixLength > 0
                && (!network.BaseAddress.IsIPv4MappedToIPv6 || network.PrefixLength > 96), subnet.Path);
            configured = true;
        }

        const string handled = "HttpsRedirection:HandledByProxy";
        Require(config[handled] is null || bool.TryParse(config[handled], out bool enabled) && (!enabled || configured), handled);
    }

    private static void ValidateStorage(IConfiguration config)
    {
        Require(string.Equals(config["Storage:Provider"], "s3", StringComparison.OrdinalIgnoreCase), "Storage:Provider");
        const string prefix = "Storage:S3:";
        Require(!string.IsNullOrWhiteSpace(config[prefix + "Bucket"]), prefix + "Bucket");
        if (!string.IsNullOrEmpty(config[prefix + "AccessKey"]) || !string.IsNullOrEmpty(config[prefix + "SecretKey"]))
        {
            Require(!string.IsNullOrWhiteSpace(config[prefix + "AccessKey"]), prefix + "AccessKey");
            Require(IsSecret(config[prefix + "SecretKey"]), prefix + "SecretKey");
        }

        foreach (string key in new[] { "ServiceUrl", "PresignServiceUrl", "PublicBaseUrl" })
        {
            IConfigurationSection setting = config.GetSection(prefix + key);
            // Compose uses an isolated service network. Browser-facing URLs still require TLS.
            if (key == "ServiceUrl" && setting.Value == Uri.UriSchemeHttp + "://rustfs:9000"
                && config[prefix + "AllowComposeRustFS"] == "true")
            {
                RequireOrigin(config.GetSection(prefix + "PresignServiceUrl"));
                RequireOrigin(config.GetSection(prefix + "PublicBaseUrl"), true);
                continue;
            }

            if (!string.IsNullOrEmpty(setting.Value))
            {
                RequireOrigin(setting, key == "PublicBaseUrl");
            }
        }
    }

    private static void RequireFlag(IConfiguration config, string key, bool expected) =>
        Require(bool.TryParse(config[key], out bool actual) && actual == expected, key);

    private static void RequireOrigin(IConfigurationSection setting, bool allowPath = false) =>
        Require(Uri.TryCreate(setting.Value, UriKind.Absolute, out Uri? uri)
            && uri.Scheme == Uri.UriSchemeHttps && !uri.IsLoopback && uri.Port > 0
            && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0
            && (allowPath || string.Equals(setting.Value, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)),
            setting.Path);
}
