using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SivayaanHMS.Api.Controllers;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Printing;

namespace SivayaanHMS.Tests;

/// <summary>
/// The rules that keep fifty clinics on one server from slowing each other down
/// (load review, 2026-12-11; docs/PERFORMANCE.md).
/// </summary>
[Trait("Category", TestCategory.Integration)]
public sealed class ScaleTests : IDisposable
{
    private readonly TestDb _db = new();

    public void Dispose() => _db.Dispose();

    // ── Connections ────────────────────────────────────────────────────────

    [Fact]
    public void A_full_connection_string_still_gets_the_pool_cap()
    {
        var options = new DatabaseOptions { ConnectionString = "Host=db;Database=hms;Username=u;Password=p", MaxPoolSize = 50 };
        var built = new NpgsqlConnectionStringBuilder(options.BuildConnectionString());
        // Without the cap Npgsql allows 100 - all of a default server's connections.
        Assert.Equal(50, built.MaxPoolSize);
        Assert.Equal("SivayaanHMS", built.ApplicationName);
    }

    [Fact]
    public void A_pool_size_written_in_the_connection_string_wins()
    {
        var options = new DatabaseOptions { ConnectionString = "Host=db;Database=hms;Username=u;Password=p;Maximum Pool Size=7", MaxPoolSize = 50 };
        Assert.Equal(7, new NpgsqlConnectionStringBuilder(options.BuildConnectionString()).MaxPoolSize);
    }

    // ── Indexes ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Clinic_table_indexes_start_with_the_clinic_or_a_link()
    {
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(Guid.NewGuid());
        // Every query is one clinic's, so an index led by a date, a name or a status makes
        // each clinic read every clinic's rows (a search for "para" walked 62,000 other
        // clinics' medicines). Lead with TenantId: (TenantId, the date). An index led by a
        // link (a uuid: PatientId, AdmissionId...) is one clinic's already; a unique index
        // (a login name, a token) spans every clinic on purpose.
        var offenders = await db.Database.SqlQueryRaw<string>("""
            SELECT t.relname || '.' || i.relname AS "Value"
            FROM pg_index x
            JOIN pg_class i ON i.oid = x.indexrelid
            JOIN pg_class t ON t.oid = x.indrelid
            JOIN pg_namespace n ON n.oid = t.relnamespace AND n.nspname = 'public'
            JOIN pg_attribute a ON a.attrelid = t.oid AND a.attnum = x.indkey[0]
            WHERE NOT x.indisunique AND a.atttypid <> 'uuid'::regtype
              AND EXISTS (SELECT 1 FROM pg_attribute ta WHERE ta.attrelid = t.oid AND ta.attname = 'TenantId')
            ORDER BY 1
            """).ToListAsync();
        Assert.Empty(offenders);
    }

    [Fact]
    public async Task Patient_and_medicine_search_have_trigram_indexes()
    {
        // The real migrations, not the model: these indexes are SQL in ScaleIndexes.
        await using var db = _db.CreateContext(Guid.NewGuid());
        await db.GetInfrastructure().GetRequiredService<IMigrator>().MigrateAsync();
        var names = await db.Database.SqlQueryRaw<string>(
            """SELECT indexname AS "Value" FROM pg_indexes WHERE indexname LIKE '%\_trgm' ORDER BY 1""").ToListAsync();
        Assert.Contains("IX_Patients_Name_trgm", names);
        Assert.Contains("IX_Products_Name_trgm", names);

        // Within the clinic (btree_gin): a trigram index over every clinic's rows found a
        // common word in all of them and threw away all but one clinic's.
        var definition = await db.Database.SqlQueryRaw<string>(
            """SELECT indexdef AS "Value" FROM pg_indexes WHERE indexname = 'IX_Products_Name_trgm'""").SingleAsync();
        Assert.Contains("\"TenantId\"", definition);
    }

    // ── Search by phone, in the database ───────────────────────────────────

    [Fact]
    public async Task A_number_finds_the_family_however_it_was_written_and_only_in_this_clinic()
    {
        await _db.MigrateAsync();
        var clinic = Guid.NewGuid();
        var other = Guid.NewGuid();
        await using (var db = _db.CreateContext(clinic))
        {
            db.Patients.AddRange(
                new Patient { Name = "Ravi", PatientNo = "P1", Phone = "+91 98480-12345" },
                new Patient { Name = "Anika", PatientNo = "P2", Phone = "98480 12345" },
                new Patient { Name = "Landline", PatientNo = "P3", Phone = "2345678" },
                new Patient { Name = "Someone else", PatientNo = "P4", Phone = "9000000001" });
            await db.SaveChangesAsync();
        }
        await using (var db = _db.CreateContext(other))
        {
            db.Patients.Add(new Patient { Name = "Other clinic", PatientNo = "P1", Phone = "9848012345" });
            await db.SaveChangesAsync();
        }

        var opd = new OpdService(_db.CreateFactory(clinic), new SystemClock(), NullLogger<OpdService>.Instance);

        Assert.Equal(["Anika", "Ravi"], (await opd.GetPatientsByPhoneAsync("9848012345")).Select(p => p.Name));
        // The number as stored ends the number typed (an STD code in front).
        Assert.Equal(["Landline"], (await opd.GetPatientsByPhoneAsync("040 2345678")).Select(p => p.Name));
    }

    [Fact]
    public async Task The_digits_follow_a_changed_phone_number()
    {
        await _db.MigrateAsync();
        var clinic = Guid.NewGuid();
        await using (var db = _db.CreateContext(clinic))
        {
            db.Patients.Add(new Patient { Name = "Ravi", PatientNo = "P1", Phone = "98480 12345" });
            await db.SaveChangesAsync();
        }
        await using (var db = _db.CreateContext(clinic))
        {
            var ravi = await db.Patients.SingleAsync();
            ravi.Phone = "70000-11111";
            await db.SaveChangesAsync();
        }

        var opd = new OpdService(_db.CreateFactory(clinic), new SystemClock(), NullLogger<OpdService>.Instance);
        Assert.Empty(await opd.GetPatientsByPhoneAsync("9848012345"));
        Assert.Single(await opd.GetPatientsByPhoneAsync("7000011111"));
    }

    // ── Settings cache ─────────────────────────────────────────────────────

    [Fact]
    public async Task A_saved_setting_is_read_back_at_once_even_through_another_request()
    {
        await _db.MigrateAsync();
        var clinic = Guid.NewGuid();
        var neighbour = Guid.NewGuid();

        // Each request gets its own service; the cache is shared between them.
        SettingsService Request(Guid tenant) => new(_db.CreateFactory(tenant));

        Assert.False((await Request(clinic).GetGeneralAsync()).DiagnosticsEnabled); // now cached
        var general = await Request(clinic).GetGeneralAsync();
        general.DiagnosticsEnabled = true;
        await Request(clinic).SaveGeneralAsync(general);

        Assert.True((await Request(clinic).GetGeneralAsync()).DiagnosticsEnabled);
        Assert.False((await Request(neighbour).GetGeneralAsync()).DiagnosticsEnabled);
    }

    [Fact]
    public async Task A_caller_changing_its_settings_object_does_not_change_the_next_callers()
    {
        await _db.MigrateAsync();
        var settings = new SettingsService(_db.CreateFactory(Guid.NewGuid()));
        var first = await settings.GetGeneralAsync();
        first.DiagnosticsEnabled = true; // not saved
        Assert.False((await settings.GetGeneralAsync()).DiagnosticsEnabled);
    }

    // ── Reports ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("2025-04-01", "2026-03-31", true)]  // a financial year
    [InlineData("2023-04-01", "2024-03-31", true)]  // a leap financial year: 366 days
    [InlineData("2025-01-01", "2026-01-01", true)]  // 366 days
    [InlineData("2025-01-01", "2026-01-02", false)] // 367 days
    [InlineData("2026-12-11", "2020-01-01", false)] // backwards, and long
    public void A_report_is_limited_to_a_year(string from, string to, bool allowed)
    {
        var context = new ActionExecutingContext(
            new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()),
            [],
            new Dictionary<string, object?> { ["from"] = DateTime.Parse(from), ["to"] = DateTime.Parse(to) },
            controller: new object());

        new ReportRangeLimitAttribute().OnActionExecuting(context);

        if (allowed) Assert.Null(context.Result);
        else Assert.Contains("a year or less", Assert.IsType<BadRequestObjectResult>(context.Result).Value as string);
    }

    // ── Day book: line counts from the database ──────────────────────────────

    [Fact]
    public async Task The_day_book_counts_bill_lines_in_the_database_and_gets_the_same_book()
    {
        await _db.MigrateAsync();
        var tenant = Guid.NewGuid();
        var (para, amox, batchA, batchB) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await using (var db = _db.CreateContext(tenant))
        {
            db.Products.Add(new Product { Id = para, Name = "Para", PackSize = "10 TAB", UnitsPerPack = 10, SearchKey = "para" });
            db.Products.Add(new Product { Id = amox, Name = "Amox", PackSize = "10 CAP", UnitsPerPack = 10, SearchKey = "amox" });
            db.Batches.Add(new Batch { Id = batchA, ProductId = para, BatchNo = "A1", ExpiryDate = DateTime.Today.AddYears(1), Mrp = 30m, UnitsPerPack = 10, QtyOnHand = 100 });
            db.Batches.Add(new Batch { Id = batchB, ProductId = amox, BatchNo = "B1", ExpiryDate = DateTime.Today.AddYears(1), Mrp = 120m, UnitsPerPack = 10, QtyOnHand = 100 });
            await db.SaveChangesAsync();
        }
        var pharmacy = new PharmacyService(_db.CreateFactory(tenant), new PackageClock(DateTime.Today.AddHours(10)), NullLogger<PharmacyService>.Instance);
        SaleLine Line(Guid product, Guid batch, string name, decimal mrp) => new()
        {
            ProductId = product, BatchId = batch, ProductName = name, BatchNo = "X", ExpiryDate = DateTime.Today.AddYears(1),
            Quantity = 10, UnitsPerPack = 10, Mrp = mrp, GstRate = 12m,
        };
        await pharmacy.SaveSaleAsync(new Sale { CustomerName = "Ravi" }, [Line(para, batchA, "Para", 30m), Line(amox, batchB, "Amox", 120m)]);
        await pharmacy.SaveSaleAsync(new Sale { CustomerName = "Sita" }, [Line(para, batchA, "Para", 30m)]);

        var counts = await pharmacy.GetSaleLineCountsAsync(DateTime.Today, DateTime.Today);
        Assert.Equal([1, 2], counts.Values.Order());

        var withLines = ReportBuilders.DayBook(await pharmacy.GetSalesAsync(DateTime.Today, DateTime.Today), "Day Book", "x");
        var counted = ReportBuilders.DayBook(
            await pharmacy.GetSalesAsync(DateTime.Today, DateTime.Today, withItems: false), "Day Book", "x", lineCounts: counts);
        Assert.Equal(withLines.Rows.Select(r => string.Join("|", r.Cells)), counted.Rows.Select(r => string.Join("|", r.Cells)));
        Assert.Equal(withLines.ForExcel.Rows.Select(r => string.Join("|", r.Cells)), counted.ForExcel.Rows.Select(r => string.Join("|", r.Cells)));
    }
}
