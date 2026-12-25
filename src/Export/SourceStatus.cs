namespace TechnionMcp.Export;

/// <summary>How reading one site went.</summary>
public enum SourceStatus
{
    /// <summary>Everything was read.</summary>
    Ok,

    /// <summary>Some of it was read. The parts that failed hold an "error" field.</summary>
    Partial,

    /// <summary>Nothing was read.</summary>
    Failed,

    /// <summary>The site has no sign-in details on this computer.</summary>
    NotConfigured,
}