using System.Runtime.InteropServices;
using HaloDeck.Core.MultiScreen;
using static HaloDeck.App.Native.MultiScreen.MultiScreenNative;

namespace HaloDeck.App.Native.MultiScreen;

/// <summary>QueryDisplayConfig + EnumDisplayMonitors 的真实实现。</summary>
internal sealed class Win32DisplaySource : IDisplaySource
{
    public IReadOnlyList<DisplayTargetRaw> QueryTargets()
    {
        using var dpiScope = PerMonitorDpi();
        var result = new List<DisplayTargetRaw>();
        DISPLAYCONFIG_PATH_INFO[] paths;
        uint pathCount = 0;

        for (int attempt = 0; ; attempt++)
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out pathCount, out uint modeCount) != ERROR_SUCCESS)
                return result;
            paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
            int rc = QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, 0);
            if (rc == ERROR_SUCCESS) break;
            if (rc != ERROR_INSUFFICIENT_BUFFER || attempt >= 3) return result;
        }

        for (int i = 0; i < pathCount; i++)
        {
            var p = paths[i];
            var src = new DISPLAYCONFIG_SOURCE_DEVICE_NAME
            {
                header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME,
                    size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>(),
                    adapterId = p.sourceInfo.adapterId,
                    id = p.sourceInfo.id
                },
                viewGdiDeviceName = ""
            };
            string gdi = DisplayConfigGetDeviceInfo(ref src) == ERROR_SUCCESS ? src.viewGdiDeviceName ?? "" : "";

            var tgt = new DISPLAYCONFIG_TARGET_DEVICE_NAME
            {
                header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                {
                    type = DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME,
                    size = (uint)Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>(),
                    adapterId = p.targetInfo.adapterId,
                    id = p.targetInfo.id
                },
                monitorFriendlyDeviceName = "",
                monitorDevicePath = ""
            };
            bool hasName = DisplayConfigGetDeviceInfo(ref tgt) == ERROR_SUCCESS;
            bool edidValid = hasName && (tgt.flags & TARGET_NAME_FLAG_EDID_IDS_VALID) != 0;

            double? hz = null;
            if (p.targetInfo.refreshRate.Denominator != 0 && p.targetInfo.refreshRate.Numerator != 0)
                hz = (double)p.targetInfo.refreshRate.Numerator / p.targetInfo.refreshRate.Denominator;

            result.Add(new DisplayTargetRaw
            {
                SourceKey = $"{p.sourceInfo.adapterId.HighPart:X8}{p.sourceInfo.adapterId.LowPart:X8}:{p.sourceInfo.id}",
                GdiDeviceName = gdi,
                MonitorDevicePath = hasName ? tgt.monitorDevicePath ?? "" : "",
                FriendlyName = hasName ? tgt.monitorFriendlyDeviceName ?? "" : "",
                EdidManufactureId = edidValid ? tgt.edidManufactureId : null,
                EdidProductCodeId = edidValid ? tgt.edidProductCodeId : null,
                OutputTechnology = hasName ? tgt.outputTechnology : p.targetInfo.outputTechnology,
                RefreshRateHz = hz
            });
        }
        return result;
    }

    public IReadOnlyList<MonitorRaw> QueryMonitors()
    {
        using var dpiScope = PerMonitorDpi();
        var handles = new List<nint>();
        MonitorEnumProc proc = (nint h, nint hdc, ref RECT r, nint data) =>
        {
            handles.Add(h);
            return true;
        };
        EnumDisplayMonitors(0, 0, proc, 0);
        GC.KeepAlive(proc);

        var list = new List<MonitorRaw>();
        foreach (var h in handles)
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>(), szDevice = "" };
            if (!GetMonitorInfo(h, ref mi)) continue;
            int dpi = 96;
            try
            {
                if (GetDpiForMonitor(h, 0, out uint dx, out _) == 0 && dx > 0) dpi = (int)dx;
            }
            catch
            {
                // shcore 不可用：按 96
            }
            list.Add(new MonitorRaw
            {
                Handle = h,
                GdiDeviceName = mi.szDevice ?? "",
                Bounds = RectI.FromLtrb(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom),
                WorkArea = RectI.FromLtrb(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom),
                IsPrimary = (mi.dwFlags & MONITORINFOF_PRIMARY) != 0,
                Dpi = dpi
            });
        }
        return list;
    }

    /// <summary>SetDisplayConfig(SDC_TOPOLOGY_EXTEND | SDC_APPLY)。返回 Win32 错误码。</summary>
    public static int SetTopologyExtend() => SetDisplayConfig(0, 0, 0, 0, SDC_TOPOLOGY_EXTEND | SDC_APPLY);
}
