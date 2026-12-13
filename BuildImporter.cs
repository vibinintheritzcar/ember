using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using HtmlAgilityPack;

namespace Ember;

public sealed record BuildImportResult
{
    public string Skills { get; init; } = "";
    public string Equipment { get; init; } = "";
    public string Passives { get; init; } = "";
    public string Goals { get; init; } = "";
    public string GuideUrl { get; init; } = "";
    public IReadOnlyList<string> SuggestedGoals { get; init; } = [];
    public string Status { get; init; } = "";
}

public sealed class BuildImporter(HttpClient http, bool checkDns = true)
{
    public const int MaxBytes = 512 * 1024;
    const int MaxRedirects = 3;

    static readonly Regex UrlRegex = new(@"https://[^\s<>\""')]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex BulletPrefix = new(@"^(?:[-*•]\s*(?:\[[ xX]\]\s*)?|\[[ xX]\]\s*|\d+[.)]\s+)", RegexOptions.Compiled);
    static readonly Regex Base64ExportChars = new(@"^[A-Za-z0-9+/=_-]{24,}$", RegexOptions.Compiled);

    enum SectionKind { None, Skills, Equipment, Passives, Goals, Guide }

    public static BuildImportResult ParseSnippet(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new() { Status = "Paste build notes, copied items, or a build export first." };

        var trimmed = text.Trim();

        // Try optional PoB-style Base64/zlib XML export first when text is a compact Base64 token.
        var compact = Regex.Replace(trimmed, @"\s+", "");
        if (Base64ExportChars.IsMatch(compact))
        {
            if (TryParsePobExport(compact, out var xmlResult, out var pobError))
                return xmlResult;
            if (pobError != null)
                return new() { Status = pobError };
        }

        return ParsePlainSnippet(trimmed);
    }

    static bool TryParsePobExport(string base64Token, out BuildImportResult result, out string? error)
    {
        result = new();
        error = null;

        byte[] compressed;
        try
        {
            var normalized = base64Token.Replace('-', '+').Replace('_', '/');
            int mod = normalized.Length % 4;
            if (mod != 0) normalized += new string('=', 4 - mod);
            compressed = Convert.FromBase64String(normalized);
        }
        catch (FormatException)
        {
            return false;
        }

        if (compressed.Length > MaxBytes * 2)
        {
            error = "Build export exceeds the 512 KB size limit.";
            return false;
        }

        byte[] xmlBytes;
        try
        {
            using var src = new MemoryStream(compressed);
            using var zlib = new ZLibStream(src, CompressionMode.Decompress);
            using var dst = new MemoryStream();
            var buf = new byte[4096];
            int total = 0;
            int read;
            while ((read = zlib.Read(buf, 0, buf.Length)) > 0)
            {
                total += read;
                if (total > MaxBytes)
                {
                    error = "Decompressed build export exceeds the 512 KB limit.";
                    return false;
                }
                dst.Write(buf, 0, read);
            }
            xmlBytes = dst.ToArray();
        }
        catch (InvalidDataException)
        {
            return false;
        }

        try
        {
            using var ms = new MemoryStream(xmlBytes);
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersFromEntities = 1024
            };
            using var reader = XmlReader.Create(ms, settings);
            var doc = XDocument.Load(reader);
            var root = doc.Root;
            if (root == null) return false;

            var skills = new List<string>();
            foreach (var skill in root.Descendants("Skill"))
            {
                if (string.Equals((string?)skill.Attribute("enabled"), "false", StringComparison.OrdinalIgnoreCase)) continue;
                var gems = skill.Elements("Gem")
                    .Where(g => !string.Equals((string?)g.Attribute("enabled"), "false", StringComparison.OrdinalIgnoreCase))
                    .Select(g => ((string?)g.Attribute("nameSpec") ?? (string?)g.Attribute("skillId") ?? "").Trim())
                    .Where(n => n != "")
                    .ToList();
                if (gems.Count > 0)
                    skills.Add(string.Join(" + ", gems));
            }

            var equipment = new List<string>();
            foreach (var itemEl in root.Descendants("Item"))
            {
                var summary = SummarizeItemBlock(itemEl.Value);
                if (summary != "") equipment.Add(summary);
            }

            var passives = new List<string>();
            var buildEl = root.Element("Build");
            if (buildEl != null)
            {
                var cls = ((string?)buildEl.Attribute("className") ?? "").Trim();
                var asc = ((string?)buildEl.Attribute("ascendClassName") ?? "").Trim();
                var lvl = ((string?)buildEl.Attribute("level") ?? "").Trim();
                var header = string.Join(" · ", new[] { cls, asc == "" || asc == "None" ? "" : asc, lvl == "" ? "" : $"Level {lvl}" }.Where(s => s != ""));
                if (header != "") passives.Add(header);
            }
            foreach (var spec in root.Descendants("Spec"))
            {
                var title = ((string?)spec.Attribute("title") ?? "").Trim();
                if (title != "") passives.Add(title);
            }

            var notes = ((string?)root.Element("Notes") ?? "").Trim();
            var suggested = new List<string>();
            if (notes != "")
            {
                foreach (var line in notes.Replace("\r", "").Split('\n'))
                {
                    var trimmedLine = line.Trim();
                    if (BulletPrefix.IsMatch(trimmedLine))
                    {
                        var clean = BulletPrefix.Replace(trimmedLine, "").Trim();
                        if (clean != "") suggested.Add(clean);
                    }
                }
            }

            var dedupGoals = DeduplicateStrings(suggested);
            result = new BuildImportResult
            {
                Skills = JoinUniqueLines(skills, 1500),
                Equipment = JoinUniqueLines(equipment, 1500),
                Passives = JoinUniqueLines(passives, 1500),
                Goals = TrimTo(notes, 4000),
                SuggestedGoals = dedupGoals,
                Status = DescribeParsed(skills.Count > 0, equipment.Count > 0, passives.Count > 0, notes != "", false, dedupGoals.Count, "Decoded XML build export")
            };
            return true;
        }
        catch (XmlException)
        {
            error = "Build export XML was malformed or unsafe.";
            return false;
        }
    }

    static BuildImportResult ParsePlainSnippet(string text)
    {
        var lines = text.Replace("\r", "").Split('\n');
        string guideUrl = "";
        var urlMatch = UrlRegex.Match(text);
        if (urlMatch.Success)
        {
            var candidate = urlMatch.Value.TrimEnd('.', ',', ';', ')', ']');
            if (Uri.TryCreate(candidate, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
                guideUrl = uri.ToString();
        }

        var skills = new List<string>();
        var equipment = new List<string>();
        var passives = new List<string>();
        var goals = new List<string>();
        var loose = new List<string>();
        var suggested = new List<string>();
        bool sawAnySection = false;
        var current = SectionKind.None;

        for (int i = 0; i < lines.Length; i++)
        {
            var rawLine = lines[i];
            var line = rawLine.Trim();
            if (line == "") continue;

            // Detect PoE 2 copied item blocks ("Item Class: ..." or "Rarity: ...")
            if (IsItemBlockStart(lines, i))
            {
                var blockLines = new List<string>();
                bool sawSeparator = false;
                while (i < lines.Length)
                {
                    var cur = lines[i].Trim();
                    if (cur == "" && sawSeparator) break;
                    if (blockLines.Count > 0 && IsNewItemBlockBoundary(lines, i, blockLines[^1].Trim()))
                    {
                        i--;
                        break;
                    }
                    if (cur != "" && blockLines.Count > 2 && DetectSectionHeading(cur, out _) != SectionKind.None && !cur.StartsWith("Item Level:", StringComparison.OrdinalIgnoreCase))
                    {
                        i--;
                        break;
                    }
                    if (cur == "--------") sawSeparator = true;
                    blockLines.Add(lines[i]);
                    i++;
                }
                var summary = SummarizeItemBlock(string.Join("\n", blockLines));
                if (summary != "") equipment.Add(summary);
                continue;
            }

            var heading = DetectSectionHeading(line, out var inlineBody);
            if (heading != SectionKind.None)
            {
                sawAnySection = true;
                current = heading;
                if (inlineBody != "")
                    AppendSectionLine(current, inlineBody, skills, equipment, passives, goals, suggested, ref guideUrl);
                continue;
            }

            if (line == "--------" || line.All(c => c is '-' or '=' or '_')) continue;

            if (current != SectionKind.None)
            {
                AppendSectionLine(current, line, skills, equipment, passives, goals, suggested, ref guideUrl);
            }
            else
            {
                if (Regex.IsMatch(line, @"^(?:[-*]\s*)?\[[ xX]\]\s+"))
                {
                    var clean = BulletPrefix.Replace(line, "").Trim();
                    if (clean != "") suggested.Add(clean);
                }
                if (guideUrl != "" && line == guideUrl) continue;
                loose.Add(line);
            }
        }

        if (!sawAnySection && loose.Count > 0 && goals.Count == 0)
            goals.AddRange(loose);
        else if (sawAnySection && loose.Count > 0 && goals.Count == 0)
            goals.AddRange(loose.Where(l => !UrlRegex.IsMatch(l)));

        var dedupGoals = DeduplicateStrings(suggested);
        var skillsText = JoinUniqueLines(skills, 1500);
        var equipText = JoinUniqueLines(equipment, 1500);
        var passivesText = JoinUniqueLines(passives, 1500);
        var goalsText = JoinUniqueLines(goals, 4000);

        return new BuildImportResult
        {
            Skills = skillsText,
            Equipment = equipText,
            Passives = passivesText,
            Goals = goalsText,
            GuideUrl = guideUrl,
            SuggestedGoals = dedupGoals,
            Status = DescribeParsed(skillsText != "", equipText != "", passivesText != "", goalsText != "", guideUrl != "", dedupGoals.Count, "Parsed")
        };
    }

    static void AppendSectionLine(
        SectionKind section,
        string line,
        List<string> skills,
        List<string> equipment,
        List<string> passives,
        List<string> goals,
        List<string> suggested,
        ref string guideUrl)
    {
        switch (section)
        {
            case SectionKind.Skills:
                skills.Add(CleanBulletForText(line));
                break;
            case SectionKind.Equipment:
                equipment.Add(CleanBulletForText(line));
                break;
            case SectionKind.Passives:
                passives.Add(CleanBulletForText(line));
                break;
            case SectionKind.Goals:
                var cleanGoal = BulletPrefix.Replace(line, "").Trim();
                if (cleanGoal != "")
                {
                    goals.Add(cleanGoal);
                    if (BulletPrefix.IsMatch(line) || line.Length <= 140)
                        suggested.Add(cleanGoal);
                }
                break;
            case SectionKind.Guide:
                var m = UrlRegex.Match(line);
                if (m.Success && guideUrl == "")
                {
                    var u = m.Value.TrimEnd('.', ',', ';', ')', ']');
                    if (Uri.TryCreate(u, UriKind.Absolute, out var parsed) && parsed.Scheme == Uri.UriSchemeHttps)
                        guideUrl = parsed.ToString();
                }
                break;
        }
    }

    static string CleanBulletForText(string line) => BulletPrefix.IsMatch(line) ? BulletPrefix.Replace(line, "").Trim() : line;

    static SectionKind DetectSectionHeading(string line, out string inlineBody)
    {
        inlineBody = "";
        var clean = line.Trim();
        clean = Regex.Replace(clean, @"^#{1,6}\s*", "");
        if (clean.StartsWith("**") && clean.EndsWith("**") && clean.Length > 4)
            clean = clean[2..^2].Trim();
        else if (clean.StartsWith('[') && clean.EndsWith(']') && clean.Length > 2 && !clean.StartsWith("[ ]") && !clean.StartsWith("[x]", StringComparison.OrdinalIgnoreCase))
            clean = clean[1..^1].Trim();

        int colon = clean.IndexOf(':');
        string head = clean;
        if (colon > 0 && colon < 40)
        {
            var left = clean[..colon].Trim().TrimEnd('*');
            var right = clean[(colon + 1)..].Trim();
            if (!right.StartsWith("//"))
            {
                head = left;
                inlineBody = right;
            }
        }
        else if (clean.EndsWith(':'))
        {
            head = clean[..^1].Trim();
        }
        else if (line == clean && line.Length > 36)
        {
            return SectionKind.None;
        }

        head = head.Trim().Trim('*').ToLowerInvariant();
        var kind = head switch
        {
            "skills" or "skill" or "gems" or "skill gems" or "active skills" or "skills and supports" or "skills & supports" or "gem setup" or "links" => SectionKind.Skills,
            "equipment" or "gear" or "items" or "uniques" or "equipment and important modifiers" or "gear & items" => SectionKind.Equipment,
            "passives" or "passive tree" or "ascendancy" or "keystones" or "passive tree, keystones and ascendancy" or "tree" or "passives & ascendancy" => SectionKind.Passives,
            "goals" or "notes" or "upgrades" or "upgrade checklist" or "checklist" or "goals and notes" or "build goals" or "overview" => SectionKind.Goals,
            "guide" or "guide url" or "build guide" or "link" or "url" => SectionKind.Guide,
            _ => SectionKind.None
        };
        if (kind == SectionKind.None) inlineBody = "";
        return kind;
    }

    static bool IsNewItemBlockBoundary(string[] lines, int index, string prevLine)
    {
        var cur = lines[index].Trim();
        if (cur.StartsWith("Item Class:", StringComparison.OrdinalIgnoreCase))
            return IsItemBlockStart(lines, index);
        if (cur.StartsWith("Rarity:", StringComparison.OrdinalIgnoreCase) && !prevLine.StartsWith("Item Class:", StringComparison.OrdinalIgnoreCase))
            return IsItemBlockStart(lines, index);
        return false;
    }

    static bool IsItemBlockStart(string[] lines, int index)
    {
        var line = lines[index].Trim();
        if (line.StartsWith("Item Class:", StringComparison.OrdinalIgnoreCase))
            return index + 1 < lines.Length && lines[index + 1].Trim().StartsWith("Rarity:", StringComparison.OrdinalIgnoreCase);
        if (line.StartsWith("Rarity:", StringComparison.OrdinalIgnoreCase))
            return index + 1 < lines.Length && lines[index + 1].Trim() != "";
        return false;
    }

    static string SummarizeItemBlock(string raw)
    {
        var lines = raw.Replace("\r", "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        int rarityIdx = Array.FindIndex(lines, l => l.StartsWith("Rarity:", StringComparison.OrdinalIgnoreCase));
        if (rarityIdx < 0 || rarityIdx + 1 >= lines.Length) return "";
        string title = lines[rarityIdx + 1];
        if (title == "--------") return "";
        string baseType = rarityIdx + 2 < lines.Length && lines[rarityIdx + 2] != "--------" ? lines[rarityIdx + 2] : "";
        return baseType == "" || baseType.Equals(title, StringComparison.OrdinalIgnoreCase) ? title : $"{title} ({baseType})";
    }

    public async Task<BuildImportResult> FetchUrlAsync(string url, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("Enter a valid https:// build guide link first.");

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));
        var token = timeoutCts.Token;

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var currentUri))
            throw new ArgumentException("Enter a valid https:// build guide link first.");

        for (int hop = 0; hop <= MaxRedirects; hop++)
        {
            await ValidateRemoteUriAsync(currentUri, token);

            using var req = new HttpRequestMessage(HttpMethod.Get, currentUri);
            req.Headers.UserAgent.ParseAdd("EmberPoE2/1.0");
            using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token);

            int code = (int)resp.StatusCode;
            if (code is 301 or 302 or 303 or 307 or 308)
            {
                if (hop == MaxRedirects)
                    throw new InvalidOperationException("Too many redirects while fetching the build guide.");
                if (resp.Headers.Location is not Uri loc)
                    throw new InvalidOperationException("Redirect response did not include a destination URL.");
                currentUri = loc.IsAbsoluteUri ? loc : new Uri(currentUri, loc);
                continue;
            }

            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Guide host returned HTTP {code}.");

            if (resp.Content.Headers.ContentLength is long contentLength && contentLength > MaxBytes)
                throw new InvalidOperationException("Page exceeds the 512 KB size limit.");

            using var stream = await resp.Content.ReadAsStreamAsync(token);
            using var ms = new MemoryStream();
            var buf = new byte[8192];
            int total = 0;
            int read;
            while ((read = await stream.ReadAsync(buf, token)) > 0)
            {
                total += read;
                if (total > MaxBytes)
                    throw new InvalidOperationException("Page exceeds the 512 KB size limit.");
                ms.Write(buf, 0, read);
            }

            var encoding = Encoding.UTF8;
            var charset = resp.Content.Headers.ContentType?.CharSet?.Trim('"');
            if (!string.IsNullOrWhiteSpace(charset))
            {
                try { encoding = Encoding.GetEncoding(charset); } catch { encoding = Encoding.UTF8; }
            }

            var body = encoding.GetString(ms.ToArray());
            var mediaType = resp.Content.Headers.ContentType?.MediaType ?? "";
            if (mediaType.Contains("text/plain", StringComparison.OrdinalIgnoreCase) && !body.TrimStart().StartsWith('<'))
            {
                var plain = ParseSnippet(body);
                return plain with
                {
                    GuideUrl = currentUri.ToString(),
                    Status = $"Fetched guide notes from {currentUri.Host}."
                };
            }

            return ParseHtml(body, currentUri);
        }

        throw new InvalidOperationException("Too many redirects while fetching the build guide.");
    }

    static BuildImportResult ParseHtml(string html, Uri finalUri)
    {
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        string Clean(string? s) => string.IsNullOrWhiteSpace(s) ? "" : Regex.Replace(HtmlEntity.DeEntitize(s), @"\s+", " ").Trim();

        var title = Clean(doc.DocumentNode.SelectSingleNode("//title")?.InnerText);
        var ogTitle = Clean(doc.DocumentNode.SelectSingleNode("//meta[@property='og:title']")?.GetAttributeValue("content", ""));
        var metaDesc = Clean(doc.DocumentNode.SelectSingleNode("//meta[@name='description']")?.GetAttributeValue("content", ""));
        var ogDesc = Clean(doc.DocumentNode.SelectSingleNode("//meta[@property='og:description']")?.GetAttributeValue("content", ""));

        var bestTitle = ogTitle != "" ? ogTitle : title;
        var bestDesc = ogDesc != "" ? ogDesc : metaDesc;

        var skills = new List<string>();
        var equipment = new List<string>();
        var passives = new List<string>();
        var goals = new List<string>();
        var suggested = new List<string>();

        var nodes = doc.DocumentNode.SelectNodes("//h1|//h2|//h3|//h4|//p|//li");
        if (nodes != null)
        {
            var activeSection = SectionKind.None;
            foreach (var node in nodes)
            {
                var text = Clean(node.InnerText);
                if (text == "") continue;

                if (node.Name is "h1" or "h2" or "h3" or "h4")
                {
                    var detected = DetectSectionHeading(text, out var inlineBody);
                    if (detected != SectionKind.None)
                    {
                        activeSection = detected;
                        if (inlineBody != "")
                            AddHtmlSectionItem(activeSection, inlineBody, skills, equipment, passives, goals, suggested);
                    }
                    else
                    {
                        activeSection = SectionKind.None;
                    }
                    continue;
                }

                if (activeSection != SectionKind.None)
                    AddHtmlSectionItem(activeSection, text, skills, equipment, passives, goals, suggested);
            }
        }

        if (bestTitle != "" && !goals.Any(g => g.Contains(bestTitle, StringComparison.OrdinalIgnoreCase)))
            goals.Insert(0, bestTitle);
        if (bestDesc != "" && !goals.Any(g => g.Contains(bestDesc, StringComparison.OrdinalIgnoreCase)))
            goals.Insert(bestTitle != "" ? 1 : 0, bestDesc);

        var dedupGoals = DeduplicateStrings(suggested);
        var skillsText = JoinUniqueLines(skills, 1500);
        var equipText = JoinUniqueLines(equipment, 1500);
        var passivesText = JoinUniqueLines(passives, 1500);
        var goalsText = JoinUniqueLines(goals, 4000);

        return new BuildImportResult
        {
            Skills = skillsText,
            Equipment = equipText,
            Passives = passivesText,
            Goals = goalsText,
            GuideUrl = finalUri.ToString(),
            SuggestedGoals = dedupGoals,
            Status = DescribeParsed(skillsText != "", equipText != "", passivesText != "", goalsText != "", true, dedupGoals.Count, $"Fetched {finalUri.Host}")
        };
    }

    static void AddHtmlSectionItem(SectionKind section, string text, List<string> skills, List<string> equipment, List<string> passives, List<string> goals, List<string> suggested)
    {
        switch (section)
        {
            case SectionKind.Skills:
                if (skills.Count < 20) skills.Add(text);
                break;
            case SectionKind.Equipment:
                if (equipment.Count < 20) equipment.Add(text);
                break;
            case SectionKind.Passives:
                if (passives.Count < 20) passives.Add(text);
                break;
            case SectionKind.Goals:
                if (goals.Count < 20) goals.Add(text);
                if (text.Length <= 140) suggested.Add(text);
                break;
        }
    }

    async Task ValidateRemoteUriAsync(Uri uri, CancellationToken ct)
    {
        if (!uri.IsAbsoluteUri || !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Only https:// URLs are allowed.");
        if (!string.IsNullOrEmpty(uri.UserInfo))
            throw new ArgumentException("URLs with user credentials are not allowed.");
        if (!uri.IsDefaultPort)
            throw new ArgumentException("Only standard HTTPS port 443 is allowed.");

        var host = uri.DnsSafeHost.Trim().TrimEnd('.').ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("URL host is missing.");
        if (host == "localhost"
            || host.EndsWith(".localhost")
            || host.EndsWith(".local")
            || host.EndsWith(".internal"))
            throw new ArgumentException("Local or internal hosts are not allowed.");

        if (IPAddress.TryParse(host, out var literalIp))
        {
            if (IsBlockedIp(literalIp))
                throw new ArgumentException("Loopback, private, or link-local IP addresses are not allowed.");
            return;
        }

        if (checkDns)
        {
            IPAddress[] addresses;
            try
            {
                addresses = await Dns.GetHostAddressesAsync(host, ct);
            }
            catch (SocketException ex)
            {
                throw new InvalidOperationException("Could not resolve build guide host.", ex);
            }
            if (addresses.Length == 0)
                throw new InvalidOperationException("Could not resolve build guide host.");
            foreach (var ip in addresses)
            {
                if (IsBlockedIp(ip))
                    throw new ArgumentException("Host resolves to a private, loopback, or link-local address.");
            }
        }
    }

    public static bool IsBlockedIp(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6)
            ip = ip.MapToIPv4();

        if (IPAddress.IsLoopback(ip))
            return true;

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            if (b[0] == 0) return true;                                  // 0.0.0.0/8 unspecified
            if (b[0] == 10) return true;                                 // 10.0.0.0/8 private
            if (b[0] == 127) return true;                                // 127.0.0.0/8 loopback
            if (b[0] == 169 && b[1] == 254) return true;                 // 169.254.0.0/16 link-local
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;    // 172.16.0.0/12 private
            if (b[0] == 192 && b[1] == 168) return true;                 // 192.168.0.0/16 private
            if (b[0] == 100 && (b[1] & 0xC0) == 64) return true;         // 100.64.0.0/10 CGNAT
            if (b[0] >= 224) return true;                                // multicast / reserved
            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.IPv6None))
                return true;
            if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast)
                return true;
            var b = ip.GetAddressBytes();
            if ((b[0] & 0xFE) == 0xFC) return true;                      // fc00::/7 unique local
            return false;
        }

        return true;
    }

    static List<string> DeduplicateStrings(IEnumerable<string> items)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        foreach (var item in items)
        {
            var t = item.Trim();
            if (t != "" && seen.Add(t)) list.Add(t);
        }
        return list;
    }

    static string JoinUniqueLines(IEnumerable<string> lines, int maxLength)
    {
        var list = DeduplicateStrings(lines);
        if (list.Count == 0) return "";
        return TrimTo(string.Join("\n", list), maxLength);
    }

    static string TrimTo(string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength].TrimEnd();

    static string DescribeParsed(bool hasSkills, bool hasEquip, bool hasPassives, bool hasGoals, bool hasUrl, int goalCount, string prefix)
    {
        var parts = new List<string>();
        if (hasSkills) parts.Add("Skills");
        if (hasEquip) parts.Add("Equipment");
        if (hasPassives) parts.Add("Passives");
        if (hasGoals) parts.Add("Goals");
        if (hasUrl) parts.Add("Link");
        if (goalCount > 0) parts.Add($"{goalCount} checklist {(goalCount == 1 ? "goal" : "goals")}");
        return parts.Count == 0 ? $"{prefix}: no recognizable build sections found." : $"{prefix}: {string.Join(", ", parts)}.";
    }
}
