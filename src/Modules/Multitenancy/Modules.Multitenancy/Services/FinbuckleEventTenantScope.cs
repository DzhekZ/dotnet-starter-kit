using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using FSH.Framework.Eventing.Abstractions;
using FSH.Framework.Shared.Multitenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FSH.Modules.Multitenancy.Services;

/// <summary>
/// Finbuckle-backed <see cref="IEventTenantScope"/>. Installs the ambient tenant context
/// (an AsyncLocal in Finbuckle) for the duration of an integration-event dispatch so that
/// handler DbContexts resolved afterwards capture a real <c>TenantInfo</c> instead of the
/// null one a background scope would otherwise carry.
///
/// <see cref="ExecuteAsync"/> resolves the full tenant (including a dedicated connection string)
/// before the action constructs consumers, in the same async flow.
/// </summary>
public sealed class FinbuckleEventTenantScope : IEventTenantScope
{
    private readonly ITenantContext<AppTenantInfo, string> _accessor;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<FinbuckleEventTenantScope> _logger;

    public FinbuckleEventTenantScope(
        ITenantContext<AppTenantInfo, string> accessor,
        IServiceScopeFactory scopeFactory,
        ILogger<FinbuckleEventTenantScope> logger)
    {
        _accessor = accessor;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public IDisposable Begin(string? tenantId)
    {
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            // Global events: leave the ambient context untouched.
            return NoopScope.Instance;
        }

        return new TenantScope(_accessor, new AppTenantInfo(tenantId, tenantId));
    }

    public async Task ExecuteAsync(
        string? tenantId,
        Func<CancellationToken, Task> action,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        var previous = _accessor is ITenantScopeProvider { HasScope: false } ? null : _accessor.TenantInfo;
        if (string.IsNullOrWhiteSpace(tenantId) ||
            (string.Equals(previous?.Id, tenantId, StringComparison.Ordinal) &&
             !string.IsNullOrWhiteSpace(previous?.ConnectionString)))
        {
            await action(ct).ConfigureAwait(false);
            return;
        }

        var tenant = await FindTenantAsync(tenantId, ct).ConfigureAwait(false);
        if (tenant is null || !tenant.IsActive)
        {
            _logger.LogWarning("Event tenant {TenantId} is missing or inactive; dispatching with tenant identity only", tenantId);
            tenant = new AppTenantInfo(tenantId, tenantId);
        }

        using var scope = new TenantScope(_accessor, tenant);
        await action(ct).ConfigureAwait(false);
    }

    private async Task<AppTenantInfo?> FindTenantAsync(string tenantId, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<TenantManager<AppTenantInfo, string>>();
        return await manager.GetAsync(tenantId, ct).ConfigureAwait(false);
    }

    private sealed class NoopScope : IDisposable
    {
        public static readonly NoopScope Instance = new();
        public void Dispose() { }
    }
}
