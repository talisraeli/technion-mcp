using TechnionMcp.Grades;
using TechnionMcp.GradesPlus;
using TechnionMcp.Moodle;

namespace TechnionMcp.Tools;

/// <summary>Runs a tool body and turns site errors into a readable message instead of a generic failure.</summary>
internal static class ToolRunner
{
    public static async Task<string> Run<T>(Func<Task<T>> body)
    {
        try
        {
            return Json.Write((await body())!);
        }
        catch (MoodleException ex)
        {
            return Json.Write(new ToolError(ex.Message));
        }
        catch (GradesPlusException ex)
        {
            return Json.Write(new ToolError(ex.Message));
        }
        catch (GradesException ex)
        {
            return Json.Write(new ToolError(ex.Message));
        }
        catch (HttpRequestException ex)
        {
            return Json.Write(new ToolError($"Couldn't reach the site: {ex.Message}"));
        }
        catch (TaskCanceledException)
        {
            return Json.Write(new ToolError("The site took too long to answer."));
        }
    }

    internal sealed record ToolError(string Error);
}