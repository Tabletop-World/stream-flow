using System;
using System.Linq;
using StreamFlow.Native;

namespace StreamFlow.Services;

public sealed class AudioService
{
    private readonly object gate = new();
    public string[] Outputs() { lock (gate) return AudioControl.Devices(0); }
    public string[] Inputs() { lock (gate) return AudioControl.Devices(1); }
    public string? CurrentOutput() => Current(0);
    public string? CurrentInput() => Current(1);
    private string? Current(int flow)
    {
        lock (gate) { try { return AudioControl.Current(flow); } catch (Exception) { return null; } } // No device is connected.
    }
    public object State()
    {
        lock (gate)
        {
            bool? mic = null, sound = null;
            string? output = null;
            try { mic = AudioControl.Muted(1); } catch (Exception) { }
            try { sound = AudioControl.Muted(0); } catch (Exception) { }
            try { output = AudioControl.Output(); } catch (Exception) { }
            return new { micMuted = mic, soundMuted = sound, output };
        }
    }
    public void Volume(bool up) { lock (gate) AudioControl.ChangeVolume(up ? .06f : -.06f); }
    public void Toggle(bool mic) { lock (gate) AudioControl.Toggle(mic ? 1 : 0); }
    public void SetOutput(string name) { lock (gate) AudioControl.SetOutput(name); }
    public void SetInput(string name) { lock (gate) AudioControl.SetDevice(1, name); }
    public void Cycle(System.Collections.Generic.List<string> configured)
    {
        lock (gate)
        {
            var available = AudioControl.Devices(0);
            var devices = configured.Where(n => available.Contains(n, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (devices.Length < 2) devices = available;
            if (devices.Length == 0) throw new InvalidOperationException("No playback devices available.");
            string current = AudioControl.Output();
            int index = Array.FindIndex(devices, n => string.Equals(n, current, StringComparison.OrdinalIgnoreCase));
            AudioControl.SetOutput(devices[(index + 1) % devices.Length]);
        }
    }
}
