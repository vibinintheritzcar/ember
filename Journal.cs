using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
namespace Ember;

public record Usage(int Tokens, decimal? Cost, bool Estimate = false)
{
    public string Label => (Estimate ? "≈ " : "") + (Tokens > 0 ? $"{Tokens:N0} tokens" : "Tokens unavailable") + " · " + (Cost is decimal c ? $"\u0024{c:0.######}" : "Cost unavailable");
}
public record Exchange(string Question, string Answer, List<Source> Sources, Usage Usage, string Model, string Item = "", bool Screenshot = false);
public record Conversation(Guid Id, string Character, DateTime Updated, List<Exchange> Turns)
{
    public static Conversation New(string character) => new(Guid.NewGuid(), character, DateTime.Now, []);
    public bool Matches(string text) => Turns.Any(t => t.Question.Contains(text, StringComparison.OrdinalIgnoreCase) || t.Answer.Contains(text, StringComparison.OrdinalIgnoreCase));
}
public sealed class Journal(string folder)
{
    public static Journal Local() => new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EmberPoE2", "Chats"));
    string FileFor(Guid id) => Path.Combine(folder, id.ToString("N") + ".chat");
    public void Save(Conversation chat)
    {
        Directory.CreateDirectory(folder);
        var path = FileFor(chat.Id);
        var data = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(chat), null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(path + ".tmp", data);
        File.Move(path + ".tmp", path, true);
    }
    public void Remove(Guid id) => File.Delete(FileFor(id));
    public List<Conversation> Read(string character, bool allCharacters = false)
    {
        if (!Directory.Exists(folder)) return [];
        var result = new List<Conversation>();
        foreach (var path in Directory.EnumerateFiles(folder, "*.chat"))
        {
            try
            {
                var data = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
                var chat = JsonSerializer.Deserialize<Conversation>(data);
                if (chat != null && (allCharacters || chat.Character == character) && chat.Turns.Count > 0) result.Add(chat);
            }
            catch (Exception ex) when (ex is CryptographicException or JsonException or IOException) { continue; }
        }
        return result.OrderByDescending(c => c.Updated).ToList();
    }
}
