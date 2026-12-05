using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>
/// A concession someone at a counter is asking to give: the amount in rupees, why,
/// who they are, whether they may go past the limit (an Admin may), and the limit
/// that applies to this kind of bill (a percentage of the bill, from Settings).
/// </summary>
public sealed record ConcessionGrant(
    ConcessionBill Bill, decimal Amount, string? Reason, string? By, bool CanExceed, decimal MaxPercent);

/// <summary>A concession that passed <see cref="ConcessionRules.Check"/>: what to store.</summary>
public sealed record ApprovedConcession(decimal Amount, string? Reason, string? By)
{
    public static readonly ApprovedConcession None = new(0, null, null);
}

/// <summary>
/// The one set of rules every bill's concession goes through, so that a limit set in
/// Settings means the same thing at every counter:
///   - it cannot be negative, or more than the bill it is taken off;
///   - any concession needs a reason;
///   - it may be at most the bill type's percentage of the bill, unless the person
///     giving it is an Admin, who may give more.
/// The bill it is measured against is the amount before the concession - after any
/// package price, which is a price and not a concession.
/// </summary>
public static class ConcessionRules
{
    public static string Label(ConcessionBill bill) => bill switch
    {
        ConcessionBill.Opd => "an OPD fee",
        ConcessionBill.Pharmacy => "a pharmacy bill",
        ConcessionBill.Diagnostics => "a diagnostics bill",
        ConcessionBill.Lab => "a lab bill",
        ConcessionBill.Procedures => "a procedure bill",
        ConcessionBill.Dental => "a dental case",
        ConcessionBill.Inpatient => "an IP bill",
        _ => "this bill"
    };

    /// <summary>The most this bill may carry without an Admin, in rupees.</summary>
    public static decimal MaxAmount(decimal billAmount, decimal maxPercent)
        => Math.Round(Math.Max(0, billAmount) * Math.Clamp(maxPercent, 0, 100) / 100m, 2, MidpointRounding.ToZero);

    /// <param name="existing">What the bill already carries, when it is being edited. The same
    /// amount re-saved (adding a test, changing the payment mode) keeps who gave it and is not
    /// measured against the limit again - an Admin's concession must not lock a bill against
    /// the desk's later edits. Any change to the amount is checked afresh.</param>
    public static ApprovedConcession Check(ConcessionGrant grant, decimal billAmount, ApprovedConcession? existing = null)
    {
        var amount = Math.Round(grant.Amount, 2);
        if (amount < 0) throw new InvalidOperationException("A concession cannot be negative.");
        if (amount == 0) return ApprovedConcession.None;

        if (amount > billAmount)
            throw new InvalidOperationException(
                $"The concession ({amount:0.00}) is more than the bill ({billAmount:0.00}).");

        if (existing is { Amount: > 0 } kept && kept.Amount == amount)
            return string.IsNullOrWhiteSpace(grant.Reason) || grant.Reason.Trim() == kept.Reason
                ? kept
                : kept with { Reason = grant.Reason.Trim() };

        if (string.IsNullOrWhiteSpace(grant.Reason))
            throw new InvalidOperationException("Give a reason for the concession.");

        var max = MaxAmount(billAmount, grant.MaxPercent);
        if (amount > max && !grant.CanExceed)
            throw new InvalidOperationException(grant.MaxPercent <= 0
                ? $"Concessions on {Label(grant.Bill)} need an Admin - none is allowed otherwise. Ask an Admin, or set a limit under Settings > Features > Concession limits."
                : $"The most concession allowed on {Label(grant.Bill)} is {grant.MaxPercent:0.##}% ({max:0.00} on this bill). Only an Admin can give more.");

        var reason = grant.Reason.Trim();
        return new ApprovedConcession(amount, reason.Length > 200 ? reason[..200] : reason, grant.By);
    }
}
