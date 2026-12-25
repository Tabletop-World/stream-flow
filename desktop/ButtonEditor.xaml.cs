using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using StreamFlow.Models;
using StreamFlow.Services;

namespace StreamFlow;

public partial class ButtonEditor : Window
{
    private sealed record Choice(string Value, string Caption) { public override string ToString() => Caption; }
    private sealed record IconChoice(string Name) { public Geometry Shape => IconLibrary.Find(Name); }
    private static readonly string[] Colors = { "#355c8a", "#386b62", "#75423f", "#535caa", "#67458c", "#94713c", "#8a3f63", "#4a5568" };
    private readonly DeckConfig config;
    private readonly AppIconService icons;
    private readonly DeckButton? original;
    private readonly string? shortcut, droppedCommand;
    private readonly bool ready;
    private bool iconPicked;
    private string icon;
    private string? iconKey, iconCommand;
    // Null after the dialog is accepted means the button should be deleted.
    public DeckButton? Result { get; private set; }

    public ButtonEditor(DeckConfig config, DeckButton? button, string? command, List<string>? args, string? label,
        AppIconService icons, string? shortcut = null, string? workingDirectory = null)
    {
        InitializeComponent();
        WindowAppearance.UseDarkTitleBar(this);
        this.config = config; this.icons = icons; this.shortcut = shortcut; original = button; droppedCommand = command;
        Title = button == null ? "New button" : "Edit button";
        DeleteButton.Visibility = button == null ? Visibility.Collapsed : Visibility.Visible;
        var action = button?.Action ?? new ActionSpec { Type = ActionTypes.Launch, Command = command, Args = args, WorkingDirectory = workingDirectory };
        icon = button?.Icon ?? IconLibrary.Default;
        iconPicked = button != null;
        LabelBox.Text = button?.Label ?? label ?? "";
        Fill(TypeBox, action.Type, new(ActionTypes.Launch, "Open an app"), new(ActionTypes.Volume, "Change volume"), new(ActionTypes.Toggle, "Mute"),
            new(ActionTypes.AudioCycle, "Switch speakers"), new(ActionTypes.AudioSet, "Use one device"));
        Fill(DirectionBox, action.Direction ?? "up", new("up", "Louder"), new("down", "Quieter"));
        Fill(TargetBox, action.Target ?? "sound", new("sound", "Sound"), new("mic", "Microphone"));
        CommandBox.Text = action.Command ?? "";
        ArgsBox.Text = string.Join(Environment.NewLine, action.Args ?? new());
        WorkingDirectoryBox.Text = action.WorkingDirectory ?? "";
        DeviceBox.ItemsSource = config.AudioDevices;
        if (action.DeviceIndex is int index && index >= 0 && index < config.AudioDevices.Count) DeviceBox.SelectedIndex = index;
        string color = button?.Color ?? Colors[0];
        ColorBox.ItemsSource = Colors.Contains(color, StringComparer.OrdinalIgnoreCase) ? Colors : Colors.Append(color).ToArray();
        ColorBox.SelectedItem = ColorBox.Items.Cast<string>().First(c => c.Equals(color, StringComparison.OrdinalIgnoreCase));
        IconBox.ItemsSource = IconLibrary.Names.Select(n => new IconChoice(n)).ToList();
        if (button?.IconKey != null && action.Type == ActionTypes.Launch) { iconKey = button.IconKey; iconCommand = action.Command; }
        ready = true;
        FindAppIcon(); UpdatePanels();
        Loaded += (_, _) => { if (LabelBox.Text.Length == 0) LabelBox.Focus(); };
    }
    private static void Fill(ListBox list, string? value, params Choice[] choices)
    {
        list.ItemsSource = choices;
        list.SelectedItem = choices.FirstOrDefault(c => c.Value == value) ?? choices[0];
    }
    private static string Value(ListBox list) => ((Choice)list.SelectedItem).Value;

    private void UpdatePanels()
    {
        if (!ready || TypeBox.SelectedItem == null) return;
        string type = Value(TypeBox);
        static Visibility When(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;
        DirectionBox.Visibility = When(type == ActionTypes.Volume);
        TargetBox.Visibility = When(type == ActionTypes.Toggle);
        CycleHint.Visibility = When(type == ActionTypes.AudioCycle);
        DevicePanel.Visibility = When(type == ActionTypes.AudioSet);
        LaunchPanel.Visibility = When(type == ActionTypes.Launch);
        if (!iconPicked) icon = SuggestedIcon(type);
        IconBox.SelectedItem = IconBox.Items.Cast<IconChoice>().FirstOrDefault(i => i.Name == icon);
        string? appIcon = type == ActionTypes.Launch ? icons.Find(iconKey) : null;
        OwnIconHint.Visibility = When(appIcon != null);
        IconBox.Visibility = When(appIcon == null);
        PreviewImage.Source = appIcon == null ? null : new BitmapImage(new Uri(appIcon));
        PreviewGlyph.Data = appIcon == null ? IconLibrary.Find(icon) : null;
        PreviewChip.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString((string)ColorBox.SelectedItem));
        PreviewLabel.Text = string.IsNullOrWhiteSpace(LabelBox.Text) ? "Name" : LabelBox.Text;
    }
    private string SuggestedIcon(string type) => type switch
    {
        ActionTypes.Volume => Value(DirectionBox) == "up" ? "volume-high" : "volume-low",
        ActionTypes.Toggle => Value(TargetBox) == "mic" ? "microphone" : "volume-mute",
        ActionTypes.AudioCycle or ActionTypes.AudioSet => "headphones",
        _ => IconLibrary.Default
    };
    private void Type_Changed(object sender, SelectionChangedEventArgs e) => UpdatePanels();
    private void Direction_Changed(object sender, SelectionChangedEventArgs e) => UpdatePanels();
    private void Look_Changed(object sender, SelectionChangedEventArgs e) => UpdatePanels();
    private void Label_Changed(object sender, TextChangedEventArgs e) => UpdatePanels();
    private void Icon_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!ready || IconBox.SelectedItem is not IconChoice choice || choice.Name == icon) return;
        icon = choice.Name; iconPicked = true; UpdatePanels();
    }
    private void More_Click(object sender, RoutedEventArgs e)
    {
        bool open = MorePanel.Visibility != Visibility.Visible;
        MorePanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        MoreButton.Content = open ? "Fewer options" : "More options";
    }

    private void FindAppIcon()
    {
        string command = CommandBox.Text.Trim();
        if (command == iconCommand) return;
        iconCommand = command;
        iconKey = command.Length == 0 ? null : icons.Extract(command, command == droppedCommand ? shortcut : null);
    }
    private void Command_LostFocus(object sender, RoutedEventArgs e) { FindAppIcon(); UpdatePanels(); }
    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Choose an app", Filter = "Apps and shortcuts|*.exe;*.lnk|All files|*.*" };
        if (dialog.ShowDialog(this) != true) return;
        CommandBox.Text = dialog.FileName;
        ArgsBox.Text = ""; WorkingDirectoryBox.Text = "";
        if (string.IsNullOrWhiteSpace(LabelBox.Text)) LabelBox.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
        FindAppIcon(); UpdatePanels();
    }
    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, $"Delete \"{original!.Label}\"?", "Stream Flow", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        Result = null; DialogResult = true;
    }
    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        string type = Value(TypeBox);
        var action = new ActionSpec { Type = type };
        switch (type)
        {
            case ActionTypes.Volume: action.Direction = Value(DirectionBox); break;
            case ActionTypes.Toggle: action.Target = Value(TargetBox); break;
            case ActionTypes.Launch:
                action.Command = CommandBox.Text.Trim();
                action.Args = ArgsBox.Text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries).ToList();
                action.WorkingDirectory = string.IsNullOrWhiteSpace(WorkingDirectoryBox.Text) ? null : WorkingDirectoryBox.Text.Trim();
                FindAppIcon();
                break;
            case ActionTypes.AudioSet: action.DeviceIndex = DeviceBox.SelectedIndex; break;
        }
        var candidate = new DeckButton {
            Id = original?.Id ?? Guid.NewGuid().ToString("N"), Label = LabelBox.Text.Trim(),
            Category = original?.Category ?? (type == ActionTypes.Launch ? "Apps/Games" : "Core"),
            Icon = icon, Color = (string)ColorBox.SelectedItem, Action = action, IconKey = type == ActionTypes.Launch ? iconKey : null
        };
        try { ConfigService.ValidateButton(candidate, config, original?.Id); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Stream Flow"); return; }
        Result = candidate;
        DialogResult = true;
    }
}
