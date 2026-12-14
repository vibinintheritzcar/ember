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
        rail = [NavChat, ToolsButton, NavStash, ChatLog, Inspect, BuildBadge, NavSettings];
        NavChat.Click += (s, e) => { if (Chat.Visibility != Visibility.Visible) Cancel(s, e); };
        ToolsButton.Click += (s, e) => Go(ShowTools, 0);
        NavStash.Click += (s, e) => Go(ShowTools, 3);
        ChatLog.Click += (s, e) => Go(ShowHistory);
        Inspect.Click += (s, e) => Go(InspectContext);
        BuildBadge.Click += EditBuild;
        NavSettings.Click += Settings;
        HelpButton.Click += ToggleHelp; CloseHelp.Click += ToggleHelp; StartTourButton.Click += (_, _) => StartTour();
        TourNext.Click += TourAdvance; TourBack.Click += TourPrevious; TourSkip.Click += TourDismiss; TourBrowseLog.Click += TourBrowse;
        MinimizeButton.Click += Minimize;
        HideButton.Click += Quit;
        Plus.Click += NewChat; ChatHistoryButton.Click += ShowHistory;
        foreach (var view in new FrameworkElement[] { Chat, Library, Toolkit, Inspector, Editor, Options, StashPage })
            DependencyPropertyDescriptor.FromProperty(VisibilityProperty, typeof(UIElement)).AddValueChanged(view, (_, _) => SyncRail());
        SyncRail();

        // Chat
        Setup.Click += Settings;
        RemoveShotButton.Click += RemoveShot;
        Attach.Click += AddItem;
        ShotButton.Click += ChooseImage;
        Send.Click += Submit;
        Input.TextChanged += Typing;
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
        CampaignActBox.SelectionChanged += CampaignActChanged;
        PermanentOnly.Checked += (_, _) => DrawCampaign(); PermanentOnly.Unchecked += (_, _) => DrawCampaign();
        AtlasGroupBox.SelectionChanged += (_, _) => DrawAtlas();
        AtlasExpander.Expanded += (_, _) => DrawAtlas();
        WhispersExpander.Expanded += (_, _) => DrawWhispers();
        ResetSessionButton.Click += (_, _) =>
        {
            sessionResetAt = DateTime.Now;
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
        CloseSettings.Click += Cancel; SaveSettings.Click += Save; KeyLink.Click += GetKey; BrowseButton.Click += Browse;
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
        var on = new[] { Shown(Chat), Shown(Toolkit) && !stash, stash, Shown(Library), Shown(Inspector), Shown(Editor), Shown(Options) };
        for (int i = 0; i < rail.Length; i++) rail[i].Tag = on[i] ? "on" : null;
    }
    /// Ctrl+1 to Ctrl+7 select rail items, so every panel is reachable from the keyboard.
    bool RailKey(KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control || e.Key < Key.D1 || e.Key > Key.D7) return false;
        var target = rail[e.Key - Key.D1];
        if (target.IsEnabled) target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        return e.Handled = true;
    }
    /// Controls now live inside panel views with their own name scopes; look there too.
    public new object? FindName(string name) =>
        base.FindName(name) ?? new FrameworkElement[] { Chat, Library, Toolkit, Inspector, Editor, Options }.Select(v => v.FindName(name)).FirstOrDefault(x => x != null);
}
