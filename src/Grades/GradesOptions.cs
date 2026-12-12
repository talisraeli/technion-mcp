namespace TechnionMcp.Grades;

/// <summary>Settings for the Technion grades site (https://grades.technion.ac.il). Bound from the "Grades" config section
/// (env vars: Grades__Username, Grades__Password, Grades__BaseUrl).</summary>
public sealed class GradesOptions
{
    /// <summary>Gets or sets root URL of the grades site.</summary>
    public string BaseUrl { get; set; } = "https://grades.technion.ac.il";

    /// <summary>Gets or sets the Technion username the site signs in with. Never commit it.</summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>Gets or sets the matching password. A secret: never commit it.</summary>
    public string Password { get; set; } = string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(this.Username) && !string.IsNullOrWhiteSpace(this.Password);
}