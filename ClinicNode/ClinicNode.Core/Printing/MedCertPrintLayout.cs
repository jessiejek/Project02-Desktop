//JJQR - AI (2026-11-27) - why: owner: a "Print as" choice under Diagnosis / Impressions on the medical certificate ("Paragraph" / "List"; owner: "SO paragraph | List").
// There is no database column for it, so it is print-time state only: kept in memory per visit for this run of the app, never saved or synced.
// Not chosen yet = read from the diagnosis text (ClinicFormsHtml.DiagnosisLayoutFromText), the same rule as the web.
using System.Collections.Concurrent;

namespace ClinicNode.Core.Printing;

/// <summary>"Print as" for the certificate's diagnosis (web DiagnosisLayout "lines" = List | "paragraph").</summary>
public enum DiagnosisLayout { Lines, Paragraph }

public static class MedCertPrintLayout
{
    static readonly ConcurrentDictionary<Guid, DiagnosisLayout> Chosen = new();

    /// <summary>The doctor's pick for this visit, or null when she has not picked one.</summary>
    public static DiagnosisLayout? Get(Guid bookingId) => Chosen.TryGetValue(bookingId, out var v) ? v : null;

    /// <summary>Her pick, else what the text reads as.</summary>
    public static DiagnosisLayout For(Guid bookingId, string? text) => Get(bookingId) ?? ClinicFormsHtml.DiagnosisLayoutFromText(text);

    public static void Set(Guid bookingId, DiagnosisLayout layout) => Chosen[bookingId] = layout;

    //JJQR - AI (2026-12-01) - why: owner: "apila recommendation": the same pick for Recommendations (its own, so each can differ)
    static readonly ConcurrentDictionary<Guid, DiagnosisLayout> ChosenRec = new();
    public static DiagnosisLayout? GetRec(Guid bookingId) => ChosenRec.TryGetValue(bookingId, out var v) ? v : null;
    public static DiagnosisLayout ForRec(Guid bookingId, string? text) => GetRec(bookingId) ?? ClinicFormsHtml.DiagnosisLayoutFromText(text);
    public static void SetRec(Guid bookingId, DiagnosisLayout layout) => ChosenRec[bookingId] = layout;
    public static void ClearRec(Guid bookingId) => ChosenRec.TryRemove(bookingId, out _);
    //JJQR - END
}
//JJQR - END
