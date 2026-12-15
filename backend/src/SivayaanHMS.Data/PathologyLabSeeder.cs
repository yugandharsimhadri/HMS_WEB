using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SivayaanHMS.Core;

namespace SivayaanHMS.Data;

/// <summary>
/// The standard pathology catalogue: analytes with their reference ranges,
/// and the reports (panels) built from them, so Analyte Master and Report
/// Master are full on day one. Prices, units and ranges are common Indian
/// defaults, editable afterwards from the master screens. Ranges depend on the
/// analyser and kit, so a lab should check them against its own method.
///
/// One set of rules, written once as SQL (<see cref="BuildSql"/>), used two ways:
/// a new clinic gets it when it is provisioned, and existing clinics get it
/// from deploy/sql/lab-catalogue.sql, which is generated from the same text.
/// The rules only ever add, never change or remove:
///   - an analyte or report is added only if the clinic has none by that name
///     (a deleted one counts, so nothing the clinic removed comes back);
///   - reference ranges are added only to an analyte that has none yet;
///   - a report gets the catalogue analytes it does not already list, after
///     its own; nothing already on it is moved, removed or repriced;
///   - a report with no analytes at all, under another usual name for a
///     catalogue test (<see cref="OtherNames"/>) or the name of an analyte,
///     gets that test's analytes. Empty, it has nowhere to enter a result.
/// </summary>
public static class PathologyLabSeeder
{
    public sealed record Range(string Label, Gender? Gender, decimal? MinAge, decimal? MaxAge, decimal? Low, decimal? High, string? Text = null);

    public sealed record Analyte(string Name, string Category, string Units, LabResultType Type, int Decimals, Range[] Ranges);

    public sealed record Report(string Name, string Category, decimal Price, string[] Analytes);

    /// <summary>
    /// A standard phrase for a descriptive analyte.
    /// </summary>
    /// <param name="Guide">
    /// The analyte whose value marks this phrase as the likely one, with the
    /// band it belongs to. Null for a phrase that is simply always offered.
    /// </param>
    public sealed record Phrase(string Analyte, string Text, string? Guide = null,
                                decimal? Low = null, decimal? High = null);

    /// <summary>
    /// The peripheral smear phrases, as a working laboratory keeps them beside
    /// the microscope. Their wording and their order are the laboratory's, not
    /// ours - a clinic that reports differently edits them, and a clinic that
    /// reports a finding nobody wrote a phrase for still types it, because the
    /// box is free text either way.
    ///
    /// The red-cell phrases carry the haemoglobin they go with, which is how
    /// the sheet they came from is arranged: what the cells look like follows
    /// from how low the haemoglobin has gone. The white-cell and platelet
    /// phrases carry none, because nothing predicts them.
    /// </summary>
    public static readonly Phrase[] Phrases =
    [
        new("RBC Morphology", "NORMOCYTIC NORMOCHROMIC RBCS.", "Hemoglobin", 11.0m, 17.5m),
        new("RBC Morphology", "NORMOCYTIC MILDLY HYPOCHROMIC RBCS.", "Hemoglobin", 8.0m, 10.5m),
        new("RBC Morphology", "NORMOCYTIC MILDLY HYPOCHROMIC RBCS WITH FEW MICROCYTES.", "Hemoglobin", 8.0m, 10.5m),
        new("RBC Morphology",
            "ANISOPOIKILOCYTOSIS, MICROCYTIC HYPOCHROMIC RBC'S ALONG WITH PENCIL FORMS, "
            + "TEAR DROP CELLS AND TARGET CELLS SEEN.", "Hemoglobin", 3.5m, 7.9m),

        new("WBC Morphology", "LEUCOPENIA WITH LYMPHOCYTIC PREDOMINANCE."),
        new("WBC Morphology", "LEUCOPENIA WITH NORMAL DISTRIBUTION."),
        new("WBC Morphology", "NEUTROPHILIC LEUCOCYTOSIS"),
        new("WBC Morphology", "NORMAL TOTAL COUNT WITH LYMPHOCYTIC PREDOMINANCE"),
        new("WBC Morphology", "NORMAL TOTAL COUNT WITH NEUTROPHILIC PREDOMINANCE"),
        new("WBC Morphology", "WITHIN NORMAL LIMITS"),

        new("Platelets on Smear", "ADEQUATE."),
        new("Platelets on Smear", "INCREASED."),
        new("Platelets on Smear", "REDUCED.")
    ];

    /// <summary>A ready summary for a whole test, by the report's name.</summary>
    public sealed record Summary(string Report, string Text);

    /// <summary>
    /// Starter summaries for the everyday tests: what a lab commonly writes at
    /// the end of each, as findings, not diagnoses - "Raised TSH with low T4.",
    /// never "Hypothyroidism.". A starting point for the clinic to edit in
    /// Masters; the laboratory reviews the wording before relying on it.
    ///
    /// The peripheral smear has none here: its summary is built from the
    /// phrases picked on its three lines (PathologyLabService.DraftSummary).
    /// </summary>
    public static readonly Summary[] Summaries =
    [
        .. For("Complete Blood Picture (CBC)",
            "Blood picture within normal limits.",
            "Microcytic hypochromic blood picture.",
            "Macrocytic blood picture.",
            "Leucocytosis with neutrophilia.",
            "Leucopenia.",
            "Eosinophilia.",
            "Thrombocytopenia."),
        .. For("CBC with ESR",
            "Blood picture within normal limits, with normal ESR.",
            "Microcytic hypochromic blood picture.",
            "Leucocytosis with neutrophilia and raised ESR.",
            "Raised ESR."),

        .. For("Liver Function Test (LFT)",
            "Liver function parameters are within normal limits.",
            "Raised transaminases (SGOT and SGPT).",
            "Raised bilirubin, predominantly direct (conjugated).",
            "Raised bilirubin, predominantly indirect (unconjugated).",
            "Raised alkaline phosphatase.",
            "Low serum albumin."),
        .. For("Kidney Function Test (KFT)",
            "Kidney function parameters are within normal limits.",
            "Raised blood urea and serum creatinine.",
            "Raised serum uric acid.",
            "Serum electrolytes are outside the reference range."),
        .. For("Lipid Profile",
            "Lipid profile is within the desirable range.",
            "Raised total cholesterol and LDL cholesterol.",
            "Raised triglycerides.",
            "Low HDL cholesterol."),

        .. For("Thyroid Profile (T3 T4 TSH)",
            "Thyroid function parameters are within normal limits.",
            "Raised TSH with low T4.",
            "Raised TSH with normal T3 and T4.",
            "Low TSH with raised T3 and T4."),
        .. For("Free Thyroid Profile (FT3 FT4 TSH)",
            "Thyroid function parameters are within normal limits.",
            "Raised TSH with low free T4.",
            "Raised TSH with normal free T3 and free T4.",
            "Low TSH with raised free T3 and free T4."),
        .. For("TSH", "TSH is within normal limits.", "Raised TSH.", "Low TSH."),

        .. For("Urine Routine",
            "Urine routine examination is within normal limits.",
            "Increased pus cells seen.",
            "Increased pus cells with bacteria seen.",
            "Sugar present in urine.",
            "Albumin present in urine.",
            "Red blood cells seen in urine."),

        .. For("Widal Test",
            "Widal test negative.",
            "Widal test positive. Significant titres as shown above.",
            "Widal test borderline. A repeat after 7 to 10 days shows any rise in titre."),
        .. For("Dengue NS1 Antigen", "Dengue NS1 antigen negative.", "Dengue NS1 antigen positive."),
        .. For("Dengue IgG & IgM",
            "Dengue IgM and IgG negative.",
            "Dengue IgM positive, IgG negative.",
            "Dengue IgM negative, IgG positive.",
            "Dengue IgM and IgG positive."),
        .. For("Malaria Antigen (Rapid)",
            "Malaria antigen negative for P. falciparum and P. vivax.",
            "Malaria antigen positive for P. falciparum.",
            "Malaria antigen positive for P. vivax.",
            "Malaria antigen positive for P. falciparum and P. vivax."),
        .. For("Malaria Parasite (Smear)",
            "Malaria parasite not seen in the smear examined.",
            "Ring forms of P. falciparum seen.",
            "Trophozoites of P. vivax seen."),

        .. For("HbA1c (Glycated Hemoglobin)",
            "HbA1c below 5.7%: within the normal range.",
            "HbA1c 5.7% to 6.4%: above the normal range.",
            "HbA1c 6.5% or above: raised."),
        .. For("Blood Sugar (Fasting & PP)",
            "Fasting and post prandial blood glucose are within normal limits.",
            "Raised fasting blood glucose.",
            "Raised post prandial blood glucose.",
            "Raised fasting and post prandial blood glucose."),
        .. For("Fasting Blood Sugar (FBS)",
            "Fasting blood glucose is within normal limits.", "Raised fasting blood glucose.", "Low fasting blood glucose."),
        .. For("Post Prandial Blood Sugar (PPBS)",
            "Post prandial blood glucose is within normal limits.", "Raised post prandial blood glucose."),
        .. For("Random Blood Sugar",
            "Random blood glucose is within normal limits.", "Raised random blood glucose.", "Low random blood glucose.")
    ];

    private static IEnumerable<Summary> For(string report, params string[] texts) =>
        texts.Select(t => new Summary(report, t));

    // ── Range helpers ──────────────────────────────────────────────────────

    private static Range All(decimal low, decimal high) => new("All", null, null, null, low, high);
    private static Range Below(decimal high) => new("All", null, null, null, null, high);
    private static Range Above(decimal low) => new("All", null, null, null, low, null);
    private static Range Text(string text) => new("All", null, null, null, null, null, text);
    private static Range Male(decimal? low, decimal? high, decimal? minAge = null) =>
        new(minAge is null ? "Male" : $"Male ({minAge} y+)", Gender.Male, minAge, null, low, high);
    private static Range Female(decimal? low, decimal? high, decimal? minAge = null) =>
        new(minAge is null ? "Female" : $"Female ({minAge} y+)", Gender.Female, minAge, null, low, high);
    private static Range FemaleText(string text) => new("Female", Gender.Female, null, null, null, null, text);
    private static Range Child(decimal low, decimal high, decimal maxAge = 12) =>
        new($"Child (0-{maxAge} y)", null, null, maxAge, low, high);
    private static Range Adult(decimal low, decimal high, decimal minAge = 13) =>
        new($"Adult ({minAge} y+)", null, minAge, null, low, high);

    private static Analyte Num(string name, string category, string units, int decimals, params Range[] ranges) =>
        new(name, category, units, LabResultType.Numeric, decimals, ranges);

    private static Analyte Txt(string name, string category, string units, string? normal = null) =>
        new(name, category, units, LabResultType.Text, 0, normal is null ? [] : [Text(normal)]);

    // ── The catalogue ──────────────────────────────────────────────────────

    public static readonly Analyte[] Analytes =
    [
        // Hematology
        Num("Hemoglobin", "Hematology", "g/dL", 1, Child(11.0m, 14.5m), Male(13.0m, 17.0m, 13), Female(12.0m, 15.0m, 13)),
        Num("Total Leukocyte Count", "Hematology", "/cumm", 0, Child(5000, 15000), Adult(4000, 11000)),
        Num("Neutrophils", "Hematology", "%", 0, All(40, 80)),
        Num("Lymphocytes", "Hematology", "%", 0, All(20, 40)),
        Num("Monocytes", "Hematology", "%", 0, All(2, 10)),
        Num("Eosinophils", "Hematology", "%", 0, All(1, 6)),
        Num("Basophils", "Hematology", "%", 0, All(0, 2)),
        Num("RBC Count", "Hematology", "mill/cumm", 2, Child(4.0m, 5.2m), Male(4.5m, 5.5m, 13), Female(3.8m, 4.8m, 13)),
        Num("PCV (Hematocrit)", "Hematology", "%", 1, Child(35, 45), Male(40, 50, 13), Female(36, 46, 13)),
        Num("MCV", "Hematology", "fL", 1, All(83, 101)),
        Num("MCH", "Hematology", "pg", 1, All(27, 32)),
        Num("MCHC", "Hematology", "g/dL", 1, All(31.5m, 34.5m)),
        Num("RDW-CV", "Hematology", "%", 1, All(11.6m, 14.0m)),
        Num("RDW-SD", "Hematology", "fL", 1, All(39, 46)),
        // MCV / RBC. Below 13 points to iron deficiency, above 13 to thalassaemia
        // trait - an index, so the "range" is the cut-off, not a normal band.
        Num("Mentzer Index", "Hematology", "", 1, Below(13)),
        Num("Absolute Neutrophil Count", "Hematology", "/cumm", 0, All(2000, 7000)),
        Num("Absolute Lymphocyte Count", "Hematology", "/cumm", 0, All(1000, 3000)),
        Num("Absolute Monocyte Count", "Hematology", "/cumm", 0, All(200, 1000)),
        Num("Absolute Basophil Count", "Hematology", "/cumm", 0, All(20, 100)),
        Num("Platelet Count", "Hematology", "/cumm", 0, All(150000, 410000)),
        Num("MPV", "Hematology", "fL", 1, All(7.5m, 11.5m)),
        Num("Absolute Eosinophil Count", "Hematology", "/cumm", 0, All(40, 440)),
        Num("ESR", "Hematology", "mm/hr", 0, Male(0, 15), Female(0, 20)),
        Num("Reticulocyte Count", "Hematology", "%", 1, All(0.5m, 2.5m)),
        Txt("RBC Morphology", "Hematology", "", "Normocytic normochromic"),
        Txt("WBC Morphology", "Hematology", "", "Within normal limits"),
        Txt("Platelets on Smear", "Hematology", "", "Adequate"),
        Txt("Smear for Malaria Parasite", "Hematology", "", "Not seen"),
        Txt("ABO Blood Group", "Hematology", ""),
        Txt("Rh Factor", "Hematology", ""),

        // Coagulation
        Num("Bleeding Time", "Coagulation", "min", 1, All(1, 5)),
        Num("Clotting Time", "Coagulation", "min", 1, All(2, 8)),
        Num("Prothrombin Time (Patient)", "Coagulation", "sec", 1, All(11.0m, 13.5m)),
        Num("Prothrombin Time (Control)", "Coagulation", "sec", 1),
        Num("INR", "Coagulation", "", 2, All(0.8m, 1.2m)),
        Num("APTT (Patient)", "Coagulation", "sec", 1, All(25, 35)),
        Num("APTT (Control)", "Coagulation", "sec", 1),
        Num("D-Dimer", "Coagulation", "ng/mL FEU", 0, Below(500)),

        // Biochemistry - sugar
        Num("Fasting Blood Glucose", "Biochemistry", "mg/dL", 0, All(70, 100)),
        Num("Post Prandial Blood Glucose", "Biochemistry", "mg/dL", 0, All(70, 140)),
        Num("Random Blood Sugar", "Biochemistry", "mg/dL", 0, All(70, 140)),
        Num("HbA1c", "Biochemistry", "%", 1, All(4.0m, 5.6m)),
        Num("Estimated Average Glucose", "Biochemistry", "mg/dL", 0, All(68, 114)),
        Num("Fasting Insulin", "Biochemistry", "µIU/mL", 1, All(2.6m, 24.9m)),

        // Biochemistry - kidney and electrolytes
        Num("Blood Urea", "Biochemistry", "mg/dL", 1, All(15, 40)),
        Num("Blood Urea Nitrogen (BUN)", "Biochemistry", "mg/dL", 1, All(7, 20)),
        Num("Serum Creatinine", "Biochemistry", "mg/dL", 2, Child(0.3m, 0.7m), Male(0.7m, 1.3m, 13), Female(0.6m, 1.1m, 13)),
        Num("Uric Acid", "Biochemistry", "mg/dL", 1, Male(3.5m, 7.2m), Female(2.6m, 6.0m)),
        Num("Serum Sodium", "Electrolytes", "mEq/L", 0, All(135, 145)),
        Num("Serum Potassium", "Electrolytes", "mEq/L", 1, All(3.5m, 5.1m)),
        Num("Serum Chloride", "Electrolytes", "mEq/L", 0, All(98, 107)),
        Num("Serum Bicarbonate", "Electrolytes", "mEq/L", 0, All(22, 29)),
        Num("Serum Calcium", "Biochemistry", "mg/dL", 1, All(8.5m, 10.5m)),
        Num("Ionized Calcium", "Biochemistry", "mmol/L", 2, All(1.12m, 1.32m)),
        Num("Serum Phosphorus", "Biochemistry", "mg/dL", 1, Child(4.0m, 7.0m), Adult(2.5m, 4.5m)),
        Num("Serum Magnesium", "Biochemistry", "mg/dL", 1, All(1.7m, 2.4m)),

        // Biochemistry - liver
        Num("Bilirubin Total", "Biochemistry", "mg/dL", 2, All(0.3m, 1.2m)),
        Num("Bilirubin Direct", "Biochemistry", "mg/dL", 2, All(0.0m, 0.3m)),
        Num("Bilirubin Indirect", "Biochemistry", "mg/dL", 2, All(0.2m, 0.9m)),
        Num("SGOT (AST)", "Biochemistry", "U/L", 0, All(5, 40)),
        Num("SGPT (ALT)", "Biochemistry", "U/L", 0, All(5, 40)),
        Num("Alkaline Phosphatase", "Biochemistry", "U/L", 0, Child(100, 400, 17), Adult(44, 147, 18)),
        Num("Gamma GT (GGT)", "Biochemistry", "U/L", 0, All(8, 61)),
        Num("Total Protein", "Biochemistry", "g/dL", 1, All(6.0m, 8.3m)),
        Num("Albumin", "Biochemistry", "g/dL", 1, All(3.5m, 5.2m)),
        Num("Globulin", "Biochemistry", "g/dL", 1, All(2.0m, 3.5m)),
        Num("A/G Ratio", "Biochemistry", "", 2, All(1.0m, 2.1m)),

        // Biochemistry - lipids
        Num("Total Cholesterol", "Biochemistry", "mg/dL", 0, Below(200)),
        Num("Triglycerides", "Biochemistry", "mg/dL", 0, Below(150)),
        Num("HDL Cholesterol", "Biochemistry", "mg/dL", 0, Male(40, null), Female(50, null)),
        Num("LDL Cholesterol", "Biochemistry", "mg/dL", 0, Below(100)),
        Num("VLDL Cholesterol", "Biochemistry", "mg/dL", 0, Below(30)),
        Num("Non-HDL Cholesterol", "Biochemistry", "mg/dL", 0, Below(130)),
        Num("Total Cholesterol/HDL Ratio", "Biochemistry", "", 1, Below(5.0m)),
        Num("LDL/HDL Ratio", "Biochemistry", "", 1, Below(3.5m)),
        Num("Triglyceride/HDL Ratio", "Biochemistry", "", 2, Below(3.12m)),
        Num("HDL/LDL Ratio", "Biochemistry", "", 2, Above(0.40m)),
        Num("Lipoprotein (a) [Lp(a)]", "Biochemistry", "mg/dL", 1, Below(30)),
        Num("Apolipoprotein A1", "Biochemistry", "mg/dL", 0, Male(107, 177), Female(101, 199)),
        Num("Apolipoprotein B", "Biochemistry", "mg/dL", 0, Male(66, 133), Female(60, 117)),
        Num("Apolipoprotein B/A1 Ratio", "Biochemistry", "", 2, Below(0.9m)),

        // Biochemistry - cardiac and pancreas
        Num("CPK Total", "Cardiac", "U/L", 0, Male(39, 308), Female(26, 192)),
        Num("CK-MB", "Cardiac", "U/L", 0, Below(25)),
        Num("LDH", "Cardiac", "U/L", 0, All(140, 280)),
        Txt("Troponin I (Rapid)", "Cardiac", "", "Negative"),
        Num("Serum Amylase", "Biochemistry", "U/L", 0, All(28, 100)),
        Num("Serum Lipase", "Biochemistry", "U/L", 0, All(13, 60)),

        // Iron and vitamins
        Num("Serum Iron", "Biochemistry", "µg/dL", 0, Male(65, 175), Female(50, 170)),
        Num("TIBC", "Biochemistry", "µg/dL", 0, All(250, 450)),
        Num("Transferrin Saturation", "Biochemistry", "%", 0, All(20, 50)),
        Num("Serum Ferritin", "Biochemistry", "ng/mL", 1, Male(24, 336), Female(11, 307)),
        Num("Vitamin B12", "Vitamins", "pg/mL", 0, All(211, 911)),
        Num("Vitamin D (25-OH)", "Vitamins", "ng/mL", 1, All(30, 100)),

        // Thyroid
        Num("T3", "Thyroid", "ng/mL", 2, All(0.8m, 2.0m)),
        Num("T4", "Thyroid", "µg/dL", 2, All(5.1m, 14.1m)),
        Num("TSH", "Thyroid", "µIU/mL", 2, All(0.27m, 4.2m)),
        Num("Free T3", "Thyroid", "pg/mL", 2, All(2.0m, 4.4m)),
        Num("Free T4", "Thyroid", "ng/dL", 2, All(0.93m, 1.7m)),
        Num("Anti-TPO Antibodies", "Thyroid", "IU/mL", 1, Below(34)),

        // Hormones
        Num("Prolactin", "Hormones", "ng/mL", 1, Male(4.0m, 15.2m), Female(4.8m, 23.3m)),
        Num("LH", "Hormones", "mIU/mL", 2, Male(1.7m, 8.6m),
            FemaleText("Follicular 2.4-12.6; Mid-cycle 14-96; Luteal 1.0-11.4; Postmenopausal 7.7-59")),
        Num("FSH", "Hormones", "mIU/mL", 2, Male(1.5m, 12.4m),
            FemaleText("Follicular 3.5-12.5; Mid-cycle 4.7-21.5; Luteal 1.7-7.7; Postmenopausal 25.8-134.8")),
        Num("Testosterone (Total)", "Hormones", "ng/dL", 0, Male(249, 836), Female(8, 48)),
        Num("Beta hCG", "Hormones", "mIU/mL", 1, Text("Non-pregnant < 5")),
        Num("Serum Cortisol (Morning)", "Hormones", "µg/dL", 1, All(6.2m, 19.4m)),

        // Serology and immunology
        Num("CRP (Quantitative)", "Serology", "mg/L", 1, Below(6)),
        // A different test from CRP above: same analyte, a far more sensitive
        // assay, read as cardiovascular risk. Under 1 is low risk, 1-3 average,
        // over 3 high; 3 is the cut-off worth flagging on.
        Num("hs-CRP", "Serology", "mg/L", 2, Below(3)),
        Num("Anti-CCP (ACCP)", "Serology", "U/mL", 1, Below(20)),
        Num("RA Factor", "Serology", "IU/mL", 1, Below(20)),
        Num("ASO Titre", "Serology", "IU/mL", 0, Below(200)),
        Txt("S. Typhi O", "Serology", "titre", "Less than 1:80"),
        Txt("S. Typhi H", "Serology", "titre", "Less than 1:80"),
        Txt("S. Paratyphi AH", "Serology", "titre", "Less than 1:80"),
        Txt("S. Paratyphi BH", "Serology", "titre", "Less than 1:80"),
        Txt("HIV I & II Antibodies", "Serology", "", "Non-reactive"),
        Txt("HBsAg", "Serology", "", "Non-reactive"),
        Txt("HCV Antibodies", "Serology", "", "Non-reactive"),
        Txt("VDRL", "Serology", "", "Non-reactive"),
        Txt("Dengue NS1 Antigen", "Serology", "", "Negative"),
        Txt("Dengue IgM", "Serology", "", "Negative"),
        Txt("Dengue IgG", "Serology", "", "Negative"),
        Txt("Malaria Antigen (P. falciparum)", "Serology", "", "Negative"),
        Txt("Malaria Antigen (P. vivax)", "Serology", "", "Negative"),
        Txt("Typhoid IgM", "Serology", "", "Negative"),
        Txt("Typhoid IgG", "Serology", "", "Negative"),

        // Tumour markers
        Num("PSA (Total)", "Tumour Markers", "ng/mL", 2, Male(null, 4.0m)),
        Num("CA-125", "Tumour Markers", "U/mL", 1, Below(35)),
        Num("CEA", "Tumour Markers", "ng/mL", 1, Below(5.0m)),
        Num("AFP", "Tumour Markers", "ng/mL", 1, Below(10)),

        // Urine
        Txt("Urine Colour", "Urine", "", "Pale yellow"),
        Txt("Urine Appearance", "Urine", "", "Clear"),
        Num("Urine pH", "Urine", "", 1, All(4.5m, 8.0m)),
        new("Urine Specific Gravity", "Urine", "", LabResultType.Text, 0, [Text("1.005 - 1.030")]),
        Txt("Urine Albumin", "Urine", "-", "Nil"),
        Txt("Urine Sugar", "Urine", "-", "Nil"),
        Txt("Urine Ketone Bodies", "Urine", "", "Negative"),
        Txt("Urine Bile Salts", "Urine", "", "Negative"),
        Txt("Urine Bile Pigments", "Urine", "", "Negative"),
        Txt("Urine Urobilinogen", "Urine", "", "Normal"),
        Txt("Urine Blood", "Urine", "", "Negative"),
        Txt("Urine Nitrite", "Urine", "", "Negative"),
        Txt("Urine Pus Cells", "Urine", "/hpf", "0 - 5"),
        Txt("Urine RBCs", "Urine", "/hpf", "Nil"),
        Txt("Urine Epithelial Cells", "Urine", "/hpf", "0 - 5"),
        Txt("Urine Casts", "Urine", "", "Nil"),
        Txt("Urine Crystals", "Urine", "", "Nil"),
        Txt("Urine Bacteria", "Urine", "", "Nil"),
        Txt("Urine Pregnancy Test", "Urine", ""),
        Num("Urine Albumin/Creatinine Ratio", "Urine", "mg/g", 0, Below(30)),
        Txt("Urine Culture - Organism Isolated", "Urine", "", "No growth"),
        Txt("Urine Culture - Colony Count", "Urine", "CFU/mL"),
        Txt("Urine Culture - Antibiotic Sensitivity", "Urine", ""),

        // Stool
        Txt("Stool Colour", "Stool", "", "Brown"),
        Txt("Stool Consistency", "Stool", "", "Formed"),
        Txt("Stool Mucus", "Stool", "", "Absent"),
        Txt("Stool Blood", "Stool", "", "Absent"),
        Txt("Stool Ova", "Stool", "", "Not seen"),
        Txt("Stool Cysts", "Stool", "", "Not seen"),
        Txt("Stool Pus Cells", "Stool", "/hpf", "0 - 2"),
        Txt("Stool Occult Blood", "Stool", "", "Negative"),

        // Semen (WHO 2021 lower reference limits)
        Num("Semen Volume", "Semen", "mL", 1, Above(1.4m)),
        Txt("Semen Liquefaction Time", "Semen", "min", "Within 30"),
        Num("Semen pH", "Semen", "", 1, Above(7.2m)),
        Num("Sperm Concentration", "Semen", "million/mL", 1, Above(16)),
        Num("Total Motility", "Semen", "%", 0, Above(42)),
        Num("Progressive Motility", "Semen", "%", 0, Above(30)),
        Num("Normal Morphology", "Semen", "%", 0, Above(4)),
        Txt("Semen Pus Cells", "Semen", "/hpf", "0 - 5")
    ];

    private static readonly string[] Cbc =
    [
        "Hemoglobin", "Total Leukocyte Count", "Neutrophils", "Lymphocytes", "Monocytes", "Eosinophils", "Basophils",
        "RBC Count", "PCV (Hematocrit)", "MCV", "MCH", "MCHC", "RDW-CV", "RDW-SD", "Platelet Count", "MPV",
        "Absolute Neutrophil Count", "Absolute Lymphocyte Count", "Absolute Monocyte Count",
        "Absolute Eosinophil Count", "Absolute Basophil Count", "Mentzer Index"
    ];

    private static readonly string[] Lft =
    [
        "Bilirubin Total", "Bilirubin Direct", "Bilirubin Indirect", "SGOT (AST)", "SGPT (ALT)", "Alkaline Phosphatase",
        "Gamma GT (GGT)", "Total Protein", "Albumin", "Globulin", "A/G Ratio"
    ];

    private static readonly string[] Kft =
        ["Blood Urea", "Blood Urea Nitrogen (BUN)", "Serum Creatinine", "Uric Acid", "Serum Sodium", "Serum Potassium", "Serum Chloride"];

    private static readonly string[] Lipids =
    [
        "Total Cholesterol", "Triglycerides", "HDL Cholesterol", "LDL Cholesterol", "VLDL Cholesterol", "Non-HDL Cholesterol",
        "Total Cholesterol/HDL Ratio", "LDL/HDL Ratio", "Triglyceride/HDL Ratio", "HDL/LDL Ratio"
    ];

    private static readonly string[] Viral = ["HIV I & II Antibodies", "HBsAg", "HCV Antibodies"];

    public static readonly Report[] Reports =
    [
        // The first nine are the names earlier clinics were seeded with; kept so
        // those clinics' reports gain the new analytes instead of being duplicated.
        new("Complete Blood Picture (CBC)", "Hematology", 300, Cbc),
        new("ESR", "Hematology", 150, ["ESR"]),
        new("Blood Sugar (Fasting & PP)", "Biochemistry", 200, ["Fasting Blood Glucose", "Post Prandial Blood Glucose"]),
        new("Random Blood Sugar", "Biochemistry", 100, ["Random Blood Sugar"]),
        new("Kidney Function Test (KFT)", "Biochemistry", 600, Kft),
        new("Liver Function Test (LFT)", "Biochemistry", 600, Lft),
        new("Lipid Profile", "Biochemistry", 600, Lipids),
        new("Lipoprotein (a) [Lp(a)]", "Biochemistry", 1200, ["Lipoprotein (a) [Lp(a)]"]),
        new("Apolipoprotein Profile", "Biochemistry", 1300,
            ["Apolipoprotein A1", "Apolipoprotein B", "Apolipoprotein B/A1 Ratio"]),
        new("Thyroid Profile (T3 T4 TSH)", "Thyroid", 500, ["T3", "T4", "TSH"]),
        new("Urine Routine", "Urine", 150,
        [
            "Urine Colour", "Urine Appearance", "Urine pH", "Urine Specific Gravity", "Urine Albumin", "Urine Sugar",
            "Urine Ketone Bodies", "Urine Bile Salts", "Urine Bile Pigments", "Urine Urobilinogen", "Urine Blood", "Urine Nitrite",
            "Urine Pus Cells", "Urine RBCs", "Urine Epithelial Cells", "Urine Casts", "Urine Crystals", "Urine Bacteria"
        ]),

        // Hematology
        new("Hemoglobin (Hb)", "Hematology", 100, ["Hemoglobin"]),
        new("Total & Differential Count (TC/DC)", "Hematology", 150,
            ["Total Leukocyte Count", "Neutrophils", "Lymphocytes", "Monocytes", "Eosinophils", "Basophils"]),
        new("Platelet Count", "Hematology", 150, ["Platelet Count"]),
        new("Absolute Eosinophil Count (AEC)", "Hematology", 150, ["Absolute Eosinophil Count"]),
        new("Reticulocyte Count", "Hematology", 200, ["Reticulocyte Count"]),
        new("Peripheral Smear Examination", "Hematology", 200, ["RBC Morphology", "WBC Morphology", "Platelets on Smear"]),
        new("Malaria Parasite (Smear)", "Hematology", 150, ["Smear for Malaria Parasite"]),
        new("Blood Group & Rh Typing", "Hematology", 100, ["ABO Blood Group", "Rh Factor"]),
        new("CBC with ESR", "Hematology", 400, [.. Cbc, "ESR"]),

        // Coagulation
        new("Bleeding Time & Clotting Time (BT/CT)", "Coagulation", 100, ["Bleeding Time", "Clotting Time"]),
        new("Prothrombin Time (PT/INR)", "Coagulation", 300, ["Prothrombin Time (Patient)", "Prothrombin Time (Control)", "INR"]),
        new("APTT", "Coagulation", 400, ["APTT (Patient)", "APTT (Control)"]),
        new("D-Dimer", "Coagulation", 1200, ["D-Dimer"]),

        // Sugar
        new("Fasting Blood Sugar (FBS)", "Biochemistry", 80, ["Fasting Blood Glucose"]),
        new("Post Prandial Blood Sugar (PPBS)", "Biochemistry", 80, ["Post Prandial Blood Glucose"]),
        new("HbA1c (Glycated Hemoglobin)", "Biochemistry", 500, ["HbA1c", "Estimated Average Glucose"]),
        new("Fasting Insulin", "Biochemistry", 700, ["Fasting Insulin"]),

        // Kidney and electrolytes
        new("Blood Urea", "Biochemistry", 150, ["Blood Urea"]),
        new("Serum Creatinine", "Biochemistry", 150, ["Serum Creatinine"]),
        new("Serum Uric Acid", "Biochemistry", 200, ["Uric Acid"]),
        new("Serum Electrolytes", "Electrolytes", 500, ["Serum Sodium", "Serum Potassium", "Serum Chloride", "Serum Bicarbonate"]),
        new("Serum Calcium", "Biochemistry", 200, ["Serum Calcium"]),
        new("Ionized Calcium", "Biochemistry", 400, ["Ionized Calcium"]),
        new("Serum Phosphorus", "Biochemistry", 200, ["Serum Phosphorus"]),
        new("Serum Magnesium", "Biochemistry", 300, ["Serum Magnesium"]),

        // Liver
        new("Serum Bilirubin (Total, Direct, Indirect)", "Biochemistry", 200, ["Bilirubin Total", "Bilirubin Direct", "Bilirubin Indirect"]),
        new("SGOT (AST)", "Biochemistry", 150, ["SGOT (AST)"]),
        new("SGPT (ALT)", "Biochemistry", 150, ["SGPT (ALT)"]),
        new("Alkaline Phosphatase (ALP)", "Biochemistry", 200, ["Alkaline Phosphatase"]),
        new("Gamma GT (GGT)", "Biochemistry", 300, ["Gamma GT (GGT)"]),
        new("Total Protein, Albumin & Globulin", "Biochemistry", 250, ["Total Protein", "Albumin", "Globulin", "A/G Ratio"]),

        // Cardiac and pancreas
        new("Cardiac Profile", "Cardiac", 1500, ["CPK Total", "CK-MB", "LDH", "Troponin I (Rapid)"]),
        new("CPK Total", "Cardiac", 400, ["CPK Total"]),
        new("CK-MB", "Cardiac", 500, ["CK-MB"]),
        new("LDH", "Cardiac", 400, ["LDH"]),
        new("Troponin I (Rapid)", "Cardiac", 800, ["Troponin I (Rapid)"]),
        new("Serum Amylase", "Biochemistry", 400, ["Serum Amylase"]),
        new("Serum Lipase", "Biochemistry", 500, ["Serum Lipase"]),

        // Iron and vitamins
        new("Iron Studies", "Biochemistry", 900, ["Serum Iron", "TIBC", "Transferrin Saturation"]),
        new("Iron Deficiency Profile", "Biochemistry", 1400,
            ["Serum Iron", "TIBC", "Transferrin Saturation", "Serum Ferritin"]),
        new("Serum Ferritin", "Biochemistry", 600, ["Serum Ferritin"]),
        new("Vitamin B12", "Vitamins", 900, ["Vitamin B12"]),
        new("Vitamin D (25-OH)", "Vitamins", 1500, ["Vitamin D (25-OH)"]),

        // Thyroid
        new("TSH", "Thyroid", 250, ["TSH"]),
        new("Free Thyroid Profile (FT3 FT4 TSH)", "Thyroid", 700, ["Free T3", "Free T4", "TSH"]),
        new("Anti-TPO Antibodies", "Thyroid", 900, ["Anti-TPO Antibodies"]),

        // Hormones
        new("Prolactin", "Hormones", 500, ["Prolactin"]),
        new("LH", "Hormones", 450, ["LH"]),
        new("FSH", "Hormones", 450, ["FSH"]),
        new("LH, FSH & Prolactin", "Hormones", 1200, ["LH", "FSH", "Prolactin"]),
        new("Testosterone (Total)", "Hormones", 700, ["Testosterone (Total)"]),
        new("Beta hCG (Quantitative)", "Hormones", 700, ["Beta hCG"]),
        new("Serum Cortisol (Morning)", "Hormones", 600, ["Serum Cortisol (Morning)"]),

        // Serology and immunology
        new("CRP (Quantitative)", "Serology", 400, ["CRP (Quantitative)"]),
        new("hs-CRP", "Serology", 700, ["hs-CRP"]),
        new("Anti-CCP (ACCP)", "Serology", 1400, ["Anti-CCP (ACCP)"]),
        new("RA Factor", "Serology", 400, ["RA Factor"]),
        new("ASO Titre", "Serology", 400, ["ASO Titre"]),
        new("Widal Test", "Serology", 200, ["S. Typhi O", "S. Typhi H", "S. Paratyphi AH", "S. Paratyphi BH"]),
        new("HIV I & II", "Serology", 300, ["HIV I & II Antibodies"]),
        new("HBsAg", "Serology", 250, ["HBsAg"]),
        new("HCV Antibodies", "Serology", 500, ["HCV Antibodies"]),
        new("VDRL", "Serology", 200, ["VDRL"]),
        new("Viral Markers (HIV, HBsAg, HCV)", "Serology", 900, Viral),
        new("Dengue NS1 Antigen", "Serology", 600, ["Dengue NS1 Antigen"]),
        new("Dengue IgG & IgM", "Serology", 700, ["Dengue IgM", "Dengue IgG"]),
        new("Malaria Antigen (Rapid)", "Serology", 300, ["Malaria Antigen (P. falciparum)", "Malaria Antigen (P. vivax)"]),
        new("Typhoid IgM (Rapid)", "Serology", 500, ["Typhoid IgM"]),
        new("Typhi Dot", "Serology", 500, ["Typhoid IgM", "Typhoid IgG"]),

        // Tumour markers
        new("PSA (Total)", "Tumour Markers", 700, ["PSA (Total)"]),
        new("CA-125", "Tumour Markers", 900, ["CA-125"]),
        new("CEA", "Tumour Markers", 800, ["CEA"]),
        new("AFP", "Tumour Markers", 800, ["AFP"]),

        // Urine, stool, semen
        new("Urine Pregnancy Test", "Urine", 100, ["Urine Pregnancy Test"]),
        new("Urine Microalbumin (ACR)", "Urine", 500, ["Urine Albumin/Creatinine Ratio"]),
        new("Urine Culture", "Urine", 500,
            ["Urine Culture - Organism Isolated", "Urine Culture - Colony Count", "Urine Culture - Antibiotic Sensitivity"]),
        new("Stool Routine", "Stool", 150,
            ["Stool Colour", "Stool Consistency", "Stool Mucus", "Stool Blood", "Stool Ova", "Stool Cysts", "Stool Pus Cells"]),
        new("Stool Occult Blood", "Stool", 200, ["Stool Occult Blood"]),
        new("Semen Analysis", "Semen", 400,
        [
            "Semen Volume", "Semen Liquefaction Time", "Semen pH", "Sperm Concentration", "Total Motility",
            "Progressive Motility", "Normal Morphology", "Semen Pus Cells"
        ])
    ];

    /// <summary>
    /// Other usual names for the catalogue's tests, the Diagnostics Test Master's own among
    /// them. No report is added under these names. They only say which analytes belong on a
    /// report a clinic made under one and left empty - on the results screen such a test had
    /// no boxes to type in. Matched ignoring case.
    /// </summary>
    public static readonly (string Name, string[] Analytes)[] OtherNames =
    [
        .. Same(Cbc, "Complete Blood Picture (CBP/CBC)", "Complete Blood Picture", "Complete Blood Count",
            "Complete Blood Count (CBC)", "CBC", "CBP", "Hemogram"),
        .. Same(["Hemoglobin"], "Hb", "Haemoglobin"),
        .. Same(["ESR"], "Erythrocyte Sedimentation Rate (ESR)"),
        .. Same(["Smear for Malaria Parasite"], "Malaria Parasite", "Malarial Parasite", "MP", "Smear for MP"),
        .. Same(["RBC Morphology", "WBC Morphology", "Platelets on Smear"], "Peripheral Smear"),
        .. Same(["ABO Blood Group", "Rh Factor"], "Blood Group", "Blood Grouping", "Blood Grouping & Rh Typing"),

        .. Same(["Fasting Blood Glucose"], "Fasting Blood Sugar", "FBS", "Glucose (Fasting)"),
        .. Same(["Post Prandial Blood Glucose"], "Post Prandial Blood Sugar", "PPBS", "Glucose (PP)"),
        .. Same(["Random Blood Sugar"], "Random Blood Sugar (RBS)", "Random Blood Glucose", "RBS"),
        .. Same(["HbA1c", "Estimated Average Glucose"], "HbA1c", "Glycated Hemoglobin", "Glycosylated Hemoglobin"),

        .. Same(Lft, "LFT", "Liver Function Test", "Liver Function Tests"),
        .. Same(Kft, "KFT", "RFT", "Kidney Function Test", "Renal Function Test", "Renal Function Test (RFT)"),
        .. Same(Lipids, "Lipid Profile Test"),
        .. Same(["Serum Creatinine"], "Creatinine"),
        .. Same(["Serum Calcium"], "Calcium"),
        .. Same(["Serum Sodium", "Serum Potassium", "Serum Chloride", "Serum Bicarbonate"], "Electrolytes"),
        .. Same(["Vitamin D (25-OH)"], "Vitamin D", "Vitamin D3"),

        .. Same(["T3", "T4", "TSH"], "Thyroid Profile", "Thyroid Function Test", "TFT"),
        .. Same(["T3"], "Thyroid Profile T3"),
        .. Same(["T4"], "Thyroid Profile T4"),
        .. Same(["TSH"], "Thyroid Profile TSH"),

        .. Same(["CRP (Quantitative)"], "CRP", "C-Reactive Protein"),
        .. Same(["S. Typhi O", "S. Typhi H", "S. Paratyphi AH", "S. Paratyphi BH"], "Widal"),
        .. Same(["Typhoid IgM", "Typhoid IgG"], "Typhidot", "Typhoid IgG & IgM"),
        .. Same(["Dengue NS1 Antigen"], "Dengue NS1"),
        .. Same(["Dengue IgM", "Dengue IgG"], "Dengue IgM & IgG", "Dengue Antibodies"),
        .. Same(["Dengue NS1 Antigen", "Dengue IgM", "Dengue IgG"], "Dengue Profile"),

        .. Same(["Urine Pregnancy Test"], "UPT", "Pregnancy Test"),
        .. Same(["Urine Culture - Organism Isolated", "Urine Culture - Colony Count", "Urine Culture - Antibiotic Sensitivity"],
            "Urine Culture & Sensitivity", "Urine C/S")
    ];

    private static (string Name, string[] Analytes)[] Same(string[] analytes, params string[] names) =>
        [.. names.Select(n => (n, analytes))];

    /// <summary>Adds the catalogue to the clinic this context belongs to.</summary>
    public static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        var targets = $"(SELECT '{db.TenantId}'::uuid AS \"Id\")";
        await db.Database.ExecuteSqlRawAsync(BuildSql(targets), ct);
    }

    // ── SQL ────────────────────────────────────────────────────────────────

    /// <summary>
    /// The statements that add the catalogue to every clinic <paramref name="targets"/>
    /// names: a table expression with one uuid column, "Id", per clinic.
    /// Each kind of row goes in with one statement, so a NOT EXISTS check sees
    /// the clinic as it was before that statement, and the script can be run
    /// again and again without adding anything twice.
    /// </summary>
    public static string BuildSql(string targets)
    {
        var sql = new StringBuilder();

        sql.AppendLine("-- Analytes the clinic has no row for, under that name (a deleted one counts).");
        sql.AppendLine("""INSERT INTO "LabAnalytes" ("Id", "TenantId", "Name", "Category", "Units", "ResultType", "DecimalPlaces", "SequenceOrder", "Active", "RowVersion", "CreatedAt", "IsDeleted")""");
        sql.AppendLine("""SELECT gen_random_uuid(), t."Id", v.name, v.category, v.units, v.result_type, v.decimals, v.seq, true, uuid_send(gen_random_uuid()), LOCALTIMESTAMP, false""");
        sql.AppendLine($"FROM {targets} t");
        sql.AppendLine("CROSS JOIN (VALUES");
        sql.AppendLine(string.Join(",\n", Analytes.Select((a, i) =>
            $"    ({S(a.Name)}, {S(a.Category)}, {S(a.Units)}, {(int)a.Type}, {a.Decimals}, {i})")));
        sql.AppendLine(") AS v(name, category, units, result_type, decimals, seq)");
        sql.AppendLine("""WHERE NOT EXISTS (SELECT 1 FROM "LabAnalytes" a WHERE a."TenantId" = t."Id" AND a."Name" = v.name);""");
        sql.AppendLine();

        sql.AppendLine("-- Reference ranges, only for an analyte that has none yet.");
        sql.AppendLine("""INSERT INTO "LabAnalyteReferenceRanges" ("Id", "TenantId", "AnalyteId", "Gender", "MinAgeYears", "MaxAgeYears", "LowValue", "HighValue", "TextRange", "Label", "RowVersion", "CreatedAt", "IsDeleted")""");
        sql.AppendLine("""SELECT gen_random_uuid(), a."TenantId", a."Id", v.gender, v.min_age, v.max_age, v.low, v.high, v.text_range, v.label, uuid_send(gen_random_uuid()), LOCALTIMESTAMP, false""");
        sql.AppendLine("FROM (VALUES");
        sql.AppendLine(string.Join(",\n", Analytes.SelectMany(a => a.Ranges.Select(r =>
            $"    ({S(a.Name)}, {I(r.Gender is null ? null : (int)r.Gender)}, {D(r.MinAge)}, {D(r.MaxAge)}, {D(r.Low)}, {D(r.High)}, {(r.Text is null ? "NULL::text" : S(r.Text))}, {S(r.Label)})"))));
        sql.AppendLine(") AS v(analyte, gender, min_age, max_age, low, high, text_range, label)");
        sql.AppendLine("""JOIN "LabAnalytes" a ON a."Name" = v.analyte AND NOT a."IsDeleted" """.TrimEnd());
        sql.AppendLine($"JOIN {targets} t ON t.\"Id\" = a.\"TenantId\"");
        sql.AppendLine("""WHERE NOT EXISTS (SELECT 1 FROM "LabAnalyteReferenceRanges" r WHERE r."AnalyteId" = a."Id" AND NOT r."IsDeleted");""");
        sql.AppendLine();

        // Phrases are matched on their text, not on the analyte having none, so
        // a clinic that wrote its own keeps them and still gains any we add
        // later. The guide analyte is looked up by name in the same clinic; a
        // clinic without one simply gets a phrase that is never marked.
        sql.AppendLine("-- Standard phrases the clinic has no row for, under that text.");
        sql.AppendLine("""INSERT INTO "LabResultPhrases" ("Id", "TenantId", "AnalyteId", "Text", "GuideAnalyteId", "GuideLow", "GuideHigh", "SequenceOrder", "Active", "RowVersion", "CreatedAt", "IsDeleted")""");
        sql.AppendLine("""SELECT gen_random_uuid(), a."TenantId", a."Id", v.text, g."Id", v.low, v.high, v.seq, true, uuid_send(gen_random_uuid()), LOCALTIMESTAMP, false""");
        sql.AppendLine("FROM (VALUES");
        sql.AppendLine(string.Join(",\n", Phrases.Select((p, i) =>
            $"    ({S(p.Analyte)}, {S(p.Text)}, {S(p.Guide)}, {D(p.Low)}, {D(p.High)}, {i})")));
        sql.AppendLine(") AS v(analyte, text, guide, low, high, seq)");
        sql.AppendLine("""JOIN "LabAnalytes" a ON a."Name" = v.analyte AND NOT a."IsDeleted" """.TrimEnd());
        sql.AppendLine($"JOIN {targets} t ON t.\"Id\" = a.\"TenantId\"");
        sql.AppendLine("""LEFT JOIN "LabAnalytes" g ON g."TenantId" = a."TenantId" AND g."Name" = v.guide AND NOT g."IsDeleted" """.TrimEnd());
        sql.AppendLine("""WHERE NOT EXISTS (SELECT 1 FROM "LabResultPhrases" p WHERE p."AnalyteId" = a."Id" AND p."Text" = v.text);""");
        sql.AppendLine();

        // The department comes from the category rather than from eighty-nine
        // more literals: one mapping, shared with the migration that filled
        // this in for clinics that already existed, so a clinic seeded today
        // and one upgraded yesterday print the same heading.
        sql.AppendLine("-- Reports the clinic has no row for, under that name (a deleted one counts).");
        sql.AppendLine("""INSERT INTO "LabReports" ("Id", "TenantId", "Name", "Category", "Department", "Price", "SequenceOrder", "Active", "RowVersion", "CreatedAt", "IsDeleted")""");
        sql.AppendLine("""SELECT gen_random_uuid(), t."Id", v.name, v.category, v.department, v.price, v.seq, true, uuid_send(gen_random_uuid()), LOCALTIMESTAMP, false""");
        sql.AppendLine($"FROM {targets} t");
        sql.AppendLine("CROSS JOIN (VALUES");
        sql.AppendLine(string.Join(",\n", Reports.Select((r, i) =>
            $"    ({S(r.Name)}, {S(r.Category)}, {S(LabDepartments.ForCategory(r.Category))}, {D(r.Price)}, {i})")));
        sql.AppendLine(") AS v(name, category, department, price, seq)");
        sql.AppendLine("""WHERE NOT EXISTS (SELECT 1 FROM "LabReports" r WHERE r."TenantId" = t."Id" AND r."Name" = v.name);""");
        sql.AppendLine();

        sql.AppendLine("-- Each report's analytes that it does not list yet, after the ones it has.");
        sql.AppendLine("""INSERT INTO "LabReportAnalytes" ("Id", "TenantId", "ReportId", "AnalyteId", "SequenceOrder", "RowVersion", "CreatedAt", "IsDeleted")""");
        sql.AppendLine("""SELECT gen_random_uuid(), r."TenantId", r."Id", a."Id",""");
        sql.AppendLine("""       COALESCE((SELECT max(x."SequenceOrder") FROM "LabReportAnalytes" x WHERE x."ReportId" = r."Id" AND NOT x."IsDeleted"), -1) + 1 + v.pos,""");
        sql.AppendLine("""       uuid_send(gen_random_uuid()), LOCALTIMESTAMP, false""");
        sql.AppendLine("FROM (VALUES");
        sql.AppendLine(string.Join(",\n", Reports.SelectMany(r => r.Analytes.Select((a, i) =>
            $"    ({S(r.Name)}, {S(a)}, {i})"))));
        sql.AppendLine(") AS v(report, analyte, pos)");
        sql.AppendLine("""JOIN "LabReports" r ON r."Name" = v.report AND NOT r."IsDeleted" """.TrimEnd());
        sql.AppendLine($"JOIN {targets} t ON t.\"Id\" = r.\"TenantId\"");
        sql.AppendLine("""CROSS JOIN LATERAL (SELECT a."Id" FROM "LabAnalytes" a WHERE a."TenantId" = r."TenantId" AND a."Name" = v.analyte AND NOT a."IsDeleted" ORDER BY a."CreatedAt" LIMIT 1) a""");
        sql.AppendLine("""WHERE NOT EXISTS (SELECT 1 FROM "LabReportAnalytes" x WHERE x."ReportId" = r."Id" AND x."AnalyteId" = a."Id" AND NOT x."IsDeleted");""");
        sql.AppendLine();

        // Only a report that lists nothing: one the clinic has put analytes on is
        // its own business, whatever it is called.
        sql.AppendLine("-- Reports with no analytes at all, under another usual name for a catalogue test.");
        sql.AppendLine("""INSERT INTO "LabReportAnalytes" ("Id", "TenantId", "ReportId", "AnalyteId", "SequenceOrder", "RowVersion", "CreatedAt", "IsDeleted")""");
        sql.AppendLine("""SELECT gen_random_uuid(), r."TenantId", r."Id", a."Id", v.pos, uuid_send(gen_random_uuid()), LOCALTIMESTAMP, false""");
        sql.AppendLine("FROM (VALUES");
        sql.AppendLine(string.Join(",\n", OtherNames.SelectMany(o => o.Analytes.Select((a, i) =>
            $"    ({S(o.Name.ToLowerInvariant())}, {S(a)}, {i})"))));
        sql.AppendLine(") AS v(report, analyte, pos)");
        sql.AppendLine("""JOIN "LabReports" r ON lower(btrim(r."Name")) = v.report AND NOT r."IsDeleted" """.TrimEnd());
        sql.AppendLine($"JOIN {targets} t ON t.\"Id\" = r.\"TenantId\"");
        sql.AppendLine("""CROSS JOIN LATERAL (SELECT a."Id" FROM "LabAnalytes" a WHERE a."TenantId" = r."TenantId" AND a."Name" = v.analyte AND NOT a."IsDeleted" ORDER BY a."CreatedAt" LIMIT 1) a""");
        sql.AppendLine("""WHERE NOT EXISTS (SELECT 1 FROM "LabReportAnalytes" x WHERE x."ReportId" = r."Id" AND NOT x."IsDeleted");""");
        sql.AppendLine();

        sql.AppendLine("-- Reports still with no analytes, named exactly as one of the clinic's analytes: that one.");
        sql.AppendLine("""INSERT INTO "LabReportAnalytes" ("Id", "TenantId", "ReportId", "AnalyteId", "SequenceOrder", "RowVersion", "CreatedAt", "IsDeleted")""");
        sql.AppendLine("""SELECT gen_random_uuid(), r."TenantId", r."Id", a."Id", 0, uuid_send(gen_random_uuid()), LOCALTIMESTAMP, false""");
        sql.AppendLine("""FROM "LabReports" r""");
        sql.AppendLine($"JOIN {targets} t ON t.\"Id\" = r.\"TenantId\"");
        sql.AppendLine("""CROSS JOIN LATERAL (SELECT a."Id" FROM "LabAnalytes" a WHERE a."TenantId" = r."TenantId" AND lower(btrim(a."Name")) = lower(btrim(r."Name")) AND NOT a."IsDeleted" ORDER BY a."CreatedAt" LIMIT 1) a""");
        sql.AppendLine("""WHERE NOT r."IsDeleted" AND NOT EXISTS (SELECT 1 FROM "LabReportAnalytes" x WHERE x."ReportId" = r."Id" AND NOT x."IsDeleted");""");
        sql.AppendLine();

        // Matched on the text, so a clinic keeps its own wording and gains only
        // what it does not have. A deleted row counts: a starter summary the
        // clinic took out does not come back.
        sql.AppendLine("-- Ready summaries each test does not have yet, under that text (a deleted one counts).");
        sql.AppendLine("""INSERT INTO "LabReportSummaries" ("Id", "TenantId", "ReportId", "Text", "SequenceOrder", "Active", "RowVersion", "CreatedAt", "IsDeleted")""");
        sql.AppendLine("""SELECT gen_random_uuid(), r."TenantId", r."Id", v.text, v.seq, true, uuid_send(gen_random_uuid()), LOCALTIMESTAMP, false""");
        sql.AppendLine("FROM (VALUES");
        sql.AppendLine(string.Join(",\n", Summaries.GroupBy(s => s.Report).SelectMany(g => g.Select((s, i) =>
            $"    ({S(s.Report)}, {S(s.Text)}, {i})"))));
        sql.AppendLine(") AS v(report, text, seq)");
        sql.AppendLine("""JOIN "LabReports" r ON r."Name" = v.report AND NOT r."IsDeleted" """.TrimEnd());
        sql.AppendLine($"JOIN {targets} t ON t.\"Id\" = r.\"TenantId\"");
        sql.AppendLine("""WHERE NOT EXISTS (SELECT 1 FROM "LabReportSummaries" s WHERE s."ReportId" = r."Id" AND s."Text" = v.text);""");

        return sql.ToString().Replace("\r\n", "\n");
    }

    /// <summary>
    /// deploy/sql/lab-catalogue.sql: <see cref="BuildSql"/> for existing clinics,
    /// in one transaction, with a count per clinic at the end.
    /// </summary>
    public static string BuildScript()
    {
        var script = new StringBuilder();
        script.Append($"""
            -- Standard pathology lab catalogue: {Analytes.Length} analytes with reference ranges, {Reports.Length} reports.
            --
            -- GENERATED from backend/src/SivayaanHMS.Data/PathologyLabSeeder.cs - do not edit by hand.
            -- Change the catalogue there, then regenerate this file:
            --     set SIVAYAANHMS_WRITE_LAB_SQL=1 and run the LabCatalogueTests.
            --
            -- New clinics get this catalogue automatically when they register. This script
            -- adds it to clinics that already exist. It only ever adds:
            --   - analytes and reports the clinic has no row for by that name (a deleted one
            --     counts, so nothing a clinic removed comes back);
            --   - reference ranges, only to an analyte that has none yet;
            --   - on each report, the catalogue analytes it does not list yet, after its own;
            --   - on a report with no analytes at all, those of the test it is another name for;
            --   - standard phrases and ready summaries the clinic does not have under that text.
            -- Nothing the clinic already has is changed, moved, repriced or removed, and the
            -- script can be run more than once.
            --
            -- Run after apply-pending-migrations.sql, as the database owner, for example:
            --     psql -h <host> -U <owner> -d <database> -f lab-catalogue.sql
            --
            -- Every clinic by default. For one clinic only, change the SELECT just below to
            --     SELECT "Id" FROM "Tenants" WHERE "Slug" = 'clinic-code';

            SET client_encoding = 'UTF8';

            BEGIN;

            CREATE TEMP TABLE lab_catalogue_clinics ON COMMIT DROP AS
                SELECT "Id" FROM "Tenants";


            """);
        script.Append(BuildSql("lab_catalogue_clinics"));
        script.Append("""

            -- What each clinic has now.
            SELECT t."Slug" AS clinic,
                   (SELECT count(*) FROM "LabAnalytes" a WHERE a."TenantId" = t."Id" AND NOT a."IsDeleted") AS analytes,
                   (SELECT count(*) FROM "LabAnalyteReferenceRanges" r WHERE r."TenantId" = t."Id" AND NOT r."IsDeleted") AS reference_ranges,
                   (SELECT count(*) FROM "LabReports" r WHERE r."TenantId" = t."Id" AND NOT r."IsDeleted") AS reports
            FROM "Tenants" t JOIN lab_catalogue_clinics c ON c."Id" = t."Id"
            ORDER BY t."Slug";

            -- Reports that still have no analytes, so no result can be entered on them. Add
            -- their analytes in Masters > Lab reports. No rows here means there are none.
            SELECT t."Slug" AS clinic, r."Name" AS report_without_analytes
            FROM "LabReports" r
            JOIN lab_catalogue_clinics c ON c."Id" = r."TenantId"
            JOIN "Tenants" t ON t."Id" = r."TenantId"
            WHERE NOT r."IsDeleted" AND r."Active"
              AND NOT EXISTS (SELECT 1 FROM "LabReportAnalytes" x WHERE x."ReportId" = r."Id" AND NOT x."IsDeleted")
            ORDER BY t."Slug", r."Name";

            COMMIT;

            """);
        return script.ToString().Replace("\r\n", "\n");
    }

    /// <summary>A SQL text literal, or NULL where there is no value to write.</summary>
    private static string S(string? value) =>
        value is null ? "NULL::text" : $"'{value.Replace("'", "''")}'::text";
    private static string I(int? value) => value is null ? "NULL::integer" : value.Value.ToString(CultureInfo.InvariantCulture);
    private static string D(decimal? value) => value is null ? "NULL::numeric" : $"{value.Value.ToString(CultureInfo.InvariantCulture)}::numeric";
}
