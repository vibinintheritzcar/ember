using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
namespace Ember;

/// Journal panel: Session, History, Trades and Progress over the local session ledger.
/// The visible title is Journal; the internal names are Continuity because Journal is the chat store.
public partial class MainWindow
{
    /// A campaign/Atlas/build-goal change between two saved session snapshots.
    public sealed record JournalDelta(DateTime At, int Campaign, int Atlas, int Goals, bool Baseline);

    int journalTab;
    int historyPage = 1, tradePage = 1;
    string journalHistoryCharacter = "", journalHistoryLeague = "";
    string journalTradeStatus = "", journalTradeDirection = "", journalTradeCharacter = "", journalTradeLeague = "";
    string journalProgressCharacter = "";
    string? journalNoteSession;
    LedgerTrade? journalEditingTrade;
    string journalClearArmed = "";
    DateTime journalClearArmedAt;
    DateTime journalEndArmedAt;
    bool syncingJournalFilters;
    bool journalHistoryLeagueInitialized, journalTradeLeagueInitialized;

    void OpenContinuity(object s, RoutedEventArgs e)
    {
        Warn(); ReadArea(); Chat.Visibility = Visibility.Collapsed; Continuity.Visibility = Visibility.Visible;
        RenderJournal();
    }

    void SelectJournalTab(int index)
    {
        journalTab = Math.Clamp(index, 0, 3);
        journalClearArmed = "";
        journalEndArmedAt = default;
        Continuity.JournalHistoryActionStatus.Text = "";
        Continuity.JournalSessionStatus.Text = "";
        Continuity.JournalNoteStatus.Text = "";
        Continuity.JournalTradeEditStatus.Text = "";
        Continuity.JournalAddStatus.Text = "";
        CloseTradeEditor();
        RenderJournal();
        Continuity.JournalScroll.ScrollToHome();
    }

    /// Tabs sit four across when there is room and wrap into two rows at 360 px.
    void LayoutJournalTabs()
    {
        if (Continuity.JournalTabs == null) return;
        Continuity.JournalTabs.Columns = Continuity.ActualWidth > 0 && Continuity.ActualWidth < 350 ? 2 : 4;
    }

    /// Re-render the open Journal tab. The 4-second Client.txt tail calls this while the panel is visible.
    void RefreshContinuity()
    {
        EnsureJournalLoaded();
        if (journalTab == 0) RenderJournalSession();
    }

    void RenderJournal()
    {
        EnsureJournalLoaded();
        LayoutJournalTabs();
        var pages = new[] { Continuity.JournalSessionPage, Continuity.JournalHistoryPage, Continuity.JournalTradesPage, Continuity.JournalProgressPage };
        var tabs = new[] { Continuity.JournalTab0, Continuity.JournalTab1, Continuity.JournalTab2, Continuity.JournalTab3 };
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].Visibility = i == journalTab ? Visibility.Visible : Visibility.Collapsed;
            tabs[i].Tag = i == journalTab ? "on" : null;
        }
        Continuity.JournalSubtitle.Text = !profile.Prefs.SaveSessionHistory ? "History off" : ledger.ReadOnly ? "Read-only" : "Local only";
        switch (journalTab)
        {
            case 0: RenderJournalSession(); break;
            case 1: RenderJournalHistory(); break;
            case 2: RenderJournalTrades(); break;
            default: RenderJournalProgress(); break;
        }
    }

    /// Reading stored rows is allowed while history is off; the panel never triggers a save by itself.
    /// Off-state loads skip the .bak copy so merely opening the Journal does not write.
    void EnsureJournalLoaded()
    {
        if (ledger.Loaded || (!File.Exists(ledger.FilePath) && !File.Exists(ledger.FilePath + ".bak"))) return;
        try { ledger.Load(backup: profile.Prefs.SaveSessionHistory); }
        catch (Exception ex) { Diagnostics.Write("Journal ledger load", ex); }
    }

    void ShowJournalBanner(string? text, bool settings = false, bool warn = false)
    {
        Continuity.JournalBanner.Visibility = Shown(text != null);
        Continuity.JournalBannerText.Text = text ?? "";
        Continuity.JournalOffSettings.Visibility = Shown(settings);
        Continuity.JournalBannerIcon.Kind = warn ? "alert" : "journal";
        TextElement.SetForeground(Continuity.JournalBannerIcon, warn ? Palette.Warn : Palette.Amber);
    }

    string JournalRecoveryNote() =>
        ledger.LastNotice.Contains("could not be read", StringComparison.OrdinalIgnoreCase)
        || ledger.LastNotice.Contains("recovered", StringComparison.OrdinalIgnoreCase)
        || ledger.LastNotice.Contains("copy was kept", StringComparison.OrdinalIgnoreCase)
            ? " A recovery copy may be kept beside ledger.json."
            : "";

    /// A stored session is only "open" while the log has touched it recently; a crash or a closed
    /// game leaves a stale row that must read as ended/idle, not as the live session.
    static bool JournalSessionOpen(LedgerSession session, DateTime now) =>
        session.ClosedAt == null && now - session.LastSeenAt <= TimeSpan.FromHours(2);

    LedgerSession? OpenJournalSession()
    {
        var session = ledger.OpenSessionFor(LedgerOwner());
        return session != null && JournalSessionOpen(session, DateTime.Now) ? session : null;
    }

    /// What the Session tab shows: the live row while it is fresh, a stale row as ended/idle, and
    /// the newest stored row when history is off or read-only.
    LedgerSession? JournalShownSession(out bool open, out bool readOnly)
    {
        readOnly = !profile.Prefs.SaveSessionHistory || ledger.ReadOnly;
        var live = readOnly ? null : ledger.OpenSessionFor(LedgerOwner());
        open = live != null && JournalSessionOpen(live, DateTime.Now);
        return readOnly ? JournalLatestStored() : live;
    }

    LedgerSession? JournalLatestStored() =>
        ledger.Store.Sessions.Where(s => s != null).OrderByDescending(s => s.LastSeenAt).FirstOrDefault();

    /// The comparison strip stays inside one league so two economies never share a total.
    /// An open fallback with no league must stay at All leagues instead of guessing another economy.
    string JournalLeague()
    {
        var open = OpenJournalSession();
        if (open != null) return open.League;
        var owner = LedgerOwner();
        var mine = ledger.Store.Sessions
            .Where(s => s != null && owner != "" && string.Equals(s.Character, owner, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(s => s.LastSeenAt).FirstOrDefault();
        if (mine != null) return mine.League;
        var newest = ledger.Store.Sessions.Where(s => s != null).OrderByDescending(s => s.LastSeenAt).FirstOrDefault();
        return newest?.League ?? profile.Prefs.League;
    }

    bool JournalNoteWritable() => profile.Prefs.SaveSessionHistory && profile.Prefs.SaveSessionNotes && !ledger.ReadOnly;
    bool JournalTradesWritable() => profile.Prefs.SaveSessionHistory && profile.Prefs.SaveTradeHistory && ledger.Policy.SaveTrades && !ledger.ReadOnly;

    /// W1 mutators return true when they accept a change, not when the JSON write lands, and a
    /// refused write can leave the in-memory row ahead of the file. Read the stored copy back before
    /// the UI says "saved"/"ended" so a full disk or a locked file cannot be reported as success.
    bool JournalWriteLanded(Func<SessionStore, bool> landed)
    {
        if (ledger.LastSaveFailed) return false;
        try
        {
            var stored = new SessionLedger(ledger.FilePath);
            stored.Load(backup: false);
            return landed(stored.Store);
        }
        catch (Exception ex)
        {
            Diagnostics.Write("Journal save verification", ex);
            return false;
        }
    }

    static string JournalEndedLabel(EndedReason reason) => reason switch
    {
        EndedReason.UserEnded => "ended by you",
        EndedReason.GameClosed => "game closed",
        EndedReason.ProcessReplaced => "process replaced",
        EndedReason.CharacterSwitch => "character switch",
        EndedReason.Inactivity => "idle",
        _ => "ended"
    };

    string JournalWho(LedgerSession session) => profile.IncludeCharacter ? session.Character : "Character hidden";

    static string JournalCount(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";

    // ---------------------------------------------------------------- Session

    void RenderJournalSession()
    {
        if (journalEndArmedAt != default && DateTime.Now - journalEndArmedAt >= TimeSpan.FromSeconds(6)) journalEndArmedAt = default;

        bool on = profile.Prefs.SaveSessionHistory;
        string notice = ledger.LastNotice == "" ? "" : " " + ledger.LastNotice;
        if (!on) ShowJournalBanner("Session history is off. No new maps or trades are recorded while history is off." + JournalRecoveryNote(), settings: true);
        else if (ledger.ReadOnly) ShowJournalBanner("This Journal was saved by a newer Ember version. It is open read-only until Ember is updated.", warn: true);
        else if (notice != "") ShowJournalBanner(notice.Trim(), warn: true);
        else ShowJournalBanner(null);

        var shown = JournalShownSession(out bool openNow, out bool readOnly);
        bool writable = JournalNoteWritable();
        bool canEnd = openNow && on && !ledger.ReadOnly;
        bool hasStored = ledger.Store.Sessions.Any(s => s != null);
        Continuity.JournalSessionCardTitle.Text = readOnly
            ? (shown != null ? "Last saved (read-only)" : "Nothing stored yet")
            : openNow ? "This session" : shown != null ? "Last saved" : hasStored ? "No open session" : "Nothing stored yet";

        if (shown == null)
        {
            Continuity.JournalSessionHeadline.Text = on
                ? (active == "" ? "No open session yet." : $"No open session for {active}.")
                : "Live history is off.";
            Continuity.JournalSessionDetail.Text = on
                ? "Ember opens a session when Client.txt shows area activity or you record a trade or evaluation."
                : "Turn on Remember session and trade history in Settings to keep maps, trades and notes. Game context and My build stay live.";
            Continuity.JournalSessionProgress.Text = "";
            Continuity.JournalSessionState.Text = shown == null && readOnly
                ? "Nothing stored yet."
                : readOnly
                    ? (ledger.ReadOnly ? "Stored; read-only." : "Stored; live history is off.")
                    : on ? "Waiting for Client.txt activity · local only" : "Nothing is being recorded.";
        }
        else
        {
            var stats = SessionLedger.Stats(shown, DateTime.Now);
            string maps = JournalCount(stats.Maps, "map", "maps");
            string duration = SessionRecap.FormatDuration(stats.Duration);
            string prefix = openNow ? "This session" : "Last saved";
            Continuity.JournalSessionHeadline.Text =
                $"{prefix}: {maps} · {duration} wall clock · {JournalCount(stats.Whispers, "whisper", "whispers")} · " +
                $"{JournalCount(stats.Completed, "confirmed sale", "confirmed sales")} · {JournalCount(stats.Evaluations, "item evaluated", "items evaluated")}";
            var who = JournalWho(shown);
            var whoClass = profile.IncludeCharacter && shown.Class != "" ? " · " + shown.Class : "";
            var level = profile.IncludeCharacter && shown.Level > 0 ? " · Level " + shown.Level : "";
            var league = shown.League == "" ? "" : " · " + shown.League;
            Continuity.JournalSessionDetail.Text = openNow
                ? $"{who}{whoClass}{level}{league} · started {shown.StartedAt:MMM d, HH:mm}"
                : $"Last saved {shown.StartedAt:MMM d, HH:mm} · {who}{league}";
            Continuity.JournalSessionProgress.Text =
                $"Campaign {shown.CampaignDone.Count} checked · Atlas {shown.AtlasDone.Count} milestones" +
                (shown.BuildGoalsTotal > 0 ? $" · build goals {shown.BuildGoalsDone}/{shown.BuildGoalsTotal}" : " · no build-goal snapshot");
            Continuity.JournalSessionState.Text = ledger.ReadOnly
                ? "Stored; read-only."
                : readOnly
                    ? "Stored; live history is off."
                    : openNow
                        ? shown.LogSessionStart == default
                            ? "Open · started by a manual entry, not a log session · local only"
                            : "Open · detected from Client.txt · wall clock includes AFK"
                        : shown.ClosedAt == null
                            ? "Ended · idle: no activity for over 2 hours · stored locally"
                            : "Ended · " + JournalEndedLabel(shown.EndedReason) + " · stored locally";
            if (openNow && !profile.Prefs.SaveTradeHistory) Continuity.JournalSessionState.Text += " · new trades are not being saved";
            if (openNow && !profile.Prefs.SaveItemEvaluations) Continuity.JournalSessionState.Text += " · new item evaluations are not being saved";
        }

        Continuity.JournalCopyRecap.IsEnabled = shown != null;
        Continuity.JournalEndSession.IsEnabled = canEnd;
        Continuity.JournalEndSession.Content = canEnd && journalEndArmedAt != default ? "Confirm end" : "End session";
        Continuity.JournalEndHint.Visibility = Shown(canEnd && journalEndArmedAt != default);
        Continuity.JournalOpenContext.IsEnabled = true;

        Continuity.JournalNote.IsEnabled = writable && openNow;
        Continuity.JournalSaveNote.IsEnabled = writable && openNow;
        string? id = openNow ? shown?.Id : null;
        if (journalNoteSession != id)
        {
            Continuity.JournalNote.Text = openNow ? shown?.Notes ?? "" : "";
            journalNoteSession = id;
        }
        if (!openNow)
        {
            if (shown == null) Continuity.JournalNoteStatus.Text = "";
            else if (!on) Continuity.JournalNoteStatus.Text = "Notes are not saved while history is off.";
            else if (ledger.ReadOnly) Continuity.JournalNoteStatus.Text = "Notes are read-only in this state.";
            else Continuity.JournalNoteStatus.Text = "Open a session to write a note.";
        }
        else if (!profile.Prefs.SaveSessionNotes)
            Continuity.JournalNoteStatus.Text = "New notes are not being saved; existing notes stay on this PC.";
    }

    void CopyJournalRecap()
    {
        var session = JournalShownSession(out _, out _);
        if (session == null) { Warn("No saved session to copy yet."); return; }
        var stats = SessionLedger.Stats(session, DateTime.Now);
        var lines = new List<string> { "Ember · session recap" };
        string who = profile.IncludeCharacter ? session.Character : "";
        string league = profile.IncludeCharacter ? session.League : "";
        if (who != "") lines.Add("Character: " + who);
        if (league != "") lines.Add("League: " + league);
        lines.Add($"Playtime: {SessionRecap.FormatDuration(stats.Duration)} wall clock (includes AFK)");
        lines.Add(string.Create(CultureInfo.InvariantCulture, $"Maps: {stats.Maps} · avg {SessionRecap.FormatPace(stats.AverageMap)} · {stats.MapsPerHour:0.0}/hr"));
        lines.Add($"Trades: {stats.CompletedWhisper} whisper sale{(stats.CompletedWhisper == 1 ? "" : "s")} · {stats.CompletedManual} manual · {stats.Purchases} purchase{(stats.Purchases == 1 ? "" : "s")}");
        lines.Add($"Items evaluated: {stats.Evaluations}" + (stats.DistinctItems > 0 ? $" · distinct {stats.DistinctItems}" : ""));
        lines.Add($"Progress: campaign {stats.CampaignDone} · atlas {stats.AtlasDone} · build goals {stats.BuildGoalsDone}/{stats.BuildGoalsTotal}");
        lines.Add("Stored locally by Ember. No seller names are stored.");
        try
        {
            Clipboard.SetText(string.Join("\n", lines));
            Continuity.JournalCopyRecap.Content = "Copied";
            Dispatcher.BeginInvoke(async () => { await Task.Delay(1200); Continuity.JournalCopyRecap.Content = "Copy recap"; });
        }
        catch { Warn("Could not copy the session recap."); }
    }

    void SaveJournalNote()
    {
        var session = OpenJournalSession();
        if (session == null) { Continuity.JournalNoteStatus.Text = "Open a session before saving a note."; return; }
        if (!JournalNoteWritable()) { Continuity.JournalNoteStatus.Text = "Notes are not being saved in this state."; return; }
        string before = session.Notes;
        string text = Continuity.JournalNote.Text.Trim();
        if (string.Equals(before, text, StringComparison.Ordinal))
        {
            Continuity.JournalNoteStatus.Text = "Note is unchanged.";
            return;
        }
        try
        {
            bool changed = ledger.SetNote(session.Id, text, DateTime.Now);
            if (changed && JournalWriteLanded(store => store.Sessions.Any(s => s != null && s.Id == session.Id && s.Notes == text)))
                Continuity.JournalNoteStatus.Text = "Note saved locally.";
            else
            {
                // A refused write can leave the in-memory note ahead of the file; keep the row in
                // step with what is stored so the next Save retries instead of looking unchanged.
                session.Notes = before;
                Continuity.JournalNoteStatus.Text = "Could not save the note. " + ledger.FilePath;
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Write("Journal note", ex);
            session.Notes = before;
            Continuity.JournalNoteStatus.Text = "Could not save the note. " + ledger.FilePath;
        }
    }

    void AskEndJournalSession()
    {
        var session = OpenJournalSession();
        if (session == null || !profile.Prefs.SaveSessionHistory || ledger.ReadOnly) return;
        if (journalEndArmedAt != default && DateTime.Now - journalEndArmedAt < TimeSpan.FromSeconds(6))
        {
            journalEndArmedAt = default;
            var before = ledger.Store.Sessions
                .Where(s => s != null && s.ClosedAt == null && string.Equals(s.Character, session.Character, StringComparison.OrdinalIgnoreCase))
                .Select(s => (session: s, s.ClosedAt, s.EndedReason))
                .ToList();
            try
            {
                bool closed = ledger.CloseCurrent(session.Character, EndedReason.UserEnded, DateTime.Now)
                    && JournalWriteLanded(store => store.Sessions.Any(s => s != null && s.Id == session.Id && s.ClosedAt != null));
                if (closed)
                {
                    sessionResetAt = DateTime.Now;
                    soldWhispers.Clear();
                    if (miniTimer?.IsVisible == true) UpdateMiniTimer();
                    Continuity.JournalSessionStatus.Text = "Session ended. It stays in History.";
                }
                else
                {
                    foreach (var (row, closedAt, reason) in before) { row.ClosedAt = closedAt; row.EndedReason = reason; }
                    Continuity.JournalSessionStatus.Text = "Could not end the session. " + ledger.FilePath;
                }
            }
            catch (Exception ex)
            {
                Diagnostics.Write("Journal end session", ex);
                foreach (var (row, closedAt, reason) in before) { row.ClosedAt = closedAt; row.EndedReason = reason; }
                Continuity.JournalSessionStatus.Text = "Could not end the session. " + ledger.FilePath;
            }
            RenderJournalSession();
            return;
        }
        journalEndArmedAt = DateTime.Now;
        Continuity.JournalSessionStatus.Text = "";
        RenderJournalSession();
        // The inline confirmation is only valid for six seconds; let the label go back on its own.
        var armed = journalEndArmedAt;
        Dispatcher.BeginInvoke(async () =>
        {
            await Task.Delay(6000);
            if (journalEndArmedAt == armed && DateTime.Now - armed >= TimeSpan.FromSeconds(6))
            {
                journalEndArmedAt = default;
                if (journalTab == 0 && Continuity.IsVisible) RenderJournalSession();
            }
        });
    }

    // ---------------------------------------------------------------- History

    void JournalHistoryFilterChanged(object s, SelectionChangedEventArgs e)
    {
        if (syncingJournalFilters) return;
        journalHistoryCharacter = Continuity.JournalHistoryFilter.SelectedValue as string ?? "";
        journalHistoryLeague = Continuity.JournalHistoryLeague.SelectedValue as string ?? "";
        historyPage = 1;
        journalClearArmed = "";
        Continuity.JournalHistoryActionStatus.Text = "";
        if (journalTab == 1) RenderJournalHistory();
    }

    /// Character scope comes from the ledger, so a filter can only offer characters that exist.
    /// A null row can only appear in a hand-edited store; the UI still refuses to render it.
    List<LedgerSession> JournalSessions(string character) =>
        (ledger.Store.Sessions.Any(s => s == null)
            ? ledger.Store.Sessions.Where(s => s != null && (character == "" || string.Equals(s.Character, character, StringComparison.OrdinalIgnoreCase)))
            : ledger.ForCharacter(character))
        .Where(s => s != null)
        .OrderByDescending(s => s.LastSeenAt)
        .ToList();

    void RenderJournalHistory()
    {
        bool on = profile.Prefs.SaveSessionHistory;
        string notice = ledger.LastNotice == "" ? "" : " " + ledger.LastNotice;
        if (!on) ShowJournalBanner("Session history is off. No new maps or trades are recorded while history is off. Stored sessions are read-only; Export and Clear stay available." + JournalRecoveryNote(), settings: true);
        else if (ledger.ReadOnly) ShowJournalBanner("This Journal was saved by a newer Ember version. It is open read-only until Ember is updated.", warn: true);
        else if (notice != "") ShowJournalBanner(notice.Trim(), warn: true);
        else ShowJournalBanner(null);

        var all = JournalSessions("");
        FillJournalHistoryFilter();
        var filtered = JournalSessions(journalHistoryCharacter);
        if (journalHistoryLeague != "")
            filtered = filtered.Where(s => string.Equals(s.League, journalHistoryLeague, StringComparison.OrdinalIgnoreCase)).ToList();
        var ordered = filtered.OrderByDescending(s => s.LastSeenAt).ThenByDescending(s => s.StartedAt).ToList();
        string scope = journalHistoryLeague == "" ? "All leagues" : journalHistoryLeague;

        RenderJournalComparison(filtered);
        Continuity.JournalExport.IsEnabled = all.Count > 0;
        Continuity.JournalImport.IsEnabled = on && !ledger.ReadOnly;
        Continuity.JournalImport.ToolTip = on
            ? "Replace the Journal from a JSON file after a backup"
            : "Turn on Remember session and trade history to import a saved Journal";
        Continuity.JournalClear.IsEnabled = all.Count > 0 && !ledger.ReadOnly;
        Continuity.JournalClearCharacter.IsEnabled = all.Count > 0 && !ledger.ReadOnly && journalHistoryCharacter != "";
        Continuity.JournalClearCharacter.ToolTip = journalHistoryCharacter == ""
            ? "Choose one character in the filter first."
            : "Delete saved Journal history for " + journalHistoryCharacter;

        int take = Math.Min(ordered.Count, historyPage * 100);
        Continuity.JournalHistoryRows.Children.Clear();
        foreach (var session in ordered.Take(take)) Continuity.JournalHistoryRows.Children.Add(JournalSessionCard(session));
        if (ordered.Count == 0)
        {
            string empty = all.Count == 0 ? "No saved sessions yet."
                : journalHistoryCharacter != "" || journalHistoryLeague != "" ? "No saved sessions match these filters."
                : "No saved sessions yet.";
            Continuity.JournalHistoryRows.Children.Add(JournalLine(empty, Palette.Muted));
        }
        Continuity.JournalLoadOlder.Visibility = Shown(ordered.Count > take);
        Continuity.JournalHistoryStatus.Text = ordered.Count == 0
            ? (on ? "Sessions appear here after Client.txt shows activity." : "History is off; nothing is being recorded.")
            : $"{take} of {ordered.Count} sessions · newest first · {scope}" + (on ? " · local only" : " · read-only (history off)");
    }

    void FillJournalHistoryFilter()
    {
        var all = JournalSessions("");
        var characters = new List<Option> { new("", "All characters") };
        characters.AddRange(all.Select(s => s.Character).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase).Select(c => new Option(c, c)));
        var leagues = all.Select(s => s.League).Where(l => !string.IsNullOrWhiteSpace(l)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (!journalHistoryLeagueInitialized)
        {
            string preferred = JournalLeague();
            journalHistoryLeague = leagues.Contains(preferred, StringComparer.OrdinalIgnoreCase) ? preferred : "";
            journalHistoryLeagueInitialized = true;
        }
        var leagueOptions = new List<Option> { new("", "All leagues") };
        leagueOptions.AddRange(leagues.Select(l => new Option(l, l)));
        syncingJournalFilters = true;
        try
        {
            Continuity.JournalHistoryLeague.ItemsSource = leagueOptions;
            Continuity.JournalHistoryLeague.SelectedValue = journalHistoryLeague;
            if (Continuity.JournalHistoryLeague.SelectedIndex < 0) Continuity.JournalHistoryLeague.SelectedIndex = 0;
            Continuity.JournalHistoryFilter.ItemsSource = characters;
            Continuity.JournalHistoryFilter.SelectedValue = journalHistoryCharacter;
            if (Continuity.JournalHistoryFilter.SelectedIndex < 0) Continuity.JournalHistoryFilter.SelectedIndex = 0;
        }
        finally { syncingJournalFilters = false; }
        journalHistoryLeague = Continuity.JournalHistoryLeague.SelectedValue as string ?? "";
        journalHistoryCharacter = Continuity.JournalHistoryFilter.SelectedValue as string ?? "";
    }

    void RenderJournalComparison(List<LedgerSession> scoped)
    {
        string scope = journalHistoryLeague == "" ? "All leagues" : journalHistoryLeague;
        bool multiLeague = journalHistoryLeague == "";
        var groups = (multiLeague
                ? scoped.GroupBy(s => (s.Character == "" ? "Unknown" : s.Character, s.League == "" ? "No league" : s.League))
                : scoped.GroupBy(s => (s.Character == "" ? "Unknown" : s.Character, "")))
            .OrderByDescending(g => g.Max(s => s.LastSeenAt)).ToList();
        int characters = scoped.Select(s => s.Character).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        Continuity.JournalHistoryHeadline.Text = scoped.Count == 0
            ? "No saved sessions to compare yet."
            : $"{scope} · {JournalCount(scoped.Count, "session", "sessions")} · {JournalCount(characters, "character", "characters")}";
        Continuity.JournalHistoryComparison.Children.Clear();
        foreach (var group in groups)
        {
            var summary = SessionLedger.Summarize(group, DateTime.Now);
            string label = multiLeague ? $"{group.Key.Item1} · {group.Key.Item2}" : group.Key.Item1;
            var margin = Continuity.JournalHistoryComparison.Children.Count == 0 ? (Thickness?)null : new Thickness(0, 2, 0, 0);
            Continuity.JournalHistoryComparison.Children.Add(JournalLine(
                $"{label} · {summary.Sessions} sessions · {summary.Maps} maps · avg {SessionRecap.FormatPace(summary.AverageMap)} · " +
                $"{summary.CompletedWhisper} completed whisper · {summary.CompletedManual} manual · {summary.Purchases} purchases · {summary.Evaluations} evaluated · " +
                $"{summary.From:MMM d} – {summary.To:MMM d, yyyy}",
                Palette.Muted, margin: margin));
        }
        Continuity.JournalSparkHost.Children.Clear();
        var trend = JournalTrend(scoped);
        Continuity.JournalSparkHost.Children.Add(Theme.Sparkline(trend, down: false, width: 54, height: 18));
        Continuity.JournalTrendLabel.Text = trend.Length == 0
            ? "No map runs in saved sessions yet; maps/hr needs at least one finished map."
            : $"maps/hr · last {trend.Length} saved {(trend.Length == 1 ? "session" : "sessions")} with maps · wall clock, includes AFK · {scope}";
    }

    /// Maps/hr for the most recent ten saved sessions that actually have map runs.
    public static double?[] JournalTrend(IEnumerable<LedgerSession> sessions) =>
        (sessions ?? []).Where(s => s != null && s.Maps.Count > 0)
            .OrderBy(s => s.StartedAt).ThenBy(s => s.LastSeenAt)
            .TakeLast(10)
            .Select(s => (double?)SessionLedger.Stats(s).MapsPerHour)
            .ToArray();

    Border JournalSessionCard(LedgerSession session)
    {
        var stats = SessionLedger.Stats(session, DateTime.Now);
        string state = session.ClosedAt != null ? JournalEndedLabel(session.EndedReason)
            : JournalSessionOpen(session, DateTime.Now) ? "open" : "idle";
        var card = new Border
        {
            Background = Palette.Field,
            BorderBrush = Palette.Seam,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(9, 6, 9, 7),
            Margin = new Thickness(0, 3, 0, 3)
        };
        var stack = new StackPanel();
        var top = new DockPanel();
        var copy = new Button { Style = (Style)FindResource("Small"), Content = "Copy", VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(copy, "Copy saved session");
        copy.Click += (_, _) =>
        {
            try { Clipboard.SetText(SessionLedgerSummary(session, stats)); copy.Content = "Copied"; Dispatcher.BeginInvoke(async () => { await Task.Delay(1200); copy.Content = "Copy"; }); }
            catch { Warn("Could not copy the session summary."); }
        };
        DockPanel.SetDock(copy, Dock.Right); top.Children.Add(copy);
        var head = new StackPanel();
        head.Children.Add(JournalLine($"{session.StartedAt:MMM d, HH:mm} · {session.Character} · {state}" + (session.League == "" ? "" : " · " + session.League), Palette.Text, FontWeights.Medium));
        head.Children.Add(JournalLine(
            $"{SessionRecap.FormatDuration(stats.Duration)} wall clock · {stats.Maps} maps · avg {SessionRecap.FormatPace(stats.AverageMap)} · " +
            $"Completed {JournalCount(stats.Completed, "sale", "sales")} · {stats.CompletedWhisper} whisper / {stats.CompletedManual} manual · " +
            $"{JournalCount(stats.Whispers, "detected whisper", "detected whispers")} · {stats.Evaluations} evaluated · " +
            $"campaign {stats.CampaignDone} · atlas {stats.AtlasDone}" +
            (session.BuildGoalsTotal > 0 ? $" · goals {session.BuildGoalsDone}/{session.BuildGoalsTotal}" : ""),
            Palette.Muted, margin: new Thickness(0, 1, 0, 0)));
        top.Children.Add(head);
        stack.Children.Add(top);
        var details = new Expander { Header = "Details", Margin = new Thickness(0, 4, 0, 0) };
        var body = new StackPanel();
        var maps = session.Maps.OrderByDescending(m => m.FinishedAt).Take(6).ToList();
        body.Children.Add(JournalLine(maps.Count == 0 ? "No maps saved for this session." : "Maps", Palette.Muted, FontWeights.Medium, margin: new Thickness(0, 3, 0, 1)));
        foreach (var map in maps)
            body.Children.Add(JournalLine($"{map.Zone} · Lv {map.AreaLevel} · {SessionRecap.FormatPace(TimeSpan.FromSeconds(map.DurationSeconds))} · {map.FinishedAt:HH:mm}", Palette.Muted));
        var trades = session.Trades.OrderByDescending(t => t.At).Take(6).ToList();
        body.Children.Add(JournalLine(trades.Count == 0 ? "No trades saved for this session." : "Trades", Palette.Muted, FontWeights.Medium, margin: new Thickness(0, 4, 0, 1)));
        foreach (var trade in trades)
            body.Children.Add(JournalLine($"{trade.Item} · {JournalTradePrice(trade)} · {trade.State} · {trade.At:HH:mm}", Palette.Muted));
        body.Children.Add(JournalLine(session.Notes == "" ? "No note." : "Note: " + session.Notes, Palette.Muted, margin: new Thickness(0, 4, 0, 0)));
        details.Content = body;
        stack.Children.Add(details);
        card.Child = stack;
        return card;
    }

    // ---------------------------------------------------------------- Trades

    void JournalTradeFilterChanged(object s, SelectionChangedEventArgs e)
    {
        if (syncingJournalFilters) return;
        journalTradeLeague = Continuity.JournalTradeFilterLeague.SelectedValue as string ?? "";
        journalTradeStatus = Continuity.JournalTradeFilterStatus.SelectedValue as string ?? "";
        journalTradeDirection = Continuity.JournalTradeFilterDirection.SelectedValue as string ?? "";
        journalTradeCharacter = Continuity.JournalTradeFilterCharacter.SelectedValue as string ?? "";
        tradePage = 1;
        CloseTradeEditor();
        if (journalTab == 2) RenderJournalTrades();
    }

    void FillJournalTradeFilters()
    {
        var all = JournalSessions("");
        var characters = new List<Option> { new("", "All characters") };
        characters.AddRange(all.Select(s => s.Character).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase).Select(c => new Option(c, c)));
        var leagues = all.Select(s => s.League).Where(l => !string.IsNullOrWhiteSpace(l)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (!journalTradeLeagueInitialized)
        {
            string preferred = JournalLeague();
            journalTradeLeague = leagues.Contains(preferred, StringComparer.OrdinalIgnoreCase) ? preferred : "";
            journalTradeLeagueInitialized = true;
        }
        var leagueOptions = new List<Option> { new("", "All leagues") };
        leagueOptions.AddRange(leagues.Select(l => new Option(l, l)));
        syncingJournalFilters = true;
        try
        {
            Continuity.JournalTradeFilterLeague.ItemsSource = leagueOptions;
            Continuity.JournalTradeFilterLeague.SelectedValue = journalTradeLeague;
            if (Continuity.JournalTradeFilterLeague.SelectedIndex < 0) Continuity.JournalTradeFilterLeague.SelectedIndex = 0;
            Continuity.JournalTradeFilterStatus.ItemsSource = new[]
            {
                new Option("", "All statuses"), new Option("pending", "Pending"),
                new Option("completed", "Completed"), new Option("cancelled", "Cancelled")
            };
            Continuity.JournalTradeFilterStatus.SelectedValue = journalTradeStatus;
            if (Continuity.JournalTradeFilterStatus.SelectedIndex < 0) Continuity.JournalTradeFilterStatus.SelectedIndex = 0;
            Continuity.JournalTradeFilterDirection.ItemsSource = new[]
            {
                new Option("", "All directions"), new Option("sale", "Sales (incoming)"), new Option("purchase", "Purchases (outgoing)")
            };
            Continuity.JournalTradeFilterDirection.SelectedValue = journalTradeDirection;
            if (Continuity.JournalTradeFilterDirection.SelectedIndex < 0) Continuity.JournalTradeFilterDirection.SelectedIndex = 0;
            Continuity.JournalTradeFilterCharacter.ItemsSource = characters;
            Continuity.JournalTradeFilterCharacter.SelectedValue = journalTradeCharacter;
            if (Continuity.JournalTradeFilterCharacter.SelectedIndex < 0) Continuity.JournalTradeFilterCharacter.SelectedIndex = 0;
            if (Continuity.JournalAddDirection.ItemsSource == null)
            {
                Continuity.JournalAddDirection.ItemsSource = new[] { new Option("sale", "Sale"), new Option("purchase", "Purchase") };
                Continuity.JournalAddDirection.SelectedIndex = 0;
            }
        }
        finally { syncingJournalFilters = false; }
        journalTradeLeague = Continuity.JournalTradeFilterLeague.SelectedValue as string ?? "";
        journalTradeStatus = Continuity.JournalTradeFilterStatus.SelectedValue as string ?? "";
        journalTradeDirection = Continuity.JournalTradeFilterDirection.SelectedValue as string ?? "";
        journalTradeCharacter = Continuity.JournalTradeFilterCharacter.SelectedValue as string ?? "";
    }

    void RenderJournalTrades()
    {
        bool on = profile.Prefs.SaveSessionHistory;
        string notice = ledger.LastNotice == "" ? "" : " " + ledger.LastNotice;
        if (!on) ShowJournalBanner("Session history is off. No new maps or trades are recorded while history is off. Stored trades are read-only; Export and Clear stay available in History." + JournalRecoveryNote(), settings: true);
        else if (!profile.Prefs.SaveTradeHistory) ShowJournalBanner("New trades are not being saved. Existing rows stay here and are read-only; Export and Clear stay available in History.");
        else if (ledger.ReadOnly) ShowJournalBanner("This Journal was saved by a newer Ember version. It is open read-only until Ember is updated.", warn: true);
        else if (notice != "") ShowJournalBanner(notice.Trim(), warn: true);
        else ShowJournalBanner(null);

        FillJournalTradeFilters();
        bool writable = JournalTradesWritable();
        var scopedSessions = JournalSessions(journalTradeCharacter);
        if (journalTradeLeague != "")
            scopedSessions = scopedSessions.Where(s => string.Equals(s.League, journalTradeLeague, StringComparison.OrdinalIgnoreCase)).ToList();
        string scope = journalTradeLeague == "" ? "All leagues" : journalTradeLeague;
        var refs = scopedSessions
            .SelectMany(s => s.Trades.Select(t => (session: s, trade: t)))
            .Where(x => x.trade != null)
            .OrderByDescending(x => x.trade.At)
            .ToList();
        var filtered = refs.Where(x =>
            journalTradeStatus switch
            {
                "pending" => x.trade.State == TradeState.Pending,
                "completed" => x.trade.State == TradeState.Completed,
                "cancelled" => x.trade.State == TradeState.Cancelled,
                _ => true
            })
            .Where(x => journalTradeDirection switch { "sale" => x.trade.Incoming, "purchase" => !x.trade.Incoming, _ => true })
            .ToList();

        var scoped = scopedSessions.Select(s => SessionLedger.Stats(s, DateTime.Now)).ToList();
        int whispers = scoped.Sum(s => s.Whispers), manual = scoped.Sum(s => s.CompletedManual), completedWhisper = scoped.Sum(s => s.CompletedWhisper);
        int purchases = scoped.Sum(s => s.Purchases);
        var allTrades = scopedSessions.SelectMany(s => s.Trades).ToList();
        int pending = allTrades.Count(t => t.State == TradeState.Pending), cancelled = allTrades.Count(t => t.State == TradeState.Cancelled);
        var completedSales = allTrades.Where(t => t.Incoming && t.State == TradeState.Completed).ToList();
        var confirmedTrades = completedSales.Where(t => t.Manual || t.ActualAmount != null).ToList();
        var whisperTrades = completedSales.Where(t => !t.Manual && t.ActualAmount == null).ToList();
        int userEdited = confirmedTrades.Count(t => !t.Manual);
        int manualSales = confirmedTrades.Count(t => t.Manual);
        int whisperPriced = whisperTrades.Count;
        string confirmedValue = confirmedTrades.Count == 0 ? "none yet" : string.Join(" · ", confirmedTrades
            .GroupBy(t => t.ActualCurrency ?? t.Currency)
            .OrderByDescending(g => g.Count())
            .Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Sum(t => t.ActualAmount ?? t.Amount):0.##} {g.Key}")));
        string whisperValue = whisperTrades.Count == 0 ? "none yet" : string.Join(" · ", whisperTrades
            .GroupBy(t => t.Currency)
            .OrderByDescending(g => g.Count())
            .Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Sum(t => t.Amount):0.##} {g.Key}")));
        Continuity.JournalTradeSummary.Text =
            $"{scope} · Completed {JournalCount(completedSales.Count, "sale", "sales")} · {completedWhisper} whisper / {manual} manual · " +
            $"{JournalCount(whispers, "detected whisper", "detected whispers")} · {purchases} purchase{(purchases == 1 ? "" : "s")} · {pending} pending · {cancelled} cancelled";
        Continuity.JournalTradeConfirmedValue.Text =
            $"Recorded (manual or user-edited values): {confirmedValue} · {userEdited} user-edited · {manualSales} manual";
        Continuity.JournalTradeWhisperValue.Text =
            $"Whisper-priced (listed-only completed sales): {whisperValue} · {whisperPriced} listed-only";
        Continuity.JournalTradeRate.Text = whispers == 0
            ? "Completion rate — · no detected whispers. Manual sales are outside the denominator."
            : $"Completion rate {Math.Min(100, completedWhisper * 100 / whispers)}% · {completedWhisper} of {whispers} detected whispers · manual sales are outside the denominator";

        int take = Math.Min(filtered.Count, tradePage * 100);
        Continuity.JournalTradeRows.Children.Clear();
        foreach (var (session, trade) in filtered.Take(take)) Continuity.JournalTradeRows.Children.Add(JournalTradeCard(session, trade, writable));
        if (filtered.Count == 0)
            Continuity.JournalTradeRows.Children.Add(JournalLine(refs.Count == 0 ? "No saved trades yet. Incoming whispers appear here automatically; Mark sold only when you actually sell." : "No trades match these filters.", Palette.Muted));
        Continuity.JournalTradeLoadMore.Visibility = Shown(filtered.Count > take);
        Continuity.JournalTradeStatus.Text = $"{take} of {filtered.Count} trades · newest first · {scope}" +
            (on && profile.Prefs.SaveTradeHistory ? " · new detected whispers stay Pending until you decide" : " · read-only");
        Continuity.JournalAddOpen.IsEnabled = writable;
        Continuity.JournalAddOpen.ToolTip = writable
            ? "Record a sale or purchase that had no whisper"
            : "Manual trades are not being saved in this state.";
        Continuity.JournalAddExpander.IsEnabled = writable;
        Continuity.JournalAddButton.IsEnabled = writable;
        Continuity.JournalAddStatus.Text = writable ? "" : "Manual trades are not being saved in this state.";
        if (!writable) CloseTradeEditor();
    }

    Border JournalTradeCard(LedgerSession session, LedgerTrade trade, bool writable)
    {
        var card = new Border
        {
            Background = Palette.Field,
            BorderBrush = Palette.Seam,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(9, 6, 9, 7),
            Margin = new Thickness(0, 3, 0, 3)
        };
        var stack = new StackPanel();
        var price = JournalLine(JournalTradePrice(trade), Palette.Text, FontWeights.SemiBold, margin: new Thickness(0, 2, 0, 0));
        price.TextAlignment = TextAlignment.Right; price.TextWrapping = TextWrapping.Wrap; price.TextTrimming = TextTrimming.CharacterEllipsis;
        Typography.SetNumeralAlignment(price, FontNumeralAlignment.Tabular);
        bool compact = Continuity.ActualWidth > 0 && Continuity.ActualWidth < 400;
        if (compact)
        {
            stack.Children.Add(JournalLine(trade.Item, Palette.Text, FontWeights.Medium));
            stack.Children.Add(price);
        }
        else
        {
            var top = new DockPanel();
            price.VerticalAlignment = VerticalAlignment.Center;
            price.MaxWidth = Math.Max(150, Math.Min(250, Continuity.ActualWidth * 0.62));
            price.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(price, Dock.Right); top.Children.Add(price);
            top.Children.Add(JournalLine(trade.Item, Palette.Text, FontWeights.Medium));
            stack.Children.Add(top);
        }
        var meta = new DockPanel();
        var state = JournalLine(trade.State == TradeState.Completed ? "Completed" : trade.State == TradeState.Cancelled ? "Cancelled" : "Pending",
            trade.State == TradeState.Completed ? Palette.Gain : trade.State == TradeState.Cancelled ? Palette.Muted : Palette.Amber);
        DockPanel.SetDock(state, Dock.Right); meta.Children.Add(state);
        meta.Children.Add(JournalLine($"{JournalTradeProvenance(trade)} · {(trade.Incoming ? "Sale" : "Purchase")} · {trade.At:MMM d, HH:mm}" + (session.League == "" ? "" : " · " + session.League), Palette.Muted));
        stack.Children.Add(meta);
        if (!string.IsNullOrWhiteSpace(trade.Note)) stack.Children.Add(JournalLine("Note: " + trade.Note, Palette.Muted));
        var actions = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
        bool completed = trade.State == TradeState.Completed;
        string toggle = trade.Incoming ? (completed ? "Undo sold" : "Sold") : (completed ? "Undo bought" : "Bought");
        var sold = new Button { Style = (Style)FindResource("Small"), Content = toggle, IsEnabled = writable, Margin = new Thickness(0, 0, 6, 0) };
        System.Windows.Automation.AutomationProperties.SetName(sold, toggle);
        sold.ToolTip = completed
            ? "Returns this row to Pending. It is an explicit undo, not a cancellation."
            : trade.Incoming
                ? "User-confirmed sale. Keeps the listed whisper price unless you edit it."
                : "User-confirmed purchase. Keeps the listed whisper price unless you edit it.";
        sold.Click += (_, _) =>
        {
            string message = "";
            try
            {
                if (!ledger.SetTradeState(trade.Id, completed ? TradeState.Pending : TradeState.Completed, DateTime.Now))
                    message = "Could not update the trade. " + ledger.FilePath;
            }
            catch (Exception ex) { Diagnostics.Write("Journal trade state", ex); message = "Could not update the trade. " + ledger.FilePath; }
            if (Inspector.IsVisible) RenderInspector();
            RenderJournalTrades();
            if (message != "") Continuity.JournalTradeStatus.Text = message;
        };
        actions.Children.Add(sold);
        var cancel = new Button { Style = (Style)FindResource("Small"), Content = "Cancel", IsEnabled = writable, Margin = new Thickness(0, 0, 6, 0) };
        System.Windows.Automation.AutomationProperties.SetName(cancel, "Cancel trade");
        cancel.ToolTip = "User-confirmed. Click again on an active Cancel to return the row to Pending.";
        cancel.Click += (_, _) =>
        {
            string message = "";
            try
            {
                if (!ledger.SetTradeState(trade.Id, trade.State == TradeState.Cancelled ? TradeState.Pending : TradeState.Cancelled, DateTime.Now))
                    message = "Could not update the trade. " + ledger.FilePath;
            }
            catch (Exception ex) { Diagnostics.Write("Journal cancel", ex); message = "Could not update the trade. " + ledger.FilePath; }
            if (Inspector.IsVisible) RenderInspector();
            RenderJournalTrades();
            if (message != "") Continuity.JournalTradeStatus.Text = message;
        };
        actions.Children.Add(cancel);
        var edit = new Button { Style = (Style)FindResource("Small"), Content = "Edit", IsEnabled = writable, Margin = new Thickness(0, 0, 6, 0) };
        System.Windows.Automation.AutomationProperties.SetName(edit, "Edit trade price");
        edit.ToolTip = "Record the actual amount, currency, item and note.";
        edit.Click += (_, _) => OpenTradeEditor(trade);
        actions.Children.Add(edit);
        var delete = new Button { Style = (Style)FindResource("Small"), Content = "Delete", IsEnabled = writable };
        System.Windows.Automation.AutomationProperties.SetName(delete, "Delete trade");
        delete.ToolTip = "Delete this saved trade row. It will not reappear from the log.";
        delete.Click += (_, _) =>
        {
            string message = "";
            try { if (!ledger.DeleteTrade(trade.Id, DateTime.Now)) message = "Could not delete the trade. " + ledger.FilePath; }
            catch (Exception ex) { Diagnostics.Write("Journal delete trade", ex); message = "Could not delete the trade. " + ledger.FilePath; }
            RenderJournalTrades();
            if (message != "") Continuity.JournalTradeStatus.Text = message;
        };
        actions.Children.Add(delete);
        stack.Children.Add(actions);
        card.Child = stack;
        return card;
    }

    static string JournalTradePrice(LedgerTrade trade)
    {
        string amount = $"{trade.Amount:0.##} {trade.Currency}";
        if (trade.ActualAmount is decimal actual) return $"{amount} → actual {actual:0.##} {(trade.ActualCurrency ?? trade.Currency)}";
        return trade.Manual || trade.PriceSource == LedgerPriceSource.UserEntered ? $"{amount} · recorded" : $"{amount} · whisper price";
    }

    static string JournalTradeProvenance(LedgerTrade trade) =>
        trade.Manual || trade.PriceSource == LedgerPriceSource.UserEntered ? "User-entered"
        : trade.UserEdited || trade.PriceSource == LedgerPriceSource.UserEdited ? "User-edited"
        : trade.State == TradeState.Pending ? "Detected whisper"
        : "User-confirmed";

    void OpenTradeEditor(LedgerTrade trade)
    {
        journalEditingTrade = trade;
        Continuity.JournalTradeEditPanel.Visibility = Visibility.Visible;
        string basis = trade.Manual || trade.PriceSource == LedgerPriceSource.UserEntered ? "recorded" : "listed";
        Continuity.JournalTradeEditLabel.Text = $"Edit {trade.Item} · {basis} {trade.Amount:0.##} {trade.Currency}";
        Continuity.JournalTradeEditAmount.Text = trade.ActualAmount?.ToString("0.##", CultureInfo.CurrentCulture) ?? "";
        Continuity.JournalTradeEditCurrency.Text = trade.ActualCurrency ?? trade.Currency;
        Continuity.JournalTradeEditItem.Text = trade.Item;
        Continuity.JournalTradeEditNote.Text = trade.Note ?? "";
        Continuity.JournalTradeEditStatus.Text = "";
        Continuity.JournalTradeEditPanel.BringIntoView();
    }

    void CloseTradeEditor()
    {
        journalEditingTrade = null;
        Continuity.JournalTradeEditPanel.Visibility = Visibility.Collapsed;
        Continuity.JournalTradeEditStatus.Text = "";
    }

    void SaveTradeActual()
    {
        var trade = journalEditingTrade;
        if (trade == null) return;
        decimal? amount = null;
        string raw = Continuity.JournalTradeEditAmount.Text.Trim();
        if (raw != "")
        {
            if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal parsed) || parsed <= 0)
            {
                Continuity.JournalTradeEditStatus.Text = "Enter a positive actual amount, or leave it blank.";
                return;
            }
            amount = parsed;
        }
        string item = Continuity.JournalTradeEditItem.Text.Trim();
        if (item == "") { Continuity.JournalTradeEditStatus.Text = "The item name cannot be empty."; return; }
        string currency = Continuity.JournalTradeEditCurrency.Text.Trim();
        try
        {
            if (ledger.SetTradeActual(trade.Id, amount, currency == "" ? trade.Currency : currency, item, Continuity.JournalTradeEditNote.Text.Trim(), DateTime.Now))
            {
                CloseTradeEditor();
                RenderJournalTrades();
            }
            else Continuity.JournalTradeEditStatus.Text = "Could not save the actual price. " + ledger.FilePath;
        }
        catch (Exception ex)
        {
            Diagnostics.Write("Journal actual price", ex);
            Continuity.JournalTradeEditStatus.Text = "Could not save the actual price. " + ledger.FilePath;
        }
    }

    void AddManualTrade()
    {
        if (!JournalTradesWritable()) return;
        string item = Continuity.JournalAddItem.Text.Trim();
        if (item == "") { Continuity.JournalAddStatus.Text = "Enter the item name."; return; }
        if (!decimal.TryParse(Continuity.JournalAddAmount.Text.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out decimal amount) || amount <= 0)
        {
            Continuity.JournalAddStatus.Text = "Enter a positive amount.";
            return;
        }
        string currency = Continuity.JournalAddCurrency.Text.Trim();
        if (currency == "") { Continuity.JournalAddStatus.Text = "Enter the currency."; return; }
        var trade = new LedgerTrade
        {
            Id = Guid.NewGuid().ToString("N")[..12],
            At = DateTime.Now,
            Incoming = (Continuity.JournalAddDirection.SelectedValue as string ?? "sale") == "sale",
            Item = item,
            Amount = amount,
            Currency = currency,
            State = TradeState.Completed,
            PriceSource = LedgerPriceSource.UserEntered,
            Manual = true,
            UserEdited = true,
            Note = Continuity.JournalAddNote.Text.Trim(),
            UpdatedAt = DateTime.Now
        };
        var beforeSessions = ledger.Store.Sessions.ToList();
        try
        {
            bool added = ledger.AddManualTrade(LedgerOwner(), trade, DateTime.Now);
            if (added && JournalWriteLanded(store => store.Sessions.SelectMany(s => s.Trades).Any(t => t.Id == trade.Id)))
            {
                Continuity.JournalAddItem.Text = ""; Continuity.JournalAddAmount.Text = "";
                Continuity.JournalAddCurrency.Text = ""; Continuity.JournalAddNote.Text = "";
                tradePage = 1; historyPage = 1;
                // The fallback a manual sale creates carries no league. Show All leagues so the new
                // row is visible without the player having to discover and change a filter.
                journalHistoryLeague = ""; journalTradeLeague = "";
                journalHistoryLeagueInitialized = true; journalTradeLeagueInitialized = true;
                RenderJournalTrades();
                Continuity.JournalAddStatus.Text = "Manual trade recorded locally.";
            }
            else
            {
                // Keep the in-memory store aligned with the untouched file so a failure cannot make
                // the trade look saved or leave an empty fallback session behind.
                foreach (var host in ledger.Store.Sessions) host.Trades.RemoveAll(t => t.Id == trade.Id);
                foreach (var addedSession in ledger.Store.Sessions.Where(s => !beforeSessions.Contains(s)).ToList())
                    ledger.Store.Sessions.Remove(addedSession);
                RenderJournalTrades();
                Continuity.JournalAddStatus.Text = "Could not save the manual trade. " + ledger.FilePath;
            }
        }
        catch (Exception ex)
        {
            Diagnostics.Write("Journal manual trade", ex);
            foreach (var host in ledger.Store.Sessions) host.Trades.RemoveAll(t => t.Id == trade.Id);
            foreach (var addedSession in ledger.Store.Sessions.Where(s => !beforeSessions.Contains(s)).ToList())
                ledger.Store.Sessions.Remove(addedSession);
            RenderJournalTrades();
            Continuity.JournalAddStatus.Text = "Could not save the manual trade. " + ledger.FilePath;
        }
    }

    // ---------------------------------------------------------------- Progress

    void JournalProgressCharacterChanged(object s, SelectionChangedEventArgs e)
    {
        if (syncingJournalFilters) return;
        journalProgressCharacter = Continuity.JournalProgressCharacter.SelectedValue as string ?? "";
        if (journalTab == 3) RenderJournalProgress();
    }

    void RenderJournalProgress()
    {
        bool on = profile.Prefs.SaveSessionHistory;
        string notice = ledger.LastNotice == "" ? "" : " " + ledger.LastNotice;
        if (!on) ShowJournalBanner("Session history is off. No new maps or trades are recorded while history is off. Progress snapshots are read-only; Game context and My build stay live." + JournalRecoveryNote(), settings: true);
        else if (ledger.ReadOnly) ShowJournalBanner("This Journal was saved by a newer Ember version. It is open read-only until Ember is updated.", warn: true);
        else if (notice != "") ShowJournalBanner(notice.Trim(), warn: true);
        else ShowJournalBanner(null);

        var sessions = JournalSessions("");
        var names = sessions.Select(s => s.Character).Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        if (active != "") names.Add(active);
        if (profile.Builds != null) names.AddRange(profile.Builds.Keys);
        names = names.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        syncingJournalFilters = true;
        try
        {
            Continuity.JournalProgressCharacter.ItemsSource = names.Select(n => new Option(n, n)).ToList();
            if (journalProgressCharacter == "" || !names.Contains(journalProgressCharacter, StringComparer.OrdinalIgnoreCase))
                journalProgressCharacter = names.Contains(active, StringComparer.OrdinalIgnoreCase) ? active : names.FirstOrDefault() ?? "";
            Continuity.JournalProgressCharacter.SelectedValue = journalProgressCharacter;
        }
        finally { syncingJournalFilters = false; }

        var mine = JournalSessions(journalProgressCharacter)
            .OrderBy(s => s.StartedAt).ThenBy(s => s.LastSeenAt).ToList();
        // A manual fallback row has no log start and no campaign/Atlas/build-goal snapshot. It must
        // not hide the newest log-backed session or turn the snapshot timeline into fake deltas.
        var snapshots = mine.Where(JournalSnapshotBearing).ToList();
        var latest = (snapshots.Count > 0 ? snapshots : mine)
            .OrderByDescending(s => s.LastSeenAt).ThenByDescending(s => s.StartedAt).FirstOrDefault();
        int act = JournalProgressAct(journalProgressCharacter, latest);
        var done = latest?.CampaignDone ?? [];
        var (stepsDone, stepsTotal) = Campaign.Progress(act, done);
        var next = Campaign.NextStep(act, done, journalProgressCharacter == active ? game : null);
        int atlasTotal = Atlas.Groups.Sum(g => g.entries.Count);
        Continuity.JournalProgressCampaign.Text = latest == null
            ? "Campaign · no saved snapshot for this character yet."
            : $"Campaign · Act {act} · {stepsDone} of {stepsTotal} steps checked in the snapshot";
        Continuity.JournalProgressAtlas.Text = latest == null
            ? $"Atlas · {atlasTotal} milestones available; none checked yet."
            : $"Atlas · {latest.AtlasDone.Count} of {atlasTotal} milestones checked in the snapshot";
        Continuity.JournalProgressNext.Text = next == null
            ? (latest == null ? "Next objective: link a character in My build or play a session." : $"Next objective: every step in Act {act} is checked in this snapshot.")
            : $"Next: {next.title} · {next.zone} · {next.reward}";
        Continuity.JournalProgressStatus.Text =
            "Inferred suggestion from your checked steps; Ember does not detect quests, XP or Atlas completion. " +
            (latest == null ? "No session snapshot yet." : $"Snapshot from {latest.StartedAt:MMM d, HH:mm}.");

        var build = JournalBuild(journalProgressCharacter);
        var checklist = (build.Checklist ?? []).Where(g => !string.IsNullOrWhiteSpace(g.Text)).ToList();
        if (checklist.Count > 0)
        {
            int doneGoals = checklist.Count(g => g.Done);
            var nextGoal = checklist.FirstOrDefault(g => !g.Done);
            Continuity.JournalProgressGoals.Text = $"Build checklist · {doneGoals} of {checklist.Count} done" +
                (nextGoal == null ? " · all goals checked" : " · next: " + nextGoal.Text);
        }
        else if (latest != null && latest.BuildGoalsTotal > 0)
            Continuity.JournalProgressGoals.Text = $"Build checklist snapshot · {latest.BuildGoalsDone} of {latest.BuildGoalsTotal} done · no live checklist for this character";
        else
            Continuity.JournalProgressGoals.Text = "Build checklist · no goals yet. Add goals in My build.";

        Continuity.JournalProgressTimeline.Children.Clear();
        var deltas = JournalDeltas(snapshots.Count > 0 ? snapshots : mine).TakeLast(10).Reverse().ToList();
        if (deltas.Count == 0)
            Continuity.JournalProgressTimeline.Children.Add(JournalLine("No saved sessions for this character yet.", Palette.Muted));
        foreach (var delta in deltas)
        {
            string text = delta.Baseline
                ? "first saved snapshot · no earlier baseline"
                : $"{JournalSigned(delta.Campaign)} campaign · {JournalSigned(delta.Atlas)} atlas · {JournalSigned(delta.Goals)} build goals";
            var color = delta.Baseline || (delta.Campaign <= 0 && delta.Atlas <= 0 && delta.Goals <= 0) ? Palette.Muted
                : delta.Campaign < 0 || delta.Atlas < 0 || delta.Goals < 0 ? Palette.Warn : Palette.Gain;
            var card = new Border
            {
                Background = Palette.Field, BorderBrush = Palette.Seam, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 6, 9, 7), Margin = new Thickness(0, 3, 0, 3)
            };
            var stack = new StackPanel();
            stack.Children.Add(JournalLine($"{delta.At:MMM d · HH:mm}", Palette.Muted));
            stack.Children.Add(JournalLine(text, color));
            card.Child = stack;
            Continuity.JournalProgressTimeline.Children.Add(card);
        }
    }

    static string JournalSigned(int value) => value >= 0 ? "+" + value.ToString(CultureInfo.InvariantCulture) : value.ToString(CultureInfo.InvariantCulture);

    static bool JournalSnapshotBearing(LedgerSession session) =>
        session.LogSessionStart != default || session.CampaignDone.Count > 0 || session.AtlasDone.Count > 0 || session.BuildGoalsTotal > 0;

    int JournalProgressAct(string character, LedgerSession? latest)
    {
        // The live log only wins while it actually names an act/area; otherwise an empty log would
        // report Act 1 over the snapshot's evidence.
        if (character != "" && string.Equals(character, active, StringComparison.OrdinalIgnoreCase)
            && (!string.IsNullOrWhiteSpace(game.Act) || !string.IsNullOrWhiteSpace(game.Area)))
            return Campaign.MatchAct(game);
        var done = latest?.CampaignDone;
        if (done == null || done.Count == 0) return 1;
        var acts = Campaign.Acts.Where(a => a.steps.Any(s => done.Contains(s.id))).Select(a => a.act).ToList();
        return acts.Count == 0 ? 1 : acts.Max();
    }

    BuildData JournalBuild(string character)
    {
        if (character != "" && profile.Builds != null && profile.Builds.TryGetValue(character, out var build) && build != null) return build;
        if (string.Equals(character, active, StringComparison.OrdinalIgnoreCase)) return Current;
        return new BuildData(Goals: profile.Build);
    }

    /// Campaign/Atlas/build-goal change between consecutive saved snapshots, oldest first.
    public static JournalDelta[] JournalDeltas(IEnumerable<LedgerSession> sessions)
    {
        var ordered = (sessions ?? []).Where(s => s != null)
            .OrderBy(s => s.StartedAt).ThenBy(s => s.LastSeenAt).ToList();
        var deltas = new List<JournalDelta>();
        LedgerSession? previous = null;
        foreach (var session in ordered)
        {
            int campaign = session.CampaignDone?.Count ?? 0, atlas = session.AtlasDone?.Count ?? 0, goals = session.BuildGoalsDone;
            deltas.Add(new JournalDelta(session.StartedAt,
                campaign - (previous?.CampaignDone?.Count ?? 0),
                atlas - (previous?.AtlasDone?.Count ?? 0),
                goals - (previous?.BuildGoalsDone ?? 0),
                previous == null));
            previous = session;
        }
        return deltas.ToArray();
    }

    // ---------------------------------------------------------------- Export, import, clear

    void ExportJournal()
    {
        if (!ledger.Loaded) EnsureJournalLoaded();
        if (ledger.Store.Sessions.Count == 0) { Continuity.JournalHistoryActionStatus.Text = "No saved Journal history to export."; return; }
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Ember Journal (*.json)|*.json", FileName = "ember-journal.json" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, ledger.Export(DateTime.Now));
            Continuity.JournalHistoryActionStatus.Text = "Journal exported locally. It contains the same local history (character, maps, trades, checks, notes), and no seller names.";
        }
        catch (Exception ex)
        {
            Diagnostics.Write("Journal export", ex);
            Continuity.JournalHistoryActionStatus.Text = "Could not export the Journal.";
        }
    }

    void ImportJournal()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Ember Journal (*.json)|*.json" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            if (new FileInfo(dialog.FileName).Length > 16 * 1024 * 1024) { Continuity.JournalHistoryActionStatus.Text = "Import refused: the file is larger than 16 MB."; return; }
            string json = File.ReadAllText(dialog.FileName);
            var preview = ledger.PreviewImport(json);
            if (!preview.Ok) { Continuity.JournalHistoryActionStatus.Text = "Import refused: " + preview.Message; return; }
            var answer = MessageBox.Show(this, $"Replace the current Journal with {preview.Sessions} sessions, {preview.Trades} trades and {preview.Evaluations} evaluations?\n\nThe current ledger is backed up first.", "Import Journal", MessageBoxButton.YesNo);
            if (answer != MessageBoxResult.Yes) return;
            var result = ledger.Import(json, DateTime.Now);
            Continuity.JournalHistoryActionStatus.Text = result.Ok
                ? $"Journal imported: {result.Sessions} sessions, {result.Trades} trades, {result.Evaluations} evaluations."
                : "Import refused: " + result.Message;
            historyPage = 1; tradePage = 1;
            RenderJournalHistory();
        }
        catch (Exception ex)
        {
            Diagnostics.Write("Journal import", ex);
            Continuity.JournalHistoryActionStatus.Text = "Import refused: the file is not valid Journal JSON.";
        }
    }

    void ClearJournal(bool all)
    {
        if (ledger.ReadOnly) return;
        string scope = all ? "all characters" : string.IsNullOrWhiteSpace(journalHistoryCharacter) ? "" : journalHistoryCharacter;
        if (scope == "") { Continuity.JournalHistoryActionStatus.Text = "Choose one character in the filter before clearing that character."; return; }
        string action = all ? "Clear all" : "Clear character";
        if (journalClearArmed == action && DateTime.Now - journalClearArmedAt < TimeSpan.FromSeconds(6))
        {
            journalClearArmed = "";
            try
            {
                bool cleared = all ? ledger.ClearAll() : ledger.ClearCharacter(scope);
                if (cleared)
                {
                    Continuity.JournalHistoryActionStatus.Text = all ? "All saved Journal history cleared." : $"{scope} history cleared.";
                    sessionResetAt = DateTime.Now;
                    soldWhispers.Clear();
                    historyPage = 1; tradePage = 1;
                    if (Inspector.IsVisible) RenderInspector();
                    RenderJournalHistory();
                }
                else Continuity.JournalHistoryActionStatus.Text = "Could not clear the Journal. " + ledger.FilePath;
            }
            catch (Exception ex)
            {
                Diagnostics.Write("Journal clear", ex);
                Continuity.JournalHistoryActionStatus.Text = "Could not clear the Journal. " + ledger.FilePath;
            }
            return;
        }
        journalClearArmed = action;
        journalClearArmedAt = DateTime.Now;
        Continuity.JournalHistoryActionStatus.Text = $"Click {action} again within a few seconds to delete {(all ? "every character's" : scope + "'s")} saved Journal history. This cannot be undone.";
    }

    static TextBlock JournalLine(string text, Brush color, FontWeight? weight = null, Thickness? margin = null)
    {
        var block = Theme.Sized(new TextBlock
        {
            Text = text,
            Foreground = color,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 18,
            FontWeight = weight ?? FontWeights.Normal,
            Margin = margin ?? new Thickness(0)
        }, "SmallSize");
        Typography.SetNumeralAlignment(block, FontNumeralAlignment.Tabular);
        return block;
    }
}
