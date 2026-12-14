using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
namespace Ember;

public partial class MainWindow
{
    public BuildImporter GuideImporter { get; init; } = new(new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10) });
    GameLog game = new();
    readonly SessionLedger ledger = new();
    bool ledgerPolicySynced;
    string active = "", draftKey = "", autoKey = "";
    /// The ledger follows the character the log actually shows; the pinned build only drives the UI.
    string LedgerOwner() => string.IsNullOrWhiteSpace(game.Latest) ? active : game.Latest;
    /// Progression snapshots come from the pinned build's gear store, so they may only be written when the
    /// logged character is the active build (pinned or auto-detected); otherwise two characters would mix.
    bool LedgerOwnerIsActive() => string.Equals(LedgerOwner(), active, StringComparison.OrdinalIgnoreCase);
    string inspectorSignature = "";
    bool syncingBuild;
    Dictionary<string, BuildData> drafts = [];
    record Option(string id, string Label);
    BuildData Current => profile.Builds?.GetValueOrDefault(active) ?? new BuildData(Goals: profile.Build);
    List<Message> Preview(string q) => Router.Messages(profile, area, comparison == "" ? item : item + "\nComparison item:\n" + comparison, history, q, character, Current, game, ToolContext());

    /// A ledger write must never take down the live overlay; the next tick retries.
    bool RecordLedger(Func<bool> write)
    {
        if (!ledger.Enabled) return false;
        try { return write(); }
        catch (Exception ex) { Diagnostics.Write("Session ledger", ex); return false; }
    }
    LedgerSession? OpenLedgerSession()
    {
        if (!ledger.Enabled) return null;
        try { return ledger.OpenSessionFor(active); }
        catch (Exception ex) { Diagnostics.Write("Session ledger", ex); return null; }
    }
    /// Settings own the category toggles and retention. Apply them once the profile is loaded, before the
    /// first log tick can write anything, so a saved policy is never replaced by the defaults.
    void ApplyLedgerPolicyOnce()
    {
        if (ledgerPolicySynced) return;
        var prefs = profile.Prefs;
        var policy = LedgerPolicy.From(prefs with { HistoryRetentionSessions = ClampRetention(prefs.HistoryRetentionSessions) });
        try { ledger.Configure(prefs.SaveSessionHistory, policy); ledgerPolicySynced = true; }
        catch (Exception ex) { Diagnostics.Write("Session ledger", ex); }
    }

    void UpdateGame()
    {
        ApplyLedgerPolicyOnce();
        if (pending != null) return;
        var key = profile.Pinned != "" ? profile.Pinned : game.Latest;
        if (profile.Build != "" && profile.Builds == null)
            profile = profile with { Builds = new() { { key, new BuildData(Goals: profile.Build) } }, Build = "" };
        if (key != active)
        {
            if (history.Count > 0 || item != "" || shot != null)
            {
                ResetChat();
                Warn("Profile changed. Started a fresh chat and detached the previous item.");
            }
            active = key;
            chosenAct = null;
            conversation = null;
            if (Library.IsVisible) { Library.Visibility = Visibility.Collapsed; Chat.Visibility = Visibility.Visible; }
            if (Toolkit.IsVisible) DrawItems();
        }
        character = game.Characters.GetValueOrDefault(active)?.ToString() ?? "";
        area = game.Area;
        Player.Text = !profile.IncludeCharacter ? "Character hidden" : character == "" ? (active == "" ? "No Character Found" : active) : character;
        LeagueLine.Text = currentLeague;
        Player.ToolTip = active == "" ? "Link a character in My build (Ctrl+6) or level up in PoE 2" : active + " · Active character";
        Zone.Text = !profile.IncludeArea ? "Area hidden" : area == "" ? "Waiting for game" : area;
        Zone.ToolTip = game.Act + "  " + Zone.Text;
        if (logError)
        {
            StatusOrb.Fill = Palette.Warn;
            StatusOrb.ToolTip = "Error reading Client.txt — check Settings";
        }
        else if (Game.GameWindow() != 0 || Game.RunningGame() != 0)
        {
            StatusOrb.Fill = Palette.Gain;
            StatusOrb.ToolTip = "Connected to Path of Exile 2";
        }
        else
        {
            StatusOrb.Fill = Palette.Amber;
            StatusOrb.ToolTip = "Path of Exile 2 is not running";
        }
        BuildBadge.ToolTip = active == "" ? "Character profiles" : active;
        if (Inspector.IsVisible)
        {
            RenderInspector();
            // The recap duration moves even when the log is idle; update its text without rebuilding the checklist.
            RenderSessionCard(GameLog.SummarizeSession(game, soldWhispers, whisperCurrencyRates, since: sessionResetAt));
        }
        if (miniTimer?.IsVisible == true) UpdateMiniTimer();
    }
    void InspectContext(object s, RoutedEventArgs e)
    {
        if (pending != null) { Warn("Wait for the answer or stop it to inspect the next request."); return; }
        Warn(); ReadArea(); inspectorSignature = ""; Chat.Visibility = Visibility.Collapsed; Inspector.Visibility = Visibility.Visible;
        Payload.Visibility = Visibility.Collapsed; RenderInspector();
    }
    /// The game log ticks every four seconds. Rebuilding the campaign checklist, atlas and whisper rows on
    /// every tick stole focus and scroll position while the player was reading them.
    string InspectorSignature()
    {
        var lastWhisper = game.Whispers.Count == 0 ? "" : game.Whispers[^1].Id;
        var lastArea = game.Trail.Count == 0 ? "" : game.Trail[^1];
        return string.Join("|", new object?[]
        {
            active, game.LastEvent, game.Area, game.Act, game.Visits, game.Levels, game.MapsRun,
            game.SessionStart.Ticks, game.SessionEnd.Ticks, game.Trail.Count, lastArea,
            game.Whispers.Count, lastWhisper, sessionResetAt?.Ticks ?? 0,
            profile.IncludeArea, profile.IncludeCharacter, profile.ShareBuild,
            item.Length, comparison.Length, shot != null,
            Payload.Visibility,
            Payload.Visibility == Visibility.Visible ? Input.Text : ""
        });
    }
    void RenderInspector()
    {
        var signature = InspectorSignature();
        if (signature == inspectorSignature) return;
        var known = game.Characters.GetValueOrDefault(active);
        Identity.Text = (active == "" ? "No Character Found" : active) + (known == null ? "" : " · " + known.Class);
        LevelBlock.Visibility = Shown(known != null);
        LevelFigure.Text = known?.Level.ToString() ?? ""; LevelUnit.Text = "LVL";
        LocationLine.Text = (game.Act == "" ? "" : game.Act + " · ") + (area == "" ? "Not in game yet" : area.Replace("Area level ", "Area\u00A0level\u00A0"));
        var zoneTip = Atlas.MatchArea(area);
        ZoneTipCard.Visibility = Shown(zoneTip != null);
        if (zoneTip != null) { ZoneTipTitle.Text = zoneTip.Value.Title; ZoneTipBody.Text = zoneTip.Value.Tip; }
        EventTime.Text = (active == "" ? "Link a character in My build (Ctrl+6) or level up in PoE 2" : profile.Pinned == "" ? "Auto-detected from game" : "Selected character") + (game.LastEvent == "" ? "" : " · " + (DateTime.TryParse(game.LastEvent, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var when) ? Theme.Ago(when) : game.LastEvent));
        var sessionPace = GameLog.SummarizeSession(game, soldWhispers, whisperCurrencyRates, since: sessionResetAt);
        RenderSessionCard(sessionPace);
        var pace = sessionPace.MapsRun > 0 ? $"{sessionPace.MapsRun} {(sessionPace.MapsRun == 1 ? "map" : "maps")} · avg {FormatPace(sessionPace.AvgMapTime)} · {sessionPace.MapsPerHour:0.0} maps/hr · " : "";
        Stats.Text = $"{pace}{game.Visits} area {(game.Visits == 1 ? "load" : "loads")} · {game.Levels} {(game.Levels == 1 ? "level-up" : "level-ups")}";
        UpdateSessionRatesText(sessionPace);
        MapRunRows.Children.Clear();
        var runs = (sessionResetAt is DateTime runCutoff ? game.MapRuns.Where(r => r.FinishedAt >= runCutoff) : game.MapRuns)
            .AsEnumerable().Reverse().Take(6).ToList();
        MapRunRows.Visibility = Shown(runs.Count > 0);
        foreach (var run in runs)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var dur = Theme.Sized(new TextBlock
            {
                Text = FormatPace(run.Duration),
                Foreground = Palette.Text,
                FontWeight = FontWeights.Medium,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            }, "SmallSize");
            System.Windows.Documents.Typography.SetNumeralAlignment(dur, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(dur, Dock.Right);
            row.Children.Add(dur);
            var label = Theme.Sized(new TextBlock
            {
                Text = run.AreaLevel > 0 ? $"{run.Zone} · Lv {run.AreaLevel}" : run.Zone,
                Foreground = Palette.Muted,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            }, "SmallSize");
            System.Windows.Documents.Typography.SetNumeralAlignment(label, FontNumeralAlignment.Tabular);
            row.Children.Add(label);
            MapRunRows.Children.Add(row);
        }
        if (soldWhispers.Count > 0 && game.Whispers.Any(w => w.Incoming && soldWhispers.Contains(w.Id) && (sessionResetAt == null || w.At >= sessionResetAt.Value) && !IsExaltedCurrency(w.Currency)))
            MaybeEnsureWhisperRates();
        Route.Text = game.Trail.Count == 0 ? "No visits recorded" : string.Join("\n", game.Trail.TakeLast(6).Reverse());
        DrawCampaign();
        if (LedgerOwnerIsActive())
        {
            ledger.SetAtlas(LedgerOwner(), gearStore.AtlasDone, DateTime.Now);
            var checklist = Current.Checklist;
            if (active != "" && checklist is { Count: > 0 })
                RecordLedger(() => ledger.SetBuildGoals(LedgerOwner(), checklist.Count(g => g.Done), checklist.Count, DateTime.Now));
        }
        if (WhispersExpander.IsExpanded) DrawWhispers();
        if (SessionHistoryExpander.IsExpanded) DrawSessionHistory();
        var fields = new List<string>();
        if (profile.IncludeCharacter && character != "") fields.Add("Class and level");
        if (profile.IncludeArea && (area != "" || game.Visits > 0)) fields.Add("Area and campaign context");
        if (profile.ShareBuild && !Current.IsEmpty) fields.Add("Build details");
        if (item != "") fields.Add(Context.ItemTitle(item));
        if (comparison != "") fields.Add("Comparison: " + Context.ItemTitle(comparison));
        if (shot != null) fields.Add("Screenshot (one message)");
        if (profile.Prefs.Research) fields.Add("Live references added on send");
        fields.Add($"{Math.Min(12, history.Count)} prior messages");
        Shared.Text = string.Join(" · ", fields);
        TogglePayload.Content = Payload.Visibility == Visibility.Visible ? "Hide message preview" : "Preview base messages";
        if (Payload.Visibility == Visibility.Visible) Payload.Text = string.Join("\n\n", Preview(Input.Text.Trim()).Select(m => m.role.ToUpperInvariant() + "\n" + m.content));
        inspectorSignature = signature;
    }
    int? chosenAct;
    bool syncingAct;
    void CampaignActChanged(object sender, SelectionChangedEventArgs e)
    {
        if (syncingAct || CampaignActBox.SelectedValue is not string val || !int.TryParse(val, out int act)) return;
        chosenAct = act;
        DrawCampaign();
        if (WhispersExpander.IsExpanded) DrawWhispers();
    }
    void DrawCampaign()
    {
        EnsureGear();
        if (LedgerOwnerIsActive()) ledger.SetCampaign(LedgerOwner(), gearStore.CampaignDone, DateTime.Now);
        if (CampaignActBox.Items.Count == 0)
        {
            syncingAct = true;
            CampaignActBox.ItemsSource = Campaign.Acts.Select(a => new Option(a.act.ToString(), $"Act {a.act} · {a.town}")).ToList();
            syncingAct = false;
        }
        int actNum = chosenAct ?? Campaign.MatchAct(game);
        syncingAct = true;
        CampaignActBox.SelectedValue = actNum.ToString();
        syncingAct = false;
        var act = Campaign.Acts.FirstOrDefault(a => a.act == actNum) ?? Campaign.Acts[0];
        bool onlyPerm = PermanentOnly.IsChecked == true;
        var (done, total) = Campaign.Progress(act.act, gearStore.CampaignDone, onlyPerm);
        var (pDone, pTotal) = Campaign.Progress(act.act, gearStore.CampaignDone, true);
        CampaignSummary.Text = onlyPerm
            ? $"{pDone} of {pTotal} permanent rewards checked · Act {act.act}"
            : $"{done} of {total} steps checked · {pDone} of {pTotal} permanent rewards · Act {act.act}";
        var remaining = act.steps.Where(s => !gearStore.CampaignDone.Contains(s.id) && (!onlyPerm || s.permanent)).ToList();
        var zoneNow = game.Area.Split('·')[0].Trim();
        var here = remaining.FirstOrDefault(s => zoneNow.Contains(s.zone, StringComparison.OrdinalIgnoreCase));
        var nextStep = here ?? remaining.FirstOrDefault();
        CampaignNext.Text = nextStep == null
            ? "All steps in this act are checked."
            : $"Next: {nextStep.title} · {nextStep.zone} · {nextStep.reward}" + (here != null ? " · you are here" : "");
        CampaignSteps.Children.Clear();
        foreach (var step in act.steps.Where(s => !onlyPerm || s.permanent))
        {
            bool isDone = gearStore.CampaignDone.Contains(step.id);
            bool visited = Campaign.ZoneVisited(step, game);
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var reward = Theme.Sized(new TextBlock
            {
                Text = step.reward,
                Foreground = isDone ? Palette.Faint : step.permanent ? Palette.Text : Palette.Muted,
                FontWeight = step.permanent && !isDone ? FontWeights.SemiBold : FontWeights.Normal,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(10, 2, 0, 0)
            }, "SmallSize");
            System.Windows.Documents.Typography.SetNumeralAlignment(reward, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(reward, Dock.Right); row.Children.Add(reward);

            var body = new StackPanel();
            var title = Theme.Sized(new TextBlock
            {
                Text = step.title,
                Foreground = isDone ? Palette.Faint : Palette.Text,
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap
            }, "BodySize");
            if (isDone) title.TextDecorations = TextDecorations.Strikethrough;
            body.Children.Add(title);
            var meta = step.zone + (visited ? " · Visited" : "");
            body.Children.Add(Theme.Sized(new TextBlock { Text = meta, Foreground = visited && !isDone ? Palette.Text : Palette.Muted, TextWrapping = TextWrapping.Wrap }, "SmallSize"));
            var note = new TextBlock { Text = step.note, Style = (Style)FindResource("Roomy"), Margin = new Thickness(0, 1, 0, 0) };
            body.Children.Add(note);

            var check = new CheckBox { IsChecked = isDone, Content = body, Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Top };
            check.Checked += (_, _) => { gearStore.CampaignDone.Add(step.id); Commit(gearStore, gearPath); if (LedgerOwnerIsActive()) ledger.SetCampaign(LedgerOwner(), gearStore.CampaignDone, DateTime.Now); DrawCampaign(); };
            check.Unchecked += (_, _) => { gearStore.CampaignDone.Remove(step.id); Commit(gearStore, gearPath); if (LedgerOwnerIsActive()) ledger.SetCampaign(LedgerOwner(), gearStore.CampaignDone, DateTime.Now); DrawCampaign(); };
            row.Children.Add(check);
            CampaignSteps.Children.Add(row);
        }
    }
    void DrawAtlas()
    {
        if (AtlasGroupBox.Items.Count == 0)
        {
            AtlasGroupBox.ItemsSource = Atlas.Groups.Select(g => new Option(g.group, g.group)).ToList();
            AtlasGroupBox.SelectedIndex = 0;
        }
        var selected = AtlasGroupBox.SelectedValue as string ?? Atlas.Groups.FirstOrDefault()?.group ?? "";
        var group = Atlas.Groups.FirstOrDefault(g => g.group == selected) ?? Atlas.Groups.FirstOrDefault();
        AtlasEntries.Children.Clear();
        if (group == null) return;
        gearStore.AtlasDone ??= [];
        if (LedgerOwnerIsActive()) ledger.SetAtlas(LedgerOwner(), gearStore.AtlasDone, DateTime.Now);
        var groupKeys = group.entries.Select(e => group.group + "|" + e.name).ToList();
        AtlasProgress.Text = $"{groupKeys.Count(k => gearStore.AtlasDone.Contains(k))} of {groupKeys.Count} milestones checked · local";
        foreach (var entry in group.entries)
        {
            var key = group.group + "|" + entry.name;
            var card = new Border
            {
                Background = Palette.Field,
                BorderBrush = Palette.Seam,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 7, 10, 8),
                Margin = new Thickness(0, 3, 0, 3)
            };
            var stack = new StackPanel();
            var title = new TextBlock { Text = entry.name, FontWeight = FontWeights.SemiBold, Foreground = Palette.Text, TextWrapping = TextWrapping.Wrap };
            var check = new CheckBox { Content = title, IsChecked = gearStore.AtlasDone.Contains(key), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Top };
            void UpdateAtlas()
            {
                if (check.IsChecked == true) gearStore.AtlasDone.Add(key); else gearStore.AtlasDone.Remove(key);
                Commit(gearStore, gearPath);
                if (LedgerOwnerIsActive()) ledger.SetAtlas(LedgerOwner(), gearStore.AtlasDone, DateTime.Now);
                AtlasProgress.Text = $"{groupKeys.Count(k => gearStore.AtlasDone.Contains(k))} of {groupKeys.Count} milestones checked · local";
            }
            check.Checked += (_, _) => UpdateAtlas();
            check.Unchecked += (_, _) => UpdateAtlas();
            stack.Children.Add(check);
            stack.Children.Add(Theme.Sized(new TextBlock { Text = entry.access, Foreground = Palette.Muted, FontWeight = FontWeights.Medium, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 3) }, "SmallSize"));
            stack.Children.Add(Theme.Sized(new TextBlock { Text = entry.tip, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, LineHeight = 18 }, "SmallSize"));
            card.Child = stack;
            AtlasEntries.Children.Add(card);
        }
    }
    static string FormatPace(TimeSpan span) => span.TotalMinutes >= 1 ? $"{(int)span.TotalMinutes}m {span.Seconds:00}s" : $"{(int)span.TotalSeconds}s";
    DateTime? sessionResetAt;
    readonly HashSet<string> soldWhispers = [];
    Dictionary<string, QuoteValue>? whisperCurrencyRates;
    string whisperRatesLeague = "";
    DateTime whisperRatesAt, whisperRatesRetryAfter;
    bool loadingWhisperRates;
    static bool IsExaltedCurrency(string? cur) => cur != null && cur.Trim().ToLowerInvariant() is "exalted" or "exalted orb" or "ex";
    void UpdateSessionRatesText(SessionPace pace)
    {
        if (pace.SoldCount == 0)
        {
            SessionRates.Text = "";
            SessionRates.Visibility = Visibility.Collapsed;
            return;
        }
        string line = $"{pace.SoldCount} sold · {pace.SoldExalted:0.#} ex ({pace.ExaltedPerHour:0.#} ex/hr) · {pace.MapsPerHour:0.0} maps/hr";
        if (pace.UnconvertedSummary != "") line += $" + {pace.UnconvertedSummary}";
        SessionRates.Text = line;
        SessionRates.Visibility = Visibility.Visible;
    }
    void RenderSessionCard(SessionPace pace)
    {
        SessionHeadline.Text = SessionRecap.Headline(pace, game.Visits);
        SessionDetail.Text = SessionRecap.Detail(game, pace, DateTime.Now, sessionResetAt);
        CopyRecap.IsEnabled = game.Visits > 0 || game.Levels > 0 || pace.MapsRun > 0 || pace.SoldCount > 0;
    }
    void CopySessionRecap(object s, RoutedEventArgs e)
    {
        var pace = GameLog.SummarizeSession(game, soldWhispers, whisperCurrencyRates, since: sessionResetAt);
        var league = currentLeague != "" ? currentLeague : profile.Prefs.League;
        var who = active == "" ? character : active + (character == "" ? "" : " · " + character);
        var text = SessionRecap.Text(game, pace, profile.IncludeCharacter ? who : "", league, DateTime.Now, sessionResetAt);
        if (OpenLedgerSession() is { } session)
        {
            var stats = SessionLedger.Stats(session, DateTime.Now);
            var extra = new List<string>();
            if (stats.Evaluations > 0) extra.Add("Evaluations: " + stats.Evaluations);
            if (stats.BuildGoalsTotal > 0) extra.Add($"Build goals: {stats.BuildGoalsDone}/{stats.BuildGoalsTotal}");
            if (extra.Count > 0) text += "\n" + string.Join("\n", extra);
        }
        try
        {
            Clipboard.SetText(text);
            CopyRecap.Content = "Copied";
            Dispatcher.BeginInvoke(async () => { await Task.Delay(1200); CopyRecap.Content = "Copy recap"; });
        }
        catch { Warn("Could not copy the session recap."); }
    }
    async void MaybeEnsureWhisperRates()
    {
        if (loadingWhisperRates || DateTime.UtcNow < whisperRatesRetryAfter) return;
        string targetLeague = currentLeague != "" ? currentLeague : profile.Prefs.League;
        if (whisperCurrencyRates != null && (targetLeague == "" || whisperRatesLeague == targetLeague) && DateTime.UtcNow - whisperRatesAt < TimeSpan.FromMinutes(5))
            return;
        loadingWhisperRates = true;
        try
        {
            var league = await PriceLeague(CancellationToken.None);
            if (league == "") return;
            if (whisperCurrencyRates != null && whisperRatesLeague == league && DateTime.UtcNow - whisperRatesAt < TimeSpan.FromMinutes(5))
                return;
            var table = await knowledge.Table(league, "Currency");
            whisperCurrencyRates = table;
            whisperRatesLeague = league;
            whisperRatesAt = DateTime.UtcNow;
            if (Inspector.IsVisible)
            {
                var pace = GameLog.SummarizeSession(game, soldWhispers, whisperCurrencyRates, since: sessionResetAt);
                UpdateSessionRatesText(pace);
                RenderSessionCard(pace);
                if (WhispersExpander.IsExpanded) DrawWhispers();
            }
            if (miniTimer?.IsVisible == true) UpdateMiniTimer();
        }
        catch
        {
            whisperRatesRetryAfter = DateTime.UtcNow.AddMinutes(2);
        }
        finally
        {
            loadingWhisperRates = false;
        }
    }
    /// Mark sold and Cancel are ledger writes. With history off, the trades category off, or a read-only
    /// file they must stay inert; the reason replaces a state change in the HUD.
    string TradeWriteBlocked()
    {
        if (!ledger.Enabled) return "History is off in Settings, so Mark sold and Cancel are read-only.";
        if (ledger.ReadOnly) return "This Journal was saved by a newer Ember, so Mark sold and Cancel are read-only.";
        if (!ledger.Policy.SaveTrades) return "Trade history is off in Settings, so Mark sold and Cancel are read-only.";
        return "";
    }
    /// One Mark sold / Cancel write. SetTradeState persists, so its result is only half the story: a false
    /// result also means "already in that state". The stored row and LastSaveFailed decide, and a failed
    /// write keeps the HUD row unchanged and says why.
    bool WriteTrade(string tradeKey, TradeState state, string blocked)
    {
        if (blocked != "")
        {
            Warn(blocked);
            DrawWhispers();
            return false;
        }
        DateTime stamp = default;
        try { if (File.Exists(ledger.FilePath)) stamp = File.GetLastWriteTimeUtc(ledger.FilePath); }
        catch (Exception ex) { Diagnostics.Write("Session ledger", ex); }
        bool wrote;
        try { wrote = ledger.SetTradeState(tradeKey, state, DateTime.Now); }
        catch (Exception ex) { Diagnostics.Write("Session ledger", ex); wrote = false; }
        // This worktree's SessionLedger ignores a failed persist and returns true; a call that claims a change
        // must also have rewritten ledger.json. W1's LastSaveFailed/rollback makes this check redundant.
        bool rewritten;
        try { rewritten = File.Exists(ledger.FilePath) && File.GetLastWriteTimeUtc(ledger.FilePath) > stamp; }
        catch (Exception ex) { Diagnostics.Write("Session ledger", ex); rewritten = false; }
        if (ledger.LastSaveFailed || ledger.StateOf(tradeKey) != state || (wrote && !rewritten))
        {
            // Re-read the file so the row shows what is actually stored, never the click that did not land.
            try { ledger.Load(backup: false); }
            catch (Exception ex) { Diagnostics.Write("Session ledger", ex); }
            Warn("Could not save the trade, so the whisper was left unchanged. " + ledger.FilePath);
            DrawWhispers();
            return false;
        }
        Warn();
        return true;
    }
    void DrawWhispers()
    {
        WhisperRows.Children.Clear();
        var list = game.Whispers;
        var blocked = TradeWriteBlocked();
        var sold = list.Where(w => w.Incoming && soldWhispers.Contains(w.Id) && (sessionResetAt == null || w.At >= sessionResetAt.Value)).ToList();
        var sessionPace = GameLog.SummarizeSession(game, soldWhispers, whisperCurrencyRates, since: sessionResetAt);
        UpdateSessionRatesText(sessionPace);
        RenderSessionCard(sessionPace);
        if (list.Count == 0)
        {
            WhisperSummary.Text = "No trade whispers logged in Client.txt yet. Incoming and outgoing trade messages appear here automatically.";
            return;
        }
        if (sold.Any(w => !IsExaltedCurrency(w.Currency)))
            MaybeEnsureWhisperRates();
        if (sold.Count == 0)
        {
            string mapRate = sessionPace.MapsRun > 0 ? $" · {sessionPace.MapsPerHour:0.0} maps/hr" : "";
            WhisperSummary.Text = blocked == ""
                ? $"{list.Count} recent {(list.Count == 1 ? "whisper" : "whispers")}{mapRate} · click Mark sold to track session earnings"
                : $"{list.Count} recent {(list.Count == 1 ? "whisper" : "whispers")}{mapRate} · {blocked}";
        }
        else
        {
            string rateSummary = $"{sold.Count} sold · {sessionPace.SoldExalted:0.#} ex ({sessionPace.ExaltedPerHour:0.#} ex/hr) · {sessionPace.MapsPerHour:0.0} maps/hr";
            if (sessionPace.UnconvertedSummary != "") rateSummary += $" + {sessionPace.UnconvertedSummary}";
            if (blocked != "") rateSummary += " · " + blocked;
            WhisperSummary.Text = $"{list.Count} recent {(list.Count == 1 ? "whisper" : "whispers")} · {rateSummary}";
        }
        foreach (var w in list.AsEnumerable().Reverse().Take(10))
        {
            var tradeKey = SessionLedger.KeyFor(w.Id);
            var state = ledger.StateOf(tradeKey) ?? (soldWhispers.Contains(w.Id) ? TradeState.Completed : TradeState.Pending);
            bool isSold = state == TradeState.Completed;
            bool isCancelled = state == TradeState.Cancelled;
            var row = new StackPanel { Margin = new Thickness(0, 4, 0, 5) };
            var top = new DockPanel();
            var price = Theme.Sized(new TextBlock { Text = $"{w.Amount:0.##} {w.Currency}", FontWeight = FontWeights.SemiBold, Foreground = w.Incoming ? Palette.Gain : Palette.Muted, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) }, "SmallSize");
            System.Windows.Documents.Typography.SetNumeralAlignment(price, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(price, Dock.Right); top.Children.Add(price);
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(Theme.Sized(new TextBlock { Text = w.Item, FontWeight = FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis }, "BodySize"));
            info.Children.Add(Theme.Sized(new TextBlock { Text = $"{(w.Incoming ? "From" : "To")} {w.Player} · {Theme.Ago(w.At)}", Foreground = Palette.Muted, TextTrimming = TextTrimming.CharacterEllipsis }, "SmallSize"));
            if (w.Incoming)
                info.Children.Add(Theme.Sized(new TextBlock
                {
                    Text = state switch { TradeState.Completed => "Completed", TradeState.Cancelled => "Cancelled", _ => "Pending" },
                    Foreground = state == TradeState.Completed ? Palette.Gain : state == TradeState.Cancelled ? Palette.Faint : Palette.Amber
                }, "SmallSize"));
            top.Children.Add(info);
            row.Children.Add(top);
            if (w.Incoming)
            {
                var actions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                Button QuickCopy(string label, string reply, string tip)
                {
                    var b = new Button { Style = (Style)FindResource("Small"), Content = label, Padding = new Thickness(7, 2, 7, 2), Margin = new Thickness(0, 0, 4, 2), ToolTip = tip };
                    b.Click += (_, _) =>
                    {
                        try { Clipboard.SetText(reply); b.Content = "✓"; Dispatcher.BeginInvoke(async () => { await Task.Delay(1000); b.Content = label; }); }
                        catch { Warn("Could not copy reply to clipboard."); }
                    };
                    return b;
                }
                actions.Children.Add(QuickCopy("Invite", $"/invite {w.Player}", $"Copy '/invite {w.Player}' to clipboard"));
                actions.Children.Add(QuickCopy("1m", $"@{w.Player} {BusyReplyText()}", "Copy 'one moment' whisper reply to clipboard"));
                actions.Children.Add(QuickCopy("TY", $"@{w.Player} {ThanksReplyText()}", "Copy 'thanks for the trade' reply to clipboard"));
                var btn = new Button
                {
                    Style = (Style)FindResource("Small"),
                    Content = isSold ? "Sold" : "Mark sold",
                    Foreground = isSold ? Palette.Gain : Palette.Text,
                    Padding = new Thickness(8, 2, 8, 2),
                    Margin = new Thickness(0, 0, 4, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsEnabled = blocked == "",
                    ToolTip = blocked == "" ? "Mark this whisper as sold in the local Journal" : blocked
                };
                ToolTipService.SetShowOnDisabled(btn, true);
                var wid = w.Id;
                btn.Click += (_, _) =>
                {
                    if (!WriteTrade(tradeKey, isSold ? TradeState.Pending : TradeState.Completed, blocked)) return;
                    if (isSold) soldWhispers.Remove(wid); else soldWhispers.Add(wid);
                    DrawWhispers(); DrawSessionHistory();
                };
                actions.Children.Add(btn);
                var cancel = new Button
                {
                    Style = (Style)FindResource("Small"),
                    Content = isCancelled ? "Cancelled" : "Cancel",
                    Foreground = isCancelled ? Palette.Warn : Palette.Muted,
                    Padding = new Thickness(8, 2, 8, 2),
                    Margin = new Thickness(0, 0, 0, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                    IsEnabled = blocked == "",
                    ToolTip = blocked == "" ? "Cancel this whisper in the local Journal" : blocked
                };
                ToolTipService.SetShowOnDisabled(cancel, true);
                cancel.Click += (_, _) =>
                {
                    if (!WriteTrade(tradeKey, isCancelled ? TradeState.Pending : TradeState.Cancelled, blocked)) return;
                    soldWhispers.Remove(wid);
                    DrawWhispers(); DrawSessionHistory();
                };
                actions.Children.Add(cancel);
                row.Children.Add(actions);
            }
            WhisperRows.Children.Add(row);
        }
    }
    void SyncSoldWithLedger()
    {
        if (!ledger.Enabled) return;
        foreach (var whisper in game.Whispers.Where(w => w.Incoming))
        {
            var state = ledger.StateOf(SessionLedger.KeyFor(whisper.Id));
            if (state == TradeState.Completed) soldWhispers.Add(whisper.Id);
            else if (state is TradeState.Pending or TradeState.Cancelled) soldWhispers.Remove(whisper.Id);
        }
    }
    void DrawSessionHistory()
    {
        SessionHistoryRows.Children.Clear();
        SessionHistoryTrades.Children.Clear();
        SessionTradesHeading.Visibility = Visibility.Collapsed;
        if (!ledger.Loaded) ledger.Load(backup: profile.Prefs.SaveSessionHistory);
        bool on = profile.Prefs.SaveSessionHistory;
        ExportSessions.IsEnabled = ClearSessions.IsEnabled = ledger.Store.Sessions.Count > 0;
        if (!on && ledger.Store.Sessions.Count == 0)
        {
            SessionHistoryStatus.Text = "Off. Enable Remember session and trade history in Settings.";
            return;
        }
        var sessions = ledger.ForCharacter(active).Take(6).ToList();
        var updated = ledger.Store.UpdatedAt == default ? "not saved yet" : Theme.Ago(ledger.Store.UpdatedAt);
        // A failed write must not read as an up-to-date Journal.
        SessionHistoryStatus.Text = !on
            ? $"Off · {ledger.Store.Sessions.Count} saved locally · enable in Settings to keep new sessions"
            : ledger.LastSaveFailed
                ? $"Local only · the last Journal write failed · {ledger.Store.Sessions.Count} saved"
                : $"Local only · from Client.txt · updated {updated} · {ledger.Store.Sessions.Count} saved";
        if (sessions.Count == 0)
        {
            SessionHistoryRows.Children.Add(Theme.Sized(new TextBlock { Text = "No saved sessions for this character yet.", Foreground = Palette.Muted }, "SmallSize"));
            return;
        }
        foreach (var session in sessions)
        {
            var stats = SessionLedger.Stats(session, DateTime.Now);
            var isOpen = session.ClosedAt == null && DateTime.Now - session.LastSeenAt < TimeSpan.FromHours(2);
            var card = new Border
            {
                Background = Palette.Field,
                BorderBrush = Palette.Seam,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(9, 6, 9, 7),
                Margin = new Thickness(0, 3, 0, 3)
            };
            var row = new DockPanel();
            var copy = new Button { Style = (Style)FindResource("Small"), Content = "Copy", VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 0, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(copy, "Copy saved session");
            copy.Click += (_, _) =>
            {
                var text = SessionLedgerSummary(session, stats);
                try { Clipboard.SetText(text); copy.Content = "Copied"; Dispatcher.BeginInvoke(async () => { await Task.Delay(1200); copy.Content = "Copy"; }); }
                catch { Warn("Could not copy the session summary."); }
            };
            DockPanel.SetDock(copy, Dock.Right); row.Children.Add(copy);
            var body = new StackPanel();
            body.Children.Add(Theme.Sized(new TextBlock
            {
                Text = session.StartedAt.ToString("MMM d, HH:mm") + (isOpen ? " · open" : " · ended") +
                       (session.League == "" ? "" : " · " + session.League),
                Foreground = Palette.Text,
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap
            }, "SmallSize"));
            string tradeText = $"{stats.Completed} completed";
            if (stats.Completed > 0 && (stats.Whispers > 0 || stats.CompletedManual > 0))
                tradeText = $"{stats.Completed} completed · {stats.CompletedWhisper} whisper · {stats.CompletedManual} manual";
            if (stats.Pending > 0) tradeText += $" · {stats.Pending} pending";
            if (stats.Cancelled > 0) tradeText += $" · {stats.Cancelled} cancelled";
            body.Children.Add(Theme.Sized(new TextBlock
            {
                Text = $"{stats.Maps} maps · avg {FormatPace(stats.AverageMap)} · {stats.MapsPerHour:0.0}/hr · {tradeText}" +
                       (stats.Evaluations > 0 ? $" · {stats.Evaluations} checked" : "") +
                       (stats.BuildGoalsTotal > 0 ? $" · goals {stats.BuildGoalsDone}/{stats.BuildGoalsTotal}" : "") +
                       (stats.CampaignDone > 0 || stats.AtlasDone > 0 ? $" · campaign {stats.CampaignDone} · atlas {stats.AtlasDone}" : "") +
                       $" · {FormatPace(stats.Duration)}",
                Foreground = Palette.Muted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 1, 0, 0)
            }, "SmallSize"));
            row.Children.Add(body);
            card.Child = row;
            SessionHistoryRows.Children.Add(card);
        }
        var trades = sessions.SelectMany(s => s.Trades).Where(t => t.Incoming).OrderByDescending(t => t.At).Take(6).ToList();
        SessionTradesHeading.Visibility = Shown(trades.Count > 0);
        foreach (var trade in trades)
        {
            var tradeRow = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var status = Theme.Sized(new TextBlock
            {
                Text = trade.State switch { TradeState.Completed => "Completed", TradeState.Cancelled => "Cancelled", _ => "Pending" },
                Foreground = trade.State == TradeState.Completed ? Palette.Gain : trade.State == TradeState.Cancelled ? Palette.Faint : Palette.Amber,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            }, "SmallSize");
            DockPanel.SetDock(status, Dock.Right); tradeRow.Children.Add(status);
            tradeRow.Children.Add(Theme.Sized(new TextBlock
            {
                Text = $"{trade.Item} · {trade.Amount:0.##} {trade.Currency} · {trade.At:MMM d, HH:mm}",
                Foreground = Palette.Muted,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            }, "SmallSize"));
            SessionHistoryTrades.Children.Add(tradeRow);
        }
    }
    static string SessionLedgerSummary(LedgerSession session, LedgerStats stats)
    {
        var open = session.ClosedAt == null && DateTime.Now - session.LastSeenAt < TimeSpan.FromHours(2);
        return string.Join("\n", new[]
        {
            "Ember · saved session",
            "When: " + session.StartedAt.ToString("MMM d, HH:mm") + (open ? " (open)" : " → " + SessionLedger.EndOf(session).ToString("HH:mm")),
            session.Character == "" ? null : "Character: " + session.Character,
            session.League == "" ? null : "League: " + session.League,
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Maps: {stats.Maps} · avg {SessionRecap.FormatPace(stats.AverageMap)} · {stats.MapsPerHour:0.0}/hr"),
            $"Trades: {stats.Completed} completed · {stats.Pending} pending · {stats.Cancelled} cancelled",
            stats.Evaluations > 0 ? $"Evaluations: {stats.Evaluations}" : null,
            stats.BuildGoalsTotal > 0 ? $"Build goals: {stats.BuildGoalsDone}/{stats.BuildGoalsTotal}" : null,
            $"Progress: campaign {stats.CampaignDone} · atlas {stats.AtlasDone}",
            "Stored locally by Ember. No seller names are stored."
        }.Where(line => line != null));
    }
    void ExportSessionHistory(object s, RoutedEventArgs e)
    {
        if (!ledger.Loaded) ledger.Load(backup: profile.Prefs.SaveSessionHistory);
        if (ledger.Store.Sessions.Count == 0) { Warn("No saved session history to export."); return; }
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Ember session history (*.json)|*.json", FileName = "ember-session-history.json" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, System.Text.Json.JsonSerializer.Serialize(ledger.Store, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
            Warn("Session history exported locally. It contains no seller names, chat text or API key.");
        }
        catch { Warn("Could not export session history."); }
    }
    void ClearSessionHistory(object s, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Delete all saved session history for every character? This cannot be undone.", "Clear session history", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        ClearSessionHistoryConfirmed();
    }
    /// Clear is storage plus a fresh live baseline. Kept separate from the confirmation so the Journal's
    /// clear path and the desktop checks share one implementation.
    void ClearSessionHistoryConfirmed()
    {
        bool cleared;
        try { cleared = ledger.ClearAll(); }
        catch (Exception ex) { Diagnostics.Write("Session ledger", ex); cleared = false; }
        if (!cleared)
        {
            DrawSessionHistory();
            Warn("Saved session history could not be cleared. The live session pace was kept.");
            return;
        }
        sessionResetAt = DateTime.Now;
        soldWhispers.Clear();
        DrawSessionHistory();
        if (WhispersExpander.IsExpanded) DrawWhispers();
        Warn("Saved session history cleared.");
    }
    void ShowPayload(object s, RoutedEventArgs e)
    {
        Payload.Visibility = Payload.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        RenderInspector(); if (Payload.Visibility == Visibility.Visible) Payload.BringIntoView();
    }
    void EditBuild(object s, RoutedEventArgs e)
    {
        if (Editor.IsVisible) return;
        if (pending != null) { Warn("Stop the request before editing your build."); return; }
        Warn(); ReadArea(); Inspector.Visibility = Chat.Visibility = Visibility.Collapsed; Editor.Visibility = Visibility.Visible;
        drafts = profile.Builds == null ? new() : new(profile.Builds);
        autoKey = game.Latest;
        drafts.TryAdd(active, Current);
        foreach (var name in game.Characters.Keys) drafts.TryAdd(name, new());
        NewName.Clear(); NewGoalInput.Clear(); ImportSnippet.Clear();
        ImportStatus.Text = ""; ImportStatus.Visibility = Visibility.Collapsed;
        SendBuild.IsChecked = profile.ShareBuild;
        Profiles.SelectedIndex = -1; draftKey = active;
        FillProfiles(profile.Pinned);
    }
    void FillProfiles(string selected)
    {
        var choices = new List<Option> { new("", autoKey == "" ? "Auto · No Character Found" : "Auto · " + autoKey) };
        choices.AddRange(drafts.Keys.Where(k => k != "").Order().Select(k => new Option(k, k + (game.Characters.TryGetValue(k, out var c) ? " · " + c : ""))));
        Profiles.ItemsSource = choices; Profiles.SelectedValue = selected;
    }
    static int? ParseOptionalInt(string raw) => int.TryParse(raw.Trim(), out int v) ? v : null;
    BuildStats ReadTrackerInput() => new(
        ParseOptionalInt(FireResInput.Text),
        ParseOptionalInt(ColdResInput.Text),
        ParseOptionalInt(LightResInput.Text),
        ParseOptionalInt(ChaosResInput.Text),
        ParseOptionalInt(SpiritUsedInput.Text),
        ParseOptionalInt(SpiritMaxInput.Text));
    void StoreDraft()
    {
        var existing = drafts.GetValueOrDefault(draftKey) ?? new();
        var tracker = ReadTrackerInput();
        var checklist = existing.Checklist is { Count: > 0 } ? existing.Checklist : null;
        drafts[draftKey] = existing with
        {
            Skills = Skills.Text.Trim(),
            Equipment = Equipment.Text.Trim(),
            Passives = Passives.Text.Trim(),
            Goals = Build.Text.Trim(),
            GuideUrl = GuideUrl.Text.Trim(),
            Checklist = checklist,
            Tracker = tracker.IsEmpty ? null : tracker
        };
    }
    void SwitchDraft(object sender, SelectionChangedEventArgs e)
    {
        if (Profiles.SelectedItem is not Option option) return;
        if (e.RemovedItems.Count > 0) StoreDraft();
        draftKey = option.id == "" ? autoKey : option.id;
        var d = drafts.GetValueOrDefault(draftKey) ?? new();
        syncingBuild = true;
        try
        {
            Skills.Text = d.Skills; Equipment.Text = d.Equipment; Passives.Text = d.Passives; Build.Text = d.Goals; GuideUrl.Text = d.GuideUrl;
            var t = d.Tracker ?? new();
            FireResInput.Text = t.FireRes?.ToString() ?? "";
            ColdResInput.Text = t.ColdRes?.ToString() ?? "";
            LightResInput.Text = t.LightningRes?.ToString() ?? "";
            ChaosResInput.Text = t.ChaosRes?.ToString() ?? "";
            SpiritUsedInput.Text = t.SpiritUsed?.ToString() ?? "";
            SpiritMaxInput.Text = t.SpiritMax?.ToString() ?? "";
        }
        finally { syncingBuild = false; }
        ProfileHint.Text = (option.id == "" ? "Auto follows the last level-up." : "Pinned until you select Auto.");
        RenderTracker(d.Tracker);
        RenderChecklist();
    }
    void TrackerInputChanged()
    {
        if (syncingBuild) return;
        var stats = ReadTrackerInput();
        var existing = drafts.GetValueOrDefault(draftKey) ?? new();
        drafts[draftKey] = existing with { Tracker = stats.IsEmpty ? null : stats };
        RenderTracker(stats);
    }
    void RenderTracker(BuildStats? stats)
    {
        if (stats == null || stats.IsEmpty)
        {
            TrackerAlertBanner.Visibility = Visibility.Collapsed;
            TrackerSummary.Text = "";
            return;
        }
        var issues = new List<string>();
        if (stats.FireRes is int f && f < stats.TargetEleRes) issues.Add($"Fire {f}% (need {stats.TargetEleRes - f}%)");
        if (stats.ColdRes is int c && c < stats.TargetEleRes) issues.Add($"Cold {c}% (need {stats.TargetEleRes - c}%)");
        if (stats.LightningRes is int l && l < stats.TargetEleRes) issues.Add($"Light {l}% (need {stats.TargetEleRes - l}%)");
        if (stats.ChaosRes is int ch && ch < stats.TargetChaosRes) issues.Add($"Chaos {ch}% (need {stats.TargetChaosRes - ch}%)");

        string spiritNote = "";
        if (stats.SpiritMax is int sm && stats.SpiritUsed is int su)
        {
            int free = sm - su;
            if (free < 0) issues.Add($"Spirit over by {-free} ({su}/{sm})");
            else spiritNote = $"{free} Spirit free ({su}/{sm})";
        }
        else if (stats.SpiritMax is int smOnly) spiritNote = $"{smOnly} Spirit max";
        else if (stats.SpiritUsed is int suOnly) spiritNote = $"{suOnly} Spirit used";

        TrackerAlertBanner.Visibility = Visibility.Visible;
        if (issues.Count > 0)
        {
            TrackerAlertBanner.Background = Palette.WarnTint;
            TrackerAlertBanner.BorderBrush = Palette.Warn;
            Editor.TrackerAlertIcon.Visibility = Visibility.Visible;
            TextElement.SetForeground(Editor.TrackerAlertIcon, Palette.Warn);
            TrackerSummary.Foreground = Palette.Warn;
            TrackerSummary.Text = string.Join(" · ", issues) + (spiritNote == "" ? "" : " · " + spiritNote);
        }
        else
        {
            TrackerAlertBanner.Background = Palette.Field;
            TrackerAlertBanner.BorderBrush = Palette.Gain;
            Editor.TrackerAlertIcon.Visibility = Visibility.Collapsed;
            TrackerSummary.Foreground = Palette.Gain;
            var ok = new List<string>();
            if (stats.FireRes != null || stats.ColdRes != null || stats.LightningRes != null || stats.ChaosRes != null)
            {
                bool allFour = stats.FireRes != null && stats.ColdRes != null && stats.LightningRes != null && stats.ChaosRes != null;
                ok.Add(allFour ? "All resistances capped" : "Entered resistances capped");
            }
            if (spiritNote != "") ok.Add(spiritNote);
            TrackerSummary.Text = string.Join(" · ", ok);
        }
    }
    void AddGoal(object s, RoutedEventArgs e)
    {
        var text = NewGoalInput.Text.Trim();
        if (text == "") { Warn("Enter an upgrade goal first."); return; }
        Warn();
        var cur = drafts.GetValueOrDefault(draftKey) ?? new();
        var list = cur.Checklist != null ? new List<BuildGoal>(cur.Checklist) : new List<BuildGoal>();
        list.Add(new BuildGoal(Guid.NewGuid().ToString("N")[..8], text, false));
        drafts[draftKey] = cur with { Checklist = list };
        NewGoalInput.Clear();
        ChecklistExpander.IsExpanded = true;
        RenderChecklist();
    }
    void RenderChecklist()
    {
        ChecklistRows.Children.Clear();
        var list = drafts.GetValueOrDefault(draftKey)?.Checklist;
        if (list == null || list.Count == 0)
        {
            ChecklistRows.Children.Add(new TextBlock { Text = "No upgrade goals yet. Add one above or import from a build guide.", Style = (Style)FindResource("Hint"), Margin = new Thickness(0, 2, 0, 2) });
            return;
        }
        foreach (var goal in list)
        {
            var id = goal.Id;
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var del = DangerButton("Remove upgrade goal", () =>
            {
                var cur = drafts.GetValueOrDefault(draftKey) ?? new();
                var next = cur.Checklist?.Where(g => g.Id != id).ToList();
                drafts[draftKey] = cur with { Checklist = next is { Count: > 0 } ? next : null };
                RenderChecklist();
            });
            DockPanel.SetDock(del, Dock.Right);
            row.Children.Add(del);

            var label = Theme.Sized(new TextBlock
            {
                Text = goal.Text,
                TextWrapping = TextWrapping.Wrap,
                Foreground = goal.Done ? Palette.Muted : Palette.Text
            }, "BodySize");
            if (goal.Done) label.TextDecorations = TextDecorations.Strikethrough;

            var check = new CheckBox
            {
                IsChecked = goal.Done,
                Content = label,
                Margin = new Thickness(0, 2, 6, 2),
                VerticalAlignment = VerticalAlignment.Center
            };
            void Toggle(bool done)
            {
                var cur = drafts.GetValueOrDefault(draftKey) ?? new();
                if (cur.Checklist == null) return;
                var next = cur.Checklist.Select(g => g.Id == id ? g with { Done = done } : g).ToList();
                drafts[draftKey] = cur with { Checklist = next };
                RenderChecklist();
            }
            check.Checked += (_, _) => Toggle(true);
            check.Unchecked += (_, _) => Toggle(false);
            row.Children.Add(check);
            ChecklistRows.Children.Add(row);
        }
    }
    void ApplySnippetImport(object s, RoutedEventArgs e)
    {
        Warn();
        var result = BuildImporter.ParseSnippet(ImportSnippet.Text);
        ApplyImportResult(result);
    }
    async void FetchGuideInfo(object s, RoutedEventArgs e)
    {
        var url = GuideUrl.Text.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != "https") { Warn("Enter a valid https:// build guide link first."); return; }
        Warn();
        FetchGuideButton.IsEnabled = false;
        ImportStatus.Text = "Fetching public guide metadata…";
        ImportStatus.Visibility = Visibility.Visible;
        ImportBuildExpander.IsExpanded = true;
        try
        {
            var result = await GuideImporter.FetchUrlAsync(url);
            ApplyImportResult(result);
        }
        catch (OperationCanceledException)
        {
            var msg = "Timed out fetching the build guide.";
            ImportStatus.Text = msg;
            ImportStatus.Visibility = Visibility.Visible;
            Warn(msg);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or HttpRequestException or System.Net.Sockets.SocketException)
        {
            ImportStatus.Text = ex.Message;
            ImportStatus.Visibility = Visibility.Visible;
            Warn(ex.Message);
        }
        catch (Exception)
        {
            var msg = "Could not fetch build guide metadata.";
            ImportStatus.Text = msg;
            ImportStatus.Visibility = Visibility.Visible;
            Warn(msg);
        }
        finally
        {
            FetchGuideButton.IsEnabled = true;
        }
    }
    void ApplyImportResult(BuildImportResult result)
    {
        if (result.Skills != "") Skills.Text = result.Skills;
        if (result.Equipment != "") Equipment.Text = result.Equipment;
        if (result.Passives != "") Passives.Text = result.Passives;
        if (result.Goals != "") Build.Text = result.Goals;
        if (result.GuideUrl != "") GuideUrl.Text = result.GuideUrl;

        int addedGoals = 0;
        if (result.SuggestedGoals.Count > 0)
        {
            var cur = drafts.GetValueOrDefault(draftKey) ?? new();
            var list = cur.Checklist != null ? new List<BuildGoal>(cur.Checklist) : new List<BuildGoal>();
            var seen = new HashSet<string>(list.Select(g => g.Text.Trim()), StringComparer.OrdinalIgnoreCase);
            foreach (var goalText in result.SuggestedGoals)
            {
                var clean = goalText.Trim();
                if (clean != "" && seen.Add(clean))
                {
                    list.Add(new BuildGoal(Guid.NewGuid().ToString("N")[..8], clean, false));
                    addedGoals++;
                }
            }
            drafts[draftKey] = cur with { Checklist = list.Count > 0 ? list : null };
            RenderChecklist();
        }

        StoreDraft();
        ImportStatus.Text = addedGoals > 0 && !result.Status.Contains("checklist", StringComparison.OrdinalIgnoreCase)
            ? $"{result.Status} Added {addedGoals} checklist {(addedGoals == 1 ? "goal" : "goals")}."
            : result.Status;
        ImportStatus.Visibility = string.IsNullOrWhiteSpace(ImportStatus.Text) ? Visibility.Collapsed : Visibility.Visible;
    }
    void OpenBuildGuide(object s, RoutedEventArgs e)
    {
        var url = GuideUrl.Text.Trim();
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != "https") { Warn("Enter a valid https:// build guide link first."); return; }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { Warn("Could not open link in your browser."); }
    }
    void AddProfile(object s, RoutedEventArgs e)
    {
        var name = NewName.Text.Trim();
        if (name == "") { Warn("Enter a character name to add a profile."); return; }
        Warn(); StoreDraft(); drafts.TryAdd(name, new()); FillProfiles(name); NewName.Clear();
    }
    void SaveBuild(object s, RoutedEventArgs e)
    {
        if (NewName.Text.Trim() != "") { Warn("Click Add character or clear the name first."); return; }
        StoreDraft();
        var next = profile with { Build = "", Builds = new(drafts), Pinned = Profiles.SelectedValue as string ?? "", ShareBuild = SendBuild.IsChecked == true };
        try { next.Save(); } catch { Warn("Unable to save build profiles."); return; }
        profile = next; Cancel(s, e); Refresh();
    }
}

