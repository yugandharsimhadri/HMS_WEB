namespace SivayaanHMS.Core;

/// <summary>
/// When a lab value may be seen outside the laboratory.
///
/// One rule for every department: only once the lab has verified the order. A value still being
/// entered may yet be corrected, and a doctor should not act on it. Anywhere that shows results
/// asks here, so no screen can decide it differently.
/// </summary>
public static class LabRelease
{
    /// <summary>The statuses whose results are out - for use inside a database query.</summary>
    public static readonly LabOrderStatus[] Statuses = [LabOrderStatus.Verified, LabOrderStatus.Completed];

    public static bool IsReleased(this LabOrderStatus status)
        => status is LabOrderStatus.Verified or LabOrderStatus.Completed;
}
