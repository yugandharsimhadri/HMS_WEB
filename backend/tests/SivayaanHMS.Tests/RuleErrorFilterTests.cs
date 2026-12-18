using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Api;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>Which errors reach the desk as a sentence, and which stay a fault in the log.</summary>
[Trait("Category", TestCategory.Dev)]
[Trait("Kind", TestCategory.Negative)]
public class RuleErrorFilterTests
{
    private static ExceptionContext Handle(Exception ex)
    {
        var context = new ExceptionContext(
            new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), []) { Exception = ex };
        new RuleErrorFilter().OnException(context);
        return context;
    }

    [Fact]
    public void A_rule_our_own_code_refused_is_a_400_with_its_sentence()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => AuditLog.RequireReason(" ", "the case is being cancelled"));
        var context = Handle(ex);

        Assert.True(context.ExceptionHandled);
        Assert.Equal(ex.Message, Assert.IsType<BadRequestObjectResult>(context.Result).Value);
    }

    [Fact]
    public async Task The_same_thrown_inside_awaited_code_is_too()
    {
        static async Task Refuse() { await Task.Yield(); AuditLog.RequireReason(null, "it is being cancelled"); }
        Assert.True(Handle(await Assert.ThrowsAsync<InvalidOperationException>(Refuse)).ExceptionHandled);
    }

    [Fact]
    public void The_frameworks_own_error_of_the_same_type_is_not_shown_to_anybody()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Array.Empty<int>().First());
        var context = Handle(ex);
        Assert.False(context.ExceptionHandled);
        Assert.Null(context.Result);
    }

    [Fact]
    public void Any_other_error_is_left_alone()
        => Assert.False(Handle(new ArgumentException("no")).ExceptionHandled);

    [Fact]
    public async Task One_part_of_a_screen_failing_leaves_the_rest()
    {
        using var parts = new ScreenParts(NullLogger.Instance);
        var good = parts.ReadAsync("good", () => Task.FromResult<string?>("here"));
        var bad = parts.ReadAsync<string>("bad", () => throw new TimeoutException());
        var off = parts.ReadAsync("off", () => Task.FromResult<string?>("never read"), wanted: false);
        await Task.WhenAll(good, bad, off);

        Assert.Equal("here", await good);
        Assert.Null(await bad);
        Assert.Null(await off);
        Assert.Equal(["bad"], parts.NotLoaded());
    }

    [Fact]
    public async Task Every_part_failing_is_an_error_not_an_empty_screen()
    {
        using var parts = new ScreenParts(NullLogger.Instance);
        await parts.ReadAsync<string>("one", () => throw new TimeoutException());
        await parts.ReadAsync<string>("two", () => throw new TimeoutException());
        Assert.Throws<AggregateException>(() => parts.NotLoaded());
    }

    [Fact]
    public async Task A_screen_never_takes_more_than_three_connections_at_once()
    {
        using var parts = new ScreenParts(NullLogger.Instance);
        int now = 0, most = 0;
        var gate = new Lock();
        await Task.WhenAll(Enumerable.Range(0, 12).Select(i => parts.ReadAsync($"p{i}", async () =>
        {
            lock (gate) most = Math.Max(most, ++now);
            await Task.Delay(15);
            lock (gate) now--;
            return "x";
        })));
        Assert.InRange(most, 1, ScreenParts.Parallelism);
    }
}
