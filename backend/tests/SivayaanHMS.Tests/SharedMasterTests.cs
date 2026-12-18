using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using SivayaanHMS.Core;
using SivayaanHMS.Data;
using SivayaanHMS.Data.Import;

namespace SivayaanHMS.Tests;

/// <summary>
/// Shared masters (docs/SHARED_MASTERS.md): rows kept once for every clinic, visible to all,
/// changeable only by the platform's maintenance context.
/// </summary>
[Trait("Category", TestCategory.Integration)]
public sealed class SharedMasterTests : IDisposable
{
    private readonly TestDb _db = new();
    private readonly Guid _clinicA = Guid.NewGuid();
    private readonly Guid _clinicB = Guid.NewGuid();

    public void Dispose() => _db.Dispose();

    private SharedMasterService Platform() => new(_db.Options, new SystemClock());

    private static ImportProfile Profile(string name) => new()
    {
        Name = name, ColumnMap = "BillNo=FeedNo", DateFormats = "dd/MM/yyyy", ExpiryFormats = "MM/yy", DefaultGstRate = 5m,
    };

    [Fact]
    public async Task Every_clinic_sees_a_shared_row_and_none_can_change_or_delete_it()
    {
        await _db.MigrateAsync();
        var shared = await Platform().SaveImportProfileAsync(Profile("Vendor X"));
        Assert.Equal(SharedMasters.Owner, shared.TenantId);

        foreach (var clinic in new[] { _clinicA, _clinicB })
        {
            await using var db = _db.CreateContext(clinic);
            Assert.Contains(await db.ImportProfiles.Select(p => p.Name).ToListAsync(), n => n == "Vendor X");
        }

        await using (var db = _db.CreateContext(_clinicA))
        {
            var row = await db.ImportProfiles.SingleAsync(p => p.Id == shared.Id);
            row.DefaultGstRate = 12m;
            Assert.Equal(SharedMasters.ReadOnlyMessage, (await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync())).Message);
        }
        await using (var db = _db.CreateContext(_clinicA))
        {
            db.ImportProfiles.Remove(await db.ImportProfiles.SingleAsync(p => p.Id == shared.Id));
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
        await using (var db = _db.CreateContext(_clinicA))
        {
            (await db.ImportProfiles.SingleAsync(p => p.Id == shared.Id)).IsDeleted = true;
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }

        await using (var db = _db.CreateContext(_clinicB))
            Assert.Equal(5m, (await db.ImportProfiles.SingleAsync(p => p.Id == shared.Id)).DefaultGstRate);
    }

    [Fact]
    public async Task A_request_with_no_clinic_cannot_add_a_shared_row()
    {
        // Anonymous requests run as "no clinic" too - which is what a shared row's owner is.
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(Guid.Empty);
        db.ImportProfiles.Add(Profile("Sneaky"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task A_clinics_own_row_stays_its_own()
    {
        await _db.MigrateAsync();
        await using (var db = _db.CreateContext(_clinicA))
        {
            db.ImportProfiles.Add(Profile("Clinic A's own"));
            await db.SaveChangesAsync();
        }

        await using (var db = _db.CreateContext(_clinicB))
            Assert.DoesNotContain(await db.ImportProfiles.Select(p => p.Name).ToListAsync(), n => n == "Clinic A's own");
        Assert.DoesNotContain((await Platform().GetImportProfilesAsync()).Select(p => p.Name), n => n == "Clinic A's own");
    }

    [Fact]
    public async Task Provisioning_clinics_makes_one_shared_set_not_a_copy_each()
    {
        await _db.MigrateAsync();
        foreach (var clinic in new[] { _clinicA, _clinicB })
        {
            await using var db = _db.CreateContext(clinic);
            await ImportProfileSeeder.SeedAsync(db);
        }

        await using var all = _db.CreateContext(_clinicA);
        var rows = await all.ImportProfiles.IgnoreQueryFilters().ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(SharedMasters.Owner, r.TenantId));
        Assert.Equal(2, await all.ImportProfiles.CountAsync());
    }

    [Fact]
    public async Task The_platform_keeps_formats_valid_and_unique()
    {
        await _db.MigrateAsync();
        var platform = Platform();
        var saved = await platform.SaveImportProfileAsync(Profile("Vendor Y"));

        var noMap = Profile("Vendor Z"); noMap.ColumnMap = "";
        Assert.Contains("column map", (await Assert.ThrowsAsync<InvalidOperationException>(() => platform.SaveImportProfileAsync(noMap))).Message);
        var badLine = Profile("Vendor Z"); badLine.ColumnMap = "BillNo=FeedNo\nFeedDate";
        Assert.Contains("needs an =", (await Assert.ThrowsAsync<InvalidOperationException>(() => platform.SaveImportProfileAsync(badLine))).Message);
        Assert.Contains("already", (await Assert.ThrowsAsync<InvalidOperationException>(() => platform.SaveImportProfileAsync(Profile("Vendor Y")))).Message);

        saved.DefaultGstRate = 12m;
        saved.IsActive = false;
        await platform.SaveImportProfileAsync(saved);
        var reread = Assert.Single(await platform.GetImportProfilesAsync(), p => p.Id == saved.Id);
        Assert.Equal(12m, reread.DefaultGstRate);
        Assert.False(reread.IsActive);
    }

    [Fact]
    public async Task The_migration_turns_every_clinics_copy_into_one_shared_set()
    {
        await using var db = _db.CreateContext(Guid.NewGuid());
        var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
        await migrator.MigrateAsync("20261211164653_ScaleIndexes");

        foreach (var clinic in new[] { _clinicA, _clinicB })
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO "ImportProfiles" ("Id", "TenantId", "Name", "ColumnMap", "DateFormats", "ExpiryFormats",
                                              "DefaultGstRate", "IsActive", "RowVersion", "CreatedAt", "IsDeleted")
                VALUES (gen_random_uuid(), {clinic}, 'Profile A', 'BillNo=FeedNo', 'dd/MM/yyyy', 'M/yyyy', 5, TRUE, '\x01'::bytea, now(), FALSE),
                       (gen_random_uuid(), {clinic}, 'Profile B', 'BillNo=FeedNo', 'dd-MM-yyyy', 'MMM-yy', 5, TRUE, '\x01'::bytea, now(), FALSE)
                """);

        await migrator.MigrateAsync();

        var rows = await db.ImportProfiles.IgnoreQueryFilters().ToListAsync();
        Assert.Equal(["Profile A", "Profile B"], rows.Select(r => r.Name).Order());
        Assert.All(rows, r => Assert.Equal(SharedMasters.Owner, r.TenantId));
        await using var clinicA = _db.CreateContext(_clinicA);
        Assert.Equal(2, await clinicA.ImportProfiles.CountAsync());
    }
}
