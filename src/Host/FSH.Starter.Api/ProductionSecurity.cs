using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Architecture.Tests")]

namespace FSH.Starter.Api;

internal static class ProductionSecurity
{
    internal static void Validate(IConfiguration config)
    {
        RequireFlag(config, "CorsOptions:AllowAll", false);
        RequireFlag(config, "SecurityHeadersOptions:Enabled", true);
        RequireFlag(config, "RateLimitingOptions:Enabled", true);
        RequireFlag(config, "OpenApiOptions:Enabled", false);

        RequireOrigin(config.GetSection("FrontendOptions:DefaultOrigin"));
        foreach (string key in new[] { "CorsOptions:AllowedOrigins", "FrontendOptions:AllowedOrigins" })
        {
            foreach (IConfigurationSection origin in config.GetSection(key).GetChildren())
            {
                RequireOrigin(origin);
            }
        }
    }

    private static void RequireFlag(IConfiguration config, string key, bool expected)
    {
        if (!bool.TryParse(config[key], out bool actual) || actual != expected)
        {
            throw new InvalidOperationException($"Production requires '{key}' to be {expected}.");
        }
    }

    private static void RequireOrigin(IConfigurationSection setting)
    {
        if (!Uri.TryCreate(setting.Value, UriKind.Absolute, out Uri? uri)
            || uri.Scheme != Uri.UriSchemeHttps || uri.IsLoopback
            || !string.Equals(setting.Value, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)
            || uri.UserInfo.Length != 0)
        {
            throw new InvalidOperationException(
                $"Production requires '{setting.Path}' to be a non-loopback HTTPS origin without credentials, path or trailing slash.");
        }
    }
}
