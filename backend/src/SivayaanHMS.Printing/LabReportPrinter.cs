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
    /// <summary>
    /// Five lines, in points: how much further down every format starts its first box than the
    /// heading alone needs. A pre-printed letterhead's own heading runs to about 4.9cm (138pt),
    /// and all three formats now start below that.
    /// </summary>
    internal const float FirstBoxDrop = 60;

    /// <summary>
    /// What stays clear at the foot of every page when the header is off, page margin included -
    /// about 3.5cm. Letterhead paper that prints its own heading prints its own address at the
    /// bottom too (3.2cm on the sheet this was measured from), and results must not run over it.
    /// </summary>
    internal const float StationeryFooter = 100;

    /// <param name="format">The clinic's choice, from <see cref="DocumentTheme.LabReportFormat"/>.</param>
    /// <param name="letterhead">
    /// Null follows the clinic's own setting; true or false is one print
    /// overriding it. Every format honours it, for the footer as well as the
    /// heading: off, neither prints and the space for both is left clear.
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
