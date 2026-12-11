using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace SivayaanHMS.Api.Controllers;

/// <summary>
/// Refuses a report over more than a year (MaxDays, a financial year in a leap year
/// included). A report reads its whole range into memory to build the rows, so "from
/// 2020" on a busy clinic was the one request that could tie up the server for
/// everyone (load review, 2026-12-11). Applies to every action with <c>from</c> and
/// <c>to</c> query values; either end missing means a single day, which is fine.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class ReportRangeLimitAttribute : ActionFilterAttribute
{
    public const int MaxDays = 366;

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (context.ActionArguments.TryGetValue("from", out var f) && f is DateTime from
            && context.ActionArguments.TryGetValue("to", out var t) && t is DateTime to
            && Math.Abs((to.Date - from.Date).TotalDays) + 1 > MaxDays)
        {
            context.Result = new BadRequestObjectResult(
                $"Choose a range of a year or less ({MaxDays} days at most) - run longer periods a year at a time.");
        }
    }
}
