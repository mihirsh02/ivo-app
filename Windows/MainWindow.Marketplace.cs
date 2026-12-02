using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Ivo;

public partial class MainWindow
{
    string marketplaceQuery = "";
    string marketplaceCategory = "All";
    bool marketplaceInstalledView;
    bool marketplaceFiltersOpen;
    bool marketplaceModelUi;
    string marketplaceModelSource = "All";
    bool marketplaceApplied = true;
    bool marketplaceHasPendingCapabilities;
    HashSet<string> marketplaceCapabilities = new(StringComparer.OrdinalIgnoreCase);
    HashSet<string> marketplaceAppliedCapabilities = new(StringComparer.OrdinalIgnoreCase);
    string marketplaceSort = "Best match for this device";
    HardwareSnapshot? marketplaceHardware;

    static readonly string[] MarketplaceModelCapabilities =
    [
        "Chat & Reasoning", "Coding", "Image Generation", "Image Editing", "Vision", "Audio Understanding",
        "Speech Generation", "Audio Generation", "Video Generation", "Video Understanding", "Embeddings", "Reranking", "Multimodal"
    ];

    static readonly string[] MarketplaceSortOptions =
    [
        "Best match for this device", "Recommended / Relevance", "Smallest download", "Lowest memory requirement",
        "Fastest (Ivo estimate)", "Name (A–Z)"
    ];

    static readonly (string Name, string Icon, CapabilityKind? Kind)[] MarketplaceCategoryOptions =
    [
        ("All", "✦", null), ("AI Models", "🧠", CapabilityKind.Model), ("Voice", "〰", CapabilityKind.Voice),
        ("Plugins", "🧩", CapabilityKind.Plugin), ("MCP & APIs", "🔌", CapabilityKind.McpServer),
        ("Agents", "🤖", CapabilityKind.Agent), ("Workflows", "⌘", CapabilityKind.Utility), ("CLI Tools", "›_", CapabilityKind.CliTool),
    ];

    void MarketplaceHardwareScan_Click(object sender, RoutedEventArgs e)
    {
        marketplaceHardware = HardwareCompatibility.Scan(refresh: true);
        MarketplaceHardwareSummary.Text = $"Available memory {marketplaceHardware.TotalMemoryBytes / 1024d / 1024 / 1024:0.#} GB  ·  {marketplaceHardware.LogicalCores} CPU cores  ·  free disk {marketplaceHardware.AvailableDiskBytes / 1024d / 1024 / 1024:0.#} GB  ·  " +
            (marketplaceHardware.HasKnownGpu ? $"GPU {marketplaceHardware.GpuName}" : "GPU not verified");
        DrawMarketplace();
    }

    void DrawMarketplace()
    {
        if (MarketplaceModeCards == null || MarketplaceResults == null) return;
        DrawMarketplaceModes();
        DrawMarketplaceCategories();
        MarketplaceViewBadge.Text = marketplaceInstalledView ? "Installed" : "Discover";
        marketplaceModelUi = marketplaceCategory == "AI Models" && !marketplaceInstalledView;
        MarketplaceGenericNavigation.Visibility = marketplaceModelUi ? Visibility.Collapsed : Visibility.Visible;
        MarketplaceModelBrowser.Visibility = marketplaceModelUi ? Visibility.Visible : Visibility.Collapsed;
        if (marketplaceModelUi) DrawMarketplaceModelControls();

        var catalog = CapabilityCatalog.Build(S);
        IEnumerable<CapabilityItem> shown = catalog.Where(x => x.Installed == marketplaceInstalledView);
        if (marketplaceCategory != "All")
        {
            var category = MarketplaceCategoryOptions.First(x => x.Name == marketplaceCategory);
            shown = category.Name == "MCP & APIs"
                ? shown.Where(x => x.Kind is CapabilityKind.McpServer or CapabilityKind.Integration)
                : category.Name == "Workflows"
                    ? shown.Where(x => x.Kind == CapabilityKind.Utility)
                    : category.Kind.HasValue ? shown.Where(x => x.Kind == category.Kind.Value) : shown;
        }
        if (marketplaceModelUi)
        {
            shown = shown.Where(x => x.Kind == CapabilityKind.Model && !x.Id.StartsWith("category:model-", StringComparison.Ordinal));
            shown = marketplaceModelSource switch
            {
                "Local" => shown.Where(x => x.Local),
                "Cloud" => shown.Where(x => !x.Local),
                _ => shown
            };
            var capabilities = marketplaceApplied ? marketplaceAppliedCapabilities : marketplaceCapabilities;
            if (capabilities.Count > 0)
                shown = shown.Where(x => CapabilityCatalog.MatchesCapabilities(x, capabilities));
            if (MarketplaceCompatibleOnly?.IsChecked == true)
                shown = shown.Where(IsVerifiedCompatible);
        }
        if (!string.IsNullOrWhiteSpace(marketplaceQuery))
        {
            var q = marketplaceQuery.Trim();
            shown = shown.Where(x => $"{x.Name} {x.Description} {x.Publisher} {string.Join(' ', x.Capabilities ?? [])}".Contains(q, StringComparison.OrdinalIgnoreCase));
        }
        if (MarketplaceLocalOnly?.IsChecked == true)
            shown = shown.Where(x => x.Id.StartsWith("ivo-model:", StringComparison.Ordinal)
                || x.Id.StartsWith("voice-pack:", StringComparison.Ordinal)
                || x.Publisher.Contains("local", StringComparison.OrdinalIgnoreCase));
        var matched = shown.ToList();
        var items = marketplaceModelUi ? SortModelItems(matched) : matched
            .OrderByDescending(x => x.Id.StartsWith("ivo-model:", StringComparison.Ordinal) || x.Id.StartsWith("voice-pack:", StringComparison.Ordinal))
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
        MarketplaceResultsTitle.Text = marketplaceInstalledView ? "Installed resources" : "Featured resources";
        MarketplaceResultsCount.Text = items.Count == 0 ? "" : $"{items.Count} resource{(items.Count == 1 ? "" : "s")}";
        if (MarketplaceModelResultsCount != null) MarketplaceModelResultsCount.Text = $"{items.Count} available";
        MarketplaceResults.Children.Clear();
        if (items.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = marketplaceInstalledView
                    ? "Nothing installed in this category yet. Switch to Discover to browse what Ivo supports."
                    : "No matches here yet. Try another category or search, or check Installed for resources already set up.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 18, 4, 24), FontSize = 13
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            MarketplaceResults.Children.Add(empty);
            return;
        }

        foreach (var item in items) MarketplaceResults.Children.Add(MarketplaceResourceCard(item));
        MarketplaceFiltersPanel.Visibility = !marketplaceModelUi && marketplaceFiltersOpen ? Visibility.Visible : Visibility.Collapsed;
        MarketplaceModelFilters.Visibility = marketplaceModelUi && marketplaceFiltersOpen ? Visibility.Visible : Visibility.Collapsed;
    }

    void DrawMarketplaceModelControls()
    {
        MarketplaceSourceChoices.Children.Clear();
        AddSource("All", "Local + Cloud", "☷", 0);
        AddSource("Local", "Offline models", "▣", 1);
        AddSource("Cloud", "Online models", "☁", 2);
        MarketplaceCapabilityChoices.Children.Clear();
        foreach (var capability in MarketplaceModelCapabilities)
        {
            var check = new ToggleButton
            {
                Content = capability,
                IsChecked = marketplaceCapabilities.Contains(capability),
                Margin = new Thickness(0, 0, 6, 5),
                Padding = new Thickness(7, 4, 7, 4),
                Background = (Brush)FindResource("InputBg"),
                BorderBrush = (Brush)FindResource("GlassStroke"),
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Style = null,
                ToolTip = "Select this capability, then Apply selection to update the results."
            };
            check.Checked += MarketplaceCapability_Changed;
            check.Unchecked += MarketplaceCapability_Changed;
            MarketplaceCapabilityChoices.Children.Add(check);
        }
        MarketplaceCapabilityCount.Text = marketplaceHasPendingCapabilities
            ? $"{marketplaceCapabilities.Count} selected · Apply to update"
            : $"{marketplaceAppliedCapabilities.Count} selected";
        MarketplaceRefineCount.Text = $"{(MarketplaceCompatibleOnly?.IsChecked == true ? 1 : 0)} filter{(MarketplaceCompatibleOnly?.IsChecked == true ? "" : "s")}";
        if (MarketplaceSort.Items.Count == 0)
        {
            foreach (var option in MarketplaceSortOptions) MarketplaceSort.Items.Add(option);
        }
        MarketplaceSort.SelectedItem = marketplaceSort;
        MarketplaceSelectionSummary.Text = $"{marketplaceModelSource} · {marketplaceAppliedCapabilities.Count} applied capabilities · Sort: {marketplaceSort}";

        void AddSource(string source, string description, string icon, int column)
        {
            var stack = new StackPanel();
            var glyph = new TextBlock { Text = icon, FontSize = 15, Margin = new Thickness(0, 0, 0, 3) };
            glyph.SetResourceReference(TextBlock.ForegroundProperty, "AccentGrad");
            var title = new TextBlock { Text = source, FontWeight = FontWeights.SemiBold, FontSize = 13 };
            title.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            var hint = new TextBlock { Text = description, FontSize = 10.5, Margin = new Thickness(0, 2, 0, 0) };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            stack.Children.Add(glyph); stack.Children.Add(title); stack.Children.Add(hint);
            var selected = marketplaceModelSource == source;
            var button = new Button
            {
                Content = stack, HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(10, 7, 8, 7), Margin = new Thickness(0, 0, column < 2 ? 6 : 0, 0), MinHeight = 66,
                Background = (Brush)FindResource(selected ? "Glass" : "InputBg"),
                BorderBrush = (Brush)FindResource(selected ? "AccentGrad" : "GlassStroke"),
                BorderThickness = new Thickness(1)
            };
            Grid.SetColumn(button, column);
            button.Click += (_, _) => { marketplaceModelSource = source; DrawMarketplace(); };
            MarketplaceSourceChoices.Children.Add(button);
        }
    }

    bool IsVerifiedCompatible(CapabilityItem item)
    {
        if (!item.Local) return true; // Cloud models do not consume this device's model RAM or disk.
        if (marketplaceHardware is null) return false;
        if (!item.Id.StartsWith("ivo-model:", StringComparison.Ordinal)) return false;
        var offer = IvoModel.Catalog.FirstOrDefault(x => item.Id == $"ivo-model:{x.File}");
        if (offer is null) return false;
        var estimate = new ModelRequirements(
            (long)(offer.MemoryGb * 1024 * 1024 * 1024),
            (long)(offer.SizeMb * 1024 * 1024));
        return HardwareCompatibility.Evaluate(marketplaceHardware, estimate).Compatible;
    }

    List<CapabilityItem> SortModelItems(List<CapabilityItem> items)
    {
        IvoModel.Offer? Offer(CapabilityItem item) => item.Id.StartsWith("ivo-model:", StringComparison.Ordinal)
            ? IvoModel.Catalog.FirstOrDefault(x => item.Id == $"ivo-model:{x.File}") : null;
        return marketplaceSort switch
        {
            "Name (A–Z)" => items.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            "Smallest download" => items.OrderBy(x => Offer(x)?.SizeMb ?? double.MaxValue).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            "Lowest memory requirement" => items.OrderBy(x => Offer(x)?.MemoryGb ?? double.MaxValue).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            "Fastest (Ivo estimate)" => items.OrderBy(x => Offer(x)?.Cores ?? int.MaxValue).ThenBy(x => Offer(x)?.MemoryGb ?? double.MaxValue).ToList(),
            "Recommended / Relevance" when marketplaceQuery.Trim().Length > 0 => items
                .OrderByDescending(x => x.Name.Contains(marketplaceQuery.Trim(), StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => items.OrderByDescending(x => x.Local).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList()
        };
    }

    void MarketplaceCapability_Changed(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton toggle || toggle.Content is not string capability) return;
        if (toggle.IsChecked == true) marketplaceCapabilities.Add(capability);
        else marketplaceCapabilities.Remove(capability);
        marketplaceHasPendingCapabilities = true;
        if (section == "marketplace") DrawMarketplace();
    }

    void MarketplaceApply_Click(object sender, RoutedEventArgs e)
    {
        marketplaceAppliedCapabilities = new HashSet<string>(marketplaceCapabilities, StringComparer.OrdinalIgnoreCase);
        marketplaceApplied = true;
        marketplaceHasPendingCapabilities = false;
        DrawMarketplace();
    }

    void MarketplaceReset_Click(object sender, RoutedEventArgs e)
    {
        marketplaceModelSource = "All";
        marketplaceCapabilities.Clear();
        marketplaceAppliedCapabilities.Clear();
        marketplaceApplied = true;
        marketplaceHasPendingCapabilities = false;
        marketplaceSort = MarketplaceSortOptions[0];
        if (MarketplaceCompatibleOnly != null) MarketplaceCompatibleOnly.IsChecked = false;
        marketplaceFiltersOpen = false;
        DrawMarketplace();
    }

    void MarketplaceSort_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (MarketplaceSort?.SelectedItem is not string selected || selected == marketplaceSort) return;
        marketplaceSort = selected;
        if (section == "marketplace") DrawMarketplace();
    }

    void DrawMarketplaceModes()
    {
        MarketplaceModeCards.Children.Clear();
        AddMode("◉", "Discover", "Explore models, voices, tools and integrations", installed: false);
        AddMode("⬡", "Installed", "Manage resources already set up in Ivo", installed: true);

        void AddMode(string icon, string title, string subtitle, bool installed)
        {
            var body = new StackPanel();
            var glyph = new TextBlock { Text = icon, FontSize = 16, Margin = new Thickness(0, 0, 0, 4) };
            glyph.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            var name = new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 15 };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            var hint = new TextBlock { Text = subtitle, FontSize = 12, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            body.Children.Add(glyph);
            body.Children.Add(name);
            body.Children.Add(hint);
            var button = new Button
            {
                Content = body,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, installed ? 0 : 8, 0),
                Padding = new Thickness(14, 10, 14, 10),
                MinHeight = 80,
                BorderThickness = new Thickness(0),
                Background = (Brush)FindResource(installed == marketplaceInstalledView ? "Glass" : "InputBg"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
            };
            var tileTemplate = new ControlTemplate(typeof(Button));
            var tileBorder = new FrameworkElementFactory(typeof(Border));
            tileBorder.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            tileBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
            tileBorder.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            tileBorder.SetValue(Border.BorderThicknessProperty, new Thickness(installed == marketplaceInstalledView ? 1 : 0));
            tileBorder.SetValue(Border.BorderBrushProperty, (Brush)FindResource(installed == marketplaceInstalledView ? "AccentGrad" : "GlassStroke"));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            tileBorder.AppendChild(presenter);
            tileTemplate.VisualTree = tileBorder;
            button.Template = tileTemplate;
            Grid.SetColumn(button, installed ? 1 : 0);
            button.Click += (_, _) => { marketplaceInstalledView = installed; DrawMarketplace(); };
            MarketplaceModeCards.Children.Add(button);
        }
    }

    void DrawMarketplaceCategories()
    {
        MarketplaceCategoriesPanel.Children.Clear();
        foreach (var category in MarketplaceCategoryOptions)
        {
            var selected = marketplaceCategory == category.Name;
            var button = new Button
            {
                Content = $"{category.Icon}  {category.Name}", Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 6, 6),
                FontSize = 12, BorderThickness = new Thickness(1),
            };
            button.SetResourceReference(Control.BackgroundProperty, selected ? "SegmentOn" : "InputBg");
            button.SetResourceReference(Control.BorderBrushProperty, selected ? "AccentGrad" : "GlassStroke");
            button.Click += (_, _) => { marketplaceCategory = category.Name; DrawMarketplace(); };
            MarketplaceCategoriesPanel.Children.Add(button);
        }
    }

    FrameworkElement MarketplaceResourceCard(CapabilityItem item)
    {
        var icon = item.Kind switch
        {
            CapabilityKind.Model => "🧠", CapabilityKind.Voice => "〰", CapabilityKind.Plugin => "🧩",
            CapabilityKind.Integration or CapabilityKind.McpServer => "🔌", CapabilityKind.Agent => "🤖",
            CapabilityKind.CliTool => "›_", CapabilityKind.Utility => "⌘", CapabilityKind.Skill => "✦", _ => "◈"
        };
        var iconTile = new Border
        {
            Child = new TextBlock { Text = icon, FontSize = 25, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            Width = 58, Height = 58, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 12, 0)
        };
        iconTile.SetResourceReference(Border.BackgroundProperty, "Glass");
        var name = new TextBlock { Text = item.Name, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxHeight = 38 };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        var publisher = new TextBlock { Text = item.Publisher, FontSize = 11, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        publisher.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
        var titleBody = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        titleBody.Children.Add(name);
        titleBody.Children.Add(publisher);
        var statusText = item.Installed
            ? item.Enabled ? "Installed · ready" : "Installed · disabled"
            : item.Id.StartsWith("ivo-model:", StringComparison.Ordinal) ? "Downloadable · local"
            : item.Id.StartsWith("voice-pack:", StringComparison.Ordinal) ? "Offline voice pack · downloadable"
            : item.Id.StartsWith("category:", StringComparison.Ordinal) ? "Category · provider support varies"
            : item.Id.StartsWith("guide:", StringComparison.Ordinal) ? "Available in Ivo · setup required"
            : "Connect in Ivo";
        var status = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        status.SetResourceReference(Border.BackgroundProperty, item.Installed ? "SegmentOn" : "Glass");
        var statusLabel = new TextBlock { Text = statusText, FontSize = 10.5 };
        statusLabel.SetResourceReference(TextBlock.ForegroundProperty, item.Installed ? "Fg" : "Dim");
        status.Child = statusLabel;
        var summary = item.Publisher;
        if (item.Id.StartsWith("ivo-model:", StringComparison.Ordinal)) summary = "Local · Hardware compatible";
        else if (item.Id.StartsWith("voice-pack:", StringComparison.Ordinal)) summary = "Local · Speech generation";
        else if (item.Kind is CapabilityKind.Plugin or CapabilityKind.Integration or CapabilityKind.McpServer) summary = "Integration · External service";
        publisher.Text = summary;
        var view = new Button { Content = item.Installed ? "Manage" : "View", Padding = new Thickness(11, 3, 11, 3), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), FontSize = 11.5 };
        view.Click += (_, _) => OpenMarketplaceOwner(item);
        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        textStack.Children.Add(titleBody);
        textStack.Children.Add(status);
        var row = new DockPanel { LastChildFill = true };
        DockPanel.SetDock(view, Dock.Right);
        row.Children.Add(view);
        row.Children.Add(iconTile);
        row.Children.Add(textStack);
        var card = new Border { MinHeight = 72, Margin = new Thickness(0), Padding = new Thickness(0, 7, 0, 7), BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
        card.SetResourceReference(Border.BorderBrushProperty, "GlassStroke");
        return card;
    }

    void OpenMarketplaceOwner(CapabilityItem item)
    {
        if (item.Id.StartsWith("ivo-model:", StringComparison.Ordinal) || item.Id.StartsWith("category:model-local", StringComparison.Ordinal)) { ModelStore(); return; }
        if (item.Id.StartsWith("category:model-", StringComparison.Ordinal)) { OpenSettings(item.Id == "category:model-embedding" ? "data" : "providers"); return; }
        if (item.Id.StartsWith("voice-pack:", StringComparison.Ordinal) || item.Kind == CapabilityKind.Voice) { OpenSettings("voice"); return; }
        switch (item.Kind)
        {
            case CapabilityKind.Skill: OpenSettings("skills"); break;
            case CapabilityKind.Plugin or CapabilityKind.McpServer: OpenSettings("tools"); break;
            case CapabilityKind.Agent: OpenSettings("subagents"); break;
            case CapabilityKind.CliTool: OpenSettings("agents"); break;
            case CapabilityKind.Integration: OpenSettings("connections"); break;
            case CapabilityKind.Utility: OpenSettings("tasks"); break;
            case CapabilityKind.Model: OpenSettings(item.Id == "category:model-embedding" ? "data" : "providers"); break;
            default: OpenSettings("marketplace"); break;
        }
    }

    void MarketplaceSearch_Changed(object sender, TextChangedEventArgs e)
    {
        marketplaceQuery = MarketplaceSearch.Text;
        if (section == "marketplace") DrawMarketplace();
    }

    void MarketplaceFilters_Click(object sender, RoutedEventArgs e)
    {
        marketplaceFiltersOpen = !marketplaceFiltersOpen;
        MarketplaceFiltersPanel.Visibility = marketplaceFiltersOpen ? Visibility.Visible : Visibility.Collapsed;
        MarketplaceModelFilters.Visibility = marketplaceModelUi && marketplaceFiltersOpen ? Visibility.Visible : Visibility.Collapsed;
        if (marketplaceModelUi) MarketplaceRefineCount.Text = MarketplaceCompatibleOnly.IsChecked == true ? "1 filter" : "0 filters";
    }

    void MarketplaceFilter_Changed(object sender, RoutedEventArgs e)
    {
        if (section == "marketplace")
        {
            if (MarketplaceRefineCount != null) MarketplaceRefineCount.Text = MarketplaceCompatibleOnly.IsChecked == true ? "1 filter" : "0 filters";
            DrawMarketplace();
        }
    }
}
