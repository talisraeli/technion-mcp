namespace TechnionMcp.Export;

/// <summary>Where the export is saved. Bound from the "Notion" config section (env vars: Notion__Token, Notion__PageId).</summary>
public sealed class NotionOptions
{
    /// <summary>Gets or sets the token of a Notion connection that can open only the export page. A secret: never commit it.</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>Gets or sets the export page: its id, or the link that Notion's Copy link gives.</summary>
    public string PageId { get; set; } = string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(this.Token) && !string.IsNullOrWhiteSpace(this.PageId);
}