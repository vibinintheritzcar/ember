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
        Closing += (_, e) => { if (!exiting) { e.Cancel = true; PassThrough(false); orb?.Hide(); Hide(); } };
        Closed += (_, _) => { tray.Visible = false; tray.Icon?.Dispose(); tray.Dispose(); menu.Dispose(); };
    }
    void RestoreOverlay()
    {
        orb?.Hide(); PassThrough(false); Show(); WindowState = WindowState.Normal; Activate();
        if (Chat.IsVisible) Input.Focus();
    }

    public record Choice(string id, string name, bool free, bool vision = false, decimal input = 0, decimal output = 0)
    {
        public string Label => System.Text.RegularExpressions.Regex.Replace(name, @"\s*\(free\)\s*$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase) + (vision ? " · Vision" : "") + (free ? " · Free" : " · Paid");
    }
    List<Choice>? catalog;
    static readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(12) };
    void Populate(string selected)
    {
        var options = catalog!.Where(c => VisionOnly.IsChecked != true || c.vision).OrderByDescending(c => c.id == "openrouter/free")
            .ThenByDescending(c => c.free).ThenBy(c => c.name).ToList();
        if (VisionOnly.IsChecked != true && !options.Any(c => c.id == selected))
            options.Insert(0, new Choice(selected, selected + " (saved)", selected.EndsWith(":free") || selected == "openrouter/free"));
        Model.ItemsSource = options;
        Model.SelectedValue = selected;
        if (Model.SelectedIndex < 0) Model.SelectedIndex = 0;
    }
    void FilterVision(object s, RoutedEventArgs e) { if (catalog != null) Populate(Model.SelectedValue as string ?? profile.Model); }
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
        if (catalog != null) { Populate(profile.Model); return; }
        using var data = typeof(MainWindow).Assembly.GetManifestResourceStream("Ember.models.json")!;
        catalog = JsonSerializer.Deserialize<List<Choice>>(data)!;
        Populate(profile.Model);
        if (!RefreshModels) return;
        try
        {
            using var json = JsonDocument.Parse(await client.GetStringAsync("https://openrouter.ai/api/v1/models"));
            var fresh = new List<Choice>();
            foreach (var model in json.RootElement.GetProperty("data").EnumerateArray())
            {
                var arch = model.GetProperty("architecture");
                if (!arch.GetProperty("input_modalities").EnumerateArray().Any(v => v.GetString() == "text") ||
                    !arch.GetProperty("output_modalities").EnumerateArray().Any(v => v.GetString() == "text")) continue;
                var price = model.GetProperty("pricing");
                fresh.Add(new(model.GetProperty("id").GetString()!, model.GetProperty("name").GetString()!,
                    price.GetProperty("prompt").GetString() == "0" && price.GetProperty("completion").GetString() == "0",
                    arch.GetProperty("input_modalities").EnumerateArray().Any(v => v.GetString() == "image"),
                    Rate("prompt"), Rate("completion")));
                decimal Rate(string field) => decimal.TryParse(price.GetProperty(field).GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rate) ? rate : 0;
            }
            if (fresh.Count > 0)
            {
                catalog = fresh;
                if (!Model.IsDropDownOpen) Populate(Model.SelectedValue as string ?? profile.Model);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        { ModelHint.Text = "Using the bundled list. Prices and availability may change."; }
    }
}

