using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using StreamFlow.Models;

namespace StreamFlow.Services;

public sealed class ActionService
{
    private readonly AudioService audio;
    private readonly LauncherService launcher;
    private readonly SemaphoreSlim queue = new(1, 1);
    public ActionService(AudioService audio, LauncherService launcher) { this.audio = audio; this.launcher = launcher; }
    public async Task Execute(string id, DeckConfig config, CancellationToken token)
    {
        var buttons = config.Buttons.ToDictionary(b => b.Id);
        if (!buttons.TryGetValue(id, out var button)) throw new KeyNotFoundException("Unknown button.");
        await Run(button.Action, new HashSet<string> { id });

        async Task Run(ActionSpec action, HashSet<string> visited)
        {
            token.ThrowIfCancellationRequested();
            if (action.Ref != null)
            {
                if (!visited.Add(action.Ref) || !buttons.TryGetValue(action.Ref, out var target))
                    throw new InvalidOperationException("Invalid macro reference.");
                await Run(target.Action, new HashSet<string>(visited));
                return;
            }
            switch (action.Type)
            {
                case ActionTypes.Delay:
                    await Task.Delay(action.Ms!.Value, token);
                    return;
                case ActionTypes.Macro:
                    foreach (var step in action.Steps!) await Run(step, new HashSet<string>(visited));
                    return;
            }
            await queue.WaitAsync(token);
            try
            {
                switch (action.Type)
                {
                    case ActionTypes.Volume: audio.Volume(action.Direction == "up"); break;
                    case ActionTypes.Toggle: audio.Toggle(action.Target == "mic"); break;
                    case ActionTypes.AudioCycle: audio.Cycle(config.AudioDevices); break;
                    case ActionTypes.AudioSet: audio.SetOutput(config.AudioDevices[action.DeviceIndex!.Value]); break;
                    case ActionTypes.Launch: launcher.Launch(action.Command!, action.Args?.ToArray()); break;
                    default: throw new InvalidOperationException("Unknown action.");
                }
            }
            finally { queue.Release(); }
        }
    }
}
