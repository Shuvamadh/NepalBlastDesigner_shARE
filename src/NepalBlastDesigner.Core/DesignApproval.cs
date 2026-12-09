namespace NepalBlastDesigner.Core;

/// <summary>
/// EXP-5: what the approval of a design means. The stored status is only a claim; this class says whether it
/// holds. Any new computation or hole edit makes a new design object and so returns the status to Draft.
/// </summary>
public static class DesignApproval
{
    public const string NotReadyStamp = "NOT READY";
    public const string DraftStamp = "DRAFT";

    /// <summary>Reasons why this design cannot be approved. Empty = it can.</summary>
    public static IReadOnlyList<string> Blockers(BlastDesign design)
    {
        List<string> blockers = [];
        int errors = design.Warnings.Count(w => w.Severity == WarningSeverity.Error);
        if (errors > 0) blockers.Add($"The design has {errors} error-level warning(s). Resolve them and compute again.");
        // DAT-9 / plan 7.2: every product in use counts (main, per zone, bottom), not only the main explosive.
        foreach (ExplosiveProduct product in design.Input.ProductsInUse())
        {
            if (product.VerificationStatus == VerificationStatus.TemplateUnverified)
                blockers.Add($"The explosive \"{product.ProductName}\" is a template product, not a confirmed one. Enter the values of the real product from its datasheet.");
            else if (product.VerificationStatus == VerificationStatus.Retired)
                blockers.Add($"The explosive \"{product.ProductName}\" is marked as retired.");
        }
        return blockers;
    }

    /// <summary>True only when a named engineer approved it and nothing blocks the approval.</summary>
    public static bool IsApproved(BlastDesign design) =>
        design.ApprovalStatus == ApprovalStatus.Approved && !string.IsNullOrWhiteSpace(design.ApprovalBy) &&
        design.ApprovalDate is not null && Blockers(design).Count == 0;

    /// <summary>Records a decision. Throws when an approval is not allowed, so no caller can skip the rules.</summary>
    public static void Set(BlastDesign design, ApprovalStatus status, string by, string note, DateTime when)
    {
        if (status is not (ApprovalStatus.Draft or ApprovalStatus.PendingReview or ApprovalStatus.Approved))
            throw new ArgumentOutOfRangeException(nameof(status), status, "A round is a draft, pending review or approved.");
        if (status != ApprovalStatus.Draft && string.IsNullOrWhiteSpace(by))
            throw new InvalidOperationException("Enter the name of the engineer.");
        if (status == ApprovalStatus.Approved && Blockers(design) is { Count: > 0 } blockers)
            throw new InvalidOperationException(string.Join(Environment.NewLine, blockers));
        bool draft = status == ApprovalStatus.Draft;
        design.ApprovalStatus = status;
        design.ApprovalBy = draft ? "" : by.Trim();
        design.ApprovalDate = draft ? null : when;
        design.ApprovalNote = note.Trim();
    }

    /// <summary>Text stamped across every output. Empty = no stamp.</summary>
    public static string Stamp(BlastDesign design)
    {
        if (design.Warnings.Any(w => w.Severity == WarningSeverity.Error)) return NotReadyStamp;
        return design.RequiresApproval && !IsApproved(design) ? DraftStamp : "";
    }

    /// <summary>Content of an "Approved by" field. A name is shown as the approver only when the approval holds.</summary>
    public static string ApproverText(BlastDesign design) =>
        IsApproved(design) ? $"{design.ApprovalBy}, {design.ApprovalDate:yyyy-MM-dd}" : "not approved";

    /// <summary>Status for small cells.</summary>
    public static string ShortStatus(BlastDesign design)
    {
        if (IsApproved(design)) return "Approved";
        if (design.Warnings.Any(w => w.Severity == WarningSeverity.Error)) return "Not ready";
        string status = design.ApprovalStatus switch
        {
            ApprovalStatus.PendingReview => "Pending review",
            ApprovalStatus.Approved => "Draft",
            _ => design.ApprovalStatus.ToString()
        };
        return design.HasManualEdits ? status + " - manual edits" : status;
    }

    /// <summary>One line for title blocks, tables and file trailers.</summary>
    public static string StatusText(BlastDesign design)
    {
        if (IsApproved(design)) return $"Approved by {design.ApprovalBy}, {design.ApprovalDate:yyyy-MM-dd}";
        if (design.Warnings.Any(w => w.Severity == WarningSeverity.Error)) return "NOT READY - resolve the error-level warnings";
        string manual = design.HasManualEdits ? " - manual edits" : "";
        return design.ApprovalStatus switch
        {
            ApprovalStatus.PendingReview => $"Pending review{(design.ApprovalBy.Length > 0 ? $" ({design.ApprovalBy})" : "")}{manual}",
            ApprovalStatus.Draft or ApprovalStatus.Approved => $"Draft - not approved{manual}",
            _ => design.ApprovalStatus.ToString()
        };
    }
}
