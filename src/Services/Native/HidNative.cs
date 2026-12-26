using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace VoltTray.Services.Native
{
    public class HidInterfaceInfo
    {
        public string DevicePath { get; set; }
        public int VendorId { get; set; }
        public int ProductId { get; set; }
        public int VersionNumber { get; set; }
        public ushort UsagePage { get; set; }
        public ushort Usage { get; set; }
        public ushort InputReportLength { get; set; }
        public ushort OutputReportLength { get; set; }
        public ushort FeatureReportLength { get; set; }
        public string ProductName { get; set; }
        public string Manufacturer { get; set; }
        public string SerialNumber { get; set; }

        public HidInterfaceInfo()
        {
            DevicePath = string.Empty;
            ProductName = string.Empty;
            Manufacturer = string.Empty;
            SerialNumber = string.Empty;
        }
    }

    public static class HidNative
    {
        public const uint DIGCF_PRESENT = 0x00000002;
        public const uint DIGCF_DEVICEINTERFACE = 0x00000010;

        public const uint GENERIC_READ = 0x80000000;
        public const uint GENERIC_WRITE = 0x40000000;
        public const uint FILE_SHARE_READ = 0x00000001;
        public const uint FILE_SHARE_WRITE = 0x00000002;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_OVERLAPPED = 0x40000000;

        public const uint WAIT_OBJECT_0 = 0x00000000;
        public const int ERROR_IO_PENDING = 997;

        public const int HIDP_STATUS_SUCCESS = 0x00110000;

        public enum HIDP_REPORT_TYPE : int
        {
            HidP_Input = 0,
            HidP_Output = 1,
            HidP_Feature = 2
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVICE_INTERFACE_DATA
        {
            public uint cbSize;
            public Guid InterfaceClassGuid;
            public uint Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [StructLayout(LayoutKind.Explicit, Size = 72)]
        public struct HIDP_VALUE_CAPS
        {
            [FieldOffset(0)] public ushort UsagePage;
            [FieldOffset(2)] public byte ReportID;
            [FieldOffset(3)] public byte IsAlias;
            [FieldOffset(4)] public ushort BitField;
            [FieldOffset(6)] public ushort LinkCollection;
            [FieldOffset(8)] public ushort LinkUsage;
            [FieldOffset(10)] public ushort LinkUsagePage;
            [FieldOffset(12)] public byte IsRange;
            [FieldOffset(13)] public byte IsStringRange;
            [FieldOffset(14)] public byte IsDesignatorRange;
            [FieldOffset(15)] public byte IsAbsolute;
            [FieldOffset(16)] public byte HasNull;
            [FieldOffset(17)] public byte Reserved;
            [FieldOffset(18)] public ushort BitSize;
            [FieldOffset(20)] public ushort ReportCount;
            [FieldOffset(32)] public uint UnitsExp;
            [FieldOffset(36)] public uint Units;
            [FieldOffset(40)] public int LogicalMin;
            [FieldOffset(44)] public int LogicalMax;
            [FieldOffset(48)] public int PhysicalMin;
            [FieldOffset(52)] public int PhysicalMax;
            [FieldOffset(56)] public ushort UsageMin;
            [FieldOffset(58)] public ushort UsageMax;
            [FieldOffset(56)] public ushort Usage;
            [FieldOffset(68)] public ushort DataIndexMin;
            [FieldOffset(70)] public ushort DataIndexMax;
        }

        [StructLayout(LayoutKind.Explicit, Size = 72)]
        public struct HIDP_BUTTON_CAPS
        {
            [FieldOffset(0)] public ushort UsagePage;
            [FieldOffset(2)] public byte ReportID;
            [FieldOffset(3)] public byte IsAlias;
            [FieldOffset(4)] public ushort BitField;
            [FieldOffset(6)] public ushort LinkCollection;
            [FieldOffset(8)] public ushort LinkUsage;
            [FieldOffset(10)] public ushort LinkUsagePage;
            [FieldOffset(12)] public byte IsRange;
            [FieldOffset(13)] public byte IsStringRange;
            [FieldOffset(14)] public byte IsDesignatorRange;
            [FieldOffset(15)] public byte IsAbsolute;
            [FieldOffset(56)] public ushort UsageMin;
            [FieldOffset(58)] public ushort UsageMax;
            [FieldOffset(56)] public ushort Usage;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct XINPUT_BATTERY_INFORMATION
        {
            public byte BatteryType;
            public byte BatteryLevel;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DEV_BROADCAST_DEVICEINTERFACE
        {
            public int dbcc_size;
            public int dbcc_devicetype;
            public int dbcc_reserved;
            public Guid dbcc_classguid;
            public short dbcc_name;
        }

        [DllImport("hid.dll")]
        public static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevsW(
            ref Guid classGuid,
            string enumerator,
            IntPtr hwndParent,
            uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInterfaces(
            IntPtr deviceInfoSet,
            IntPtr deviceInfoData,
            ref Guid interfaceClassGuid,
            uint memberIndex,
            ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceInterfaceDetailW(
            IntPtr deviceInfoSet,
            ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData,
            IntPtr deviceInterfaceDetailData,
            uint deviceInterfaceDetailDataSize,
            out uint requiredSize,
            IntPtr deviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFileW(
            string lpFileName,
            uint dwDesiredAccess,
            uint dwShareMode,
            IntPtr lpSecurityAttributes,
            uint dwCreationDisposition,
            uint dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadFile(
            SafeFileHandle hFile,
            IntPtr lpBuffer,
            uint nNumberOfBytesToRead,
            out uint lpNumberOfBytesRead,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool WriteFile(
            SafeFileHandle hFile,
            IntPtr lpBuffer,
            uint nNumberOfBytesToWrite,
            out uint lpNumberOfBytesWritten,
            IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetOverlappedResult(
            SafeFileHandle hFile,
            IntPtr lpOverlapped,
            out uint lpNumberOfBytesTransferred,
            bool bWait);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CancelIoEx(SafeFileHandle hFile, IntPtr lpOverlapped);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetAttributes(SafeFileHandle hidDeviceObject, ref HIDD_ATTRIBUTES attributes);

        [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool HidD_GetProductString(SafeFileHandle hidDeviceObject, byte[] buffer, int bufferLength);

        [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool HidD_GetManufacturerString(SafeFileHandle hidDeviceObject, byte[] buffer, int bufferLength);

        [DllImport("hid.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool HidD_GetSerialNumberString(SafeFileHandle hidDeviceObject, byte[] buffer, int bufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetPreparsedData(SafeFileHandle hidDeviceObject, out IntPtr preparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetFeature(SafeFileHandle hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_SetFeature(SafeFileHandle hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_GetInputReport(SafeFileHandle hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_SetOutputReport(SafeFileHandle hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        public static extern bool HidD_FlushQueue(SafeFileHandle hidDeviceObject);

        [DllImport("hid.dll")]
        public static extern int HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);

        [DllImport("hid.dll")]
        public static extern int HidP_GetValueCaps(
            HIDP_REPORT_TYPE reportType,
            [Out] HIDP_VALUE_CAPS[] valueCaps,
            ref ushort valueCapsLength,
            IntPtr preparsedData);

        [DllImport("hid.dll")]
        public static extern int HidP_GetButtonCaps(
            HIDP_REPORT_TYPE reportType,
            [Out] HIDP_BUTTON_CAPS[] buttonCaps,
            ref ushort buttonCapsLength,
            IntPtr preparsedData);

        [DllImport("hid.dll")]
        public static extern int HidP_GetUsageValue(
            HIDP_REPORT_TYPE reportType,
            ushort usagePage,
            ushort linkCollection,
            ushort usage,
            out uint usageValue,
            IntPtr preparsedData,
            byte[] report,
            uint reportLength);

        [DllImport("hid.dll")]
        public static extern int HidP_GetUsages(
            HIDP_REPORT_TYPE reportType,
            ushort usagePage,
            ushort linkCollection,
            [Out] ushort[] usageList,
            ref uint usageLength,
            IntPtr preparsedData,
            byte[] report,
            uint reportLength);

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetBatteryInformation")]
        public static extern uint XInputGetBatteryInformation(
            uint dwUserIndex,
            byte devType,
            out XINPUT_BATTERY_INFORMATION pBatteryInformation);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr RegisterDeviceNotificationW(
            IntPtr hRecipient,
            IntPtr notificationFilter,
            uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterDeviceNotification(IntPtr handle);

        public static List<string> EnumerateHidDevicePaths()
        {
            List<string> paths = new List<string>();
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);

            IntPtr devInfoSet = SetupDiGetClassDevsW(
                ref hidGuid,
                null,
                IntPtr.Zero,
                DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);

            if (devInfoSet == IntPtr.Zero || devInfoSet == new IntPtr(-1))
            {
                return paths;
            }

            try
            {
                SP_DEVICE_INTERFACE_DATA ifData = new SP_DEVICE_INTERFACE_DATA();
                ifData.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));

                uint index = 0;
                while (SetupDiEnumDeviceInterfaces(devInfoSet, IntPtr.Zero, ref hidGuid, index, ref ifData))
                {
                    index++;
                    uint requiredSize = 0;
                    SetupDiGetDeviceInterfaceDetailW(devInfoSet, ref ifData, IntPtr.Zero, 0, out requiredSize, IntPtr.Zero);
                    if (requiredSize <= 4) continue;

                    IntPtr detailBuf = Marshal.AllocHGlobal((int)requiredSize);
                    try
                    {
                        int cbSize = IntPtr.Size == 8 ? 8 : 6;
                        Marshal.WriteInt32(detailBuf, cbSize);
                        if (SetupDiGetDeviceInterfaceDetailW(devInfoSet, ref ifData, detailBuf, requiredSize, out requiredSize, IntPtr.Zero))
                        {
                            IntPtr pathPtr = new IntPtr(detailBuf.ToInt64() + 4);
                            string path = Marshal.PtrToStringUni(pathPtr);
                            if (!string.IsNullOrEmpty(path))
                            {
                                paths.Add(path);
                            }
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detailBuf);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(devInfoSet);
            }

            return paths;
        }

        public static string ReadHidString(SafeFileHandle handle, Func<SafeFileHandle, byte[], int, bool> getter)
        {
            byte[] buf = new byte[256];
            try
            {
                if (getter(handle, buf, buf.Length))
                {
                    string s = Encoding.Unicode.GetString(buf);
                    int idx = s.IndexOf('\0');
                    if (idx >= 0) s = s.Substring(0, idx);
                    return s.Trim();
                }
            }
            catch
            {
            }
            return string.Empty;
        }

        public static HidInterfaceInfo InspectHidInterface(string devicePath)
        {
            using (SafeFileHandle handle = CreateFileW(
                devicePath,
                0,
                FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero,
                OPEN_EXISTING,
                0,
                IntPtr.Zero))
            {
                if (handle.IsInvalid) return null;

                HIDD_ATTRIBUTES attrs = new HIDD_ATTRIBUTES();
                attrs.Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES));
                if (!HidD_GetAttributes(handle, ref attrs))
                {
                    return null;
                }

                HidInterfaceInfo info = new HidInterfaceInfo();
                info.DevicePath = devicePath;
                info.VendorId = attrs.VendorID;
                info.ProductId = attrs.ProductID;
                info.VersionNumber = attrs.VersionNumber;
                info.ProductName = ReadHidString(handle, HidD_GetProductString);
                info.Manufacturer = ReadHidString(handle, HidD_GetManufacturerString);
                info.SerialNumber = ReadHidString(handle, HidD_GetSerialNumberString);

                IntPtr ppd = IntPtr.Zero;
                if (HidD_GetPreparsedData(handle, out ppd))
                {
                    try
                    {
                        HIDP_CAPS caps;
                        if (HidP_GetCaps(ppd, out caps) == HIDP_STATUS_SUCCESS)
                        {
                            info.UsagePage = caps.UsagePage;
                            info.Usage = caps.Usage;
                            info.InputReportLength = caps.InputReportByteLength;
                            info.OutputReportLength = caps.OutputReportByteLength;
                            info.FeatureReportLength = caps.FeatureReportByteLength;
                        }
                    }
                    finally
                    {
                        HidD_FreePreparsedData(ppd);
                    }
                }

                return info;
            }
        }

        public static bool WriteOverlapped(SafeFileHandle handle, byte[] data, int timeoutMs)
        {
            if (data == null || data.Length == 0) return false;

            using (ManualResetEvent evt = new ManualResetEvent(false))
            {
                GCHandle pinnedBuf = GCHandle.Alloc(data, GCHandleType.Pinned);
                int ovSize = Marshal.SizeOf(typeof(NativeOverlapped));
                IntPtr ovPtr = Marshal.AllocHGlobal(ovSize);
                try
                {
                    NativeOverlapped ov = new NativeOverlapped();
                    ov.EventHandle = evt.SafeWaitHandle.DangerousGetHandle();
                    Marshal.StructureToPtr(ov, ovPtr, false);

                    uint written = 0;
                    bool ok = WriteFile(handle, pinnedBuf.AddrOfPinnedObject(), (uint)data.Length, out written, ovPtr);
                    if (!ok)
                    {
                        int err = Marshal.GetLastWin32Error();
                        if (err != ERROR_IO_PENDING) return false;
                        if (!evt.WaitOne(timeoutMs))
                        {
                            CancelIoEx(handle, ovPtr);
                            GetOverlappedResult(handle, ovPtr, out written, true);
                            return false;
                        }
                        if (!GetOverlappedResult(handle, ovPtr, out written, false))
                        {
                            return false;
                        }
                    }
                    return written > 0;
                }
                finally
                {
                    Marshal.FreeHGlobal(ovPtr);
                    if (pinnedBuf.IsAllocated) pinnedBuf.Free();
                }
            }
        }

        public static int ReadOverlapped(SafeFileHandle handle, byte[] buffer, int timeoutMs)
        {
            if (buffer == null || buffer.Length == 0) return 0;

            using (ManualResetEvent evt = new ManualResetEvent(false))
            {
                GCHandle pinnedBuf = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                int ovSize = Marshal.SizeOf(typeof(NativeOverlapped));
                IntPtr ovPtr = Marshal.AllocHGlobal(ovSize);
                try
                {
                    NativeOverlapped ov = new NativeOverlapped();
                    ov.EventHandle = evt.SafeWaitHandle.DangerousGetHandle();
                    Marshal.StructureToPtr(ov, ovPtr, false);

                    uint bytesRead = 0;
                    bool ok = ReadFile(handle, pinnedBuf.AddrOfPinnedObject(), (uint)buffer.Length, out bytesRead, ovPtr);
                    if (!ok)
                    {
                        int err = Marshal.GetLastWin32Error();
                        if (err != ERROR_IO_PENDING) return 0;
                        if (!evt.WaitOne(timeoutMs))
                        {
                            CancelIoEx(handle, ovPtr);
                            GetOverlappedResult(handle, ovPtr, out bytesRead, true);
                            return 0;
                        }
                        if (!GetOverlappedResult(handle, ovPtr, out bytesRead, false))
                        {
                            return 0;
                        }
                    }
                    return (int)bytesRead;
                }
                finally
                {
                    Marshal.FreeHGlobal(ovPtr);
                    if (pinnedBuf.IsAllocated) pinnedBuf.Free();
                }
            }
        }
    }
}
