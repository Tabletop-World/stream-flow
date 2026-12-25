#nullable disable
using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
namespace StreamFlow.Native;
public static class AudioControl {
  [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator {}
  [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IEnum {
    void EnumAudioEndpoints(int flow, uint mask, out ICollectionDevices devices);
    void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
  }
  [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface ICollectionDevices { void GetCount(out uint count); void Item(uint index, out IDevice device); }
  [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IDevice {
    void Activate(ref Guid iid, uint cls, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    void OpenPropertyStore(uint access, out IStore store);
    void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    void GetState(out uint state);
  }
  [StructLayout(LayoutKind.Sequential)] struct Key { public Guid fmt; public uint pid; }
  [StructLayout(LayoutKind.Sequential)] struct Variant { public ushort type, a, b, c; public IntPtr ptr, extra; }
  [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IStore {
    void GetCount(out uint count); void GetAt(uint i, out Key key);
    void GetValue(ref Key key, out Variant value); void SetValue(ref Key key, ref Variant value); void Commit();
  }
  [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IVolume {
    void RegisterControlChangeNotify(IntPtr p); void UnregisterControlChangeNotify(IntPtr p);
    void GetChannelCount(out uint count); void SetMasterVolumeLevel(float v, IntPtr p);
    void SetMasterVolumeLevelScalar(float v, IntPtr p); void GetMasterVolumeLevel(out float v);
    void GetMasterVolumeLevelScalar(out float v); void SetChannelVolumeLevel(uint c,float v,IntPtr p);
    void SetChannelVolumeLevelScalar(uint c,float v,IntPtr p); void GetChannelVolumeLevel(uint c,out float v);
    void GetChannelVolumeLevelScalar(uint c,out float v); void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute,IntPtr p);
    void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
  }
  [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class Policy {}
  [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IPolicy {
    void A(); void B(); void C(); void D(); void E(); void F(); void G(); void H(); void I(); void J();
    void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
  }
  [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant v);

  static void Release(object obj) {
    if (obj != null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj);
  }
  static T WithDefault<T>(int flow, Func<IVolume,T> operation) {
    IEnum enumerator = (IEnum)new Enumerator();
    IDevice device = null;
    IVolume volume = null;
    try {
      enumerator.GetDefaultAudioEndpoint(flow, 1, out device);
      Guid iid = typeof(IVolume).GUID;
      device.Activate(ref iid, 23, IntPtr.Zero, out object instance);
      volume = (IVolume)instance;
      return operation(volume);
    } finally { Release(volume); Release(device); Release(enumerator); }
  }
  public static bool Muted(int flow) {
    return WithDefault(flow, v => { v.GetMute(out bool muted); return muted; });
  }
  public static void Toggle(int flow) {
    WithDefault(flow, v => { v.GetMute(out bool muted); v.SetMute(!muted, IntPtr.Zero); return true; });
  }
  public static void ChangeVolume(float delta) {
    WithDefault(0, v => {
      v.GetMasterVolumeLevelScalar(out float level);
      v.SetMasterVolumeLevelScalar(Math.Clamp(level + delta, 0, 1), IntPtr.Zero);
      return true;
    });
  }
  static string Name(IDevice device) {
    device.OpenPropertyStore(0, out IStore store);
    try {
      Key key = new Key { fmt = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid = 14 };
      store.GetValue(ref key, out Variant value);
      try { return Marshal.PtrToStringUni(value.ptr) ?? ""; }
      finally { PropVariantClear(ref value); }
    } finally { Release(store); }
  }
  public static string Output() { return Current(0); }
  public static string Current(int flow) {
    IEnum enumerator = (IEnum)new Enumerator();
    IDevice device = null;
    try { enumerator.GetDefaultAudioEndpoint(flow, 1, out device); return Name(device); }
    finally { Release(device); Release(enumerator); }
  }
  public static string[] Devices(int flow) {
    IEnum enumerator = (IEnum)new Enumerator();
    ICollectionDevices devices = null;
    try {
      enumerator.EnumAudioEndpoints(flow, 1, out devices);
      devices.GetCount(out uint count);
      List<string> names = new List<string>();
      for (uint i = 0; i < count; i++) {
        devices.Item(i, out IDevice device);
        try { names.Add(Name(device)); } finally { Release(device); }
      }
      return names.ToArray();
    } finally { Release(devices); Release(enumerator); }
  }
  public static void SetOutput(string name) { SetDevice(0, name); }
  public static void SetDevice(int flow, string name) {
    IEnum enumerator = (IEnum)new Enumerator();
    ICollectionDevices devices = null;
    try {
      enumerator.EnumAudioEndpoints(flow, 1, out devices);
      devices.GetCount(out uint count);
      for (uint i = 0; i < count; i++) {
        devices.Item(i, out IDevice device);
        try {
          if (!string.Equals(Name(device), name, StringComparison.OrdinalIgnoreCase)) continue;
          device.GetId(out string id);
          IPolicy policy = (IPolicy)new Policy();
          try { for (int role = 0; role < 3; role++) policy.SetDefaultEndpoint(id, role); }
          finally { Release(policy); }
          return;
        } finally { Release(device); }
      }
      throw new InvalidOperationException("Audio device not found: " + name);
    } finally { Release(devices); Release(enumerator); }
  }
}
