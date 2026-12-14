using System.IO;
using System.Text;

namespace Ember;

/// Local crash/diagnostic log. Nothing here is uploaded; it exists so a friend can attach one file to a bug report.
public static class Diagnostics
{
    static readonly object Gate = new();
    public static string Folder => Path.Combine(Profile.StorageFolder, "logs");
    public static string LogPath => Path.Combine(Folder, "ember.log");
    public static string LastError { get; private set; } = "";

    public static void Write(string source, Exception? error)
    {
        if (error == null) return;
        LastError = $"{source}: {error.GetType().Name}: {error.Message}";
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Folder);
                var entry = new StringBuilder()
                    .Append('[').Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("] ").AppendLine(source)
                    .AppendLine(error.ToString())
                    .AppendLine()
                    .ToString();
                // Keep the file small enough to attach to a message; rotate instead of growing without bound.
                var info = new FileInfo(LogPath);
                if (info.Exists && info.Length + entry.Length > 512 * 1024)
                    File.WriteAllText(LogPath, entry);
                else
                    File.AppendAllText(LogPath, entry);
            }
        }
        catch
        {
            // A diagnostic log must never become the reason the app stops.
        }
    }
}
