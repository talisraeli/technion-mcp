namespace TechnionMcp.Export;

/// <summary>Waits between retries. A delegate so that tests don't really wait.</summary>
public delegate Task ExportDelay(TimeSpan time, CancellationToken ct);