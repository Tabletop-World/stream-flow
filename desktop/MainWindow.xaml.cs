using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using StreamFlow.Models;
using StreamFlow.Services;

namespace StreamFlow;

public partial class MainWindow : Window
{
    private readonly ConfigService config;
    private readonly AudioService audio;
    private readonly ServerService server;
    private readonly DiscoveryService discovery;
    private readonly AppIconService icons;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer noticeTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private DeckConfig draft;
    private bool dirty, audioChanged;
    private List<DeviceRow> outputRows = new();
    private string deviceState = "";
    private string address = "";
    private Point pressedAt;
    private TileRow? pressed;
    public MainWindow(ConfigService config, AudioService audio, ServerService server, DiscoveryService discovery, AppIconService icons)
    {
        InitializeComponent();
        WindowAppearance.UseDarkTitleBar(this);
        this.config = config; this.audio = audio; this.server = server; this.discovery = discovery;
        this.icons = icons;
        draft = config.Get();
        DeckTab.Tag = IconLibrary.Find("view-grid"); SoundTab.Tag = IconLibrary.Find("headphones"); PhoneTab.Tag = IconLibrary.Find("phone");
        noticeTimer.Tick += (_, _) => { noticeTimer.Stop(); UpdateBar(); };
        RefreshDeck(); RefreshDevices(); RefreshConnection();
        timer.Tick += (_, _) => { if (IsVisible) { RefreshConnection(); RefreshDevices(); } };
        timer.Start();
        Closed += (_, _) => { timer.Stop(); noticeTimer.Stop(); };
    }
    private sealed record TileRow(DeckButton? Button, string? PreviewIcon)
    {
        public bool IsAdd => Button == null;
        public string Color => Button?.Color ?? "#2C3C54";
        public string Label => Button?.Label ?? "Add button";
        public Geometry? Glyph => Button == null ? AddGlyph : PreviewIcon == null ? IconLibrary.Find(Button.Icon) : null;
    }
    private static readonly Geometry AddGlyph = Geometry.Parse("F1 M0,0 M24,24 M11,5 H13 V11 H19 V13 H13 V19 H11 V13 H5 V11 H11 Z");
    private sealed class DeviceRow
    {
        public string Name { get; init; } = "";
        public bool IsOutput { get; init; }
        public bool Away { get; init; }
        public bool InUse { get; init; }
        public bool InCycle { get; set; }
        public bool CanUse => !Away && !InUse;
    }

    private void RefreshDeck(DeckButton? focus = null)
    {
        var rows = draft.Buttons.Select(b => new TileRow(b, icons.Find(b.IconKey))).Append(new TileRow(null, null)).ToList();
        ButtonsList.ItemsSource = rows;
        if (focus == null) return;
        ButtonsList.UpdateLayout();
        (ButtonsList.ItemContainerGenerator.ContainerFromItem(rows.First(r => r.Button == focus)) as UIElement)?.Focus();
    }
    private void MarkDirty() { dirty = true; noticeTimer.Stop(); UpdateBar(); }
    private void UpdateBar()
    {
        SaveActions.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
        Bar.Visibility = dirty ? Visibility.Visible : Visibility.Collapsed;
        Footer.Text = "Your changes aren't on the phone yet.";
    }
    private void Notify(string message)
    {
        Footer.Text = message; Bar.Visibility = Visibility.Visible;
        noticeTimer.Stop(); noticeTimer.Start();
    }

    private void RefreshDevices(bool force = false)
    {
        string[] outputs, inputs;
        string? output, input;
        try { outputs = audio.Outputs(); inputs = audio.Inputs(); output = audio.CurrentOutput(); input = audio.CurrentInput(); }
        catch (Exception) { return; } // Windows can refuse for a moment while devices change. The next tick tries again.
        string state = string.Join("\n", outputs.Append("|").Concat(inputs).Append("|" + output).Append("|" + input));
        if (!force && state == deviceState) return;
        deviceState = state;
        var cycle = audioChanged ? CycleDevices() : draft.AudioDevices;
        outputRows = ConfigService.MergeDevices(draft.AudioDevices.Concat(cycle), outputs).Select(name => new DeviceRow
        {
            Name = name,
            IsOutput = true,
            Away = !outputs.Contains(name, StringComparer.OrdinalIgnoreCase),
            InUse = string.Equals(name, output, StringComparison.OrdinalIgnoreCase),
            InCycle = cycle.Contains(name, StringComparer.OrdinalIgnoreCase)
        }).ToList();
        OutputsList.ItemsSource = outputRows;
        InputsList.ItemsSource = inputs.Select(name => new DeviceRow { Name = name, InUse = string.Equals(name, input, StringComparison.OrdinalIgnoreCase) }).ToList();
    }
    private List<string> CycleDevices() => outputRows.Where(r => r.InCycle).Select(r => r.Name).ToList();
    private void Cycle_Click(object sender, RoutedEventArgs e) { audioChanged = true; MarkDirty(); }
    private void UseDevice_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DeviceRow row }) return;
        try
        {
            if (row.IsOutput) audio.SetOutput(row.Name); else audio.SetInput(row.Name);
            RefreshDevices();
        }
        catch (Exception ex) { Error(ex); }
    }
    private void RefreshConnection()
    {
        string next = $"http://{DiscoveryService.LocalIp()}:{ServerService.Port}";
        if (next != address)
        {
            address = next; QrImage.Source = QrCode.Render(PairingLink);
            AddressText.Text = $"{DiscoveryService.LocalIp()}:{ServerService.Port}"; CodeText.Text = server.PairingCode;
        }
        int count = server.ClientCount;
        StatusText.Text = count switch { 0 => "No phone connected", 1 => "Phone connected", _ => $"{count} phones connected" };
        StatusDot.Fill = (Brush)FindResource(count > 0 ? "GoodBrush" : "BorderBrush");
    }
    private string PairingLink => address + "/?code=" + server.PairingCode;
    private void Error(Exception ex) => MessageBox.Show(this, ex.Message, "Stream Flow", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void Edit(DeckButton? button, string? command = null, List<string>? args = null, string? label = null, string? shortcut = null, string? workingDirectory = null)
    {
        var editor = new ButtonEditor(draft, button, command, args, label, icons, shortcut, workingDirectory) { Owner = this };
        if (editor.ShowDialog() != true) return;
        if (editor.Result == null) draft.Buttons.Remove(button!);
        else if (button == null) draft.Buttons.Add(editor.Result);
        else draft.Buttons[draft.Buttons.IndexOf(button)] = editor.Result;
        RefreshDeck(editor.Result); MarkDirty();
    }
    private void Move(DeckButton button, int index)
    {
        int from = draft.Buttons.IndexOf(button);
        index = Math.Clamp(index, 0, draft.Buttons.Count - 1);
        if (from < 0 || from == index) return;
        draft.Buttons.RemoveAt(from); draft.Buttons.Insert(index, button);
        RefreshDeck(button); MarkDirty();
    }
    private static TileRow? Row(object sender) => (sender as FrameworkElement)?.DataContext as TileRow;
    private void Tile_MouseDown(object sender, MouseButtonEventArgs e) { pressed = Row(sender); pressedAt = e.GetPosition(this); }
    private void Tile_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || pressed?.Button == null) return;
        Vector moved = e.GetPosition(this) - pressedAt;
        if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        var row = pressed; pressed = null;
        DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(typeof(TileRow), row), DragDropEffects.Move);
    }
    private void Tile_MouseUp(object sender, MouseButtonEventArgs e)
    {
        var row = Row(sender);
        if (row != null && row == pressed)
        {
            // Let the click finish before a dialog takes over the mouse.
            pressed = null; Mouse.Capture(null);
            Dispatcher.BeginInvoke(() => Edit(row.Button));
        }
    }
    private void Tile_KeyDown(object sender, KeyEventArgs e)
    {
        if (Row(sender) is not { } row) return;
        if (e.Key is Key.Enter or Key.Space) { e.Handled = true; Edit(row.Button); }
        else if (row.Button != null && Keyboard.Modifiers == ModifierKeys.Control && e.Key is (Key.Left or Key.Right))
        {
            e.Handled = true; Move(row.Button, draft.Buttons.IndexOf(row.Button) + (e.Key == Key.Left ? -1 : 1));
        }
    }
    private void Tile_DragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(TileRow))) return;
        e.Effects = DragDropEffects.Move; e.Handled = true;
    }
    private void Tile_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(TileRow)) is not TileRow { Button: { } button } || Row(sender) is not { } target) return;
        e.Handled = true;
        Move(button, target.Button == null ? draft.Buttons.Count - 1 : draft.Buttons.IndexOf(target.Button));
    }

    private void Save_Click(object sender, RoutedEventArgs e) => SaveDraft();
    private void Discard_Click(object sender, RoutedEventArgs e)
    {
        draft = config.Get(); audioChanged = false; dirty = false;
        RefreshDeck(); RefreshDevices(force: true); UpdateBar();
    }
    private bool SaveDraft()
    {
        try
        {
            var next = draft.Clone();
            if (audioChanged) ConfigService.RemapAudioDevices(next, draft.AudioDevices, CycleDevices());
            config.Save(next); draft = next; audioChanged = false; dirty = false;
            RefreshDeck(); RefreshDevices(force: true); UpdateBar(); Notify("Saved. Your phone is up to date.");
            return true;
        }
        catch (Exception ex) { Error(ex); return false; }
    }
    public bool ConfirmExit()
    {
        if (!dirty) return true;
        var choice = MessageBox.Show(this, "Save your changes before closing?", "Stream Flow", MessageBoxButton.YesNoCancel);
        return choice == MessageBoxResult.No || (choice == MessageBoxResult.Yes && SaveDraft());
    }
    private void CopyAddress_Click(object sender, RoutedEventArgs e) { try { Clipboard.SetText(AddressText.Text); Notify("Address copied."); } catch (Exception ex) { Error(ex); } }
    private void CopyQr_Click(object sender, RoutedEventArgs e) { try { Clipboard.SetImage(QrCode.Render(PairingLink)); Notify("QR picture copied."); } catch (Exception ex) { Error(ex); } }
    private async void Usb_Click(object sender, RoutedEventArgs e)
    {
        UsbStatus.Text = "Setting up…";
        try
        {
            string result = await UsbService.EnableReverseAsync(ServerService.Port);
            UsbStatus.Text = "Ready. Choose USB in the phone's connection settings." + (result.Length > 0 ? " " + result : "");
        }
        catch (Exception ex) { UsbStatus.Text = "That didn't work. Check that adb is installed and one phone with USB debugging is plugged in. " + ex.Message; }
    }
    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }
    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        foreach (string file in files)
        {
            try
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext != ".exe" && ext != ".lnk") continue;
                string? workingDirectory = null;
                string command = file, label = Path.GetFileNameWithoutExtension(file);
                List<string>? args = null;
                if (ext == ".lnk")
                {
                    var info = ShortcutArguments.Resolve(file);
                    command = info.TargetPath;
                    args = info.Arguments;
                    if (!string.IsNullOrWhiteSpace(info.WorkingDirectory)) workingDirectory = info.WorkingDirectory;
                    if (string.IsNullOrWhiteSpace(command)) throw new InvalidOperationException("Shortcut has no launch target.");
                }
                Edit(null, command, args, label, ext == ".lnk" ? file : null, workingDirectory);
            }
            catch (Exception ex) { Error(ex); }
        }
    }
}
