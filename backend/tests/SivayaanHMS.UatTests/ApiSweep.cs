using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using SivayaanHMS.Automation;

namespace SivayaanHMS.UatTests;

/// <summary>One operation of the API, as the API's own OpenAPI document describes it.</summary>
public sealed record ApiOperation(string Method, string Template, IReadOnlyList<ApiParameter> Parameters, bool TakesBody, bool TakesForm)
{
    public string Key => $"{Method} {Template}";
    public override string ToString() => Key;
}

public sealed record ApiParameter(string Name, string In, JsonNode? Schema);

/// <summary>
/// The run's API, every operation of it, and the people the negative tests call it as. Built once
/// per run (the API and its throwaway database are the UAT fixture's), from
/// <c>/openapi/v1.json</c> - so an endpoint added tomorrow is in tomorrow's sweep without
/// anyone listing it.
///
/// The sweeps act as the admin of a clinic registered for them alone, never the seeded test
/// clinic: an empty request to every endpoint may well change things, and the browser tests
/// that share the API must find their clinic as the seed left it.
/// </summary>
public sealed class ApiSweep
{
    /// <summary>Any id in a path or a query: one that no clinic has.</summary>
    public const string NoSuchId = "00000000-0000-0000-0000-0000000000aa";

    private static Task<ApiSweep>? _shared;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public required HttpClient Http { get; init; }
    public required string Api { get; init; }
    public required IReadOnlyList<ApiOperation> Operations { get; init; }

    /// <summary>The admin of the sweep's own clinic.</summary>
    public required string AdminToken { get; init; }

    /// <summary>A Reception login at the sweep's clinic.</summary>
    public required string ReceptionToken { get; init; }

    /// <summary>The seeded test clinic's admin - the other clinic, for the tenancy checks.</summary>
    public required string SeededAdminToken { get; init; }

    /// <summary>Platform support, with the run's own password.</summary>
    public required string SupportToken { get; init; }

    public static async Task<ApiSweep> SharedAsync(AutomationOptions options)
    {
        await Gate.WaitAsync();
        try { return await (_shared ??= CreateAsync(options)); }
        finally { Gate.Release(); }
    }

    private static async Task<ApiSweep> CreateAsync(AutomationOptions options)
    {
        var api = options.ApiBaseUrl.TrimEnd('/');
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

        var doc = JsonNode.Parse(await http.GetStringAsync($"{api}/openapi/v1.json"))
            ?? throw new InvalidOperationException("The API served no OpenAPI document.");
        var operations = new List<ApiOperation>();
        foreach (var (path, item) in doc["paths"]!.AsObject())
        {
            foreach (var (method, operation) in item!.AsObject())
            {
                var parameters = (operation!["parameters"]?.AsArray() ?? [])
                    .Select(p => new ApiParameter((string)p!["name"]!, (string)p["in"]!, p["schema"]?.DeepClone()))
                    .ToList();
                var content = operation["requestBody"]?["content"]?.AsObject();
                var form = content?.Any(c => c.Key.StartsWith("multipart/", StringComparison.Ordinal)) == true;
                operations.Add(new ApiOperation(method.ToUpperInvariant(), path, parameters, content is not null && !form, form));
            }
        }

        // The sweep's own clinic: an admin, every module switched on so the sweep reaches past
        // "this module is switched off", and a front-desk login.
        var code = "neg" + Random.Shared.Next(10_000_000, 99_999_999);
        var password = "Neg-" + Guid.NewGuid().ToString("N")[..16] + "-9a";
        var register = await http.PostAsJsonAsync($"{api}/api/tenants/register",
            new { clinicName = "Negative Sweep Clinic", clinicCode = code, username = "admin", password, phone = "+91 98200 00077" });
        await Ensure(register, "register the sweep's clinic");
        var adminToken = await SignInAsync(http, api, $"admin@{code}", password);
        await SwitchEveryModuleOnAsync(http, api, adminToken);

        var deskPassword = "Desk-" + Guid.NewGuid().ToString("N")[..16] + "-7b";
        using (var add = Request(HttpMethod.Post, $"{api}/api/users", adminToken,
                   JsonContent.Create(new { id = (Guid?)null, localPart = "desk", displayName = "Front Desk", role = "Reception", isActive = true, password = deskPassword, phone = (string?)null })))
            await Ensure(await http.SendAsync(add), "add the sweep's Reception login");
        var receptionToken = await SignInAsync(http, api, $"desk@{code}", deskPassword);

        return new ApiSweep
        {
            Http = http,
            Api = api,
            Operations = operations,
            AdminToken = adminToken,
            ReceptionToken = receptionToken,
            SeededAdminToken = await SignInAsync(http, api, DemoData.AdminUsername, DemoData.AdminPassword),
            SupportToken = await SignInAsync(http, api, "EnterpriseAdmin", options.PlatformPassword),
        };
    }

    public static async Task<string> SignInAsync(HttpClient http, string api, string username, string password)
    {
        var response = await http.PostAsJsonAsync($"{api}/api/auth/login", new { username, password });
        await Ensure(response, $"sign in as {username}");
        var body = await response.Content.ReadFromJsonAsync<JsonObject>();
        return (string?)body?["token"] ?? throw new InvalidOperationException($"Signing in as {username} returned no token.");
    }

    private static async Task SwitchEveryModuleOnAsync(HttpClient http, string api, string token)
    {
        using var get = Request(HttpMethod.Get, $"{api}/api/settings/general", token);
        var response = await http.SendAsync(get);
        await Ensure(response, "read the sweep clinic's settings");
        var settings = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        foreach (var key in settings.Select(p => p.Key).Where(k => k.EndsWith("Enabled", StringComparison.Ordinal)
                     && settings[k]?.GetValueKind() is System.Text.Json.JsonValueKind.False).ToList())
            settings[key] = true;
        using var post = Request(HttpMethod.Post, $"{api}/api/settings/general", token,
            new StringContent(settings.ToJsonString(), Encoding.UTF8, "application/json"));
        await Ensure(await http.SendAsync(post), "switch the sweep clinic's modules on");
    }

    /// <summary>
    /// Calls <paramref name="op"/> with every parameter filled in (a path id no clinic has, a
    /// query's default or a value of its type) and <paramref name="body"/> as JSON when it takes
    /// one - or an empty form when it takes a file. Returns the status code.
    /// </summary>
    public async Task<int> SendAsync(ApiOperation op, string? token, string body = "{}", string? pathValue = null)
    {
        var url = new StringBuilder(Api);
        url.Append(System.Text.RegularExpressions.Regex.Replace(op.Template, @"\{(\w+)[^}]*\}", m =>
            Uri.EscapeDataString(pathValue ?? Filler(op.Parameters.FirstOrDefault(p => p.Name == m.Groups[1].Value)))));
        var query = op.Parameters.Where(p => p.In == "query").ToList();
        if (query.Count > 0)
            url.Append('?').AppendJoin('&', query.Select(p => $"{p.Name}={Uri.EscapeDataString(Filler(p))}"));

        HttpContent? content = op.TakesForm ? new MultipartFormDataContent()
            : op.TakesBody ? new StringContent(body, Encoding.UTF8, "application/json")
            : null;
        using var request = Request(new HttpMethod(op.Method), url.ToString(), token, content);
        using var response = await Http.SendAsync(request);
        return (int)response.StatusCode;
    }

    /// <summary>A value of the parameter's own type: its default if it has one.</summary>
    public static string Filler(ApiParameter? p)
    {
        var schema = p?.Schema;
        if (schema?["default"] is { } fallback) return fallback.ToString();
        if (schema?["enum"]?.AsArray().FirstOrDefault() is { } first) return first.ToString();
        var format = (string?)schema?["format"];
        var type = schema?["type"]?.ToJsonString() ?? "";
        return format switch
        {
            "uuid" => NoSuchId,
            "date-time" => "2026-12-18T10:00:00",
            "date" => "2026-12-18",
            _ when type.Contains("integer") || type.Contains("number") => "1",
            _ when type.Contains("boolean") => "true",
            _ => "x",
        };
    }

    public static HttpRequestMessage Request(HttpMethod method, string url, string? token, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = content };
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static async Task Ensure(HttpResponseMessage response, string what)
    {
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Could not {what}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
    }
}
