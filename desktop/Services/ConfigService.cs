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
        RemoveMacros(current);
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
    // Configured devices stay listed while disconnected, for example Bluetooth headphones that are switched off.
    public static List<string> MergeDevices(IEnumerable<string> configured, IEnumerable<string> available) =>
        configured.Concat(available).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    // Macros existed in earlier versions. Drop leftovers so an old config still loads.
    private static void RemoveMacros(DeckConfig config)
    {
        config.Buttons.RemoveAll(b => b.Action.Type is "macro" or "delay" or null);
        config.Categories.Remove("Macros");
    }
    public static void RemapAudioDevices(DeckConfig next, IReadOnlyList<string> previousDevices, List<string> selectedDevices)
    {
        foreach (var b in next.Buttons)
        {
            if (b.Action.Type != ActionTypes.AudioSet || b.Action.DeviceIndex is not int index) continue;
            if (index < 0 || index >= previousDevices.Count || !selectedDevices.Contains(previousDevices[index]))
                throw new InvalidOperationException($"The button \"{b.Label}\" uses a device you turned off. Change that button first.");
            b.Action.DeviceIndex = selectedDevices.IndexOf(previousDevices[index]);
        }
        next.AudioDevices = selectedDevices;
    }
    public static void Validate(DeckConfig config)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var b in config.Buttons)
        {
            ValidateButtonFields(b);
            if (!ids.Add(b.Id)) throw new InvalidDataException(IdMessage);
            ValidateAction(b.Action, config.AudioDevices.Count);
        }
    }
    public static void ValidateButton(DeckButton button, DeckConfig config, string? replacingId = null)
    {
        ValidateButtonFields(button);
        if (config.Buttons.Any(b => b.Id != replacingId && string.Equals(b.Id, button.Id, StringComparison.Ordinal)))
            throw new InvalidDataException(IdMessage);
        ValidateAction(button.Action, config.AudioDevices.Count);
    }
    private const string IdMessage = "Button IDs must be unique and contain letters, numbers, underscores or hyphens.";
    private static void ValidateButtonFields(DeckButton b)
    {
        if (!Regex.IsMatch(b.Id, "^[a-zA-Z0-9_-]+$"))
            throw new InvalidDataException(IdMessage);
        if (string.IsNullOrWhiteSpace(b.Label))
            throw new InvalidDataException("Give the button a name.");
        if (!Regex.IsMatch(b.Color, "^#[0-9a-fA-F]{6}$"))
            throw new InvalidDataException("Use a six-digit hex color.");
    }
    private static void ValidateAction(ActionSpec a, int deviceCount)
    {
        switch (a.Type)
        {
            case ActionTypes.Volume when a.Direction is "up" or "down": return;
            case ActionTypes.Toggle when a.Target is "sound" or "mic": return;
            case ActionTypes.AudioCycle: return;
            case ActionTypes.AudioSet when a.DeviceIndex >= 0 && a.DeviceIndex < deviceCount: return;
            case ActionTypes.AudioSet: throw new InvalidDataException("Choose a device for this button.");
            case ActionTypes.Launch when !string.IsNullOrWhiteSpace(a.Command): return;
            case ActionTypes.Launch: throw new InvalidDataException("Choose an app, file or link to open.");
            default: throw new InvalidDataException("Invalid action: " + a.Type);
        }
    }
}
