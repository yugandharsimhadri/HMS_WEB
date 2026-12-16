using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace SivayaanHMS.Api;

/// <summary>
/// A rule a service refuses ("Say why the case is being cancelled.") is the user's to fix, so it
/// comes back as a 400 with that sentence, which the screen shows as it is.
///
/// Every controller used to carry its own try/catch for this - about sixty copies. Only a
/// refusal our own code wrote is turned into an answer: the framework throws the same exception
/// type for faults of its own ("Sequence contains no elements"), and that text means nothing at a
/// front desk. Those stay errors - a 500, with the detail in the log.
///
/// A controller that answers a refusal differently (a 409, or a note beside a saved bill) still
/// catches it itself, and then this never sees it.
/// </summary>
public sealed class RuleErrorFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        if (!IsRule(context.Exception)) return;
        context.Result = new BadRequestObjectResult(context.Exception.Message);
        context.ExceptionHandled = true;
    }

    /// <summary><see cref="Exception.Source"/> is the assembly that threw.</summary>
    public static bool IsRule(Exception ex)
        => ex is InvalidOperationException && ex.Source?.StartsWith("SivayaanHMS", StringComparison.Ordinal) == true;
}
