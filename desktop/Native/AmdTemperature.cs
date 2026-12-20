using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace StreamFlow.Native;

public static class AmdTemperature {
  [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
  delegate IntPtr Allocate(int size);
  static readonly object Gate = new();
  static readonly List<IntPtr> Allocations = new();
  static readonly Allocate Allocator = size => {
    IntPtr ptr = Marshal.AllocHGlobal(size);
    Allocations.Add(ptr);
    return ptr;
  };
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
  [StructLayout(LayoutKind.Sequential)]
  struct Od6Status {
    public int engineClock, memoryClock, activity, performanceLevel, busSpeed, busLanes, maxBusLanes, extValue, extMask;
  }
  [StructLayout(LayoutKind.Sequential)]
  struct Od5Activity {
    public int size, engineClock, memoryClock, voltage, activity, performanceLevel, busSpeed, busLanes, maxBusLanes, reserved;
  }
  [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
  static extern int ADL_Overdrive6_CurrentStatus_Get(int adapter, ref Od6Status status);
  [DllImport("atiadlxx.dll", CallingConvention = CallingConvention.Cdecl)]
  static extern int ADL_Overdrive5_CurrentActivity_Get(int adapter, ref Od5Activity activity);

  static double? WithAdl(Func<int, double?> read) {
    lock (Gate) {
      bool initialized = false;
      try {
        if (ADL_Main_Control_Create(Allocator, 1) != 0) return null;
        initialized = true;
        int count = 0;
        if (ADL_Adapter_NumberOfAdapters_Get(ref count) != 0) return null;
        return read(count);
      } catch (DllNotFoundException) {
      } catch (EntryPointNotFoundException) {
      } catch (BadImageFormatException) {
      } finally {
        if (initialized) ADL_Main_Control_Destroy();
        FreeAllocations();
      }
      return null;
    }
  }

  static void FreeAllocations() {
    foreach (IntPtr ptr in Allocations) Marshal.FreeHGlobal(ptr);
    Allocations.Clear();
  }

  public static double? ReadUtilization() => WithAdl(count => {
    double? busiest = null;
    for (int i = 0; i < count; i++) {
      int value = -1;
      try {
        var status = new Od6Status { activity = -1 };
        if (ADL_Overdrive6_CurrentStatus_Get(i, ref status) == 0) value = status.activity;
      } catch (EntryPointNotFoundException) { }
      if (value < 0 || value > 100) {
        try {
          var activity = new Od5Activity { size = Marshal.SizeOf<Od5Activity>(), activity = -1 };
          if (ADL_Overdrive5_CurrentActivity_Get(i, ref activity) == 0) value = activity.activity;
        } catch (EntryPointNotFoundException) { }
      }
      if (value is >= 0 and <= 100) busiest = Math.Max(busiest ?? 0, value);
    }
    return busiest;
  });

  public static double? Read() => WithAdl(count => {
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
    return null;
  });
  public static string Diagnose() {
    lock (Gate) {
      bool initialized = false;
      try {
        int create = ADL_Main_Control_Create(Allocator, 1);
        if (create != 0) return "ADL initialization: " + create;
        initialized = true;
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
      } catch (Exception e) { return e.Message; }
      finally {
        if (initialized) ADL_Main_Control_Destroy();
        FreeAllocations();
      }
    }
  }
}
