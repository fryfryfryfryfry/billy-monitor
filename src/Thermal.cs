using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Billy
{
    // Optional, read-only HWiNFO gadget output. The timestamp covers the registry key,
    // so this freshness check is a feed heartbeat, not a per-sensor guarantee.
    internal static class Thermal
    {
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int RegQueryInfoKeyW(SafeRegistryHandle key, IntPtr name, IntPtr nameSize,
            IntPtr reserved, IntPtr subkeys, IntPtr maxSubKey, IntPtr maxClass, IntPtr values,
            IntPtr maxName, IntPtr maxValue, IntPtr descriptor, out long lastWrite);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int RegEnumValueW(SafeRegistryHandle key, uint index, StringBuilder name,
            ref uint length, IntPtr reserved, IntPtr type, IntPtr data, IntPtr size);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int RegQueryValueExW(SafeRegistryHandle key, string name, IntPtr reserved,
            out uint type, [Out] byte[] value, ref uint size);

        static long Timestamp(SafeRegistryHandle key)
        {
            IntPtr n = IntPtr.Zero;
            long stamp;
            return RegQueryInfoKeyW(key, n, n, n, n, n, n, n, n, n, n, out stamp) == 0 ? stamp : 0;
        }

        // Avoid arbitrary allocations or environment expansion from user-writable keys.
        static string ReadText(SafeRegistryHandle key, string name, byte[] buffer)
        {
            uint type, size = (uint)buffer.Length;
            if (RegQueryValueExW(key, name, IntPtr.Zero, out type, buffer, ref size) != 0 ||
                type != 1 || size < 2 || size > buffer.Length || size % 2 != 0) return null;
            return Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0');
        }

        static readonly string[] Labels = { "CPU (Tctl/Tdie)", "CPU Package", "CPU Die (average)" };
        static int Priority(string label)
        {
            if (label != null)
                for (int i = 0; i < Labels.Length; i++)
                    if (String.Equals(label.Trim(), Labels[i], StringComparison.OrdinalIgnoreCase)) return i;
            return Int32.MaxValue;
        }

        internal static double Parse(string sensor, string label, string value, string formatted, double ageSeconds)
        {
            if (!(ageSeconds >= 0 && ageSeconds <= 8) || sensor == null || formatted == null ||
                String.IsNullOrEmpty(value) || Priority(label) == Int32.MaxValue ||
                !sensor.StartsWith("CPU [#0]", StringComparison.OrdinalIgnoreCase)) return double.NaN;
            double c;
            if (!double.TryParse(value.Trim().Replace(',', '.'),
                NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out c)) return double.NaN;
            string unit = formatted.TrimEnd();
            if (unit.EndsWith("°F", StringComparison.OrdinalIgnoreCase)) c = (c - 32) * 5 / 9;
            else if (!unit.EndsWith("°C", StringComparison.OrdinalIgnoreCase)) return double.NaN;
            return c >= -20 && c <= 130 ? c : double.NaN;
        }

        internal static double Read()
        {
            try
            {
                using (RegistryKey source = Registry.CurrentUser.OpenSubKey(@"Software\HWiNFO64\VSB", false))
                {
                    if (source == null) return double.NaN;
                    SafeRegistryHandle key = source.Handle;
                    long stamp = Timestamp(key);
                    double age = (DateTime.UtcNow.ToFileTimeUtc() - stamp) / 10000000.0;
                    if (age < 0 || age > 8) return double.NaN;
                    var field = new StringBuilder(64);
                    var bytes = new byte[1024];
                    int best = Int32.MaxValue;
                    double temp = double.NaN;
                    IntPtr n = IntPtr.Zero;
                    for (uint i = 0; i < 2048 && best != 0; i++)
                    {
                        uint length = (uint)field.Capacity;
                        int status = RegEnumValueW(key, i, field, ref length, n, n, n, n);
                        if (status == 234) continue; // Skip long names.
                        if (status != 0) break;
                        string name = field.ToString();
                        if (!name.StartsWith("Label", StringComparison.OrdinalIgnoreCase)) continue;
                        string suffix = name.Substring(5);
                        uint index;
                        if (!uint.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out index)) continue;
                        string label = ReadText(key, name, bytes);
                        int priority = Priority(label);
                        if (priority >= best) continue;
                        double candidate = Parse(ReadText(key, "Sensor" + suffix, bytes), label,
                            ReadText(key, "ValueRaw" + suffix, bytes), ReadText(key, "Value" + suffix, bytes), age);
                        if (double.IsNaN(candidate)) continue;
                        best = priority;
                        temp = candidate;
                    }
                    if (Timestamp(key) == stamp) return temp;
                }
            }
            catch (System.IO.IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            return double.NaN;
        }
    }
}
