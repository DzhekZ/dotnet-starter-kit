using Finbuckle.MultiTenant.Abstractions;

namespace FSH.Framework.Shared.Multitenancy;

/// <summary>Pairs Finbuckle's BeginScope and EndScope for code that owns its DI scope.
/// BeginScope replaces the ambient context, so nested operations must restore their caller.</summary>
public sealed class TenantScope : IDisposable
{
    private readonly ITenantScopeProvider _provider;
    private readonly ITenantContext<AppTenantInfo, string> _context;
    private readonly bool _hadScope;
    private readonly AppTenantInfo? _previous;
    private bool _disposed;

    public TenantScope(ITenantContext<AppTenantInfo, string> context, AppTenantInfo? tenant)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _provider = (ITenantScopeProvider)context;
        _hadScope = _provider.HasScope;
        _previous = _hadScope ? context.TenantInfo : null;
        _provider.BeginScope();
        _context.TenantInfo = tenant;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _provider.EndScope();
        if (_hadScope)
        {
            _provider.BeginScope();
            _context.TenantInfo = _previous;
        }
    }
}
