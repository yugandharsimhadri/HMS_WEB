using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Api.Controllers;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// The speciality master: doctors pick from it, the name is copied from it,
/// and every doctor already on file was made General Physician when it arrived.
/// </summary>
[Trait("Category", TestCategory.Integration)]
public sealed class DoctorSpecialityTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private DoctorsController _doctors = null!;

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        var factory = _db.CreateFactory(_tenant);
        await using (var db = _db.CreateContext(_tenant)) await SpecialitySeeder.SeedAsync(db);
        _doctors = new DoctorsController(new OpdService(factory, new PackageClock(DateTime.Now), NullLogger<OpdService>.Instance), factory);
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    private async Task<List<DoctorSpeciality>> ListAsync(bool all = true) =>
        Assert.IsType<List<DoctorSpeciality>>(Assert.IsType<OkObjectResult>((await _doctors.Specialities(all)).Result).Value);

    private static T Ok<T>(ActionResult<T> r) => Assert.IsType<T>(Assert.IsType<OkObjectResult>(r.Result).Value);

    [Fact]
    public async Task Every_clinic_starts_with_the_built_in_list_general_physician_first()
    {
        var list = await ListAsync();
        Assert.Equal(SpecialityCodes.BuiltIn.Select(b => b.Code), list.Select(s => s.Code));
        Assert.Equal("General Physician", list[0].Name);
        Assert.All(list, s => Assert.True(s.IsSystem));

        // Seeding again adds nothing.
        await using var db = _db.CreateContext(_tenant);
        await SpecialitySeeder.SeedAsync(db);
        Assert.Equal(list.Count, await db.DoctorSpecialities.CountAsync());
    }

    [Fact]
    public async Task A_doctor_takes_the_name_from_the_master_and_defaults_to_general_physician()
    {
        var gyn = (await ListAsync()).Single(s => s.Code == SpecialityCodes.Gynecology);

        var a = Ok(await _doctors.Save(new SaveDoctorRequest(null, "Dr Priya", "typed text is ignored", null, 400m, true, SpecialityId: gyn.Id)));
        Assert.Equal(gyn.Id, a.SpecialityId);
        Assert.Equal("Gynecology & Obstetrics", a.Speciality);

        var b = Ok(await _doctors.Save(new SaveDoctorRequest(null, "Dr Anand", null, null, 300m, true)));
        Assert.Equal("General Physician", b.Speciality);

        // Saved again from a screen that does not send it: keeps what it had.
        var again = Ok(await _doctors.Save(new SaveDoctorRequest(a.Id, "Dr Priya N", null, null, 400m, true)));
        Assert.Equal(gyn.Id, again.SpecialityId);

        Assert.IsType<BadRequestObjectResult>((await _doctors.Save(new SaveDoctorRequest(null, "Dr X", null, null, 0m, true, SpecialityId: Guid.NewGuid()))).Result);
    }

    [Fact]
    public async Task A_doctor_can_have_several_specialities_and_at_least_one()
    {
        var list = await ListAsync();
        var gp = list.Single(s => s.Code == SpecialityCodes.GeneralPhysician);
        var gyn = list.Single(s => s.Code == SpecialityCodes.Gynecology);
        var peds = list.Single(s => s.Code == SpecialityCodes.Pediatrics);

        // Sent in any order; kept and printed in the master's order.
        var d = Ok(await _doctors.Save(new SaveDoctorRequest(null, "Dr Priya", null, null, 400m, true, SpecialityIds: [gyn.Id, gp.Id])));
        Assert.Equal([gp.Id, gyn.Id], d.SpecialityIds);
        Assert.Equal(gp.Id, d.SpecialityId);
        Assert.Equal("General Physician, Gynecology & Obstetrics", d.Speciality);

        var listed = Ok(await _doctors.List(includeInactive: true)).Single(x => x.Id == d.Id);
        Assert.Equal([gp.Id, gyn.Id], listed.SpecialityIds);

        // Changed: one taken off, one added.
        var changed = Ok(await _doctors.Save(new SaveDoctorRequest(d.Id, "Dr Priya", null, null, 400m, true, SpecialityIds: [gyn.Id, peds.Id])));
        Assert.Equal("Pediatrics, Gynecology & Obstetrics", changed.Speciality);
        await using (var db = _db.CreateContext(_tenant))
            Assert.Equal(2, await db.DoctorSpecialityAssignments.CountAsync(a => a.DoctorId == d.Id));

        // Saved from a screen that sends none: keeps both.
        var kept = Ok(await _doctors.Save(new SaveDoctorRequest(d.Id, "Dr Priya N", null, null, 400m, true)));
        Assert.Equal("Pediatrics, Gynecology & Obstetrics", kept.Speciality);

        Assert.IsType<BadRequestObjectResult>((await _doctors.Save(new SaveDoctorRequest(d.Id, "Dr Priya", null, null, 400m, true, SpecialityIds: []))).Result);

        // Renaming one of them rebuilds the printed names.
        Ok(await _doctors.SaveSpeciality(new SaveSpecialityRequest(gyn.Id, "OBG")));
        await using (var db = _db.CreateContext(_tenant))
            Assert.Equal("Pediatrics, OBG", (await db.Doctors.SingleAsync(x => x.Id == d.Id)).Speciality);
    }

    [Fact]
    public async Task Renaming_reaches_the_doctors_the_code_stays_and_the_default_stays_on()
    {
        var gyn = (await ListAsync()).Single(s => s.Code == SpecialityCodes.Gynecology);
        var doctor = Ok(await _doctors.Save(new SaveDoctorRequest(null, "Dr Priya", null, null, 400m, true, SpecialityId: gyn.Id)));

        var renamed = Ok(await _doctors.SaveSpeciality(new SaveSpecialityRequest(gyn.Id, "OBG")));
        Assert.Equal(SpecialityCodes.Gynecology, renamed.Code);
        await using (var db = _db.CreateContext(_tenant))
            Assert.Equal("OBG", (await db.Doctors.SingleAsync(d => d.Id == doctor.Id)).Speciality);

        var general = (await ListAsync()).Single(s => s.Code == SpecialityCodes.GeneralPhysician);
        Assert.IsType<BadRequestObjectResult>((await _doctors.SaveSpeciality(new SaveSpecialityRequest(general.Id, general.Name, Active: false))).Result);

        // Switched off: not offered, and not given to a doctor.
        var ent = (await ListAsync()).Single(s => s.Code == SpecialityCodes.Ent);
        Ok(await _doctors.SaveSpeciality(new SaveSpecialityRequest(ent.Id, ent.Name, Active: false)));
        Assert.DoesNotContain(await ListAsync(all: false), s => s.Id == ent.Id);
        Assert.IsType<BadRequestObjectResult>((await _doctors.Save(new SaveDoctorRequest(null, "Dr Y", null, null, 0m, true, SpecialityId: ent.Id))).Result);
    }

    [Fact]
    public async Task A_clinic_adds_its_own_with_a_custom_code_and_no_duplicates()
    {
        var own = Ok(await _doctors.SaveSpeciality(new SaveSpecialityRequest(null, "Sleep Medicine")));
        Assert.Equal("custom-sleep-medicine", own.Code);
        Assert.False(own.IsSystem);
        Assert.IsType<BadRequestObjectResult>((await _doctors.SaveSpeciality(new SaveSpecialityRequest(null, "sleep medicine"))).Result);
        Assert.IsType<BadRequestObjectResult>((await _doctors.SaveSpeciality(new SaveSpecialityRequest(null, "  "))).Result);
    }
}

/// <summary>The migration that brought the master: existing doctors become General Physician.</summary>
[Trait("Category", TestCategory.Integration)]
public sealed class DoctorSpecialityMigrationTests : IDisposable
{
    private readonly TestDb _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Doctors_already_on_file_become_general_physician()
    {
        var tenant = Guid.NewGuid();
        var doctorId = Guid.NewGuid();
        await using (var db = _db.CreateContext(tenant))
        {
            var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
            await migrator.MigrateAsync("20261204102245_Gynecology");
            // A doctor as the old screen saved one: free-text speciality, no master.
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO "Doctors" ("Id", "TenantId", "Name", "Speciality", "ConsultationFee", "IsActive", "OpdValidDays", "RowVersion", "CreatedAt", "IsDeleted")
                VALUES ({0}, {1}, 'Dr Old', 'Paediatrics', 300, TRUE, 0, '\x01'::bytea, now(), FALSE)
                """, doctorId, tenant);
            await migrator.MigrateAsync();
        }

        await using var check = _db.CreateContext(tenant);
        var doctor = await check.Doctors.SingleAsync(d => d.Id == doctorId);
        var general = await check.DoctorSpecialities.SingleAsync(s => s.Code == SpecialityCodes.GeneralPhysician);
        Assert.Equal(general.Id, doctor.SpecialityId);
        Assert.Equal("General Physician", doctor.Speciality);
        var link = await check.DoctorSpecialityAssignments.SingleAsync(a => a.DoctorId == doctorId);
        Assert.Equal(general.Id, link.SpecialityId);
        Assert.Equal(SpecialityCodes.BuiltIn.Count, await check.DoctorSpecialities.CountAsync());
    }
}

/// <summary>
/// The MoreSpecialities migration and the seeder: a clinic gets the full list, keeps its own
/// specialities and their order, and never gets a second one of a name it already has.
/// </summary>
[Trait("Category", TestCategory.Integration)]
public sealed class MoreSpecialitiesTests : IDisposable
{
    private readonly TestDb _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task An_existing_clinic_gets_the_rest_after_its_own_and_keeps_its_own_psychiatry()
    {
        var tenant = Guid.NewGuid();
        await using (var db = _db.CreateContext(tenant))
        {
            var migrator = db.GetInfrastructure().GetRequiredService<IMigrator>();
            await migrator.MigrateAsync("20261209101752_CancellationAudit");
            await SpecialitySeederAsOf12(db);
            // The clinic's own, added on the master screen before the full list arrived.
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO "DoctorSpecialities" ("Id", "TenantId", "Code", "Name", "IsSystem", "Active", "SortOrder", "RowVersion", "CreatedAt", "IsDeleted")
                VALUES (gen_random_uuid(), {0}, 'custom-psychiatry', 'psychiatry', FALSE, TRUE, 130, '\x01'::bytea, now(), FALSE)
                """, tenant);
            await migrator.MigrateAsync();
        }

        await using var check = _db.CreateContext(tenant);
        var all = await check.DoctorSpecialities.OrderBy(s => s.SortOrder).ToListAsync();
        // Everything built in, less the one the clinic already had by name, plus its own.
        Assert.Equal(SpecialityCodes.BuiltIn.Count, all.Count);
        Assert.Single(all, s => s.Name.Equals("psychiatry", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(all, s => s.Code == "psychiatry");
        // The twelve and the clinic's own first, as they were; the new ones after, A-Z.
        Assert.Equal("custom-psychiatry", all[12].Code);
        var added = all.Skip(13).Select(s => s.Name).ToList();
        Assert.Equal(added.OrderBy(n => n, StringComparer.Ordinal), added);
        Assert.Contains("Urology", added);
        Assert.All(all.Skip(13), s => Assert.True(s.IsSystem && s.Active));

        // Running the seeder afterwards adds nothing.
        await SpecialitySeeder.SeedAsync(check);
        Assert.Equal(all.Count, await check.DoctorSpecialities.CountAsync());
    }

    [Fact]
    public async Task The_seeder_appends_what_is_missing_after_the_clinics_own()
    {
        var tenant = Guid.NewGuid();
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(tenant);
        db.DoctorSpecialities.Add(new DoctorSpeciality { Code = "custom-urology", Name = "UROLOGY", SortOrder = 500 });
        await db.SaveChangesAsync();

        await SpecialitySeeder.SeedAsync(db);

        var all = await db.DoctorSpecialities.OrderBy(s => s.SortOrder).ToListAsync();
        Assert.Equal(SpecialityCodes.BuiltIn.Count, all.Count); // Urology not added a second time
        Assert.Equal("custom-urology", all[0].Code);
        Assert.Equal(SpecialityCodes.BuiltIn[0].Name, all[1].Name);
        Assert.All(all.Skip(1), s => Assert.True(s.SortOrder > 500));
    }

    /// <summary>The twelve a clinic had before the full list (what the DoctorSpecialities migration gave).</summary>
    private static async Task SpecialitySeederAsOf12(AppDbContext db)
    {
        var order = 0;
        foreach (var (code, name) in SpecialityCodes.BuiltIn.Take(12))
            db.DoctorSpecialities.Add(new DoctorSpeciality { Code = code, Name = name, IsSystem = true, SortOrder = order += 10 });
        await db.SaveChangesAsync();
    }
}
