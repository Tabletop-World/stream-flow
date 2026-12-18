using System;
using System.Runtime.InteropServices;

public static class AmdTemperature {
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
  delegate IntPtr Allocate(int size);
  static readonly Allocate Allocator = size => Marshal.AllocHGlobal(size);
  [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
  static extern int ADL_Main_Control_Create(Allocate callback, int connected);
  [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
  static extern int ADL_Main_Control_Destroy();
  [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
  static extern int ADL_Adapter_NumberOfAdapters_Get(ref int count);
  [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
  static extern int ADL_Overdrive6_Temperature_Get(int adapter, ref int temperature);
  [StructLayout(LayoutKind.Sequential)]
  struct Temperature { public int size, value; }
  [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
  static extern int ADL_Overdrive5_Temperature_Get(int adapter, int controller, ref Temperature temperature);

  public static double? Read() {
    bool initialized = false;
    try {
      if (ADL_Main_Control_Create(Allocator, 1) != 0) return null;
      initialized = true;
      int count = 0;
      if (ADL_Adapter_NumberOfAdapters_Get(ref count) != 0) return null;
      for (int i = 0; i < count; i++) {
        int temperature = 0;
        if (ADL_Overdrive6_Temperature_Get(i, ref temperature) == 0 &&
            temperature > 0 && temperature < 150000) return temperature / 1000.0;
        for (int controller = 0; controller < 5; controller++) {
          Temperature reading = new Temperature { size = Marshal.SizeOf(typeof(Temperature)) };
          if (ADL_Overdrive5_Temperature_Get(i, controller, ref reading) == 0 &&
              reading.value > 0 && reading.value < 150000) return reading.value / 1000.0;
        }
      }
    } catch (DllNotFoundException) {
    } catch (EntryPointNotFoundException) {
    } catch (BadImageFormatException) {
    } finally {
      if (initialized) ADL_Main_Control_Destroy();
    }
    return null;
  }
  public static string Diagnose() {
    try {
      int create = ADL_Main_Control_Create(Allocator, 1);
      if (create != 0) return "ADL initialization: " + create;
      try {
        int count = 0;
        int result = ADL_Adapter_NumberOfAdapters_Get(ref count);
        string report = "Adapter query: " + result + ", count: " + count;
        for (int i = 0; i < count; i++) {
          int temp = 0;
          int status = ADL_Overdrive6_Temperature_Get(i, ref temp);
          Temperature reading = new Temperature { size = Marshal.SizeOf(typeof(Temperature)) };
          int oldStatus = ADL_Overdrive5_Temperature_Get(i, 0, ref reading);
          report += "; adapter " + i + " OD6=" + status + "/" + temp + " OD5=" + oldStatus + "/" + reading.value;
        }
        return report;
      } finally { ADL_Main_Control_Destroy(); }
    } catch (Exception e) { return e.Message; }
  }
}
