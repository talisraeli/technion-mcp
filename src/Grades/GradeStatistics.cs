namespace TechnionMcp.Grades;

/// <summary>Class-wide statistics of one grade item, as the site's chart page lists them. Anything the page doesn't give is null.</summary>
/// <param name="Students">How many students have a grade for this item.</param>
/// <param name="Passed">Students who passed.</param>
/// <param name="Failed">Students who failed.</param>
/// <param name="PassPercent">Percent who passed.</param>
/// <param name="YourLocation">The site's "Your location" value for the signed-in student, as given.</param>
/// <param name="Min">Lowest grade.</param>
/// <param name="Max">Highest grade.</param>
/// <param name="Average">Mean grade.</param>
/// <param name="Median">Median grade.</param>
/// <param name="StdDev">Standard deviation.</param>
/// <param name="Iqr">Interquartile range, Q3 minus Q1.</param>
/// <param name="Q1">First quartile.</param>
/// <param name="Q3">Third quartile.</param>
public sealed record GradeStatistics(
    int? Students,
    int? Passed,
    int? Failed,
    double? PassPercent,
    double? YourLocation,
    double? Min,
    double? Max,
    double? Average,
    double? Median,
    double? StdDev,
    double? Iqr,
    double? Q1,
    double? Q3);