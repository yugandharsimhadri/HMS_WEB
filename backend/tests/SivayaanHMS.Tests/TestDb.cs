using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>Fixed tenant for a test — no DI container involved.</summary>
public sealed class FixedTenantContext(Guid tenantId) : ICurrentTenantContext
{
    public Guid TenantId { get; } = tenantId;
}

/// <summary>
/// One throwaway PostgreSQL database per test, dropped afterwards.
///
/// Deliberately the real provider rather than SQLite or the in-memory
/// provider. Two of the suites here — <see cref="NumberServiceConcurrencyTests"/>
/// and <see cref="PharmacyServiceConcurrencyTests"/> — exist to prove that two
/// simultaneous callers cannot take the same invoice number or oversell the
/// same batch. Those guarantees are made by provider-specific locking, so a
/// test of them against a different database proves something true of a
/// database nobody runs.
///
/// Where the server is, in order:
///
/// 1. SIVAYAANHMS_TEST_PG: an Npgsql connection string naming a host and a
///    role allowed to CREATE DATABASE, with no Database key. For CI.
/// 2. The developer's own appsettings.Local.json, which already holds their
///    Database section and is git-ignored. A machine where the API runs can
///    then run the tests without being told the same thing twice.
/// 3. The local server and the development role docs/POSTGRESQL_SETUP.md
///    creates.
///
/// Step 2 exists because step 3 is only a default, and a machine whose role
/// was created with a different password failed all 300-odd tests with
/// "28P01: password authentication failed" and nothing to say the password
/// was the whole of the problem. The real password belongs in that
/// git-ignored file and nowhere else: putting it here would commit a
/// credential to a shared repository.
/// </summary>
public sealed class TestDb : IDisposable
{
    public const string ServerOverrideVariable = "SIVAYAANHMS_TEST_PG";

    private const string DefaultServer =
        "Host=localhost;Port=5432;Username=sivayaanhms;Password=sivayaanhms-dev";

    // Lower-case, like every PostgreSQL identifier that should never need
    // quoting. Prefixed so the sweep command in the automation README can
    // find any that a crashed run left behind.
    private readonly string _database = $"sivayaanhms_test_{Guid.NewGuid():N}";
    private readonly string _server;

    public TestDb()
    {
        _server = Environment.GetEnvironmentVariable(ServerOverrideVariable)
                  ?? FromDeveloperConfig()
                  ?? DefaultServer;
    }

    /// <summary>
    /// The Database section of the API's appsettings.Local.json, as a server
    /// connection string with no database name. Null when the file is not
    /// there, cannot be read, or says nothing useful: each of which simply
    /// means the default is used.
    /// </summary>
    private static string? FromDeveloperConfig()
    {
        try
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null)
            {
                var candidate = Path.Combine(dir.FullName, "src", "SivayaanHMS.Api", "appsettings.Local.json");
                if (File.Exists(candidate))
                {
                    using var json = JsonDocument.Parse(File.ReadAllText(candidate));
                    if (!json.RootElement.TryGetProperty("Database", out var database)) return null;

                    string? Read(string name) =>
                        database.TryGetProperty(name, out var value) ? value.ToString() : null;

                    if (Read("Username") is not { Length: > 0 } username) return null;
                    if (Read("Password") is not { Length: > 0 } password) return null;

                    var builder = new NpgsqlConnectionStringBuilder
                    {
                        Host = Read("Host") is { Length: > 0 } host ? host : "localhost",
                        Username = username,
                        Password = password,
                    };
                    if (int.TryParse(Read("Port"), out var port) && port > 0) builder.Port = port;

                    return builder.ConnectionString;
                }

                dir = dir.Parent;
            }
        }
        catch
        {
            // Any trouble reading it means the default, not a failure: this is
            // a convenience, and a test run must not die over a config file it
            // was only hoping to find.
        }

        return null;
    }

    /// <summary>
    /// Says what to do about the one failure that is never a bug in the code
    /// under test. Npgsql's 28P01 otherwise arrives as a stack trace out of
    /// EnsureCreated, which reads as though the schema were broken.
    /// </summary>
    private Exception Explain(PostgresException ex) =>
        ex.SqlState != PostgresErrorCodes.InvalidPassword
            ? ex
            : new InvalidOperationException(
                $"The tests cannot sign in to PostgreSQL as \"{new NpgsqlConnectionStringBuilder(_server).Username}\". " +
                "That is the database login, not anything the tests touch." + Environment.NewLine + Environment.NewLine +
                "Either create the role as docs/POSTGRESQL_SETUP.md describes, or - if your role already exists " +
                "with a different password - put it in the Database section of " +
                "backend/src/SivayaanHMS.Api/appsettings.Local.json, which these tests read and git ignores. " +
                $"For CI, set {ServerOverrideVariable} to a full Npgsql connection string with no Database key.", ex);

    private string ConnectionString =>
        new NpgsqlConnectionStringBuilder(_server) { Database = _database, ApplicationName = "SivayaanHMS-Tests" }.ConnectionString;

    /// <summary>The maintenance database every PostgreSQL server has, from
    /// which the throwaway one is created and dropped.</summary>
    private string MaintenanceConnectionString =>
        new NpgsqlConnectionStringBuilder(_server) { Database = "postgres", Pooling = false }.ConnectionString;

    /// <summary>For code that builds its own tenant-scoped contexts from options,
    /// the way the API's controllers do.
    ///
    /// A query that loads two or more collections in one go without
    /// AsSplitQuery() fails the test instead of only logging a warning: in one
    /// SQL statement those collections multiply each other's rows, which is
    /// slow on a real clinic's data and showed up as warnings in the API log.</summary>
    public DbContextOptions<AppDbContext> Options =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(ConnectionString)
            .ConfigureWarnings(w => w.Throw(RelationalEventId.MultipleCollectionIncludeWarning))
            .Options;

    public AppDbContext CreateContext(Guid tenantId) =>
        new(Options, currentTenant: new FixedTenantContext(tenantId));

    /// <summary>
    /// Builds the schema from the model rather than by replaying migrations.
    ///
    /// A test wants today's shape, and gets it in one round trip instead of
    /// several. That migrations actually apply is a different claim, and one
    /// a passing unit test should not be trusted for — it is proved by
    /// applying them to a real database, which the deployment does every
    /// time.
    /// </summary>
    public async Task MigrateAsync()
    {
        await using var db = CreateContext(Guid.Empty);
        try
        {
            await db.Database.EnsureCreatedAsync();
        }
        catch (PostgresException ex)
        {
            throw Explain(ex);
        }
    }

    public IDbContextFactory<AppDbContext> CreateFactory(Guid tenantId) => new FixedTenantDbContextFactory(this, tenantId);

    private sealed class FixedTenantDbContextFactory(TestDb db, Guid tenantId) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => db.CreateContext(tenantId);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken ct = default)
            => Task.FromResult(db.CreateContext(tenantId));
    }

    public void Dispose()
    {
        // Pooled connections keep the database in use and PostgreSQL refuses
        // to drop one with a session still attached. Clearing the pool first
        // is the equivalent of the ClearAllPools this class needed under
        // SQLite for the same reason; WITH (FORCE) below then evicts anything
        // a leaked context is still holding.
        NpgsqlConnection.ClearAllPools();

        try
        {
            using var maintenance = new NpgsqlConnection(MaintenanceConnectionString);
            maintenance.Open();

            using var drop = maintenance.CreateCommand();
            drop.CommandText = $"DROP DATABASE IF EXISTS \"{_database}\" WITH (FORCE);";
            drop.ExecuteNonQuery();
        }
        catch
        {
            // A test that has already failed should report its own reason,
            // not be replaced by a cleanup error. A stray test database is
            // untidy; a misleading failure costs someone an afternoon.
        }
    }
}
