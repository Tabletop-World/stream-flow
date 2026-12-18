using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management;

public class HardwareMetrics {
  public static double? GpuLoad() {
    try {
      var engines = new Dictionary<string, double>();
      using (var search = new ManagementObjectSearcher("root\\cimv2",
        "SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine")) {
        foreach (ManagementObject item in search.Get()) {
          string name = Convert.ToString(item["Name"]);
          int start = name.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
          if (start < 0) continue;
          string engine = name.Substring(start);
          double value = Convert.ToDouble(item["UtilizationPercentage"], CultureInfo.InvariantCulture);
          if (!engines.ContainsKey(engine)) engines[engine] = 0;
          engines[engine] += value;
        }
      }
      if (engines.Count == 0) return null;
      double max = 0;
      foreach (double value in engines.Values) max = Math.Max(max, value);
      return Math.Min(100, max);
    } catch { return null; }
  }
  public static double? GpuTemperature() {
    double? amd = AmdTemperature.Read();
    if (amd.HasValue) return amd;
    foreach (string ns in new string[] { "root\\LibreHardwareMonitor", "root\\OpenHardwareMonitor" }) {
      try {
        double? preferred = null, maximum = null;
        using (var search = new ManagementObjectSearcher(ns, "SELECT Name, Parent, Value FROM Sensor WHERE SensorType = 'Temperature'")) {
          foreach (ManagementObject item in search.Get()) {
            string parent = Convert.ToString(item["Parent"]).ToLowerInvariant();
            if (!parent.StartsWith("/gpu-") && !parent.StartsWith("/gpu/")) continue;
            if (item["Value"] == null) continue;
            double value = Convert.ToDouble(item["Value"], CultureInfo.InvariantCulture);
            if (value <= 0 || value > 150) continue;
            string name = Convert.ToString(item["Name"]).ToLowerInvariant();
            if (name == "gpu core" || name == "gpu temperature") preferred = value;
            maximum = maximum.HasValue ? Math.Max(maximum.Value, value) : value;
          }
        }
        if (preferred.HasValue || maximum.HasValue) return preferred ?? maximum;
      } catch { }
    }
    return null;
  }
  public static string Json() {
    double? gpu = GpuLoad(), temp = GpuTemperature();
    return "{\"gpu\":" + Number(gpu) + ",\"temp\":" + Number(temp) + "}";
  }
  static string Number(double? value) {
    return value.HasValue ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) : "null";
  }
}
