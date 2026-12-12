namespace SivayaanHMS.Data;

/// <summary>
/// The clinic making the current request. Populated by the API layer from
/// the caller's auth claim — never from a request body or query string, so
/// a client can never ask to see, or write into, another tenant's data by
/// simply changing an id. <see cref="AppDbContext"/> uses this for both the
/// global read filter and to stamp new rows on save; see the tenancy
/// decision in SAAS_MIGRATION.md.
/// </summary>
public interface ICurrentTenantContext
{
    Guid TenantId { get; }
}

/// <summary>The default for design-time and any context built without a
/// real request — resolves to a tenant nothing belongs to, so a missing DI
/// registration reads back zero rows rather than leaking across tenants.</summary>
public class NullCurrentTenantContext : ICurrentTenantContext
{
    public Guid TenantId => Guid.Empty;
}

/// <summary>A fixed tenant, known up front rather than resolved from a
/// request — signup provisioning a brand-new tenant before any user or
/// token exists for it, a background job working one tenant at a time.</summary>
public class StaticTenantContext(Guid tenantId) : ICurrentTenantContext
{
    public Guid TenantId { get; } = tenantId;
}

/// <summary>
/// The platform's own maintenance of the shared masters (supplier formats, vaccine schedule...)
/// - the only context that may add, change or delete a shared row (<see cref="Core.ISharedMaster"/>
/// with no clinic). Used by the platform console's master screens and by the seeders that
/// create the shared rows; never resolved from a request. Its <see cref="TenantId"/> is no
/// clinic, so it reads the shared rows and nothing of any clinic's.
/// </summary>
public sealed class PlatformTenantContext : ICurrentTenantContext
{
    public Guid TenantId => Core.SharedMasters.Owner;
}
