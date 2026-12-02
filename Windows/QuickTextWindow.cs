using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Ivo.Core;

namespace Ivo;

public sealed class QuickTextWindow : Window
{
    readonly TextBox input = new() { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MinHeight = 110 };
    readonly TextBox output = new() { AcceptsReturn = true, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MinHeight = 110 };
    readonly TextBlock status = new() { Text = "Your text stays in this window until you close it.", TextWrapping = TextWrapping.Wrap };
    readonly Button copy = new() { Content = "Copy result", Padding = new Thickness(14, 7, 14, 7), HorizontalAlignment = HorizontalAlignment.Right, IsEnabled = false };

    public QuickTextWindow()
    {
        Title = "Ivo Drop · Quick Text"; Width = 680; Height = 620; MinWidth = 480; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Brush("PopupBg", "#151A20"); Foreground = Brush("Fg", "#E6EDF3");
        var root = new DockPanel { Margin = new Thickness(22) };
        var heading = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        heading.Children.Add(new TextBlock { Text = "Quick Text", FontSize = 22, FontWeight = FontWeights.SemiBold });
        heading.Children.Add(new TextBlock { Text = "Transform text locally. The original stays unchanged; copy the result when it looks right.", FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = Brush("Dim", "#A0AAB6"), Margin = new Thickness(0, 4, 0, 0) });
        DockPanel.SetDock(heading, Dock.Top); root.Children.Add(heading);
        var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 12) };
        Add("Uppercase", "uppercase"); Add("lowercase", "lowercase"); Add("Trim each line", "trim-lines"); Add("Collapse whitespace", "collapse-whitespace");
        Add("Sort lines", "sort-lines"); Add("Unique lines", "unique-lines"); Add("URL encode", "url-encode"); Add("URL decode", "url-decode"); Add("Format JSON", "json-format");
        DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        var footer = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        copy.Click += (_, _) => { try { Clipboard.SetText(output.Text); status.Text = "Result copied to clipboard."; } catch (Exception ex) { status.Text = "Couldn't copy the result: " + ex.Message; } };
        DockPanel.SetDock(copy, Dock.Right); footer.Children.Add(copy); footer.Children.Add(status);
        DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var fields = new Grid(); fields.RowDefinitions.Add(new RowDefinition()); fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); fields.RowDefinitions.Add(new RowDefinition());
        var source = Field("Input", input); Grid.SetRow(source, 0); fields.Children.Add(source);
        var result = Field("Preview", output); Grid.SetRow(result, 2); fields.Children.Add(result);
        Grid.SetRow(actions, 1); // actions sit between the two preview areas
        // Put the transformation controls into the main grid for a compact, responsive layout.
        DockPanel.SetDock(actions, Dock.Top); root.Children.Remove(actions); fields.RowDefinitions[1].Height = GridLength.Auto; fields.Children.Add(actions);
        DockPanel.SetDock(fields, Dock.Top); root.Children.Add(fields);
        Content = root;

        void Add(string label, string operation)
        {
            var button = new Button { Content = label, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 7, 7), ToolTip = "Preview transformation; does not change the input" };
            button.Click += (_, _) =>
            {
                try { output.Text = QuickText.Transform(input.Text, operation); status.Text = "Preview ready. Input was not changed."; copy.IsEnabled = true; }
                catch (Exception ex) { output.Clear(); copy.IsEnabled = false; status.Text = operation == "json-format" ? "That isn't valid JSON. Fix the input and try again." : ex.Message; }
            };
            actions.Children.Add(button);
        }
        Border Field(string label, TextBox box)
        {
            var group = new StackPanel(); group.Children.Add(new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6) });
            box.Padding = new Thickness(9); box.AcceptsReturn = true; group.Children.Add(box);
            var border = new Border { Child = group, Margin = new Thickness(0, 0, 0, 8) };
            return border;
        }
    }

    Brush Brush(string resource, string fallback) => TryFindResource(resource) as Brush ?? (Brush)new BrushConverter().ConvertFromString(fallback)!;
}
