using System.Reflection;

using ModelContextProtocol.Server;

using TechnionMcp.Tools;

namespace TechnionMcp.Tests;

public sealed class ToolNamesTests
{
    [Test]
    public void EveryTool_NameStartsWithItsSitePrefix()
    {
        var prefixes = new Dictionary<Type, string>
        {
            [typeof(MoodleTools)] = "moodle_",
            [typeof(GradesPlusTools)] = "grp_",
            [typeof(GradesTools)] = "grades_",
        };

        var tools = AllTools().ToList();
        Assert.That(tools, Is.Not.Empty);
        foreach (var (owner, name) in tools)
        {
            Assert.That(name, Does.StartWith(prefixes[owner]), $"{owner.Name}: {name}");
        }
    }

    [Test]
    public void ToolNames_AreUnique() =>
        Assert.That(AllTools().Select(t => t.Name), Is.Unique);

    private static IEnumerable<(Type Owner, string Name)> AllTools() =>
        typeof(MoodleTools).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(t => t.GetMethods()
                .Select(m => m.GetCustomAttribute<McpServerToolAttribute>())
                .Where(a => a?.Name is not null)
                .Select(a => (t, a!.Name!)));
}