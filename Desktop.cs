using System.Windows.Controls;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using Forms = System.Windows.Forms;

namespace Ember;

public partial class MainWindow
{
    Forms.NotifyIcon? tray;
    bool exiting;
    void InitTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Show Ember", null, (_, _) => RestoreOverlay());
        menu.Items.Add("Settings", null, (_, _) => { RestoreOverlay(); Settings(this, new RoutedEventArgs()); });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit Ember", null, (_, _) => { exiting = true; Close(); });
        tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application,
            Text = "Ember • Path of Exile 2",
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) RestoreOverlay(); };
        Closing += (_, e) => { if (!exiting) { e.Cancel = true; PassThrough(false); orb?.Hide(); Hide(); ShowMiniTimer(); } };
        Closed += (_, _) => { tray.Visible = false; tray.Icon?.Dispose(); tray.Dispose(); menu.Dispose(); };
    }
    internal void RestoreOverlay()
    {
        HideMiniTimer(); orb?.Hide(); PassThrough(false); Show(); WindowState = WindowState.Normal; Activate();
        if (Chat.IsVisible) Input.Focus();
    }

    public record Choice(string id, string name, bool free, bool vision = false, decimal input = 0, decimal output = 0, int rank = 0)
    {
        public string Label => Short + (vision ? " · Vision" : "") + (free ? " · Free" : " · Paid");
        public string Short => System.Text.RegularExpressions.Regex.Replace(name, @"\s*\(free\)\s*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        /// Usage rank, then what it costs: "#3 · Free", "$3/M · Vision".
        public string Meta => string.Join(" · ", new[] { rank > 0 ? "#" + rank : null, vision ? "Vision" : null, free ? "Free" : input > 0 ? "$" + (input * 1_000_000m).ToString(input * 1_000_000m < 10 ? "0.##" : "0", System.Globalization.CultureInfo.InvariantCulture) + "/M" : "Paid" }.Where(x => x != null));
        public bool Favorite { get; init; }
    }
    List<Choice>? catalog;
    readonly HashSet<string> starred = [];
    string chosen = "";
    static readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(12) };
    /// Starred first, then free, then paid; each by OpenRouter usage rank, unranked last (newest first, as OpenRouter lists them).
    public static List<Choice> Order(IEnumerable<Choice> models, ICollection<string> favorites, string search = "", bool visionOnly = false)
    {
        var terms = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return models.Where(c => !visionOnly || c.vision)
            .Where(c => terms.All(t => c.name.Contains(t, StringComparison.OrdinalIgnoreCase) || c.id.Contains(t, StringComparison.OrdinalIgnoreCase)))
            .Select((c, i) => (c: c with { Favorite = favorites.Contains(c.id) }, i))
            .OrderByDescending(x => x.c.Favorite).ThenByDescending(x => x.c.free).ThenByDescending(x => x.c.id == "openrouter/free")
            .ThenBy(x => x.c.rank == 0 ? int.MaxValue : x.c.rank).ThenBy(x => x.i)
            .Select(x => x.c).ToList();
    }
    void Populate(string selected)
    {
        if (selected != "") chosen = selected;
        var options = Order(catalog!, starred, ModelSearch.Text, VisionOnly.IsChecked == true);
        if (VisionOnly.IsChecked != true && ModelSearch.Text.Trim() == "" && !options.Any(c => c.id == chosen))
            options.Insert(0, new Choice(chosen, chosen + " (saved)", chosen.EndsWith(":free") || chosen == "openrouter/free"));
        Model.ItemsSource = options;
        Model.SelectedValue = chosen;
        if (Model.SelectedIndex < 0 && ModelSearch.Text.Trim() == "" && options.Count > 0) Model.SelectedIndex = 0;
        if (Model.SelectedItem != null) Model.ScrollIntoView(Model.SelectedItem);
        ModelSearchHint.Visibility = ModelSearch.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        ModelHint.Text = options.Count == 0 ? "No model matches. Try part of the name, such as “gemini” or “free”." : modelNote;
    }
    string modelNote = "Free first, then paid, each by use on OpenRouter. Starred models stay on top.";
    void ModelPicked(object s, SelectionChangedEventArgs e) { if (Model.SelectedValue is string id) chosen = id; }
    void StarModel(object s, RoutedEventArgs e)
    {
        if (e.OriginalSource is not Button { Tag: string id }) return;
        e.Handled = true;
        if (!starred.Remove(id)) starred.Add(id);
        Populate(chosen);
    }
    void SearchModels(object s, TextChangedEventArgs e) { if (catalog != null) Populate(chosen); }
    void ModelKeys(object s, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Down || Model.Items.Count == 0) return;
        if (Model.SelectedIndex < 0) Model.SelectedIndex = 0;
        Model.UpdateLayout();
        (Model.ItemContainerGenerator.ContainerFromIndex(Model.SelectedIndex) as ListBoxItem)?.Focus();
        e.Handled = true;
    }
    void FilterVision(object s, RoutedEventArgs e) { if (catalog != null) Populate(chosen); }
    Choice? ModelInfo()
    {
        if (catalog == null)
        {
            using var file = typeof(MainWindow).Assembly.GetManifestResourceStream("Ember.models.json")!;
            return JsonSerializer.Deserialize<List<Choice>>(file)!.FirstOrDefault(c => c.id == profile.Model);
        }
        return catalog.FirstOrDefault(c => c.id == profile.Model);
    }
    public bool RefreshModels { get; init; } = true;
    async void LoadModels()
    {
        starred.Clear(); starred.UnionWith(profile.Prefs.Favorites ?? []); ModelSearch.Text = ""; chosen = profile.Model;
        if (catalog != null) { Populate(profile.Model); return; }
        using var data = typeof(MainWindow).Assembly.GetManifestResourceStream("Ember.models.json")!;
        catalog = JsonSerializer.Deserialize<List<Choice>>(data)!;
        Populate(profile.Model);
        if (!RefreshModels) return;
        try
        {
            using var json = JsonDocument.Parse(await client.GetStringAsync("https://openrouter.ai/api/v1/models"));
            // Usage order: OpenRouter publishes no ranking API, so read its public rankings page. On failure, keep the bundled ranks.
            Dictionary<string, int>? ranks = null;
            try { ranks = Ranks(await client.GetStringAsync("https://openrouter.ai/rankings?view=week")); } catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { }
            var bundled = catalog.ToDictionary(c => c.id, c => c.rank);
            int Ranked(string slug, string id) => ranks is { Count: > 0 } ? ranks.GetValueOrDefault(slug + "|" + Variant(id)) : bundled.GetValueOrDefault(id);
            var fresh = new List<Choice>();
            foreach (var model in json.RootElement.GetProperty("data").EnumerateArray())
            {
                var arch = model.GetProperty("architecture");
                if (!arch.GetProperty("input_modalities").EnumerateArray().Any(v => v.GetString() == "text") ||
                    !arch.GetProperty("output_modalities").EnumerateArray().Any(v => v.GetString() == "text")) continue;
                var price = model.GetProperty("pricing");
                var id = model.GetProperty("id").GetString()!;
                var slug = model.TryGetProperty("canonical_slug", out var canon) ? canon.GetString() ?? id : id;
                fresh.Add(new(id, model.GetProperty("name").GetString()!,
                    price.GetProperty("prompt").GetString() == "0" && price.GetProperty("completion").GetString() == "0",
                    arch.GetProperty("input_modalities").EnumerateArray().Any(v => v.GetString() == "image"),
                    Rate("prompt"), Rate("completion"), Ranked(slug, id)));
                decimal Rate(string field) => decimal.TryParse(price.GetProperty(field).GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rate) ? rate : 0;
            }
            if (fresh.Count > 0)
            {
                catalog = fresh;
                Populate(chosen);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        { modelNote = "Using the bundled list. Prices, availability and usage order may be out of date."; Populate(chosen); }
    }
    static string Variant(string id) => id.Contains(':') ? id[(id.IndexOf(':') + 1)..] : "standard";
    /// Rankings page rows (model permaslug, variant, tokens) as "slug|variant" → rank by token use.
    public static Dictionary<string, int> Ranks(string html)
    {
        var rows = System.Text.RegularExpressions.Regex.Matches(html.Replace("\\\"", "\""), "\"model_permaslug\":\"([^\"]+)\",\"variant\":\"([^\"]*)\",\"total_completion_tokens\":(\\d+),\"total_prompt_tokens\":(\\d+)");
        return rows.Select(m => (key: m.Groups[1].Value + "|" + m.Groups[2].Value, tokens: decimal.Parse(m.Groups[3].Value) + decimal.Parse(m.Groups[4].Value)))
            .GroupBy(r => r.key).Select(g => (g.Key, tokens: g.Sum(r => r.tokens))).OrderByDescending(r => r.tokens)
            .Select((r, i) => (r.Key, rank: i + 1)).ToDictionary(r => r.Key, r => r.rank);
    }

    void EnsureVault()
    {
        if (stashReady) return;
        var league = currentLeague != "" ? currentLeague : (profile.Prefs.League != "" ? profile.Prefs.League : "Standard");
        vaultPath = Inventory.Location("@stash", league);
        try { vault = Inventory.Read(vaultPath); stashReady = true; }
        catch { vault = new(); stashReady = false; }
    }
    public record ProfileBundle(int Version, Dictionary<string, BuildData>? Builds, List<SavedSearch>? Searches, HashSet<string>? MutedHazards, HashSet<string>? CampaignDone, List<RegexPreset>? RegexPresets = null, HashSet<string>? AtlasDone = null);
    public string ExportBundleJson()
    {
        EnsureGear();
        EnsureVault();
        var bundle = new ProfileBundle(1, profile.Builds, vault.Searches, gearStore.MutedHazards, gearStore.CampaignDone, profile.RegexPresets, gearStore.AtlasDone);
        return JsonSerializer.Serialize(bundle, new JsonSerializerOptions { WriteIndented = true });
    }
    public int ImportBundleJson(string json)
    {
        var bundle = JsonSerializer.Deserialize<ProfileBundle>(json) ?? throw new ArgumentException("Invalid bundle file.");
        EnsureVault();
        int count = 0;
        if (bundle.Builds != null)
        {
            var merged = profile.Builds == null ? new Dictionary<string, BuildData>() : new Dictionary<string, BuildData>(profile.Builds);
            foreach (var (k, v) in bundle.Builds) { merged[k] = v; count++; }
            profile = profile with { Builds = merged }; profile.Save();
        }
        if (bundle.RegexPresets != null)
        {
            var merged = profile.RegexPresets == null ? new List<RegexPreset>() : new List<RegexPreset>(profile.RegexPresets);
            foreach (var preset in bundle.RegexPresets)
            {
                int i = merged.FindIndex(p => p.Name.Equals(preset.Name, StringComparison.OrdinalIgnoreCase));
                if (i >= 0) merged[i] = preset;
                else merged.Add(preset);
                count++;
            }
            profile = profile with { RegexPresets = merged };
            profile.Save();
            DrawRegexPresets();
        }
        EnsureGear();
        if (bundle.MutedHazards != null) { foreach (var h in bundle.MutedHazards) { gearStore.MutedHazards.Add(h); count++; } Commit(gearStore, gearPath); }
        if (bundle.CampaignDone != null) { foreach (var c in bundle.CampaignDone) { gearStore.CampaignDone.Add(c); count++; } Commit(gearStore, gearPath); }
        if (bundle.AtlasDone != null) { foreach (var a in bundle.AtlasDone) { gearStore.AtlasDone.Add(a); count++; } Commit(gearStore, gearPath); }
        if (bundle.Searches != null && stashReady) { foreach (var s in bundle.Searches) { vault.SaveSearch(s); count++; } Commit(vault, vaultPath); DrawSavedSearches(); }
        return count;
    }
    void ExportBundle(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Ember profile (*.json)|*.json", FileName = "ember-profile.json" };
        if (dialog.ShowDialog(this) != true) return;
        try { System.IO.File.WriteAllText(dialog.FileName, ExportBundleJson()); Warn("Profile exported (API key excluded)."); }
        catch { Warn("Could not export profile."); }
    }
    void ImportBundle(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Ember profile (*.json)|*.json" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            int items = ImportBundleJson(System.IO.File.ReadAllText(dialog.FileName));
            Warn($"Imported {items} profile {(items == 1 ? "entry" : "entries")}.");
        }
        catch { Warn("Could not import that file. Choose a valid Ember profile JSON."); }
    }

    public static (bool hasUpdate, string message, string? url) ParseReleaseCheck(string json, Version current)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var tag = root.TryGetProperty("tag_name", out var t) ? (t.GetString() ?? "").Trim() : "";
        var url = root.TryGetProperty("html_url", out var u) ? u.GetString() : null;
        var clean = tag.TrimStart('v', 'V');
        if (!Version.TryParse(clean, out var latest))
            return (false, $"Current version v{current.ToString(3)} (latest tag unreadable).", url);
        var cur3 = new Version(current.Major, Math.Max(0, current.Minor), Math.Max(0, current.Build));
        var lat3 = new Version(latest.Major, Math.Max(0, latest.Minor), Math.Max(0, latest.Build));
        if (lat3 > cur3)
            return (true, $"Update available: v{lat3.ToString(3)} (you have v{cur3.ToString(3)}).", url);
        return (false, $"You're up to date (v{cur3.ToString(3)}).", url);
    }

    /// Release manifests, in order. The site copy works for friends without access to the private GitHub repository.
    public static readonly string[] ReleaseSources =
    [
        "https://ember.ritzcar.dev/version.json",
        "https://api.github.com/repos/vibinintheritzcar/ember/releases/latest"
    ];

    async Task<(bool hasUpdate, string message, string? url)> CheckForUpdateAsync()
    {
        var current = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
        foreach (var source in ReleaseSources)
        {
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, source);
                req.Headers.UserAgent.ParseAdd("EmberPoE2/1.0");
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                using var res = await client.SendAsync(req, cts.Token);
                if (!res.IsSuccessStatusCode) continue;
                var body = await res.Content.ReadAsStringAsync(cts.Token);
                var (hasUpdate, message, url) = ParseReleaseCheck(body, current);
                if (message.Contains("unreadable")) continue;
                return (hasUpdate, message, url);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { }
        }
        return (false, $"v{current.ToString(3)} installed · could not reach the update server right now.", null);
    }

    async void CheckForUpdates(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        UpdateStatus.Text = "Checking for updates…";
        try
        {
            var (hasUpdate, message, url) = await CheckForUpdateAsync();
            UpdateStatus.Text = message;
            if (hasUpdate && !string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https")
                Warn($"Ember update ready: {message} Download it from ember.ritzcar.dev.");
        }
        finally { CheckUpdatesButton.IsEnabled = true; }
    }

    /// Opt-in only (off by default): one manifest request at launch, shown as a notice when a newer version exists.
    async Task CheckForUpdatesAtStartup()
    {
        var (hasUpdate, message, _) = await CheckForUpdateAsync();
        if (!hasUpdate) return;
        UpdateStatus.Text = message;
        Warn($"Ember update ready: {message} Download it from ember.ritzcar.dev.");
    }

    void Settings(object s, RoutedEventArgs e)
    {
        // The tray calls this directly, bypassing rail navigation: never hide My build with unsaved drafts.
        if (Options.IsVisible || Editor.IsVisible) return;
        if (pending != null) { Warn("Stop the current request before editing settings."); return; }
        reading?.Cancel(); Library.Visibility = Toolkit.Visibility = Inspector.Visibility = Editor.Visibility = Visibility.Collapsed;
        Warn();
        try { ApiKey.Password = profile.Key(); } catch { ApiKey.Clear(); Warn("Could not decrypt key. Enter a new one."); }
        VisionOnly.IsChecked = shot != null; LoadModels(); LoadPreferences(); ShareCharacter.IsChecked = profile.IncludeCharacter; Log.Text = profile.Log; Include.IsChecked = profile.IncludeArea;
        Chat.Visibility = Visibility.Collapsed; Options.Visibility = Visibility.Visible;
        ApiKey.Focus();
    }

    void Save(object s, RoutedEventArgs e)
    {
        var modelId = chosen;
        if (modelId == "") { Warn("Choose a model from the list."); return; }
        var prefs = ReadPreferences(); if (prefs == null) return;
        bool compactToggled = prefs.Compact != profile.Prefs.Compact;
        if (compactToggled)
            prefs = prefs with { WindowWidth = null, WindowHeight = null, WindowCompact = prefs.Compact };
        string startupWarning = "";
        string ledgerNotice = "";
        try { Startup.SetEnabled(StartWithWindows.IsChecked == true); }
        catch { startupWarning = "Settings saved, but Windows startup could not be updated."; }
        try { ledger.Configure(prefs.SaveSessionHistory, LedgerPolicy.From(prefs)); ledgerNotice = ledger.LastNotice; }
        catch { ledgerNotice = "Session history could not be opened. It stays off until you try again."; }
        try
        {
            var next = profile with { Options = prefs, Model = modelId, Secret = Profile.Protect(ApiKey.Password.Trim()), Log = Log.Text.Trim(), IncludeArea = Include.IsChecked == true, IncludeCharacter = ShareCharacter.IsChecked == true };
            next.Save(); profile = next; Refresh(); Cancel(s, e); ApplyDisplay();
            if (compactToggled && ShouldPersistBounds()) PersistWindowBounds();
            if (startupWarning != "") Warn(startupWarning);
            else if (ledgerNotice != "") Warn(ledgerNotice);
        }
        catch { Warn("Could not save the profile in Local AppData."); }
    }
}
