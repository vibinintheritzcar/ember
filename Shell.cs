using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
namespace Ember;

/// The shell: icon rail navigation, event wiring for the panel views, keyboard panel switching.
public partial class MainWindow
{
    Button[] rail = [];
    void WireViews()
    {
        CraftToCompare.Click += (_, _) => SelectPage(0); StashToCompare.Click += (_, _) => SelectPage(0);
        Back.Click += AskArea;
        // Rail
        rail = [NavChat, ToolsButton, NavStash, ChatLog, Inspect, BuildBadge, NavSettings, NavContinuity];
        NavChat.Click += (s, e) => { if (Chat.Visibility != Visibility.Visible) Cancel(s, e); };
        ToolsButton.Click += (s, e) => Go(ShowTools, 0);
        NavStash.Click += (s, e) => Go(ShowTools, 3);
        ChatLog.Click += (s, e) => Go(ShowHistory);
        Inspect.Click += (s, e) => Go(InspectContext);
        BuildBadge.Click += (s, e) => { if (Editor.IsVisible) return; Go(EditBuild); };
        NavSettings.Click += (s, e) => { if (Options.IsVisible) return; Go(Settings); };
        NavContinuity.Click += (s, e) => Go(OpenContinuity);
        HelpButton.Click += ToggleHelp; CloseHelp.Click += ToggleHelp; StartTourButton.Click += (_, _) => StartTour();
        TourNext.Click += TourAdvance; TourBack.Click += TourPrevious; TourSkip.Click += TourDismiss; TourBrowseLog.Click += TourBrowse;
        MinimizeButton.Click += Minimize;
        HideButton.Click += Quit;
        Plus.Click += NewChat; ChatHistoryButton.Click += ShowHistory;
        foreach (var view in new FrameworkElement[] { Chat, Library, Toolkit, Inspector, Editor, Options, Continuity, StashPage })
            DependencyPropertyDescriptor.FromProperty(VisibilityProperty, typeof(UIElement)).AddValueChanged(view, (_, _) => SyncRail());
        // Opening Settings from the tray bypasses Go(); never leave the Journal underneath it.
        DependencyPropertyDescriptor.FromProperty(VisibilityProperty, typeof(UIElement)).AddValueChanged(Options, (_, _) => { if (Options.Visibility == Visibility.Visible) Continuity.Visibility = Visibility.Collapsed; });
        Continuity.SizeChanged += (_, _) => LayoutJournalTabs();
        SyncRail();

        // Journal
        foreach (var (tab, i) in new[] { Continuity.JournalTab0, Continuity.JournalTab1, Continuity.JournalTab2, Continuity.JournalTab3 }.Select((t, i) => (t, i)))
            tab.Click += (_, _) => SelectJournalTab(i);
        Continuity.JournalCopyRecap.Click += (_, _) => CopyJournalRecap();
        Continuity.JournalSaveNote.Click += (_, _) => SaveJournalNote();
        Continuity.JournalEndSession.Click += (_, _) => AskEndJournalSession();
        Continuity.JournalOpenContext.Click += (_, _) => Go(InspectContext);
        Continuity.JournalOffSettings.Click += (_, _) => Go(Settings);
        Continuity.JournalHistoryFilter.SelectionChanged += JournalHistoryFilterChanged;
        Continuity.JournalHistoryLeague.SelectionChanged += JournalHistoryFilterChanged;
        Continuity.JournalLoadOlder.Click += (_, _) => { historyPage++; RenderJournalHistory(); };
        Continuity.JournalExport.Click += (_, _) => ExportJournal();
        Continuity.JournalImport.Click += (_, _) => ImportJournal();
        Continuity.JournalClear.Click += (_, _) => ClearJournal(all: true);
        Continuity.JournalClearCharacter.Click += (_, _) => ClearJournal(all: false);
        foreach (var box in new[] { Continuity.JournalTradeFilterLeague, Continuity.JournalTradeFilterStatus, Continuity.JournalTradeFilterDirection, Continuity.JournalTradeFilterCharacter })
            box.SelectionChanged += JournalTradeFilterChanged;
        Continuity.JournalTradeLoadMore.Click += (_, _) => { tradePage++; RenderJournalTrades(); };
        Continuity.JournalTradeEditSave.Click += (_, _) => SaveTradeActual();
        Continuity.JournalTradeEditCancel.Click += (_, _) => CloseTradeEditor();
        Continuity.JournalAddButton.Click += (_, _) => AddManualTrade();
        Continuity.JournalAddOpen.Click += (_, _) => { Continuity.JournalAddExpander.IsExpanded = true; Continuity.JournalAddExpander.BringIntoView(); };
        Continuity.JournalProgressCharacter.SelectionChanged += JournalProgressCharacterChanged;
        Continuity.JournalOpenCampaign.Click += (_, _) => Go(InspectContext);
        Continuity.JournalOpenBuild.Click += (_, _) => Go(EditBuild);

        // Chat
        Setup.Click += Settings;
        RemoveShotButton.Click += RemoveShot;
        Attach.Click += AddItem;
        ShotButton.Click += ChooseImage;
        Send.Click += Submit;
        Input.TextChanged += Typing;
        Input.GotKeyboardFocus += (_, _) => Composer.BorderBrush = Palette.Amber;
        Input.LostKeyboardFocus += (_, _) => Composer.BorderBrush = Palette.Edge;
        Input.PreviewKeyDown += Enter;
        foreach (var prompt in new[] { PromptMods, PromptBuild, PromptArea }) prompt.Click += Suggest;

        // History
        Search.TextChanged += FilterHistory;
        AllCharacters.Checked += ReloadHistory; AllCharacters.Unchecked += ReloadHistory;

        // Workbench
        WorkbenchShot.Click += ChooseImage;
        foreach (var (tab, i) in new[] { Tab0, Tab1, Tab2, Tab3 }.Select((t, i) => (t, i))) tab.Click += (_, _) => SelectPage(i);
        PasteLeft.Click += PasteItem; PasteRight.Click += PasteItem; ClearSecond.Click += RemoveSecond;
        foreach (var b in new[] { CompareAction, ModAction, CraftAction, MarketAction }) b.Click += Prepare;
        SaveA.Click += SaveSlot; SaveRing.Click += SaveSlot;
        PriceButton.Click += Price; TradeLeague.SelectionChanged += TradeChanged; OpenSearch.Click += OpenTrade; LiveButton.Click += CheckLive; BaseButton.Click += FindBases;
        RateSearch.TextChanged += FilterRates; RatesExpander.Expanded += (_, _) => EnsureRates();
        SplitInput.TextChanged += (_, _) => UpdateSplit(); CopySplitButton.Click += CopySplit;
        SaveSearchButton.Click += SaveCurrentSearch; SearchName.TextChanged += (_, _) => SearchNameHint.Visibility = Shown(SearchName.Text == "");
        ResetHazards.Click += (_, _) => { gearStore.MutedHazards.Clear(); Commit(gearStore, gearPath); DrawItems(); };
        RegexMode.ItemsSource = new[] { new Option("waystone", "Waystone safety (exclude)"), new Option("juice", "Waystone juice (highlight)"), new Option("vendor", "Vendor gear (highlight)") };
        RegexMode.SelectedIndex = 0;
        RegexMode.SelectionChanged += (_, _) => { if (!loadingRegexPreset) DrawRegexOptions(); };
        RegexExpander.Expanded += (_, _) => { if (RegexOptions.Children.Count == 0) DrawRegexOptions(); DrawRegexPresets(); };
        RegexCustom.TextChanged += (_, _) => { RegexCustomHint.Visibility = Shown(RegexCustom.Text == ""); UpdateRegexOutput(); };
        RegexPresetName.TextChanged += (_, _) => RegexPresetNameHint.Visibility = Shown(RegexPresetName.Text == "");
        SaveRegexPreset.Click += SaveCurrentRegexPreset;
        CopyRegex.Click += CopyGeneratedRegex;
        AnointSearch.TextChanged += (_, _) => { AnointSearchHint.Visibility = Shown(AnointSearch.Text == ""); DrawAnoints(); };
        AnointExpander.Expanded += (_, _) => { DrawAnoints(); UpdateSpirit(); EnsureAnointPrices(); };
        RuneKind.ItemsSource = new[] { "All", "Rune", "Soul Core" }.Select(x => new Option(x, x));
        RuneKind.SelectedIndex = 0;
        RuneKind.SelectionChanged += (_, _) => DrawRunes();
        RuneSearch.TextChanged += (_, _) => { RuneSearchHint.Visibility = Shown(RuneSearch.Text == ""); DrawRunes(); };
        RunesExpander.Expanded += (_, _) => { DrawRunes(); EnsureRunePrices(); };
        OmenKind.ItemsSource = new[] { "All", "Omen", "Essence" }.Select(x => new Option(x, x));
        OmenKind.SelectedIndex = 0;
        OmenKind.SelectionChanged += (_, _) => DrawOmens();
        OmenSearch.TextChanged += (_, _) => { OmenSearchHint.Visibility = Shown(OmenSearch.Text == ""); DrawOmens(); };
        OmensExpander.Expanded += (_, _) => { DrawOmens(); EnsureOmenPrices(); };
        CompareQuality20.Checked += (_, _) => DrawItems();
        CompareQuality20.Unchecked += (_, _) => DrawItems();
        SpiritMax.TextChanged += (_, _) => UpdateSpirit(); SpiritCosts.TextChanged += (_, _) => UpdateSpirit();
        BaseRarity.ItemsSource = new[] { "Normal", "Magic", "Either" }.Select(x => new Option(x, x)); BaseRarity.SelectedIndex = 0;
        ReviewPrice.Click += ReadImage; ReviewStacks.Click += ReadImage;
        EstimateButton.Click += EstimateRare;
        ManualValue.TextChanged += (_, _) => ManualValueHint.Visibility = Shown(ManualValue.Text == "");
        AddStash.Click += AddHolding; AddStacks.Click += BulkStacks; SnapshotButton.Click += Reprice;
        TallyAdd.Click += AddTallyItems; TallyClear.Click += ClearTally; TallyCopy.Click += CopyTally; TallyToStash.Click += CommitTallyToStash;
        Watch(Quote, QuoteCard); Watch(Delta, DeltaCard); Watch(EstimateLabel, EstimateCard); Watch(TradePendingText, TradePending);

        // Context
        EditBuildButton.Click += EditBuild; TogglePayload.Click += ShowPayload;
        CopyRecap.Click += CopySessionRecap; Inspector.OpenJournal.Click += (s, e) => Go(OpenContinuity);
        CampaignActBox.SelectionChanged += CampaignActChanged;
        PermanentOnly.Checked += (_, _) => DrawCampaign(); PermanentOnly.Unchecked += (_, _) => DrawCampaign();
        AtlasGroupBox.SelectionChanged += (_, _) => DrawAtlas();
        AtlasExpander.Expanded += (_, _) => DrawAtlas();
        WhispersExpander.Expanded += (_, _) => DrawWhispers();
        SessionHistoryExpander.Expanded += (_, _) => DrawSessionHistory();
        ExportSessions.Click += ExportSessionHistory; ClearSessions.Click += ClearSessionHistory;
        ResetSessionButton.Click += (_, _) =>
        {
            sessionResetAt = DateTime.Now;
            ledger.CloseCurrent(LedgerOwner(), EndedReason.UserEnded, sessionResetAt.Value);
            soldWhispers.Clear();
            RenderInspector();
            if (WhispersExpander.IsExpanded) DrawWhispers();
            UpdateMiniTimer();
        };

        // Build
        Discard.Click += Cancel; SaveProfile.Click += SaveBuild; AddProfileButton.Click += AddProfile; Profiles.SelectionChanged += SwitchDraft;
        OpenGuideButton.Click += OpenBuildGuide; FetchGuideButton.Click += FetchGuideInfo;
        ApplyImportButton.Click += ApplySnippetImport;
        AddGoalButton.Click += AddGoal;
        NewGoalInput.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { AddGoal(NewGoalInput, new RoutedEventArgs()); e.Handled = true; } };
        foreach (var box in new[] { FireResInput, ColdResInput, LightResInput, ChaosResInput, SpiritUsedInput, SpiritMaxInput })
            box.TextChanged += (_, _) => TrackerInputChanged();

        // Settings
        CloseSettings.Click += Cancel; SaveSettings.Click += Save; KeyLink.Click += GetKey; BrowseButton.Click += Browse; ResetHotkeys.Click += ResetHotkeyDefaults;
        ExportProfile.Click += ExportBundle; ImportProfile.Click += ImportBundle;
        CheckUpdatesButton.Click += CheckForUpdates;
        VisionOnly.Checked += FilterVision; VisionOnly.Unchecked += FilterVision;
        foreach (var k in new[] { ToggleKey, CaptureKey, ItemKey, PassKey, PriceKey }) k.TextChanged += (_, _) => UpdateHotkeyStatus();
        ModelSearch.TextChanged += SearchModels; ModelSearch.PreviewKeyDown += ModelKeys; Model.SelectionChanged += ModelPicked; Model.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler(StarModel));
    }
    /// A label card only shows when it has something to say.
    /// Context's primary action: return to chat with the area question ready to send.
    void AskArea(object s, RoutedEventArgs e)
    {
        Cancel(s, e);
        if (Input.Text.Trim() == "") Input.Text = "What should I do in this area?";
        Input.Focus(); Input.CaretIndex = Input.Text.Length;
    }
    static void Watch(TextBlock text, FrameworkElement card) =>
        DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock)).AddValueChanged(text, (_, _) =>
            card.Visibility = string.IsNullOrWhiteSpace(text.Text) ? Visibility.Collapsed : Visibility.Visible);
    /// Rail navigation: leave the current panel (as Cancel does), then open the target.
    void Go(RoutedEventHandler open, int page = -1)
    {
        if (pending != null) { Warn("Stop the current request before switching panels."); return; }
        if (Chat.Visibility != Visibility.Visible) Cancel(this, new());
        open(this, new());
        if (page >= 0 && Toolkit.Visibility == Visibility.Visible) SelectPage(page);
    }
    void SyncRail()
    {
        if (rail.Length == 0) return;
        bool Shown(UIElement e) => e.Visibility == Visibility.Visible;
        bool stash = Shown(Toolkit) && Shown(StashPage);
        var on = new[] { Shown(Chat), Shown(Toolkit) && !stash, stash, Shown(Library), Shown(Inspector), Shown(Editor), Shown(Options), Shown(Continuity) };
        for (int i = 0; i < rail.Length; i++) rail[i].Tag = on[i] ? "on" : null;
    }
    /// Ctrl+1 to Ctrl+8 select rail items, so every panel is reachable from the keyboard.
    public static int? RailIndex(ModifierKeys modifiers, Key key) =>
        modifiers == ModifierKeys.Control && key >= Key.D1 && key <= Key.D8 ? (int)key - (int)Key.D1 : null;
    bool RailKey(KeyEventArgs e)
    {
        if (RailIndex(Keyboard.Modifiers, e.Key) is not int index || index >= rail.Length) return false;
        var target = rail[index];
        if (target.IsEnabled) target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return e.Handled = true;
    }
    /// Controls now live inside panel views with their own name scopes; look there too.
    public new object? FindName(string name) =>
        base.FindName(name) ?? new FrameworkElement[] { Chat, Library, Toolkit, Inspector, Editor, Options, Continuity }.Select(v => v.FindName(name)).FirstOrDefault(x => x != null);
}
