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

    /// <summary>The list every clinic starts with, in display order: the twelve most clinics have, then the rest A-Z.</summary>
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
        // The rest of the specialities a clinic may have, A-Z (added 2026-12-11; the
        // MoreSpecialities migration gave them to the clinics that already existed).
        ("anesthesiology", "Anesthesiology"),
        ("audiology", "Audiology & Speech Therapy"),
        ("ayurveda", "Ayurveda"),
        ("cardiothoracic-surgery", "Cardiothoracic & Vascular Surgery"),
        ("clinical-psychology", "Clinical Psychology"),
        ("critical-care", "Critical Care Medicine"),
        ("diabetology", "Diabetology"),
        ("dietetics", "Dietetics & Nutrition"),
        ("emergency-medicine", "Emergency Medicine"),
        ("endocrinology", "Endocrinology"),
        ("endodontics", "Endodontics"),
        ("family-medicine", "Family Medicine"),
        ("gastroenterology", "Gastroenterology"),
        ("geriatrics", "Geriatrics"),
        ("hematology", "Hematology"),
        ("hepatology", "Hepatology"),
        ("homeopathy", "Homeopathy"),
        ("infectious-diseases", "Infectious Diseases"),
        ("internal-medicine", "Internal Medicine"),
        ("medical-oncology", "Medical Oncology"),
        ("neonatology", "Neonatology"),
        ("nephrology", "Nephrology"),
        ("neurosurgery", "Neurosurgery"),
        ("nuclear-medicine", "Nuclear Medicine"),
        ("optometry", "Optometry"),
        ("oral-maxillofacial-surgery", "Oral & Maxillofacial Surgery"),
        ("orthodontics", "Orthodontics"),
        ("pain-medicine", "Pain Medicine"),
        ("pathology", "Pathology"),
        ("pediatric-dentistry", "Pediatric Dentistry"),
        ("pediatric-surgery", "Pediatric Surgery"),
        ("periodontics", "Periodontics"),
        ("physical-medicine", "Physical Medicine & Rehabilitation"),
        ("plastic-surgery", "Plastic & Reconstructive Surgery"),
        ("prosthodontics", "Prosthodontics"),
        ("psychiatry", "Psychiatry"),
        ("pulmonology", "Pulmonology"),
        ("radiation-oncology", "Radiation Oncology"),
        ("radiology", "Radiology"),
        ("reproductive-medicine", "Reproductive Medicine & IVF"),
        ("rheumatology", "Rheumatology"),
        ("sports-medicine", "Sports Medicine"),
        ("surgical-gastroenterology", "Surgical Gastroenterology"),
        ("surgical-oncology", "Surgical Oncology"),
        ("urology", "Urology"),
    ];
}
