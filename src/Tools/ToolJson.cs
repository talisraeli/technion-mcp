using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace TechnionMcp.Tools;

/// <summary>
/// JSON code for everything the tools, the export and /health write, generated at build time: Native AOT has no reflection to work it out at run time.
/// A type passed to <see cref="Json.Write"/> that isn't listed here (or reached from one that is) throws when the tool runs.
/// </summary>
[JsonSerializable(typeof(ToolRunner.ToolError))]
[JsonSerializable(typeof(MoodleTools.Profile))]
[JsonSerializable(typeof(List<MoodleTools.EnrolledCourse>))]
[JsonSerializable(typeof(List<MoodleTools.Deadline>))]
[JsonSerializable(typeof(MoodleTools.DeadlineList))]
[JsonSerializable(typeof(List<MoodleTools.FeedEvent>))]
[JsonSerializable(typeof(List<MoodleTools.CalendarEvent>))]
[JsonSerializable(typeof(List<MoodleTools.Assignment>))]
[JsonSerializable(typeof(MoodleTools.AssignmentStatus))]
[JsonSerializable(typeof(List<MoodleTools.CourseSection>))]
[JsonSerializable(typeof(List<MoodleTools.CourseTotal>))]
[JsonSerializable(typeof(List<MoodleTools.GradedItem>))]
[JsonSerializable(typeof(MoodleTools.ForumNote))]
[JsonSerializable(typeof(List<MoodleTools.ForumPost>))]
[JsonSerializable(typeof(List<GradesPlusTools.RegisteredCourse>))]
[JsonSerializable(typeof(List<GradesPlusTools.HomeworkItem>))]
[JsonSerializable(typeof(List<GradesPlusTools.ExamItem>))]
[JsonSerializable(typeof(List<GradesPlusTools.CourseComponents>))]
[JsonSerializable(typeof(List<GradesPlusTools.AnnouncementItem>))]
[JsonSerializable(typeof(List<GradesTools.SiteCourse>))]
[JsonSerializable(typeof(GradesTools.CourseReport))]
[JsonSerializable(typeof(List<GradesTools.CourseFinal>))]
[JsonSerializable(typeof(GradesTools.HistogramReport))]
[JsonSerializable(typeof(JsonNode))]
[JsonSerializable(typeof(JsonObject))]
[JsonSerializable(typeof(JsonArray))]
[JsonSerializable(typeof(string))]
internal sealed partial class ToolJson : JsonSerializerContext;