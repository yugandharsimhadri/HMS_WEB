namespace SivayaanHMS.Core;

/// <summary>
/// One speciality in a clinic's speciality master - "General Physician",
/// "Gynecology &amp; Obstetrics". Doctors pick from this list; the name is never
/// free text on the doctor.
///
/// <see cref="Code"/> is what the software keys off, never the name: a clinic
/// may rename "Gynecology &amp; Obstetrics" to "OBG" and anything that later
/// behaves differently for gynecologists keeps working. The built-in codes are
/// in <see cref="SpecialityCodes"/>; a speciality the clinic adds itself gets a
/// "custom-" code that nothing special is tied to.
/// </summary>
public class DoctorSpeciality : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    /// <summary>One of the built-in specialities: its code is fixed.</summary>
    public bool IsSystem { get; set; }

    public bool Active { get; set; } = true;
    public int SortOrder { get; set; }
}

/// <summary>One speciality a doctor has. A doctor has at least one, and may have several.</summary>
public class DoctorSpecialityAssignment : BaseEntity
{
    public Guid DoctorId { get; set; }
    public Guid SpecialityId { get; set; }
}

/// <summary>The built-in speciality codes. Future speciality-specific behaviour checks these.</summary>
public static class SpecialityCodes
{
    public const string GeneralPhysician = "general-physician";
    public const string Pediatrics = "pediatrics";
    public const string Gynecology = "gynecology";
    public const string Dentistry = "dentistry";
    public const string Orthopedics = "orthopedics";
    public const string Dermatology = "dermatology";
    public const string Ent = "ent";
    public const string Ophthalmology = "ophthalmology";
    public const string Cardiology = "cardiology";
    public const string GeneralSurgery = "general-surgery";
    public const string Neurology = "neurology";
    public const string Physiotherapy = "physiotherapy";

    /// <summary>The default for a doctor saved without one, and what every existing doctor was given.</summary>
    public const string Default = GeneralPhysician;

    /// <summary>The list every clinic starts with, in display order.</summary>
    public static readonly IReadOnlyList<(string Code, string Name)> BuiltIn =
    [
        (GeneralPhysician, "General Physician"),
        (Pediatrics, "Pediatrics"),
        (Gynecology, "Gynecology & Obstetrics"),
        (Dentistry, "Dentistry"),
        (Orthopedics, "Orthopedics"),
        (Dermatology, "Dermatology"),
        (Ent, "ENT"),
        (Ophthalmology, "Ophthalmology"),
        (Cardiology, "Cardiology"),
        (GeneralSurgery, "General Surgery"),
        (Neurology, "Neurology"),
        (Physiotherapy, "Physiotherapy"),
    ];
}
