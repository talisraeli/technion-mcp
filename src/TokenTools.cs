using System.Security.Cryptography;
using System.Text;

namespace TechnionMcp;

/// <summary>Command-line helpers that run instead of the server: decode-token and new-key.</summary>
public static class TokenTools
{
    /// <summary>
    /// Moodle's app login (admin/tool/mobile/launch.php) ends by redirecting to
    ///   moodlemobile://token=BASE64
    /// where BASE64 decodes to "signature:::token" or "signature:::token:::privatetoken".
    /// This prints the token in the middle. It accepts the whole link or just the base64 part.
    /// </summary>
    public static int Decode(string input)
    {
        var value = input.Trim();
        var marker = value.IndexOf("token=", StringComparison.OrdinalIgnoreCase);
        if (marker >= 0)
        {
            value = value[(marker + "token=".Length)..];
        }

        value = Uri.UnescapeDataString(value).Split('&', '#')[0].Trim().TrimEnd('/');

        string decoded;
        try
        {
            decoded = Encoding.UTF8.GetString(Convert.FromBase64String(Pad(value)));
        }
        catch (FormatException)
        {
            Console.Error.WriteLine("That isn't the base64 value from a moodlemobile://token=... link.");
            return 1;
        }

        var parts = decoded.Split(":::");
        if (parts.Length < 2 || parts[1].Length < 16)
        {
            Console.Error.WriteLine("Decoded the value but didn't find a token in it.");
            return 1;
        }

        Console.WriteLine(parts[1]);
        Console.Error.WriteLine("That's your Moodle web service token. Store it as Moodle__Token; don't share it.");
        return 0;
    }

    /// <summary>Prints a random URL-safe access key for Mcp__AccessKey.</summary>
    public static int NewKey()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        Console.WriteLine(Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_'));
        return 0;
    }

    private static string Pad(string s)
    {
        s = s.Replace('-', '+').Replace('_', '/');
        return (s.Length % 4) switch { 2 => s + "==", 3 => s + "=", _ => s };
    }
}