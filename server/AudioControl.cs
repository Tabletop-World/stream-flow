using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text;
public class AudioControl {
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
  static IEnum E() { return (IEnum)new Enumerator(); }
  static IDevice Default(int flow) { IDevice d; E().GetDefaultAudioEndpoint(flow,1,out d); return d; }
  static IVolume Vol(int flow) {
    Guid g = typeof(IVolume).GUID; object o;
    Default(flow).Activate(ref g,23,IntPtr.Zero,out o); return (IVolume)o;
  }
  public static bool Muted(int flow) { bool b; Vol(flow).GetMute(out b); return b; }
  public static void Toggle(int flow) { IVolume v=Vol(flow); bool b; v.GetMute(out b); v.SetMute(!b,IntPtr.Zero); }
  public static void ChangeVolume(float delta) {
    IVolume v=Vol(0); float f; v.GetMasterVolumeLevelScalar(out f);
    v.SetMasterVolumeLevelScalar(Math.Max(0,Math.Min(1,f+delta)),IntPtr.Zero);
  }
  static string Name(IDevice d) {
    IStore s; d.OpenPropertyStore(0,out s);
    Key k=new Key { fmt=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), pid=14 };
    Variant v; s.GetValue(ref k,out v); string n=Marshal.PtrToStringUni(v.ptr); PropVariantClear(ref v); return n;
  }
  public static string Output() { return Name(Default(0)); }
  public static string[] Outputs() {
    ICollectionDevices ds; E().EnumAudioEndpoints(0,1,out ds); uint count; ds.GetCount(out count);
    List<string> names = new List<string>();
    for (uint i=0;i<count;i++) { IDevice d; ds.Item(i,out d); names.Add(Name(d)); }
    return names.ToArray();
  }
  public static void SetOutput(string name) {
    ICollectionDevices ds; E().EnumAudioEndpoints(0,1,out ds); uint count; ds.GetCount(out count);
    for(uint i=0;i<count;i++) {
      IDevice d; ds.Item(i,out d);
      if(String.Equals(Name(d),name,StringComparison.OrdinalIgnoreCase)) {
        string id; d.GetId(out id); IPolicy p=(IPolicy)new Policy();
        for(int role=0;role<3;role++) p.SetDefaultEndpoint(id,role); return;
      }
    }
    throw new Exception("Playback device not found: "+name);
  }
}
