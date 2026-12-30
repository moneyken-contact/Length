using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Length
{
    internal static class MonitorBrightness
    {
        private const uint ActivePaths = 2;
        private const uint Hdmi = 5;
        private const byte Luminance = 0x10;

        internal sealed class Reading
        {
            public string DevicePath;
            public string Name;
            public uint Minimum;
            public uint Current;
            public uint Maximum;
            public bool UsesVcp;

            public int Percent
            {
                get { return (int)Math.Round(100.0 * (Current - Minimum) / (Maximum - Minimum)); }
            }
        }

        internal static Reading Read()
        {
            bool foundHdmi = false;
            foreach (var target in GetHdmiTargets())
            {
                foundHdmi = true;
                var reading = WithPhysicalMonitor(target.Key, handle =>
                {
                    int codeType;
                    uint min = 0, current, max;
                    bool usesVcp = GetVCPFeatureAndVCPFeatureReply(handle, Luminance, out codeType, out current, out max)
                        && max > 0 && current <= max;
                    if (!usesVcp && (!GetMonitorBrightness(handle, out min, out current, out max)
                        || min >= max || current < min || current > max))
                        return null;

                    return new Reading
                    {
                        DevicePath = target.Value.MonitorDevicePath,
                        Name = target.Value.FriendlyName,
                        Minimum = min,
                        Current = current,
                        Maximum = max,
                        UsesVcp = usesVcp
                    };
                });
                if (reading != null)
                    return reading;
            }

            throw new InvalidOperationException(foundHdmi
                ? "Монитор HDMI не отвечает на команды яркости. Проверьте DDC/CI в меню монитора."
                : "Отдельный активный монитор HDMI не найден. При дублировании выберите «Расширить».");
        }

        internal static string Apply(Reading reading, int percent)
        {
            uint value = reading.Minimum + (uint)Math.Round((reading.Maximum - reading.Minimum) * percent / 100.0);
            return WriteRaw(reading, value, value != reading.Current);
        }

        internal static string WriteRaw(Reading reading, uint value, bool write = true)
        {
            foreach (var target in GetHdmiTargets())
            {
                if (!String.Equals(target.Value.MonitorDevicePath, reading.DevicePath, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!write)
                    return target.Key;

                var result = WithPhysicalMonitor(target.Key, handle =>
                {
                    if (reading.UsesVcp && SetVCPFeature(handle, Luminance, value))
                        return reading;

                    int error = reading.UsesVcp ? Marshal.GetLastWin32Error() : 0;
                    uint min, current, max;
                    if (!reading.UsesVcp)
                    {
                        if (SetMonitorBrightness(handle, value))
                            return reading;
                        error = Marshal.GetLastWin32Error();
                    }
                    else if (GetMonitorBrightness(handle, out min, out current, out max) && max > min)
                    {
                        double fraction = (double)(value - reading.Minimum) / (reading.Maximum - reading.Minimum);
                        if (SetMonitorBrightness(handle, min + (uint)Math.Round((max - min) * fraction)))
                            return reading;
                        error = Marshal.GetLastWin32Error();
                    }

                    throw new Win32Exception(error, "Не удалось изменить яркость монитора HDMI.");
                });
                if (result != null)
                {
                    reading.Current = value;
                    return target.Key;
                }
                break;
            }
            throw new InvalidOperationException("Не удалось изменить яркость монитора HDMI.");
        }

        private static IEnumerable<KeyValuePair<string, TargetDeviceName>> GetHdmiTargets()
        {
            var paths = QueryActivePaths();
            var sourceNames = new string[paths.Length];
            var sourceCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < paths.Length; i++)
            {
                var source = new SourceDeviceName();
                source.Header = Header(1, Marshal.SizeOf(typeof(SourceDeviceName)), paths[i].Source.Adapter, paths[i].Source.Id);
                int error = GetSourceDeviceName(ref source);
                if (error != 0)
                    throw new Win32Exception(error, "Не удалось определить источники изображения Windows.");
                sourceNames[i] = source.Name;
                int count;
                sourceCounts.TryGetValue(source.Name, out count);
                sourceCounts[source.Name] = count + 1;
            }

            for (int i = 0; i < paths.Length; i++)
            {
                var target = paths[i].Target;
                // In clone mode an HMONITOR can represent several physical displays.
                if (target.OutputTechnology != Hdmi || target.Available == 0 || sourceCounts[sourceNames[i]] != 1)
                    continue;

                var name = new TargetDeviceName();
                name.Header = Header(2, Marshal.SizeOf(typeof(TargetDeviceName)), target.Adapter, target.Id);
                if (GetTargetDeviceName(ref name) == 0 && !String.IsNullOrEmpty(name.MonitorDevicePath))
                    yield return new KeyValuePair<string, TargetDeviceName>(sourceNames[i], name);
            }
        }

        private static PathInfo[] QueryActivePaths()
        {
            const int InsufficientBuffer = 122;
            int error = InsufficientBuffer;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                uint pathCount, modeCount;
                error = GetDisplayConfigBufferSizes(ActivePaths, out pathCount, out modeCount);
                if (error != 0)
                    break;

                var paths = new PathInfo[pathCount];
                var modes = new ModeInfo[modeCount];
                error = QueryDisplayConfig(ActivePaths, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
                if (error == InsufficientBuffer)
                    continue;
                if (error != 0)
                    break;

                Array.Resize(ref paths, (int)pathCount);
                return paths;
            }
            throw new Win32Exception(error, "Не удалось прочитать конфигурацию мониторов Windows.");
        }

        private static Reading WithPhysicalMonitor(string source, Func<IntPtr, Reading> useMonitor)
        {
            IntPtr logicalMonitor = IntPtr.Zero;
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (monitor, dc, rect, data) =>
            {
                var info = new MonitorInfo();
                info.Size = Marshal.SizeOf(typeof(MonitorInfo));
                if (!GetMonitorInfo(monitor, ref info) || !String.Equals(source, info.Device, StringComparison.OrdinalIgnoreCase))
                    return true;
                logicalMonitor = monitor;
                return false;
            }, IntPtr.Zero);

            uint count;
            if (logicalMonitor == IntPtr.Zero || !GetNumberOfPhysicalMonitorsFromHMONITOR(logicalMonitor, out count) || count != 1)
                return null;

            var physical = new PhysicalMonitor[1];
            if (!GetPhysicalMonitorsFromHMONITOR(logicalMonitor, count, physical))
                return null;

            try { return useMonitor(physical[0].Handle); }
            finally { DestroyPhysicalMonitor(physical[0].Handle); }
        }

        private static DeviceInfoHeader Header(uint type, int size, AdapterId adapter, uint id)
        {
            return new DeviceInfoHeader { Type = type, Size = (uint)size, Adapter = adapter, Id = id };
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AdapterId { public uint Low; public int High; }

        [StructLayout(LayoutKind.Sequential)]
        private struct PathSource { public AdapterId Adapter; public uint Id, ModeIndex, Status; }

        [StructLayout(LayoutKind.Sequential)]
        private struct PathTarget
        {
            public AdapterId Adapter;
            public uint Id, ModeIndex, OutputTechnology, Rotation, Scaling, RefreshNumerator, RefreshDenominator,
                ScanLineOrdering, Available, Status;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PathInfo { public PathSource Source; public PathTarget Target; public uint Flags; }

        // The native mode union occupies 48 bytes and contains an aligned UINT64.
        [StructLayout(LayoutKind.Explicit, Size = 64)]
        private struct ModeInfo { [FieldOffset(16)] public ulong FirstUnionField; }

        [StructLayout(LayoutKind.Sequential)]
        private struct DeviceInfoHeader { public uint Type, Size; public AdapterId Adapter; public uint Id; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SourceDeviceName
        {
            public DeviceInfoHeader Header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct TargetDeviceName
        {
            public DeviceInfoHeader Header;
            public uint Flags, OutputTechnology;
            public ushort Manufacturer, ProductCode;
            public uint ConnectorInstance;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string FriendlyName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string MonitorDevicePath;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MonitorInfo
        {
            public int Size;
            public int Left, Top, Right, Bottom, WorkLeft, WorkTop, WorkRight, WorkBottom;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PhysicalMonitor
        {
            public IntPtr Handle;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        }

        private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);

        [DllImport("user32.dll")]
        private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")]
        private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [Out] PathInfo[] paths,
            ref uint modeCount, [Out] ModeInfo[] modes, IntPtr topology);
        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
        private static extern int GetSourceDeviceName(ref SourceDeviceName request);
        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
        private static extern int GetTargetDeviceName(ref TargetDeviceName request);
        [DllImport("user32.dll")]
        private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr handle, ref MonitorInfo info);
        [DllImport("dxva2.dll")]
        private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
        [DllImport("dxva2.dll")]
        private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] PhysicalMonitor[] physical);
        [DllImport("dxva2.dll")]
        private static extern bool DestroyPhysicalMonitor(IntPtr handle);
        [DllImport("dxva2.dll")]
        private static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr handle, byte code, out int type, out uint current, out uint maximum);
        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool SetVCPFeature(IntPtr handle, byte code, uint value);
        [DllImport("dxva2.dll")]
        private static extern bool GetMonitorBrightness(IntPtr handle, out uint minimum, out uint current, out uint maximum);
        [DllImport("dxva2.dll", SetLastError = true)]
        private static extern bool SetMonitorBrightness(IntPtr handle, uint value);
    }
}
