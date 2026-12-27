# Finbuckle 11 migration

The solution uses Finbuckle 11.0.3 with .NET 11 and EF Core 11. Tenant IDs remain
strings. `AppTenantInfo` owns the existing `Name` property because the new
`TenantInfo<string>` base only supplies the ID and identifier.

## Resolving and switching tenants

- Read `ITenantContext<AppTenantInfo, string>.TenantInfo` inside a tenant scope.
  Outside HTTP, check `ITenantScopeProvider.HasScope` before reading the property.
- HTTP resolves the claim, header and query string in that order. Only the
  post-authentication root override opens a nested tenant scope for the
  downstream pipeline. Finbuckle allows one tenant assignment per scope.
- Use `RunInTenantScopeAsync<string>` when an operation needs a fresh DI scope.
  For an existing scope, use `using var` with `TenantScope` to pair Finbuckle's
  begin/end calls and restore the caller's tenant on exceptions.
- Resolve tenant-dependent services **after** selecting the tenant. A context
  already constructed for another tenant must never be reused after a switch.

## Data access

`AddHeroDbContext` uses Finbuckle's tenant-aware registration. Global contexts
(tenant catalog and billing) use `AddHeroGlobalDbContext`. The catalog is the
primary store. Use `TenantManager<AppTenantInfo, string>` for cache-aware
updates and the store directly for reads requiring authoritative data.

The tenant query filter is now named. Disable only the soft-delete filter for
trash and restore queries. A tenant-filtered query without a resolved tenant
can return no rows, so an empty result alone does not establish that a job
successfully selected its target database.

See the [Finbuckle version history](https://www.finbuckle.com/Docs/v11.0.3/History)
and [EF Core integration guide](https://www.finbuckle.com/Docs/v11.0.3/EFCore).
