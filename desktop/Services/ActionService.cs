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
        var button = config.Buttons.FirstOrDefault(b => b.Id == id) ?? throw new KeyNotFoundException("Unknown button.");
        var action = button.Action;
        await queue.WaitAsync(token);
        try
        {
            switch (action.Type)
            {
                case ActionTypes.Volume: audio.Volume(action.Direction == "up"); break;
                case ActionTypes.Toggle: audio.Toggle(action.Target == "mic"); break;
                case ActionTypes.AudioCycle: audio.Cycle(config.AudioDevices); break;
                case ActionTypes.AudioSet: audio.SetOutput(config.AudioDevices[action.DeviceIndex!.Value]); break;
                case ActionTypes.Launch: launcher.Launch(action.Command!, action.Args?.ToArray(), action.WorkingDirectory); break;
                default: throw new InvalidOperationException("Unknown action.");
            }
        }
        finally { queue.Release(); }
    }
}
