using System.Text.Json.Nodes;

namespace TechnionMcp.Export;

/// <summary>What one MCP tool returned, under the tool's own name so a reader of the tools can read the export.</summary>
public sealed record ExportSection(string Tool, JsonNode Data);