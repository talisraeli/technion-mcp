namespace TechnionMcp.Export;

/// <summary>Everything read from one site.</summary>
public sealed record SourceExport(string Name, SourceStatus Status, string? Error, IReadOnlyList<ExportSection> Sections);