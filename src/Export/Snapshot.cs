namespace TechnionMcp.Export;

/// <summary>One run of the export: when the reading started and what each site gave.</summary>
public sealed record Snapshot(string ExportedAt, IReadOnlyList<SourceExport> Sources)
{
    /// <summary>Gets a value indicating whether at least one site gave data, so the export is worth saving.</summary>
    public bool HasData => this.Sources.Any(s => s.Status is SourceStatus.Ok or SourceStatus.Partial);

    /// <summary>Gets a value indicating whether every site that is set up was read in full.</summary>
    public bool IsComplete => this.HasData && this.Sources.All(s => s.Status is SourceStatus.Ok or SourceStatus.NotConfigured);
}