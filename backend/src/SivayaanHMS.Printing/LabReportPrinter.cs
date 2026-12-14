using SivayaanHMS.Core;
using SivayaanHMS.Data;

namespace SivayaanHMS.Printing;

/// <summary>
/// Prints a lab report in whichever layout the clinic picked.
///
/// Every laboratory's report sheet looks different, and a clinic coming off
/// paper wants the one its own doctors already read rather than ours. So the
/// layout is a setting: one document per format, chosen here, and nothing
/// that prints a report needs to know which of them it got.
///
/// Adding the next clinic's format means a new document, a new member on
/// <see cref="LabReportFormat"/> and a line in the switch below - no edit to
/// the formats already here. What they all share - which results print, what
/// counts as abnormal, which tests went unreported - stays in
/// <see cref="LabReportDocument"/>'s projection helpers, so a change to any
/// of that cannot apply to one format and not another.
/// </summary>
public static class LabReportPrinter
{
    /// <param name="format">The clinic's choice, from <see cref="DocumentTheme.LabReportFormat"/>.</param>
    /// <param name="letterhead">
    /// Null follows the clinic's own setting; true or false is one print
    /// overriding it. Every format honours it.
    /// </param>
    public static byte[] Generate(LabReportFormat format, LabReportData data, ClinicProfile clinic,
                                  DocumentTheme theme, DateTime printedAt, bool? letterhead = null) =>
        format switch
        {
            LabReportFormat.B => LabReportFormatB.Generate(data, clinic, theme, printedAt, letterhead),
            LabReportFormat.C => LabReportFormatC.Generate(data, clinic, theme, printedAt, letterhead),

            // Format A is the default in both senses: it is what the product
            // printed before the choice existed, and it is what a value this
            // build does not recognise falls back to. A report that prints in
            // the wrong layout is a complaint; one that throws is a patient
            // waiting at the counter.
            _ => LabReportDocument.Generate(data, clinic, theme, printedAt, letterhead)
        };
}
