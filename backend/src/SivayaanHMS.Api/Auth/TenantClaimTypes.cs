namespace SivayaanHMS.Api.Auth;

/// <summary>Custom claim types this API issues and reads, alongside the
/// standard NameIdentifier/Role ones.</summary>
public static class TenantClaimTypes
{
    /// <summary>The clinic (Tenant.Id) a token was issued for. Every
    /// authenticated request is scoped to exactly this tenant — see
    /// HttpCurrentTenantContext.</summary>
    public const string TenantId = "tenant_id";

    /// <summary>The role name carried by a platform-support token. It is
    /// deliberately not a member of <c>UserRole</c>: no clinic can ever
    /// assign it to one of its own users, because the enum a clinic's user
    /// editor writes from does not contain it.</summary>
    public const string PlatformAdminRole = "EnterpriseAdmin";

    /// <summary>Authorization policy names. <see cref="ClinicPolicy"/> is
    /// the default for the whole API — a bare [Authorize] means "a signed-in
    /// user of some clinic", which a platform-support token is not.</summary>
    public const string ClinicPolicy = "Clinic";

    /// <summary>
    /// A clinic's own Admin — the owner. Requires the tenant claim *as well
    /// as* the role, which is the whole reason it exists as a policy: writing
    /// <c>[Authorize(Roles = "Admin")]</c> instead would replace the default
    /// clinic policy rather than add to it, quietly dropping the tenant
    /// requirement that keeps a support token out.
    /// </summary>
    public const string ClinicAdminPolicy = "ClinicAdmin";

    /// <summary>A clinic's Doctor or Admin - not the counter roles (Pharmacy,
    /// Diagnosis). Who may see gynecology records. The tenant claim is required
    /// as well, for the same reason as above.</summary>
    public const string ClinicDoctorOrAdminPolicy = "ClinicDoctorOrAdmin";

    /// <summary>Who may read a patient's lab results away from the lab: Doctor, Admin and the
    /// Diagnosis role - not the pharmacy counter.</summary>
    public const string LabResultsPolicy = "LabResults";

    public const string PlatformAdminPolicy = "PlatformAdmin";
}

public static class ClinicRoles
{
    /// <summary>The same rule as <see cref="TenantClaimTypes.LabResultsPolicy"/>, for an answer that
    /// leaves the results out rather than refusing.</summary>
    public static bool MaySeeLabResults(this System.Security.Claims.ClaimsPrincipal user)
        => user.IsInRole("Doctor") || user.IsInRole("Admin") || user.IsInRole("Diagnosis");
}
