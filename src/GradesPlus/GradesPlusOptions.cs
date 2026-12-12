namespace TechnionMcp.GradesPlus;

/// <summary>Settings for GR++ (https://grades.cs.technion.ac.il). Bound from the "GradesPlus" config section
/// (env vars: GradesPlus__Username, GradesPlus__Password, GradesPlus__BaseUrl).</summary>
public sealed class GradesPlusOptions
{
    /// <summary>Gets or sets root URL of the GR++ site.</summary>
    public string BaseUrl { get; set; } = "https://grades.cs.technion.ac.il";

    /// <summary>Gets or sets the Technion username GR++ signs in with. Never commit it.</summary>
    public string Username { get; set; } = string.Empty;

    /// <summary>Gets or sets the matching password. A secret: never commit it.</summary>
    public string Password { get; set; } = string.Empty;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(this.Username) && !string.IsNullOrWhiteSpace(this.Password);
}