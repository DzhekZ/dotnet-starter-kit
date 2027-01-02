using Finbuckle.MultiTenant.Abstractions;
using FSH.Framework.Core.Common;
using FSH.Framework.Shared.Identity.Claims;
using FSH.Framework.Shared.Multitenancy;
using Hangfire.Client;
using Hangfire.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace FSH.Framework.Jobs;

public class FshJobFilter : IClientFilter
{
    private static readonly ILog Logger = LogProvider.GetCurrentClassLogger();

    private readonly IServiceProvider _services;

    public FshJobFilter(IServiceProvider services) => _services = services;

    public void OnCreating(CreatingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        using var scope = _services.CreateScope();

        var httpContextAccessor = scope.ServiceProvider.GetService<IHttpContextAccessor>();
        var httpContext = httpContextAccessor?.HttpContext;

        if (httpContext is null)
        {
            // No HTTP context (e.g. recurring/background job creation) – skip setting tenant/user.
            Logger.DebugFormat("Creating job {0}.{1} outside an HTTP request; no request parameters to copy.",
                context.Job.Method.ReflectedType?.FullName, context.Job.Method.Name);
            return;
        }

        var mtAccessor = scope.ServiceProvider.GetService<ITenantContext<string>>();
        var tenantInfo = mtAccessor is ITenantScopeProvider { HasScope: false } ? null : mtAccessor?.TenantInfo;
        if (tenantInfo is not null)
        {
            context.SetJobParameter(MultitenancyConstants.Identifier, tenantInfo);
        }

        var userId = httpContext.User.GetUserId();
        if (!string.IsNullOrEmpty(userId))
        {
            context.SetJobParameter(QueryStringKeys.UserId, userId);
        }
    }

    public void OnCreated(CreatedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        Logger.InfoFormat("Job {0}.{1} created with {2} parameters.",
            context.Job.Method.ReflectedType?.FullName, context.Job.Method.Name, context.Parameters.Count);
    }
}
