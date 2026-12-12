using System.Security.Cryptography;
using System.Text;

namespace TechnionMcp;

/// <summary>
/// Keeps the endpoint private, since it can read the owner's Moodle.
/// Two ways in, both checked with a constant-time comparison:
///   1. POST /mcp with header "Authorization: Bearer {AccessKey}" (MCP Inspector, Claude Code, scripts).
///   2. POST /k/{AccessKey}/mcp, for clients like Claude's custom connectors that only take a URL.
/// Everything else gets 404 so the server doesn't advertise itself.
/// </summary>
public sealed class AccessKeyMiddleware(RequestDelegate next, IConfiguration config, ILogger<AccessKeyMiddleware> logger)
{
    private readonly byte[] key = Encoding.UTF8.GetBytes(config["Mcp:AccessKey"] ?? string.Empty);

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? string.Empty;

        if (path is "/health" or "/healthz")
        {
            await next(context);
            return;
        }

        // Route 2: key in the path. Rewrite to /mcp before the MCP endpoint sees it.
        if (path.StartsWith("/k/", StringComparison.Ordinal))
        {
            var rest = path["/k/".Length..];
            var slash = rest.IndexOf('/');
            var candidate = slash < 0 ? rest : rest[..slash];
            var tail = slash < 0 ? string.Empty : rest[slash..];
            if (Matches(candidate) && (tail == "/mcp" || tail.StartsWith("/mcp/", StringComparison.Ordinal)))
            {
                context.Request.Path = tail;
                await next(context);
                return;
            }

            await Deny(context);
            return;
        }

        // Route 1: bearer header.
        if (path == "/mcp" || path.StartsWith("/mcp/", StringComparison.Ordinal))
        {
            var header = context.Request.Headers.Authorization.ToString();
            if (header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && Matches(header["Bearer ".Length..].Trim()))
            {
                await next(context);
                return;
            }
        }

        await Deny(context);
    }

    private bool Matches(string candidate)
    {
        if (key.Length == 0)
        {
            return false;
        }

        var bytes = Encoding.UTF8.GetBytes(candidate);
        return CryptographicOperations.FixedTimeEquals(bytes, key);
    }

    private Task Deny(HttpContext context)
    {
        // Don't log the path: it may hold a wrong (or right) key.
        logger.LogInformation("Rejected {Method} request without a valid access key from {Ip}", context.Request.Method, context.Connection.RemoteIpAddress);
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return Task.CompletedTask;
    }
}