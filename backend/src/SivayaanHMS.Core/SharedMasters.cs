namespace SivayaanHMS.Core;

/// <summary>
/// A master list kept once for every clinic instead of copied into each: supplier import
/// formats, the vaccine schedule, and (in time) medicines, tests and procedures.
///
/// A shared row is one whose <see cref="BaseEntity.TenantId"/> is
/// <see cref="SharedMasters.Owner"/> (no clinic). Every clinic sees the shared rows beside its
/// own; no clinic can change or delete them - only the platform's own maintenance context can
/// (AppDbContext refuses anything else). A clinic adds its own rows as before, and switches a
/// shared one off for itself where the master allows it. See docs/SHARED_MASTERS.md.
/// </summary>
public interface ISharedMaster
{
}

public static class SharedMasters
{
    /// <summary>The <see cref="BaseEntity.TenantId"/> of a shared row: no clinic.</summary>
    public static readonly Guid Owner = Guid.Empty;

    /// <summary>Said when a clinic tries to change a shared row.</summary>
    public const string ReadOnlyMessage =
        "This is part of the shared master list kept by Sivayaan for every clinic, so it can't be changed here. " +
        "Add your own entry instead, or switch this one off for your clinic.";

    public static bool IsShared(BaseEntity row) => row.TenantId == Owner;
}
