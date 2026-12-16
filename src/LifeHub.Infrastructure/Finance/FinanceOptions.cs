namespace LifeHub.Infrastructure.Finance;

/// <summary>
/// "Finance" configuration. The spreadsheet id and the service-account key are server-side
/// secrets (appsettings.Local.json or Docker secrets), never in the repo or the browser.
/// </summary>
public sealed class FinanceOptions
{
    public const string SectionName = "Finance";

    /// <summary>The id from the sheet's URL (…/spreadsheets/d/&lt;id&gt;/edit).</summary>
    public string? SpreadsheetId { get; set; }

    /// <summary>The service-account key JSON itself (Docker secret Finance__ServiceAccountJson).</summary>
    public string? ServiceAccountJson { get; set; }

    /// <summary>Or a path to the key file.</summary>
    public string? ServiceAccountKeyFile { get; set; }

    /// <summary>Shown on the Finance page ("Budget (Google Sheets)").</summary>
    public string DisplayName { get; set; } = "Budget";

    /// <summary>Confirmed small writes (categories, Paid). On by default; set false for read-only.</summary>
    public bool AllowWrites { get; set; } = true;

    /// <summary>How long a read is reused before the sheet is read again.</summary>
    public TimeSpan CacheFor { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The longest a page waits for the sheet. After that it shows the problem and no figures,
    /// rather than holding the page (and everything waiting behind it) while Google is stuck.
    /// </summary>
    public TimeSpan ReadTimeout { get; set; } = TimeSpan.FromSeconds(10);

    public bool IsConfigured => !string.IsNullOrWhiteSpace(SpreadsheetId)
        && (!string.IsNullOrWhiteSpace(ServiceAccountJson) || !string.IsNullOrWhiteSpace(ServiceAccountKeyFile));

    public string? LoadKeyJson() =>
        !string.IsNullOrWhiteSpace(ServiceAccountJson) ? ServiceAccountJson
        : !string.IsNullOrWhiteSpace(ServiceAccountKeyFile) && File.Exists(ServiceAccountKeyFile) ? File.ReadAllText(ServiceAccountKeyFile)
        : null;
}
