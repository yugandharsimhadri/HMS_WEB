using System.Net;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SivayaanHMS.Api.Auth;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

var builder = WebApplication.CreateBuilder(args);

// Loaded last so it overrides appsettings.json, and git-ignored so it never
// leaves the machine. This is where a developer's own database password and
// the platform-support password live — see docs/POSTGRESQL_SETUP.md and
// docs/PLATFORM_ADMIN.md for the few lines to put in it. Optional in the
// sense that the app starts without it as long as the database password
// arrives some other way (Database__Password); EnterpriseAdmin is then
// simply unable to sign in, which is the correct failure for a credential
// nobody set.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// Log files, on any server outside Development: the main log (the app's own
// work, every API request, everyone's warnings and errors) and the messages
// log (every reset request and every SivaCom/WhatsApp call). Each has its own
// on/off switch. IIS keeps no logs of its own for us. See MessagingLog.
SivayaanHMS.Api.MessagingLog.AddFiles(builder);

// ── Database ─────────────────────────────────────────────────────────────
// Everything about the database comes from the Database section of
// appsettings — host, port, name, role, password, SSL, pool sizes, timeouts
// — bound once here into DatabaseOptions, which is the only place a
// connection string is ever assembled. See docs/POSTGRESQL_SETUP.md.
//
// Validated up front, so a missing password fails at startup with a message
// that names the key, rather than at the first request with an
// authentication error that names nothing.
builder.Services.Configure<DatabaseOptions>(builder.Configuration.GetSection(DatabaseOptions.SectionName));

var database = builder.Configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>()
    ?? throw new InvalidOperationException("The Database section is not configured.");

if (string.IsNullOrWhiteSpace(database.ConnectionString) && string.IsNullOrWhiteSpace(database.Password))
    throw new InvalidOperationException(
        "Database:Password is not configured. Put it in appsettings.Local.json (development), " +
        "appsettings.Production.json (server), or the Database__Password environment variable.");

var connectionString = database.BuildConnectionString();

// AddDbContextFactory rather than AddDbContext: every domain service takes
// IDbContextFactory<AppDbContext> and opens a short-lived context per call
// (the same pattern the desktop's services already used with
// IDbContextFactory), not one context per request.
builder.Services.AddDbContextFactory<AppDbContext>(options => options.UseNpgsql(connectionString));

// Deliberately no EnableRetryOnFailure() yet.
//
// It is the standard advice for a networked database, and turning it on
// today would break nine call sites at *runtime* rather than at compile
// time: EF Core refuses to let user code open its own transaction under a
// retrying execution strategy, because it cannot safely replay a
// transaction it did not begin. PharmacyService, DiagnosticsService,
// PathologyLabService, ProcedureBillsService and DataHealthService all do
// exactly that.
//
// Enabling it is a deliberate piece of work — wrap each of those bodies in
// CreateExecutionStrategy().ExecuteAsync(...) and re-examine anything inside
// them that is not safe to run twice. Until then a transient network fault
// surfaces as an error rather than a retry, which against a local instance
// is the right trade.

// ── Tenancy and identity ────────────────────────────────────────────────
// HttpCurrentTenantContext/HttpCurrentUserContext read the validated JWT
// per request; AppDbContext's constructor picks them up automatically
// through IDbContextFactory<AppDbContext> above.
//
// Singleton, not Scoped: AddDbContextFactory resolves AppDbContext's
// constructor arguments from the root provider (that's what lets the
// factory itself be a long-lived singleton), and the root provider refuses
// to hand out a Scoped service - ASP.NET Core throws at the first call
// rather than risk one request's scoped instance leaking into another's
// context. That's safe here specifically because neither class holds any
// per-request state itself - both just read IHttpContextAccessor.HttpContext
// fresh on every property access, and that accessor is itself safe to read
// from anywhere via AsyncLocal.
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ICurrentTenantContext, HttpCurrentTenantContext>();
builder.Services.AddSingleton<ICurrentUserContext, HttpCurrentUserContext>();
builder.Services.AddSingleton<IClock, SystemClock>();

// ── Domain services ──────────────────────────────────────────────────────
// Every one of these is the same class the desktop's Pharma.App used,
// unchanged in shape - only the collaborators (IDbContextFactory, IClock,
// ILogger) differ in where they come from.
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<OpdService>();
builder.Services.AddScoped<WaitingDisplayService>();
builder.Services.AddScoped<ConcessionLedger>();
builder.Services.AddScoped<PharmacyService>();
builder.Services.AddScoped<AppointmentsService>();
builder.Services.AddScoped<SivayaanHMS.Data.Messaging.WhatsAppReminders>();
builder.Services.AddScoped<SivayaanHMS.Api.Documents.ClinicDocuments>();
builder.Services.AddScoped<SivayaanHMS.Api.Documents.WhatsAppMessages>();
builder.Services.AddScoped<PediatricsService>();
builder.Services.AddScoped<SharedMasterService>();
builder.Services.AddScoped<GynecologyService>();
builder.Services.AddScoped<ClinicalHistoryService>();
builder.Services.AddScoped<DentistService>();
builder.Services.AddScoped<DentalRecordsService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<DiagnosticsService>();
builder.Services.AddScoped<PathologyLabService>();
builder.Services.AddScoped<LabResultsService>();
builder.Services.AddScoped<ProcedureBillsService>();
builder.Services.AddScoped<InpatientService>();
builder.Services.AddScoped<DataHealthService>();
builder.Services.AddScoped<SivayaanHMS.Data.Import.PurchaseImportService>();

// ── Outbound messages (welcome, password-reset codes) ────────────────────
// WhatsApp when it is configured, the log when it is not. Chosen here once,
// at startup, from whether the WhatsApp section actually carries both a
// token and a phone number id — so a half-filled section falls back loudly
// rather than failing at the first reset somebody needs.
builder.Services.Configure<SivayaanHMS.Data.Messaging.WhatsAppOptions>(
    builder.Configuration.GetSection(SivayaanHMS.Data.Messaging.WhatsAppOptions.SectionName));

var whatsApp = builder.Configuration
    .GetSection(SivayaanHMS.Data.Messaging.WhatsAppOptions.SectionName)
    .Get<SivayaanHMS.Data.Messaging.WhatsAppOptions>() ?? new SivayaanHMS.Data.Messaging.WhatsAppOptions();

// SivaCom:Enabled is the one switch for OTP authentication through the
// central messaging service:
//
//   true  — SivaCom generates, sends and verifies reset codes and sends the
//           welcome message. This application still owns the user, the
//           reset transaction and the password. See docs/PASSWORD_RESET.md.
//   false (default) — the normal flow, as it always was: this application's
//           own PasswordResetCodes table, sent through WhatsApp or the log.
//
// Enabled with the section incomplete refuses to start, rather than quietly
// falling back and leaving every reset to fail at the first click.
builder.Services.Configure<SivayaanHMS.Data.Messaging.SivaComOptions>(
    builder.Configuration.GetSection(SivayaanHMS.Data.Messaging.SivaComOptions.SectionName));

var sivaCom = builder.Configuration.GetSection(SivayaanHMS.Data.Messaging.SivaComOptions.SectionName)
    .Get<SivayaanHMS.Data.Messaging.SivaComOptions>() ?? new();

if (sivaCom.Enabled)
{
    if (!sivaCom.IsConfigured)
        throw new InvalidOperationException(
            "SivaCom:Enabled is true but the SivaCom section is incomplete. Set SivaCom:BaseUrl, ClientId, " +
            "KeyId and Secret (Secret in appsettings.Production.json or SivaCom__Secret) — see docs/PASSWORD_RESET.md.");

    // No HttpClient timeout of its own: SivaComClient applies
    // SivaCom:TimeoutSeconds per call and turns expiry into TEMPORARY_ERROR.
    builder.Services.AddHttpClient<SivayaanHMS.Data.Messaging.SivaComClient>(c => c.Timeout = Timeout.InfiniteTimeSpan);
    builder.Services.AddTransient<SivayaanHMS.Data.Messaging.IOtpGateway, SivayaanHMS.Data.Messaging.SivaComOtpGateway>();
    builder.Services.AddTransient<SivayaanHMS.Data.Messaging.IMessageSender, SivayaanHMS.Data.Messaging.SivaComMessageSender>();
}
else
{
    if (whatsApp.IsConfigured)
    {
        // A typed client, so the handler is pooled rather than a new socket per
        // message, and the timeout is ours rather than the 100-second default —
        // a clinic waiting on a signup form should not wait that long for Meta.
        builder.Services.AddHttpClient<SivayaanHMS.Data.Messaging.IMessageSender,
                                       SivayaanHMS.Data.Messaging.WhatsAppCloudMessageSender>(
            client => client.Timeout = TimeSpan.FromSeconds(15));
    }
    else
    {
        builder.Services.AddSingleton<SivayaanHMS.Data.Messaging.IMessageSender,
                                      SivayaanHMS.Data.Messaging.LoggingMessageSender>();
    }

    builder.Services.AddScoped<SivayaanHMS.Data.Messaging.IOtpGateway, SivayaanHMS.Data.Messaging.LocalOtpGateway>();
}

builder.Services.AddScoped<PasswordResetFlow>();

// PasswordReset:Enabled — whether "Forgot password" is offered at all. Off,
// users ask their clinic admin, as before OTP reset existed. See
// PasswordResetOptions and docs/PASSWORD_RESET.md.
builder.Services.Configure<PasswordResetOptions>(builder.Configuration.GetSection(PasswordResetOptions.SectionName));
// WhatsApp for the whole solution (on by default) and the starting value for a new
// clinic (off by default); each clinic is then switched by platform support. See MessagingOptions.
builder.Services.Configure<SivayaanHMS.Data.Messaging.MessagingOptions>(
    builder.Configuration.GetSection(SivayaanHMS.Data.Messaging.MessagingOptions.SectionName));

// ── Auth ─────────────────────────────────────────────────────────────────
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
builder.Services.AddSingleton<JwtTokenService>();

var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
    ?? throw new InvalidOperationException("Jwt configuration section is missing.");

// A clinic's whole patient record sits behind this key. The development
// default in appsettings.json is deliberately obvious filler text so a
// forgotten override is loud, not a quiet vulnerability discovered later.
if (!builder.Environment.IsDevelopment() && jwt.Key.Contains("REPLACE-BEFORE-PRODUCTION"))
    throw new InvalidOperationException(
        "Jwt:Key is still the development placeholder. Set a real signing key via environment " +
        "variable or secret store before running outside Development.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key))
        };
    });

// ── Platform support identity ────────────────────────────────────────────
// EnterpriseAdmin belongs to no clinic. Its password comes from config, not
// source: the desktop could compile it in because the binary sat on one
// clinic's PC, but on a server it is a single key to every clinic on the
// estate, and source is the one place a secret is certain to be cloned,
// pushed and kept forever in history.
builder.Services.Configure<PlatformAdminOptions>(
    builder.Configuration.GetSection(PlatformAdminOptions.SectionName));
builder.Services.AddSingleton<PlatformAdminService>();

// The Enterprise Admin watch: counts in memory on the request path, saved and recounted by
// the worker, read by the console. Enterprise:WatchEnabled (on by default) off stops the
// counting and the worker; the console then shows what was counted before.
var enterpriseWatch = builder.Configuration.GetValue("Enterprise:WatchEnabled", true);
builder.Services.AddSingleton<SivayaanHMS.Data.Enterprise.EnterpriseWatch>();
builder.Services.AddSingleton<SivayaanHMS.Data.Enterprise.EnterpriseRollup>();
builder.Services.AddScoped<SivayaanHMS.Data.Enterprise.EnterpriseHealthService>();
builder.Services.AddScoped<SivayaanHMS.Data.Enterprise.FestiveCalendar>();
builder.Services.AddScoped<SivayaanHMS.Data.Enterprise.FestiveThemeService>();
if (enterpriseWatch) builder.Services.AddHostedService<SivayaanHMS.Api.Enterprise.EnterpriseWatchWorker>();

var platformAdmin = builder.Configuration.GetSection(PlatformAdminOptions.SectionName)
    .Get<PlatformAdminOptions>() ?? new PlatformAdminOptions();

if (!builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(platformAdmin.Password))
    throw new InvalidOperationException(
        "PlatformAdmin:Password is not configured. This account can reset any clinic admin's password " +
        "on the platform — set one via the PlatformAdmin__Password environment variable or a secret " +
        "store before running outside Development.");

// ── Authorization ────────────────────────────────────────────────────────
// Two audiences that must never overlap. The clinic policy is the *default*,
// so a bare [Authorize] anywhere in this API means "a signed-in user of some
// clinic" — and a support token, which carries no tenant claim, fails it.
// That keeps EnterpriseAdmin out of patient data by construction, rather
// than by every controller author remembering to say so.
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(TenantClaimTypes.ClinicPolicy, policy =>
        policy.RequireAuthenticatedUser().RequireClaim(TenantClaimTypes.TenantId));

    // Note the tenant claim is required here too, not just the role — see
    // ClinicAdminPolicy's own comment for why that matters.
    options.AddPolicy(TenantClaimTypes.ClinicAdminPolicy, policy =>
        policy.RequireAuthenticatedUser()
              .RequireClaim(TenantClaimTypes.TenantId)
              .RequireRole(nameof(UserRole.Admin)));

    options.AddPolicy(TenantClaimTypes.ClinicDoctorOrAdminPolicy, policy =>
        policy.RequireAuthenticatedUser()
              .RequireClaim(TenantClaimTypes.TenantId)
              .RequireRole(nameof(UserRole.Doctor), nameof(UserRole.Admin)));

    options.AddPolicy(TenantClaimTypes.LabResultsPolicy, policy =>
        policy.RequireAuthenticatedUser().RequireClaim(TenantClaimTypes.TenantId)
            .RequireRole(nameof(UserRole.Doctor), nameof(UserRole.Admin), nameof(UserRole.Diagnosis)));

    options.AddPolicy(TenantClaimTypes.PlatformAdminPolicy, policy =>
        policy.RequireAuthenticatedUser().RequireRole(TenantClaimTypes.PlatformAdminRole));

    options.DefaultPolicy = options.GetPolicy(TenantClaimTypes.ClinicPolicy)!;
});

// Enums as strings ("Male", not 1) - a JSON API read by a TypeScript
// frontend should never make someone go look up what 1 means in a C# enum.
//
// IgnoreCycles: this schema has real bidirectional navigations (Visit.Patient
// <-> Patient.Visits, DentalCase.Sittings/Payments, LabOrder.Reports.Results,
// and more) - ported straight off the desktop, where nothing ever serialized
// the object graph, so nothing ever surfaced this. The first controller that
// returns a Visit with its Patient Included threw "possible object cycle
// detected" here in real browser testing, not a hunch - this guards every
// future endpoint against the same class of bug rather than patching one
// controller.
// A rule a service refuses comes back as a 400 with its sentence - see RuleErrorFilter.
builder.Services.AddControllers(o =>
    {
        o.Filters.Add<SivayaanHMS.Api.RuleErrorFilter>();
        // A Reception login reaches only the endpoints marked [FrontDesk].
        o.Filters.Add<SivayaanHMS.Api.Auth.FrontDeskFilter>();
    })
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        o.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
    });
builder.Services.AddOpenApi();

// ── CORS ─────────────────────────────────────────────────────────────────
// The frontend is a separate origin (its own dev server today, its own
// deployed domain later) - without this every request the browser makes
// is blocked before it reaches a controller at all. Origins come from
// config, not a wildcard: a bearer-token API allowing "*" would let any
// page on the internet read a signed-in clinic's data via a visitor's
// browser.
const string FrontendCorsPolicy = "Frontend";
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

builder.Services.AddCors(options =>
{
    options.AddPolicy(FrontendCorsPolicy, policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()
            // The browser asks permission (an OPTIONS request) before a call to another origin.
            // Letting it remember the answer saves that extra trip on every repeated call; two
            // hours is the longest Chrome will keep one.
            .SetPreflightMaxAge(TimeSpan.FromHours(2)));
});

// ── Compression ─────────────────────────────────────────────────────────
// The lists are JSON - the same property names on every row - and shrink to about a tenth. Over
// HTTPS too, which is the only way a clinic reaches this: the known attack on compressed HTTPS
// needs a cookie the browser sends by itself, and this API only takes a bearer token. PDFs and
// pictures are already compressed and are not in the default list of types.
builder.Services.AddResponseCompression(o => o.EnableForHttps = true);

var app = builder.Build();

SivayaanHMS.Api.MessagingLog.WriteStartup(app, sivaCom, whatsApp);

// Promised by the registration above: say it once, at startup, where it will
// be seen — not at the first reset nobody receives.
if (!app.Environment.IsDevelopment() &&
    !sivaCom.Enabled && !whatsApp.IsConfigured)
{
    app.Logger.LogWarning(
        "No WhatsApp provider is configured. Welcome messages and password-reset codes will be " +
        "written to this log instead of being delivered, where anyone who can read the log can " +
        "read the codes. Set the WhatsApp section — see docs/WHATSAPP_SETUP.md.");
}

// `--migrate`: apply pending migrations, then exit without serving anything.
//
// A third way to do what deploy\Migrate-Database.ps1 and the migrate.exe
// bundle do, and the only one that needs neither the SDK nor a second
// artifact: the deployed application migrates its own database, so the
// schema and the binaries cannot disagree about which migrations exist. It
// keeps the rule the rest of the deployment follows — migrating is a release
// step of its own, never a side-effect of a service starting.
//
//     SivayaanHMS.Api.exe --migrate
if (args.Contains("--migrate"))
{
    using var migrationScope = app.Services.CreateScope();
    var migrationFactory = migrationScope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
    await using var migrationDb = await migrationFactory.CreateDbContextAsync();

    var pending = (await migrationDb.Database.GetPendingMigrationsAsync()).ToList();
    if (pending.Count == 0)
    {
        Console.WriteLine("Already current — no migrations pending.");
        return;
    }

    Console.WriteLine($"Applying {pending.Count} migration(s): {string.Join(", ", pending)}");
    await migrationDb.Database.MigrateAsync();
    Console.WriteLine("Done.");
    return;
}

// Apply pending migrations at startup — on by default in Development so a
// fresh checkout just works, off everywhere else because a real deployment
// applies migrations as its own release step (deploy/Migrate-Database.ps1,
// or `--migrate` above), not as a race between app instances.
// Database:MigrateOnStartup overrides either way; MigrateAsync also creates
// the database itself when the role is allowed to, which is what the UAT
// harness relies on.
if (database.MigrateOnStartup ?? app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>();
    await using var db = await factory.CreateDbContextAsync();
    await db.Database.MigrateAsync();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Behind a tunnel or reverse proxy the request reaches Kestrel as plain HTTP
// from the loopback address, and the browser's original scheme survives only
// in X-Forwarded-Proto. Without this the app believes every request arrived
// over http://, which matters in two ways: UseHttpsRedirection below starts
// issuing redirects the moment an HTTPS port is configured, and a redirected
// CORS preflight reaches the browser as an opaque "CORS error" rather than
// anything that names the redirect — an afternoon lost to the wrong problem.
//
// Only the loopback proxies are trusted, and the proxy runs on this machine.
// Trusting these headers from anywhere else would let a caller claim any
// scheme and any client IP simply by setting them.
var forwarded = new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedFor,
};
forwarded.KnownProxies.Add(IPAddress.Loopback);
forwarded.KnownProxies.Add(IPAddress.IPv6Loopback);

// Loopback alone is right for the IIS and Windows-service deployments, where
// cloudflared runs on the same machine and reaches the app over 127.0.0.1 —
// and it is the only thing trusted unless configuration says otherwise.
//
// It stops being right the moment the proxy is somewhere else: another host,
// or a container bridge. The headers are then ignored, the app concludes
// every request arrived over http, and UseHttpsRedirection below starts
// redirecting — which reaches the browser as an opaque CORS failure naming
// no redirect, the exact afternoon the comment above was written about. So
// the trusted set is configurable, by address or by CIDR:
//
//     "ForwardedHeaders": { "KnownNetworks": [ "172.16.0.0/12" ] }
foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
{
    if (!IPAddress.TryParse(proxy, out var address))
        throw new InvalidOperationException(
            $"ForwardedHeaders:KnownProxies contains '{proxy}', which is not an IP address.");
    forwarded.KnownProxies.Add(address);
}

foreach (var cidr in builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
{
    // Parsed rather than trusted: a typo here silently stops the headers
    // being honoured, which is indistinguishable from the bug above.
    if (!System.Net.IPNetwork.TryParse(cidr, out var parsed))
        throw new InvalidOperationException(
            $"ForwardedHeaders:KnownNetworks contains '{cidr}', which is not CIDR notation (e.g. 172.16.0.0/12).");

    // System.Net's parser, but the collection wants the HttpOverrides type of
    // the same name - hence both spelled out, rather than a using alias that
    // would make the next reader wonder which one is in play.
    forwarded.KnownNetworks.Add(
        new Microsoft.AspNetCore.HttpOverrides.IPNetwork(parsed.BaseAddress, parsed.PrefixLength));
}

app.UseForwardedHeaders(forwarded);

app.UseHttpsRedirection();

app.UseResponseCompression();

app.UseCors(FrontendCorsPolicy);

app.UseAuthentication();
// After sign-in is read, so each line can say who; before everything that can fail. See RequestLog.
SivayaanHMS.Api.RequestLog.UseRequestLog(app);
app.UseAuthorization();
// After authorization, so only requests a clinic user was allowed to make are counted.
if (enterpriseWatch) app.UseMiddleware<SivayaanHMS.Api.Enterprise.EnterpriseWatchMiddleware>();

app.MapControllers();

// ── Health ───────────────────────────────────────────────────────────────
// Two probes, both anonymous, both deliberately silent about detail: an
// orchestrator needs a status code, and anything more through a public
// tunnel is free reconnaissance about a clinic's internals.
//
// They exist because the alternative was probing /api/settings/general and
// treating 401 as healthy - which is true, and also true of an application
// whose database is unreachable. That gap is how a server once sat
// "healthy" while every real request failed: see docs/DEPLOY_IIS.md.
app.MapGet("/health", () => Results.Text("ok")).AllowAnonymous();

app.MapGet("/health/ready", async (IDbContextFactory<AppDbContext> factory, CancellationToken ct) =>
{
    try
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Database.CanConnectAsync(ct)
            ? Results.Text("ready")
            : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
    catch
    {
        // Whatever went wrong - authentication refused, host unreachable,
        // schema missing - the answer to a probe is the same, and the
        // reason belongs in the log rather than the response body.
        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    }
}).AllowAnonymous();

app.Run();
