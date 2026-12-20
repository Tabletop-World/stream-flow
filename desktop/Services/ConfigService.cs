using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using StreamFlow.Models;

namespace StreamFlow.Services;

public sealed class ConfigService
{
    private readonly object gate = new();
    private readonly string path;
    public string ConfigPath => path;
    private DeckConfig current;
    public event Action<DeckConfig>? Saved;
    public ConfigService(string? configPath = null)
    {
        path = configPath ?? FindConfigPath();
        current = JsonSerializer.Deserialize<DeckConfig>(File.ReadAllText(path), JsonSettings.Options)
            ?? throw new InvalidDataException("Invalid config.json.");
        Validate(current);
    }
    private static string FindConfigPath()
    {
        var output = new DirectoryInfo(AppContext.BaseDirectory);
        if (!output.Name.Equals("publish", StringComparison.OrdinalIgnoreCase))
        {
            for (var dir = output.Parent; dir != null; dir = dir.Parent)
            {
                if (!dir.Name.Equals("bin", StringComparison.OrdinalIgnoreCase)) continue;
                string? project = dir.Parent?.FullName;
                if (project != null && File.Exists(Path.Combine(project, "StreamFlow.csproj")))
                    return Path.Combine(project, "config.json");
                break;
            }
        }
        return Path.Combine(AppContext.BaseDirectory, "config.json");
    }
    public DeckConfig Get() { lock (gate) return current.Clone(); }
    public void Save(DeckConfig config)
    {
        Validate(config);
        var snapshot = config.Clone();
        lock (gate)
        {
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(snapshot, JsonSettings.FileOptions));
            File.Move(temp, path, true);
            current = snapshot;
        }
        Saved?.Invoke(snapshot.Clone());
    }
    public static void RemapAudioDevices(DeckConfig next, IReadOnlyList<string> previousDevices, List<string> selectedDevices)
    {
        var seen = new HashSet<ActionSpec>();
        void Remap(ActionSpec a)
        {
            if (!seen.Add(a)) return;
            if (a.Type == ActionTypes.AudioSet && a.DeviceIndex is int index)
            {
                if (index < 0 || index >= previousDevices.Count || !selectedDevices.Contains(previousDevices[index]))
                    throw new InvalidOperationException("A macro or button uses a removed playback device. Update its action first.");
                a.DeviceIndex = selectedDevices.IndexOf(previousDevices[index]);
            }
            if (a.Steps != null) foreach (var step in a.Steps) Remap(step);
        }
        foreach (var b in next.Buttons) Remap(b.Action);
        next.AudioDevices = selectedDevices;
    }
    public static void Validate(DeckConfig config)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var b in config.Buttons)
        {
            ValidateButtonFields(b);
            if (!ids.Add(b.Id))
                throw new InvalidDataException("Button IDs must be unique and contain letters, numbers, underscores or hyphens.");
        }
        var buttons = config.Buttons.ToDictionary(b => b.Id);
        foreach (var b in config.Buttons) ValidateAction(b.Action, buttons, config.AudioDevices.Count, new HashSet<string> { b.Id });
    }
    public static void ValidateButton(DeckButton button, DeckConfig config, string? replacingId = null)
    {
        ValidateButtonFields(button);
        if (config.Buttons.Any(b => b.Id != replacingId && string.Equals(b.Id, button.Id, StringComparison.Ordinal)))
            throw new InvalidDataException("Button IDs must be unique and contain letters, numbers, underscores or hyphens.");
        var buttons = config.Buttons.Where(b => b.Id != replacingId).ToDictionary(b => b.Id);
        buttons[button.Id] = button;
        ValidateAction(button.Action, buttons, config.AudioDevices.Count, new HashSet<string> { button.Id });
    }
    private static void ValidateButtonFields(DeckButton b)
    {
        if (!Regex.IsMatch(b.Id, "^[a-zA-Z0-9_-]+$"))
            throw new InvalidDataException("Button IDs must be unique and contain letters, numbers, underscores or hyphens.");
        if (string.IsNullOrWhiteSpace(b.Label))
            throw new InvalidDataException("Every button needs a label.");
        if (!Regex.IsMatch(b.Color, "^#[0-9a-fA-F]{6}$"))
            throw new InvalidDataException("Use a six-digit hex color.");
    }
    private static void ValidateAction(ActionSpec a, Dictionary<string, DeckButton> buttons, int deviceCount, HashSet<string> visited)
    {
        if (a.Ref != null)
        {
            if (!buttons.TryGetValue(a.Ref, out var b) || !visited.Add(a.Ref))
                throw new InvalidDataException("Unknown or recursive macro reference: " + a.Ref);
            ValidateAction(b.Action, buttons, deviceCount, new HashSet<string>(visited));
            return;
        }
        switch (a.Type)
        {
            case ActionTypes.Volume when a.Direction is "up" or "down": return;
            case ActionTypes.Toggle when a.Target is "sound" or "mic": return;
            case ActionTypes.AudioCycle: return;
            case ActionTypes.AudioSet when a.DeviceIndex >= 0 && a.DeviceIndex < deviceCount: return;
            case ActionTypes.Launch when !string.IsNullOrWhiteSpace(a.Command): return;
            case ActionTypes.Delay when a.Ms is >= 0 and <= 600000: return;
            case ActionTypes.Macro when a.Steps != null:
                foreach (var step in a.Steps) ValidateAction(step, buttons, deviceCount, new HashSet<string>(visited));
                return;
            default: throw new InvalidDataException("Invalid action: " + a.Type);
        }
    }
}
