using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Api.Controllers;
using SivayaanHMS.Api.Documents;
using SivayaanHMS.Core;

namespace SivayaanHMS.Tests;

/// <summary>
/// The Reception login: the front desk and nothing else. Every endpoint is closed to it unless
/// marked [FrontDesk], and this is the list of those that are - opening one more means changing
/// it here, on purpose.
/// </summary>
[Trait("Category", TestCategory.Dev)]
[Trait("Kind", TestCategory.Negative)]
public sealed class FrontDeskTests
{
    /// <summary>Every endpoint a Reception login may call, as "VERB route".</summary>
    private static readonly string[] Open =
    [
        "GET api/app/festive",
        "GET api/app/start",
        "GET api/appointments",
        "GET api/auth/options",
        "GET api/diagnostics/bills/by-patient/{patientId:guid}",
        "GET api/display/board",
        "GET api/doctors",
        "GET api/patients",
        "GET api/patients/lookup",
        "GET api/patients/{id:guid}",
        "GET api/patients/{id:guid}/history",
        "GET api/patients/{id:guid}/record",
        "GET api/pharmacy/sales/by-patient/{patientId:guid}",
        "GET api/print/appointment/{appointmentId:guid}",
        "GET api/print/bill/{saleId:guid}",
        "GET api/print/diagnostic-bill/{billId:guid}",
        "GET api/print/prescription/{visitId:guid}",
        "GET api/print/receipt/{visitId:guid}",
        "GET api/settings/clinic",
        "GET api/settings/document-theme",
        "GET api/settings/general",
        "GET api/settings/pharmacy",
        "GET api/visits",
        "GET api/visits/by-patient/{patientId:guid}",
        "GET api/visits/day",
        "GET api/visits/fee-cover",
        "GET api/visits/{id:guid}",
        "GET api/whatsapp/status",
        "POST api/appointments",
        "POST api/appointments/{id:guid}/cancel",
        "POST api/appointments/{id:guid}/check-in",
        "POST api/appointments/{id:guid}/reschedule",
        "POST api/appointments/{id:guid}/welcome",
        "POST api/auth/change-password",
        "POST api/auth/forgot-password",
        "POST api/auth/login",
        "POST api/auth/resend-reset-code",
        "POST api/auth/reset-password",
        "POST api/auth/verify-reset-code",
        "POST api/patients",
        "POST api/patients/{id:guid}/remove",
        "POST api/visits",
        "POST api/visits/{id:guid}/collect-fee",
        "POST api/visits/{id:guid}/status",
        "POST api/whatsapp/documents",
    ];

    /// <summary>Every controller action, with its verb and route, and whether Reception may call it.</summary>
    private static IEnumerable<(string Endpoint, bool Open)> Endpoints()
    {
        var controllers = typeof(PatientsController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract);
        foreach (var controller in controllers)
        {
            var prefix = controller.GetCustomAttribute<RouteAttribute>()?.Template ?? "";
            var classOpen = controller.IsDefined(typeof(FrontDeskAttribute));
            foreach (var action in controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                foreach (var verb in action.GetCustomAttributes<HttpMethodAttribute>())
                {
                    var route = string.IsNullOrEmpty(verb.Template) ? prefix : $"{prefix}/{verb.Template}";
                    var open = classOpen || action.IsDefined(typeof(FrontDeskAttribute));
                    yield return ($"{verb.HttpMethods.Single()} {route}", open);
                }
            }
        }
    }

    [Fact]
    public void Reception_opens_exactly_the_front_desk_endpoints()
    {
        var actual = Endpoints().Where(e => e.Open).Select(e => e.Endpoint).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(string.Join("\n", Open.Order(StringComparer.Ordinal)), string.Join("\n", actual));
    }

    [Theory]
    [InlineData("GET api/visits/{id:guid}/consultation")]
    [InlineData("POST api/visits/{id:guid}/consultation")]
    [InlineData("GET api/visits/{id:guid}/history")]
    [InlineData("GET api/patients/{id:guid}/lab-results")]
    [InlineData("POST api/settings/general")]
    [InlineData("GET api/print/lab-report/{orderId:guid}")]
    [InlineData("POST api/pharmacy/sales")]
    [InlineData("GET api/reports/collections")]
    [InlineData("GET api/dashboard")]
    public void Clinical_records_money_reports_and_settings_stay_closed(string endpoint)
    {
        var known = Endpoints().Where(e => e.Endpoint == endpoint).ToList();
        if (known.Count == 0) return;   // a route renamed since: the list above still holds
        Assert.All(known, e => Assert.False(e.Open, $"{endpoint} is open to Reception"));
    }

    private static AuthorizationFilterContext Call(UserRole role, params object[] metadata)
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role.ToString())], "test")),
        };
        var action = new ActionDescriptor { EndpointMetadata = metadata.ToList() };
        var context = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), action), []);
        new FrontDeskFilter().OnAuthorization(context);
        return context;
    }

    [Fact]
    public void Reception_is_refused_an_unmarked_endpoint_with_a_sentence()
    {
        var refused = Assert.IsType<ObjectResult>(Call(UserRole.Reception).Result);
        Assert.Equal(StatusCodes.Status403Forbidden, refused.StatusCode);
        Assert.Equal("A Reception login cannot open this. Ask an Admin.", refused.Value);
    }

    [Fact]
    public void Reception_passes_a_marked_or_anonymous_endpoint()
    {
        Assert.Null(Call(UserRole.Reception, new FrontDeskAttribute()).Result);
        Assert.Null(Call(UserRole.Reception, new AllowAnonymousAttribute()).Result);
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.Doctor)]
    [InlineData(UserRole.Pharmacy)]
    [InlineData(UserRole.Diagnosis)]
    public void Every_other_role_is_left_as_it_was(UserRole role)
        => Assert.Null(Call(role).Result);

    [Fact]
    public void The_front_desk_sends_only_what_it_may_print()
        => Assert.Equal(
            [ClinicDocumentKind.Prescription, ClinicDocumentKind.OpdReceipt, ClinicDocumentKind.PharmacyBill, ClinicDocumentKind.DiagnosticBill],
            FrontDesk.Documents.Order());

    [Fact]
    public void A_new_role_needs_no_migration_because_roles_are_stored_as_numbers()
        => Assert.Equal(5, (int)UserRole.Reception);
}
