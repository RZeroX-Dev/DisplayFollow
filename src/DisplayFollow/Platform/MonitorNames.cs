using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DisplayFollow.Platform;

/// <summary>
/// Looks up the friendly model name of each active monitor (the name Windows Settings shows,
/// read from the monitor's EDID), keyed by GDI device name such as <c>\\.\DISPLAY1</c>.
/// </summary>
internal static partial class MonitorNames
{
    public static unsafe IReadOnlyDictionary<string, string> Query()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out var pathCount, out var modeCount) != 0)
                return result;

            var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
            fixed (DISPLAYCONFIG_PATH_INFO* pathBuffer = paths)
            fixed (DISPLAYCONFIG_MODE_INFO* modeBuffer = modes)
            {
                if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, pathBuffer, ref modeCount, modeBuffer, 0) != 0)
                    return result;
            }

            for (var pathIndex = 0; pathIndex < pathCount; pathIndex++)
            {
                var path = paths[pathIndex];

                var source = new DISPLAYCONFIG_SOURCE_DEVICE_NAME();
                source.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME;
                source.header.size = (uint)Unsafe.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>();
                source.header.adapterId = path.sourceInfo.adapterId;
                source.header.id = path.sourceInfo.id;
                if (GetSourceDeviceName(ref source) != 0) continue;

                var target = new DISPLAYCONFIG_TARGET_DEVICE_NAME();
                target.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME;
                target.header.size = (uint)Unsafe.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>();
                target.header.adapterId = path.targetInfo.adapterId;
                target.header.id = path.targetInfo.id;
                if (GetTargetDeviceName(ref target) != 0) continue;

                var name = new string(target.monitorFriendlyDeviceName).Trim();
                if (name.Length == 0)
                    name = target.outputTechnology is OUTPUT_TECHNOLOGY_INTERNAL or OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED
                           or OUTPUT_TECHNOLOGY_UDI_EMBEDDED
                        ? "Built-in display"
                        : "";

                // With duplicated displays several targets share one source; keep the first name.
                var gdiDeviceName = new string(source.viewGdiDeviceName);
                if (name.Length > 0 && gdiDeviceName.Length > 0)
                    result.TryAdd(gdiDeviceName, name);
            }
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            // Very old Windows: no friendly names, callers fall back to "Display N".
        }

        return result;
    }

    private const uint QDC_ONLY_ACTIVE_PATHS = 0x2;
    private const uint DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME = 1;
    private const uint DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME = 2;
    private const uint OUTPUT_TECHNOLOGY_INTERNAL = 0x80000000;
    private const uint OUTPUT_TECHNOLOGY_DISPLAYPORT_EMBEDDED = 11;
    private const uint OUTPUT_TECHNOLOGY_UDI_EMBEDDED = 13;

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID { public uint LowPart; public int HighPart; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_SOURCE_INFO
    {
        public LUID adapterId;
        public uint id;
        public uint modeInfoIdx;
        public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_TARGET_INFO
    {
        public LUID adapterId;
        public uint id;
        public uint modeInfoIdx;
        public uint outputTechnology;
        public uint rotation;
        public uint scaling;
        public uint refreshRateNumerator;
        public uint refreshRateDenominator;
        public uint scanLineOrdering;
        public int targetAvailable;
        public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_INFO
    {
        public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo;
        public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo;
        public uint flags;
    }

    // Only needed as a correctly sized buffer (64 bytes); its union contents are never read.
    [StructLayout(LayoutKind.Sequential, Size = 64)]
    private struct DISPLAYCONFIG_MODE_INFO
    {
        public uint infoType;
        public uint id;
        public LUID adapterId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_DEVICE_INFO_HEADER
    {
        public uint type;
        public uint size;
        public LUID adapterId;
        public uint id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct DISPLAYCONFIG_SOURCE_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        public fixed char viewGdiDeviceName[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct DISPLAYCONFIG_TARGET_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        public uint flags;
        public uint outputTechnology;
        public ushort edidManufactureId;
        public ushort edidProductCodeId;
        public uint connectorInstance;
        public fixed char monitorFriendlyDeviceName[64];
        public fixed char monitorDevicePath[128];
    }

    [LibraryImport("user32.dll")]
    private static partial int GetDisplayConfigBufferSizes(uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);

    [LibraryImport("user32.dll")]
    private static unsafe partial int QueryDisplayConfig(uint flags,
        ref uint numPathArrayElements, DISPLAYCONFIG_PATH_INFO* pathArray,
        ref uint numModeInfoArrayElements, DISPLAYCONFIG_MODE_INFO* modeInfoArray,
        nint currentTopologyId);

    // The same Win32 function, declared twice because it takes a different request packet per query type.
    [LibraryImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static partial int GetSourceDeviceName(ref DISPLAYCONFIG_SOURCE_DEVICE_NAME requestPacket);

    [LibraryImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    private static partial int GetTargetDeviceName(ref DISPLAYCONFIG_TARGET_DEVICE_NAME requestPacket);
}
