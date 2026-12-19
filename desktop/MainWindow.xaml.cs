using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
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
    private DeckConfig draft;
    private bool dirty, loadingAudio, audioChanged;
    private string address = "";
    public MainWindow(ConfigService config, AudioService audio, ServerService server, DiscoveryService discovery)
    {
        InitializeComponent();
        WindowAppearance.UseDarkTitleBar(this);
        this.config = config; this.audio = audio; this.server = server; this.discovery = discovery;
        icons = new AppIconService(config.ConfigPath);
        draft = config.Get();
        RefreshLists(); RefreshDevices(); RefreshConnection();
        OutputsList.SelectionChanged += (_, _) => { if (!loadingAudio) { audioChanged = true; MarkDirty(); } };
        timer.Tick += (_, _) => RefreshConnection();
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }
    private void RefreshLists()
    {
        foreach (var button in draft.Buttons) button.PreviewIcon = icons.Find(button.IconKey);
        ButtonsList.ItemsSource = null; ButtonsList.ItemsSource = draft.Buttons;
        MacrosList.ItemsSource = null; MacrosList.ItemsSource = draft.Buttons.Where(b => b.Action.Type == "macro").ToList();
    }
    private void MarkDirty() { dirty = true; Footer.Text = "Unsaved changes"; }
    private void RefreshDevices()
    {
        loadingAudio = true;
        try
        {
            OutputsList.ItemsSource = audio.Outputs();
            foreach (string name in draft.AudioDevices)
                if (OutputsList.Items.Contains(name)) OutputsList.SelectedItems.Add(name);
            InputsCombo.ItemsSource = audio.Inputs();
            if (InputsCombo.Items.Count > 0) InputsCombo.SelectedIndex = 0;
        }
        catch (Exception ex) { Footer.Text = "Audio devices: " + ex.Message; }
        finally { loadingAudio = false; }
    }
    private void RefreshConnection()
    {
        string next = $"http://{DiscoveryService.LocalIp()}:3001";
        if (next != address) { address = next; QrImage.Source = QrCode.Render(address); }
        AddressText.Text = address;
        StatusText.Text = $"{server.ClientCount} connected client(s)  ·  UDP beacon {(discovery.Broadcasting ? "sending" : "unavailable")} on 3002";
    }
    private void Error(Exception ex) => MessageBox.Show(this, ex.Message, "Stream Flow", MessageBoxButton.OK, MessageBoxImage.Warning);
    private void Edit(DeckButton? button, bool macro = false, string? command = null, List<string>? args = null, string? label = null, string? shortcut = null)
    {
        var editor = new ButtonEditor(draft, button, macro, command, args, label, icons, shortcut) { Owner = this };
        if (editor.ShowDialog() != true || editor.Result == null) return;
        if (button == null) draft.Buttons.Add(editor.Result);
        else draft.Buttons[draft.Buttons.IndexOf(button)] = editor.Result;
        RefreshLists(); MarkDirty();
    }
    private void Add_Click(object sender, RoutedEventArgs e) => Edit(null);
    private void Edit_Click(object sender, RoutedEventArgs e) { if (ButtonsList.SelectedItem is DeckButton b) Edit(b); }
    private void AddMacro_Click(object sender, RoutedEventArgs e) => Edit(null, true);
    private void EditMacro_Click(object sender, RoutedEventArgs e) { if (MacrosList.SelectedItem is DeckButton b) Edit(b, true); }
    private void Delete(DeckButton? b)
    {
        if (b == null) return;
        if (MessageBox.Show(this, $"Delete {b.Label}?", "Delete button", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        draft.Buttons.Remove(b); RefreshLists(); MarkDirty();
    }
    private void Delete_Click(object sender, RoutedEventArgs e) => Delete(ButtonsList.SelectedItem as DeckButton);
    private void DeleteMacro_Click(object sender, RoutedEventArgs e) => Delete(MacrosList.SelectedItem as DeckButton);
    private void Move(int delta)
    {
        if (ButtonsList.SelectedItem is not DeckButton b) return;
        int i = draft.Buttons.IndexOf(b), j = i + delta;
        if (j < 0 || j >= draft.Buttons.Count) return;
        (draft.Buttons[i], draft.Buttons[j]) = (draft.Buttons[j], draft.Buttons[i]);
        RefreshLists(); ButtonsList.SelectedItem = b; MarkDirty();
    }
    private void Up_Click(object sender, RoutedEventArgs e) => Move(-1);
    private void Down_Click(object sender, RoutedEventArgs e) => Move(1);
    private void Save_Click(object sender, RoutedEventArgs e) => SaveDraft();
    private bool SaveDraft()
    {
        try
        {
            var next = draft.Clone();
            if (audioChanged)
            {
                var selected = OutputsList.SelectedItems.Cast<string>().ToList();
                void Remap(ActionSpec a)
                {
                    if (a.Type == "audioSet" && a.DeviceIndex is int index)
                    {
                        if (index < 0 || index >= draft.AudioDevices.Count || !selected.Contains(draft.AudioDevices[index]))
                            throw new InvalidOperationException("A macro or button uses a removed playback device. Update its action first.");
                        a.DeviceIndex = selected.IndexOf(draft.AudioDevices[index]);
                    }
                    if (a.Steps != null) foreach (var step in a.Steps) Remap(step);
                }
                foreach (var b in next.Buttons) Remap(b.Action);
                next.AudioDevices = selected;
            }
            config.Save(next); draft = next; audioChanged = false; dirty = false;
            RefreshLists(); Footer.Text = "Changes saved and sent to connected clients.";
            return true;
        }
        catch (Exception ex) { Error(ex); return false; }
    }
    public bool ConfirmExit()
    {
        if (!dirty) return true;
        var choice = MessageBox.Show(this, "Save changes before exiting?", "Stream Flow", MessageBoxButton.YesNoCancel);
        return choice == MessageBoxResult.No || (choice == MessageBoxResult.Yes && SaveDraft());
    }
    private void SetOutput_Click(object sender, RoutedEventArgs e)
    {
        try { if (OutputsList.SelectedItem is string name) { audio.SetOutput(name); Footer.Text = "Playback device changed."; } }
        catch (Exception ex) { Error(ex); }
    }
    private void SetInput_Click(object sender, RoutedEventArgs e)
    {
        try { if (InputsCombo.SelectedItem is string name) { audio.SetInput(name); Footer.Text = "Recording device changed."; } }
        catch (Exception ex) { Error(ex); }
    }
    private void RefreshAudio_Click(object sender, RoutedEventArgs e)
    {
        if (audioChanged) { Footer.Text = "Save your audio selection before refreshing devices."; return; }
        RefreshDevices();
    }
    private void CopyAddress_Click(object sender, RoutedEventArgs e) { try { Clipboard.SetText(address); } catch (Exception ex) { Error(ex); } }
    private void CopyQr_Click(object sender, RoutedEventArgs e) { try { Clipboard.SetImage(QrCode.Render(address)); } catch (Exception ex) { Error(ex); } }
    private async void Usb_Click(object sender, RoutedEventArgs e)
    {
        UsbStatus.Text = "Running adb…";
        try
        {
            string result = await Task.Run(async () => {
                using var process = new Process { StartInfo = new ProcessStartInfo("adb") {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
                } };
                process.StartInfo.ArgumentList.Add("reverse");
                process.StartInfo.ArgumentList.Add("tcp:3001"); process.StartInfo.ArgumentList.Add("tcp:3001");
                process.Start();
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync();
                string output = await stdout, error = await stderr;
                if (process.ExitCode != 0) throw new InvalidOperationException(error.Trim());
                return output.Trim();
            });
            UsbStatus.Text = "USB ready. Select USB mode on the phone." + (result.Length > 0 ? " " + result : "");
        }
        catch (Exception ex) { UsbStatus.Text = "USB setup failed. Ensure adb is on PATH and one authorized device is connected. " + ex.Message; }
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
                string command = file, label = Path.GetFileNameWithoutExtension(file);
                List<string>? args = null;
                if (ext == ".lnk")
                {
                    var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Shortcut support unavailable.");
                    object shell = Activator.CreateInstance(type)!;
                    object shortcut = ((dynamic)shell).CreateShortcut(file);
                    try
                    {
                        command = (string)((dynamic)shortcut).TargetPath;
                        string raw = (string)((dynamic)shortcut).Arguments;
                        args = ShortcutArguments.Split(raw);
                    }
                    finally { Marshal.ReleaseComObject(shortcut); Marshal.ReleaseComObject(shell); }
                    if (string.IsNullOrWhiteSpace(command)) throw new InvalidOperationException("Shortcut has no launch target.");
                }
                Edit(null, false, command, args, label, ext == ".lnk" ? file : null);
            }
            catch (Exception ex) { Error(ex); }
        }
    }
}
