using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Tests;

/// <summary>
/// Concessions on every bill: a rupee amount with a reason, capped at the bill type's
/// percentage from Settings, which an Admin may exceed - and recorded with who gave it.
/// </summary>
[Trait("Category", TestCategory.QA)]
public sealed class ConcessionTests : IAsyncLifetime
{
    private readonly TestDb _db = new();
    private readonly Guid _tenant = Guid.NewGuid();
    private readonly Guid _patient = Guid.NewGuid();
    private readonly Guid _doctor = Guid.NewGuid();
    private readonly PackageClock _clock = new(DateTime.Today.AddHours(10));

    private static ConcessionGrant Desk(ConcessionBill bill, decimal amount, decimal maxPercent, string? reason = "Senior citizen")
        => new(bill, amount, reason, "desk@clinic", CanExceed: false, maxPercent);

    private static ConcessionGrant Admin(ConcessionBill bill, decimal amount, decimal maxPercent, string? reason = "Staff family")
        => new(bill, amount, reason, "admin@clinic", CanExceed: true, maxPercent);

    public async Task InitializeAsync()
    {
        await _db.MigrateAsync();
        await using var db = _db.CreateContext(_tenant);
        db.Patients.Add(new Patient { Id = _patient, PatientNo = "P00001", Name = "Ravi Kumar", Phone = "9876543210", Age = 60 });
        db.Doctors.Add(new Doctor { Id = _doctor, Name = "Dr Priya Nair", ConsultationFee = 500m });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync()
    {
        _db.Dispose();
        return Task.CompletedTask;
    }

    // ── The rule ────────────────────────────────────────────────────────────

    [Fact]
    public void Within_the_limit_passes_and_records_who_gave_it()
    {
        var ok = ConcessionRules.Check(Desk(ConcessionBill.Lab, 100, 10), 1000);
        Assert.Equal(100, ok.Amount);
        Assert.Equal("Senior citizen", ok.Reason);
        Assert.Equal("desk@clinic", ok.By);
    }

    [Fact]
    public void Over_the_limit_is_refused_unless_an_admin_gives_it()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => ConcessionRules.Check(Desk(ConcessionBill.Lab, 101, 10), 1000));
        Assert.Contains("10% (100.00 on this bill)", ex.Message);
        Assert.Contains("Admin", ex.Message);

        Assert.Equal(500, ConcessionRules.Check(Admin(ConcessionBill.Lab, 500, 10), 1000).Amount);
    }

    [Fact]
    public void A_limit_of_zero_means_only_an_admin_can_give_one()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => ConcessionRules.Check(Desk(ConcessionBill.Opd, 1, 0), 500));
        Assert.Contains("need an Admin", ex.Message);
        Assert.Equal(50, ConcessionRules.Check(Admin(ConcessionBill.Opd, 50, 0), 500).Amount);
    }

    [Fact]
    public void A_reason_is_required_and_the_bill_is_the_ceiling_even_for_an_admin()
    {
        Assert.Contains("reason", Assert.Throws<InvalidOperationException>(
            () => ConcessionRules.Check(Desk(ConcessionBill.Lab, 50, 10, reason: "  "), 1000)).Message);
        Assert.Contains("more than the bill", Assert.Throws<InvalidOperationException>(
            () => ConcessionRules.Check(Admin(ConcessionBill.Lab, 1001, 100), 1000)).Message);
        Assert.Throws<InvalidOperationException>(() => ConcessionRules.Check(Desk(ConcessionBill.Lab, -5, 10), 1000));
        Assert.Same(ApprovedConcession.None, ConcessionRules.Check(Desk(ConcessionBill.Lab, 0, 10, reason: null), 1000));
    }

    [Fact]
    public void Re_saving_an_admins_concession_unchanged_does_not_lock_the_desk_out()
    {
        var given = ConcessionRules.Check(Admin(ConcessionBill.Lab, 400, 10), 1000);
        var kept = ConcessionRules.Check(Desk(ConcessionBill.Lab, 400, 10, reason: null), 1200, given);
        Assert.Equal(given, kept);

        // A different amount is a new concession and is checked afresh.
        Assert.Throws<InvalidOperationException>(() => ConcessionRules.Check(Desk(ConcessionBill.Lab, 390, 10), 1200, given));
    }

    // ── The bills ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Lab_concession_comes_after_the_package_discount_the_server_works_out()
    {
        var cbc = Guid.NewGuid();
        var lft = Guid.NewGuid();
        var package = Guid.NewGuid();
        await using (var db = _db.CreateContext(_tenant))
        {
            db.LabReports.Add(new LabReport { Id = cbc, Name = "CBC", Price = 400m });
            db.LabReports.Add(new LabReport { Id = lft, Name = "LFT", Price = 700m });
            db.LabPackageMasters.Add(new LabPackageMaster { Id = package, Name = "Checkup", PackagePrice = 900m, Active = true });
            db.LabPackageReports.Add(new LabPackageReport { PackageId = package, ReportId = cbc });
            db.LabPackageReports.Add(new LabPackageReport { PackageId = package, ReportId = lft });
            await db.SaveChangesAsync();
        }

        var lab = new PathologyLabService(_db.CreateFactory(_tenant), _clock);
        List<LabOrderLine> Lines() =>
        [
            new() { ReportId = cbc, ReportName = "CBC", Price = 400m },
            new() { ReportId = lft, ReportName = "LFT", Price = 700m },
        ];

        // A client claiming a bigger "package discount" gets the real one: 1100 - 900.
        var order = await lab.SaveOrderAsync(
            new LabOrder { PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "P00001", OrderDate = _clock.Now, PackageId = package, Discount = 600m },
            Lines(), Desk(ConcessionBill.Lab, 90, 10));
        Assert.Equal(200m, order.Discount);
        Assert.Equal(90m, order.Concession);
        Assert.Equal(810m, order.FinalAmount);
        Assert.Equal("desk@clinic", order.ConcessionBy);

        // 10% is of what is left after the package (900), so 91 is one too many.
        await Assert.ThrowsAsync<InvalidOperationException>(() => lab.SaveOrderAsync(
            new LabOrder { PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "P00001", OrderDate = _clock.Now, PackageId = package },
            Lines(), Desk(ConcessionBill.Lab, 91, 10)));

        // Without a package there is no package discount, whatever the client sends.
        var plain = await lab.SaveOrderAsync(
            new LabOrder { PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "P00001", OrderDate = _clock.Now, Discount = 300m },
            Lines(), Desk(ConcessionBill.Lab, 0, 10, reason: null));
        Assert.Equal(0m, plain.Discount);
        Assert.Equal(1100m, plain.FinalAmount);
    }

    [Fact]
    public async Task Diagnostics_concession_is_capped_and_recorded()
    {
        var diagnostics = new DiagnosticsService(_db.CreateFactory(_tenant));
        DiagnosticBill Bill() => new() { PatientId = _patient, PatientName = "Ravi Kumar", PatientNo = "P00001" };
        List<DiagnosticBillLine> Lines() => [new() { TestName = "X-ray chest", Price = 600m, Quantity = 1 }];

        await Assert.ThrowsAsync<InvalidOperationException>(() => diagnostics.SaveBillAsync(Bill(), Lines(), null, Desk(ConcessionBill.Diagnostics, 61, 10)));
        var bill = await diagnostics.SaveBillAsync(Bill(), Lines(), null, Desk(ConcessionBill.Diagnostics, 60, 10));
        Assert.Equal(60m, bill.Discount);
        Assert.Equal(540m, bill.FinalAmount);
        Assert.Equal("Senior citizen", bill.ConcessionReason);
    }

    [Fact]
    public async Task Pharmacy_concession_is_spread_over_the_lines_to_the_paisa()
    {
        var productA = Guid.NewGuid();
        var productB = Guid.NewGuid();
        var batchA = Guid.NewGuid();
        var batchB = Guid.NewGuid();
        await using (var db = _db.CreateContext(_tenant))
        {
            db.Products.Add(new Product { Id = productA, Name = "Para", PackSize = "10 TAB", UnitsPerPack = 10, SearchKey = "para" });
            db.Products.Add(new Product { Id = productB, Name = "Amox", PackSize = "10 CAP", UnitsPerPack = 10, SearchKey = "amox" });
            db.Batches.Add(new Batch { Id = batchA, ProductId = productA, BatchNo = "A1", ExpiryDate = DateTime.Today.AddYears(1), Mrp = 30m, UnitsPerPack = 10, QtyOnHand = 100 });
            db.Batches.Add(new Batch { Id = batchB, ProductId = productB, BatchNo = "B1", ExpiryDate = DateTime.Today.AddYears(1), Mrp = 120m, UnitsPerPack = 10, QtyOnHand = 100 });
            await db.SaveChangesAsync();
        }

        var pharmacy = new PharmacyService(_db.CreateFactory(_tenant), _clock, NullLogger<PharmacyService>.Instance);
        List<SaleLine> Lines() =>
        [
            new() { ProductId = productA, BatchId = batchA, ProductName = "Para", BatchNo = "A1", ExpiryDate = DateTime.Today.AddYears(1), Quantity = 10, UnitsPerPack = 10, Mrp = 30m, GstRate = 12m },
            new() { ProductId = productB, BatchId = batchB, ProductName = "Amox", BatchNo = "B1", ExpiryDate = DateTime.Today.AddYears(1), Quantity = 10, UnitsPerPack = 10, Mrp = 120m, GstRate = 12m },
        ];

        await Assert.ThrowsAsync<InvalidOperationException>(() => pharmacy.SaveSaleAsync(new Sale { CustomerName = "Ravi" }, Lines(), Desk(ConcessionBill.Pharmacy, 16, 10)));

        var sale = await pharmacy.SaveSaleAsync(new Sale { CustomerName = "Ravi" }, Lines(), Desk(ConcessionBill.Pharmacy, 15, 10));
        Assert.Equal(150m, sale.GrossAmount);
        Assert.Equal(15m, sale.DiscountAmount);
        Assert.Equal(135m, sale.NetAmount);
        Assert.Equal("Senior citizen", sale.ConcessionReason);

        await using var check = _db.CreateContext(_tenant);
        var items = await check.SaleItems.Where(i => i.SaleId == sale.Id).OrderBy(i => i.Mrp).ToListAsync();
        Assert.Equal(135m, items.Sum(i => i.LineTotal));
        Assert.All(items, i => Assert.Equal(10m, i.DiscountPercent));
    }

    [Fact]
    public async Task Opd_concession_comes_off_the_fee_and_the_day_counts_what_was_paid()
    {
        var opd = new OpdService(_db.CreateFactory(_tenant), _clock, NullLogger<OpdService>.Instance);
        var visit = await opd.BookVisitAsync(_patient, _doctor, _clock.Now, "Fever", 500m);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            opd.CollectFeeAsync(visit.Id, PaymentMode.Cash, null, null, Desk(ConcessionBill.Opd, 101, 20)));

        var paid = await opd.CollectFeeAsync(visit.Id, PaymentMode.Cash, null, null, Desk(ConcessionBill.Opd, 100, 20));
        Assert.NotNull(paid);
        Assert.Equal(400m, paid.FeeNet);
        Assert.Equal("desk@clinic", paid.FeeConcessionBy);

        var (fees, _) = await opd.GetDailyOpdTotalsAsync(DateTime.Today, DateTime.Today);
        Assert.Equal(400m, fees[DateTime.Today]);

        var ledger = await new ConcessionLedger(_db.CreateFactory(_tenant)).GetAsync(DateTime.Today, DateTime.Today);
        var entry = Assert.Single(ledger);
        Assert.Equal((ConcessionBill.Opd, 500m, 100m, 20.0m), (entry.Bill, entry.BillAmount, entry.Concession, entry.Percent));
    }

    [Fact]
    public async Task A_dental_concession_cannot_take_the_case_below_what_was_paid()
    {
        var dentist = new DentistService(_db.CreateFactory(_tenant), _clock);
        var dentalCase = new DentalCase
        {
            PatientId = _patient, PatientName = "Ravi Kumar", DoctorId = _doctor, ProcedureName = "Root canal", BaseCost = 5000m,
        };
        await using (var db = _db.CreateContext(_tenant))
        {
            db.DentalCases.Add(dentalCase);
            await db.SaveChangesAsync();
        }
        await dentist.RecordPaymentAsync(new DentalPayment { DentalCaseId = dentalCase.Id, Amount = 4600m, PaymentMode = PaymentMode.Cash });

        var tooMuch = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            dentist.SetConcessionAsync(dentalCase.Id, Desk(ConcessionBill.Dental, 500, 20)));
        Assert.Contains("at most 400.00", tooMuch.Message);

        var updated = await dentist.SetConcessionAsync(dentalCase.Id, Desk(ConcessionBill.Dental, 400, 20));
        Assert.Equal(5000m, updated.GrossCost);
        Assert.Equal(4600m, updated.TotalCost);
        Assert.Equal(0m, updated.Balance);
    }

    [Fact]
    public async Task Limits_are_kept_per_bill_type_in_settings()
    {
        var settings = new SettingsService(_db.CreateFactory(_tenant));
        var general = await settings.GetGeneralAsync();
        Assert.Equal(0m, general.ConcessionMaxPercent(ConcessionBill.Lab));

        general.ConcessionMaxLabPercent = 15;
        general.ConcessionMaxOpdPercent = 120;
        await settings.SaveGeneralAsync(general);

        var back = await settings.GetGeneralAsync();
        Assert.Equal(15m, back.ConcessionMaxPercent(ConcessionBill.Lab));
        Assert.Equal(100m, back.ConcessionMaxPercent(ConcessionBill.Opd));
        Assert.Equal(0m, back.ConcessionMaxPercent(ConcessionBill.Pharmacy));
    }

    [Fact]
    public async Task A_default_concession_is_kept_per_bill_type_and_starts_at_nothing()
    {
        var settings = new SettingsService(_db.CreateFactory(_tenant));
        var general = await settings.GetGeneralAsync();
        Assert.Equal(0m, general.ConcessionDefaultPercent(ConcessionBill.Lab));

        general.ConcessionMaxLabPercent = 15;
        general.ConcessionDefaultLabPercent = 10;
        general.ConcessionMaxOpdPercent = 20;
        general.ConcessionDefaultOpdPercent = 20;
        await settings.SaveGeneralAsync(general);

        var back = await settings.GetGeneralAsync();
        Assert.Equal(10m, back.ConcessionDefaultPercent(ConcessionBill.Lab));
        Assert.Equal(20m, back.ConcessionDefaultPercent(ConcessionBill.Opd));
        Assert.Equal(0m, back.ConcessionDefaultPercent(ConcessionBill.Pharmacy));
    }

    [Fact]
    public async Task A_default_over_its_limit_is_refused_so_no_bill_opens_already_refused()
    {
        var settings = new SettingsService(_db.CreateFactory(_tenant));
        var general = await settings.GetGeneralAsync();
        general.ConcessionMaxPharmacyPercent = 5;
        general.ConcessionDefaultPharmacyPercent = 10;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => settings.SaveGeneralAsync(general));
        Assert.Equal("The default concession on the pharmacy bill (10%) is more than its limit (5%). Lower the default or raise the limit.", ex.Message);

        // Nothing was written: the limit is still what it was.
        Assert.Equal(0m, (await settings.GetGeneralAsync()).ConcessionMaxPercent(ConcessionBill.Pharmacy));
    }
}
