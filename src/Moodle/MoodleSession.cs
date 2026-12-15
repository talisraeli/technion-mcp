namespace TechnionMcp.Moodle;

/// <summary>Shared (singleton) Moodle state: <see cref="MoodleClient"/> is a transient typed client, so anything cached must live here.</summary>
public sealed class MoodleSession
{
    // Moodle user ids start at 1, so 0 means "not read yet". An int is read and written atomically across requests.
    private int userId;

    /// <summary>Gets or sets the Moodle user id of the token's owner, once read from core_webservice_get_site_info.</summary>
    public int? UserId
    {
        get => Volatile.Read(ref this.userId) is var id and > 0 ? id : null;
        set => Volatile.Write(ref this.userId, value ?? 0);
    }
}
