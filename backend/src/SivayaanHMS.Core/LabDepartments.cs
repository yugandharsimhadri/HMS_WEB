namespace SivayaanHMS.Core;

/// <summary>
/// The laboratory department a test is reported under - the
/// "DEPARTMENT OF BIOCHEMISTRY" heading a report format prints above it.
///
/// A department is not the same thing as a test category, which is why
/// <see cref="LabReport.Department"/> exists at all. A category is how a
/// clinic finds a test on the ordering screen, so it is as fine-grained as
/// the people using that screen want: Thyroid, Vitamins, Cardiac, Tumour
/// Markers. A department is where the sample is actually worked, and there
/// are only ever a handful. Printing "DEPARTMENT OF VITAMINS" above a report
/// is what happens when the two are assumed to be one field.
///
/// The names and the mapping below are taken from the reports of a working
/// diagnostic centre, not invented here: that lab runs thyroid and B12 under
/// Immunology rather than Biochemistry, bleeding and clotting times under
/// Haematology rather than a coagulation department of their own, and urine
/// and stool under Clinical Pathology.
/// </summary>
public static class LabDepartments
{
    /// <summary>
    /// What the Test Master offers, and what a clinic will recognise. It is a
    /// suggestion list and not a closed set - the field takes any text,
    /// because a lab that runs a department we have not thought of should not
    /// have to wait for a release to name it.
    ///
    /// Alphabetical, because a dropdown of ten is read by scanning it.
    /// </summary>
    public static readonly IReadOnlyList<string> Suggested =
    [
        "Biochemistry",
        "Clinical Pathology",
        "Cytology",
        "Hematology",
        "Histopathology",
        "Hormones",
        "Immunology",
        "Microbiology",
        "Molecular Biology",
        "Serology"
    ];

    /// <summary>
    /// Maps the category a test is filed under to the department it is most
    /// likely reported from, or null where there is no sensible guess.
    ///
    /// This is a default and never an override: a test that names its own
    /// department keeps it. It exists so that a clinic upgrading into this
    /// field gets correct headings on day one without visiting eighty-nine
    /// test masters, and so a newly seeded clinic starts with them filled in.
    ///
    /// Where a category could sit in two places the choice follows the sample
    /// lab's own: immunoassays (thyroid, B12, tumour markers) go to
    /// Immunology rather than Biochemistry. A clinic that works them in
    /// Biochemistry changes the field on those tests, which is the point of
    /// having it.
    /// </summary>
    public static string? ForCategory(string? category) => (category ?? "").Trim().ToLowerInvariant() switch
    {
        "hematology" or "haematology" or "coagulation" => "Hematology",
        "biochemistry" or "electrolytes" or "cardiac" or "diabetes" => "Biochemistry",
        "thyroid" or "vitamins" or "tumour markers" or "tumor markers" or "immunology" => "Immunology",
        "hormones" => "Hormones",
        "serology" => "Serology",
        "urine" or "stool" or "semen" or "clinical pathology" => "Clinical Pathology",
        "microbiology" or "culture" => "Microbiology",
        "histopathology" or "biopsy" => "Histopathology",
        "cytology" => "Cytology",
        _ => null
    };

    /// <summary>
    /// The department a report prints under: its own if it names one, else
    /// the one its category implies, else the category itself.
    ///
    /// The last step matters. A clinic with a category we have never heard of
    /// still gets a heading naming something real rather than a generic one -
    /// better to print "DEPARTMENT OF ALLERGY" than to pretend the test came
    /// from somewhere it did not.
    /// </summary>
    public static string? Resolve(string? department, string? category) =>
        !string.IsNullOrWhiteSpace(department) ? department.Trim()
        : ForCategory(category) ?? (string.IsNullOrWhiteSpace(category) ? null : category.Trim());
}
