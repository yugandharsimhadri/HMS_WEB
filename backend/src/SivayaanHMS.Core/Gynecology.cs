namespace SivayaanHMS.Core;

// ── Gynecology ──────────────────────────────────────────────────────────────
//
// Seen and written by doctors and the clinic Admin only (the API refuses the counter roles), and every
// detail is optional: a doctor records what the patient chooses to share.
//
// Deliberately no field for the sex of a foetus anywhere (PCPNDT Act). The
// baby's sex is recorded only after birth, on the outcome.

public enum PregnancyStatus
{
    Ongoing = 1,
    Ended
}

public enum PregnancyOutcome
{
    NormalDelivery = 1,
    Caesarean,
    AssistedDelivery,
    Miscarriage,
    Other
}

/// <summary>One patient's gynecological and obstetric background.</summary>
public class GynecProfile : BaseEntity
{
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    /// <summary>Times pregnant, including any current pregnancy.</summary>
    public int? Gravida { get; set; }
    /// <summary>Births after 28 weeks.</summary>
    public int? Para { get; set; }
    public int? Living { get; set; }
    public int? Abortions { get; set; }
    public int? PreviousCaesareans { get; set; }

    public int? MenarcheAge { get; set; }
    public int? CycleLengthDays { get; set; }
    public bool? CycleRegular { get; set; }
    public bool? RhNegative { get; set; }

    public string? Contraception { get; set; }
    public string? PastHistory { get; set; }
    public string? Notes { get; set; }
}

/// <summary>A pregnancy, from booking to its outcome.</summary>
public class Pregnancy : BaseEntity
{
    public Guid PatientId { get; set; }
    public Patient Patient { get; set; } = null!;

    /// <summary>First day of the last menstrual period, when known.</summary>
    public DateTime? Lmp { get; set; }

    /// <summary>The due date from a dating scan; when set it is used instead of the one from the LMP.</summary>
    public DateTime? ScanEdd { get; set; }

    public PregnancyStatus Status { get; set; } = PregnancyStatus.Ongoing;

    /// <summary>Risks the doctor notes by hand (gestational diabetes, twins, ...), beside the ones worked out.</summary>
    public string? RiskNotes { get; set; }

    /// <summary>Keys of the antenatal checklist items done (see <see cref="Obstetrics.Milestones"/>), comma-separated.</summary>
    public string? CompletedMilestones { get; set; }

    // The outcome, once there is one.
    public DateTime? OutcomeOn { get; set; }
    public PregnancyOutcome? Outcome { get; set; }
    public Gender? BabyGender { get; set; }
    public decimal? BabyWeightKg { get; set; }
    /// <summary>The baby's own patient record, when registered from here.</summary>
    public Guid? BabyPatientId { get; set; }
    public string? OutcomeNotes { get; set; }

    public ICollection<AntenatalVisit> Visits { get; set; } = [];
}

/// <summary>One antenatal check-up. Everything but the date is optional.</summary>
public class AntenatalVisit : BaseEntity
{
    public Guid PregnancyId { get; set; }
    public Pregnancy Pregnancy { get; set; } = null!;

    public DateTime VisitedOn { get; set; }
    public decimal? WeightKg { get; set; }
    /// <summary>As written, "120/80".</summary>
    public string? BloodPressure { get; set; }
    public decimal? FundalHeightCm { get; set; }
    public int? FetalHeartRate { get; set; }
    public string? Presentation { get; set; }
    public bool? Oedema { get; set; }
    public string? UrineAlbumin { get; set; }
    public string? UrineSugar { get; set; }
    public decimal? HbGdl { get; set; }
    public string? Notes { get; set; }
    public DateTime? NextVisitOn { get; set; }
}

/// <summary>One item of the antenatal checklist and the weeks it belongs in.</summary>
public sealed record AntenatalMilestone(string Key, string Label, int FromWeek, int ToWeek);

/// <summary>Pregnancy dates and the antenatal checklist. Pure functions, pinned by tests.</summary>
public static class Obstetrics
{
    /// <summary>Naegele: 280 days after the LMP.</summary>
    public const int TermDays = 280;

    /// <summary>The usual checklist of an Indian antenatal clinic. Ticked by the doctor; a guide, not a rule.</summary>
    public static readonly IReadOnlyList<AntenatalMilestone> Milestones =
    [
        new("dating-scan", "Dating scan", 6, 9),
        new("booking-bloods", "Booking blood tests (CBC, blood group, HIV, HBsAg, VDRL, TSH, urine)", 6, 12),
        new("nt-scan", "NT scan and double marker", 11, 13),
        new("td-1", "Td injection, first dose", 12, 20),
        new("td-2", "Td injection, second dose (4 weeks after the first)", 16, 24),
        new("anomaly-scan", "Anomaly scan", 18, 22),
        new("ogtt", "Glucose tolerance test (OGTT)", 24, 28),
        new("growth-scan", "Growth scan", 28, 32),
    ];

    /// <summary>The due date: the scan's when there is one, otherwise 280 days after the LMP. Null with neither.</summary>
    public static DateTime? Edd(DateTime? lmp, DateTime? scanEdd) =>
        scanEdd?.Date ?? lmp?.Date.AddDays(TermDays);

    /// <summary>Completed weeks and days of pregnancy on <paramref name="on"/>, counted back from the due date.</summary>
    public static (int Weeks, int Days)? GestationalAge(DateTime? edd, DateTime on)
    {
        if (edd is not { } due) return null;
        var days = TermDays - (int)(due.Date - on.Date).TotalDays;
        if (days < 0) return null;
        return (days / 7, days % 7);
    }

    public static int? Trimester((int Weeks, int Days)? age) => age switch
    {
        null => null,
        { Weeks: < 14 } => 1,
        { Weeks: < 28 } => 2,
        _ => 3,
    };

    /// <summary>The window a checklist item is due in, as dates.</summary>
    public static (DateTime From, DateTime To)? Window(AntenatalMilestone m, DateTime? edd) =>
        edd is { } due
            ? (due.Date.AddDays(-TermDays + m.FromWeek * 7), due.Date.AddDays(-TermDays + m.ToWeek * 7 + 6))
            : null;

    /// <summary>Systolic and diastolic from "130/85"; null when it is not written that way.</summary>
    public static (int Systolic, int Diastolic)? ParseBp(string? bp)
    {
        var parts = (bp ?? "").Split('/', StringSplitOptions.TrimEntries);
        return parts.Length == 2 && int.TryParse(parts[0], out var s) && int.TryParse(parts[1], out var d) ? (s, d) : null;
    }

    /// <summary>
    /// Risk flags worked out from what was recorded - only from what was
    /// recorded: an empty field raises nothing. The doctor's own notes are
    /// shown beside these, not merged into them.
    /// </summary>
    public static List<string> RiskFlags(int patientAge, GynecProfile? profile, AntenatalVisit? latest)
    {
        var flags = new List<string>();
        if (patientAge >= 35) flags.Add("Age 35 or over");
        if (profile?.PreviousCaesareans is > 0) flags.Add($"Previous caesarean ({profile.PreviousCaesareans})");
        if (profile?.RhNegative == true) flags.Add("Rh negative");
        if (ParseBp(latest?.BloodPressure) is { } bp && (bp.Systolic >= 140 || bp.Diastolic >= 90))
            flags.Add($"High blood pressure ({latest!.BloodPressure})");
        if (latest?.HbGdl is { } hb && hb < 11m) flags.Add($"Anaemia (Hb {hb:0.#})");
        return flags;
    }
}
