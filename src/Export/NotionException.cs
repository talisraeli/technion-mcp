namespace TechnionMcp.Export;

/// <summary>Notion refused the export, or couldn't be reached. The message is safe to print.</summary>
public sealed class NotionException(string message) : Exception(message);