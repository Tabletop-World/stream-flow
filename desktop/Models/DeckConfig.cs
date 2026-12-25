using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StreamFlow.Models;

public sealed class DeckConfig
{
    public List<string> Categories { get; set; } = new() { "Core", "Apps/Games" };
    public List<string> AudioDevices { get; set; } = new();
    public List<DeckButton> Buttons { get; set; } = new();
    public DeckConfig Clone() => new()
    {
        Categories = new(Categories),
        AudioDevices = new(AudioDevices),
        Buttons = Buttons.Select(b => b.Clone()).ToList()
    };
}

public sealed class DeckButton
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string Icon { get; set; } = "view-grid";
    public string Color { get; set; } = "#355c8a";
    public string Category { get; set; } = "Core";
    public string? IconKey { get; set; }
    public string? IconUrl => IconKey == null ? null : "/api/icons/" + IconKey;
    public ActionSpec Action { get; set; } = new();
    public DeckButton Clone() => new()
    {
        Id = Id,
        Label = Label,
        Icon = Icon,
        Color = Color,
        Category = Category,
        IconKey = IconKey,
        Action = Action.Clone()
    };
    public override string ToString() => $"{Label}  ·  {Category}";
}

public static class ActionTypes
{
    public const string Volume = "volume";
    public const string Toggle = "toggle";
    public const string AudioCycle = "audioCycle";
    public const string AudioSet = "audioSet";
    public const string Launch = "launch";
}

public sealed class ActionSpec
{
    public string? Type { get; set; }
    public string? Direction { get; set; }
    public string? Target { get; set; }
    public string? Command { get; set; }
    public List<string>? Args { get; set; }
    public string? WorkingDirectory { get; set; }
    public int? DeviceIndex { get; set; }
    public ActionSpec Clone() => new()
    {
        Type = Type,
        Direction = Direction,
        Target = Target,
        Command = Command,
        Args = Args == null ? null : new(Args),
        WorkingDirectory = WorkingDirectory,
        DeviceIndex = DeviceIndex
    };
}

public static class JsonSettings
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false
    };
    public static readonly JsonSerializerOptions FileOptions = new(Options) { WriteIndented = true };
}
