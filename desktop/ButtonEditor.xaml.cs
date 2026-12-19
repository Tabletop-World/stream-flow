using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using StreamFlow.Models;
using StreamFlow.Services;

namespace StreamFlow;

public partial class ButtonEditor : Window
{
    private readonly DeckConfig config;
    private readonly List<StepItem> steps = new();
    private readonly AppIconService icons;
    private readonly DeckButton? original;
    private readonly string? shortcut;
    private readonly string? droppedCommand;
    public DeckButton? Result { get; private set; }
    private sealed record StepItem(ActionSpec Action, string Caption) { public override string ToString() => Caption; }
    public ButtonEditor(DeckConfig config, DeckButton? button, bool macro, string? command, List<string>? args, string? label,
        AppIconService icons, string? shortcut = null)
    {
        InitializeComponent();
        WindowAppearance.UseDarkTitleBar(this);
        this.config = config;
        this.icons = icons; original = button; this.shortcut = shortcut; droppedCommand = command;
        LabelBox.Text = button?.Label ?? label ?? "";
        IdBox.Text = button?.Id ?? Guid.NewGuid().ToString("N");
        IdBox.IsReadOnly = button != null;
        CategoryBox.ItemsSource = config.Categories;
        CategoryBox.SelectedItem = button?.Category ?? (macro ? "Macros" : command != null ? "Apps/Games" : "Core");
        if (CategoryBox.SelectedIndex < 0) CategoryBox.SelectedIndex = 0;
        IconBox.ItemsSource = new[] { "view-grid", "volume-high", "volume-low", "volume-mute", "microphone", "headphones", "gamepad-variant", "chat", "code-braces", "laptop", "controller-classic", "play", "lightning-bolt" };
        IconBox.Text = button?.Icon ?? (macro ? "controller-classic" : "view-grid");
        ColorBox.Text = button?.Color ?? "#355c8a";
        DirectionBox.ItemsSource = new[] { "up", "down" };
        TargetBox.ItemsSource = new[] { "sound", "mic" };
        var action = button?.Action ?? new ActionSpec { Type = macro ? "macro" : command != null ? "launch" : "volume", Command = command, Args = args };
        DirectionBox.SelectedItem = action.Direction ?? "up";
        TargetBox.SelectedItem = action.Target ?? "sound";
        CommandBox.Text = action.Command ?? "";
        ArgsBox.Text = string.Join(Environment.NewLine, action.Args ?? new());
        DeviceBox.ItemsSource = config.AudioDevices;
        if (action.DeviceIndex is int index && index >= 0 && index < config.AudioDevices.Count) DeviceBox.SelectedIndex = index;
        RefBox.ItemsSource = config.Buttons.Where(b => b.Id != button?.Id).ToList();
        if (action.Steps != null) foreach (var step in action.Steps) steps.Add(Item(step));
        RefreshSteps();
        TypeBox.ItemsSource = new[] { "volume", "toggle", "audioCycle", "audioSet", "launch", "macro" };
        TypeBox.SelectedItem = action.Type;
        UpdatePanels();
    }
    private StepItem Item(ActionSpec step) => new(step, step.Ref != null
        ? "Action · " + (config.Buttons.FirstOrDefault(b => b.Id == step.Ref)?.Label ?? step.Ref)
        : step.Type == "delay" ? $"Delay · {step.Ms} ms" : $"Action · {step.Type}");
    private void RefreshSteps() { StepsList.ItemsSource = null; StepsList.ItemsSource = steps; }
    private void TypeChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => UpdatePanels();
    private void Color_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button { Tag: string color }) ColorBox.Text = color;
    }
    private void UpdatePanels()
    {
        if (TypeBox == null || DirectionPanel == null) return;
        string? type = TypeBox.SelectedItem as string;
        DirectionPanel.Visibility = type == "volume" ? Visibility.Visible : Visibility.Collapsed;
        TargetPanel.Visibility = type == "toggle" ? Visibility.Visible : Visibility.Collapsed;
        LaunchPanel.Visibility = type == "launch" ? Visibility.Visible : Visibility.Collapsed;
        DevicePanel.Visibility = type == "audioSet" ? Visibility.Visible : Visibility.Collapsed;
        MacroPanel.Visibility = type == "macro" ? Visibility.Visible : Visibility.Collapsed;
    }
    private void AddRef_Click(object sender, RoutedEventArgs e)
    {
        if (RefBox.SelectedItem is DeckButton b) { steps.Add(Item(new ActionSpec { Ref = b.Id })); RefreshSteps(); }
    }
    private void AddDelay_Click(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(DelayBox.Text, out int ms) && ms is >= 0 and <= 600000)
        { steps.Add(Item(new ActionSpec { Type = "delay", Ms = ms })); RefreshSteps(); }
        else MessageBox.Show(this, "Enter a delay between 0 and 600000 ms.");
    }
    private void MoveStep(int delta)
    {
        int i = StepsList.SelectedIndex, j = i + delta;
        if (i < 0 || j < 0 || j >= steps.Count) return;
        (steps[i], steps[j]) = (steps[j], steps[i]); RefreshSteps(); StepsList.SelectedIndex = j;
    }
    private void StepUp_Click(object sender, RoutedEventArgs e) => MoveStep(-1);
    private void StepDown_Click(object sender, RoutedEventArgs e) => MoveStep(1);
    private void StepRemove_Click(object sender, RoutedEventArgs e)
    {
        if (StepsList.SelectedIndex >= 0) { steps.RemoveAt(StepsList.SelectedIndex); RefreshSteps(); }
    }
    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        string? type = TypeBox.SelectedItem as string;
        if (string.IsNullOrWhiteSpace(LabelBox.Text) || string.IsNullOrWhiteSpace(IdBox.Text) ||
            !Regex.IsMatch(ColorBox.Text.Trim(), "^#[0-9a-fA-F]{6}$") || type == null ||
            (type == "launch" && string.IsNullOrWhiteSpace(CommandBox.Text)) || (type == "audioSet" && DeviceBox.SelectedIndex < 0))
        { MessageBox.Show(this, "Enter a label, ID, six-digit hex color and valid action details."); return; }
        var action = new ActionSpec { Type = type };
        switch (type)
        {
            case "volume": action.Direction = DirectionBox.SelectedItem as string; break;
            case "toggle": action.Target = TargetBox.SelectedItem as string; break;
            case "launch":
                action.Command = CommandBox.Text.Trim();
                action.Args = ArgsBox.Text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries).ToList(); break;
            case "audioSet": action.DeviceIndex = DeviceBox.SelectedIndex; break;
            case "macro": action.Steps = steps.Select(s => s.Action).ToList(); break;
        }
        Result = new DeckButton {
            Id = IdBox.Text.Trim(), Label = LabelBox.Text.Trim(), Category = CategoryBox.SelectedItem as string ?? "Core",
            Icon = IconBox.Text.Trim(), Color = ColorBox.Text.Trim(), Action = action,
            IconKey = type == "launch"
                ? (original?.Action.Type == "launch" && original.Action.Command == action.Command ? original.IconKey : null)
                    ?? icons.Extract(action.Command, action.Command == droppedCommand ? shortcut : null)
                : null
        };
        DialogResult = true;
    }
}
