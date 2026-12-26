using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace VoltTray.Services.Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct DEVPROPKEY
    {
        public Guid fmtid;
        public uint pid;

        public DEVPROPKEY(Guid formatId, uint propertyId)
        {
            fmtid = formatId;
            pid = propertyId;
        }
    }

    public static class CfgMgr32Native
    {
        public const uint CR_SUCCESS = 0x00000000;
        public const uint CR_BUFFER_SMALL = 0x0000001A;
        public const uint CM_LOCATE_DEVNODE_NORMAL = 0x00000000;
        public const uint CM_GETIDLIST_FILTER_ENUMERATOR = 0x00000001;
        public const uint CM_GETIDLIST_FILTER_PRESENT = 0x00000100;

        public const uint DEVPROP_TYPE_BYTE = 0x00000003;
        public const uint DEVPROP_TYPE_UINT32 = 0x00000007;
        public const uint DEVPROP_TYPE_UINT64 = 0x00000009;
        public const uint DEVPROP_TYPE_GUID = 0x0000000D;
        public const uint DEVPROP_TYPE_BOOLEAN = 0x00000011;
        public const uint DEVPROP_TYPE_STRING = 0x00000012;
        public const uint DEVPROP_TYPE_STRING_LIST = 0x00002012;

        public static readonly DEVPROPKEY DEVPKEY_Device_DeviceDesc =
            new DEVPROPKEY(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 2);

        public static readonly DEVPROPKEY DEVPKEY_Device_HardwareIds =
            new DEVPROPKEY(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 3);

        public static readonly DEVPROPKEY DEVPKEY_Device_Class =
            new DEVPROPKEY(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 9);

        public static readonly DEVPROPKEY DEVPKEY_Device_Manufacturer =
            new DEVPROPKEY(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 13);

        public static readonly DEVPROPKEY DEVPKEY_Device_FriendlyName =
            new DEVPROPKEY(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);

        public static readonly DEVPROPKEY DEVPKEY_Device_ContainerId =
            new DEVPROPKEY(new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), 2);

        public static readonly DEVPROPKEY DEVPKEY_Device_IsPresent =
            new DEVPROPKEY(new Guid("540B947E-8B40-45BC-A8A2-6A0B894CBDA2"), 5);

        public static readonly DEVPROPKEY DEVPKEY_Device_IsConnected =
            new DEVPROPKEY(new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), 15);

        public static readonly DEVPROPKEY DEVPKEY_Bluetooth_DeviceAddress =
            new DEVPROPKEY(new Guid("2BD67D8B-8BEB-48D5-87E0-6CDA3428040A"), 1);

        public static readonly DEVPROPKEY DEVPKEY_Bluetooth_ClassOfDevice =
            new DEVPROPKEY(new Guid("2BD67D8B-8BEB-48D5-87E0-6CDA3428040A"), 10);

        public static readonly DEVPROPKEY DEVPKEY_Bluetooth_Battery =
            new DEVPROPKEY(new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), 2);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        public static extern uint CM_Get_Device_ID_List_SizeW(
            out uint pulLen,
            string pszFilter,
            uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        public static extern uint CM_Get_Device_ID_ListW(
            string pszFilter,
            char[] buffer,
            uint bufferLen,
            uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        public static extern uint CM_Locate_DevNodeW(
            out uint pdnDevInst,
            string pDeviceID,
            uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        public static extern uint CM_Get_DevNode_PropertyW(
            uint dnDevInst,
            ref DEVPROPKEY propertyKey,
            out uint propertyType,
            byte[] propertyBuffer,
            ref uint propertyBufferSize,
            uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        public static extern uint CM_Get_Parent(
            out uint pdnDevInst,
            uint dnDevInst,
            uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        public static extern uint CM_Get_Device_IDW(
            uint dnDevInst,
            char[] buffer,
            uint bufferLen,
            uint ulFlags);

        public static List<string> GetPresentDeviceIds(string enumerator)
        {
            List<string> results = new List<string>();
            try
            {
                uint flags = CM_GETIDLIST_FILTER_PRESENT;
                if (!string.IsNullOrEmpty(enumerator))
                {
                    flags |= CM_GETIDLIST_FILTER_ENUMERATOR;
                }

                uint size = 0;
                uint rc = CM_Get_Device_ID_List_SizeW(out size, enumerator, flags);
                if (rc != CR_SUCCESS || size == 0)
                {
                    return results;
                }

                char[] buffer = new char[size];
                rc = CM_Get_Device_ID_ListW(enumerator, buffer, size, flags);
                if (rc != CR_SUCCESS)
                {
                    return results;
                }

                int start = 0;
                for (int i = 0; i < buffer.Length; i++)
                {
                    if (buffer[i] == '\0')
                    {
                        if (i > start)
                        {
                            results.Add(new string(buffer, start, i - start));
                        }
                        else
                        {
                            break;
                        }
                        start = i + 1;
                    }
                }
            }
            catch
            {
                // Return partial/empty safely
            }
            return results;
        }

        public static byte[] GetPropertyRaw(uint devInst, DEVPROPKEY key, out uint propType)
        {
            propType = 0;
            uint size = 0;
            DEVPROPKEY localKey = key;
            uint rc = CM_Get_DevNode_PropertyW(devInst, ref localKey, out propType, null, ref size, 0);
            if ((rc != CR_BUFFER_SMALL && rc != CR_SUCCESS) || size == 0)
            {
                return null;
            }

            byte[] buf = new byte[size];
            rc = CM_Get_DevNode_PropertyW(devInst, ref localKey, out propType, buf, ref size, 0);
            if (rc != CR_SUCCESS)
            {
                return null;
            }
            return buf;
        }

        public static string GetPropertyString(uint devInst, DEVPROPKEY key)
        {
            uint propType;
            byte[] buf = GetPropertyRaw(devInst, key, out propType);
            if (buf == null || buf.Length < 2) return null;
            if (propType == DEVPROP_TYPE_STRING || propType == DEVPROP_TYPE_STRING_LIST)
            {
                string s = Encoding.Unicode.GetString(buf);
                int idx = s.IndexOf('\0');
                if (idx >= 0) s = s.Substring(0, idx);
                return s.Trim();
            }
            return null;
        }

        public static byte? GetPropertyByte(uint devInst, DEVPROPKEY key)
        {
            uint propType;
            byte[] buf = GetPropertyRaw(devInst, key, out propType);
            if (buf == null || buf.Length < 1) return null;
            if (propType == DEVPROP_TYPE_BYTE)
            {
                return buf[0];
            }
            if (propType == DEVPROP_TYPE_UINT32 && buf.Length >= 4)
            {
                uint val = BitConverter.ToUInt32(buf, 0);
                if (val <= 255) return (byte)val;
            }
            return null;
        }

        public static bool? GetPropertyBool(uint devInst, DEVPROPKEY key)
        {
            uint propType;
            byte[] buf = GetPropertyRaw(devInst, key, out propType);
            if (buf == null || buf.Length < 1) return null;
            if (propType == DEVPROP_TYPE_BOOLEAN || propType == DEVPROP_TYPE_BYTE)
            {
                return buf[0] != 0;
            }
            return null;
        }

        public static uint? GetPropertyUInt32(uint devInst, DEVPROPKEY key)
        {
            uint propType;
            byte[] buf = GetPropertyRaw(devInst, key, out propType);
            if (buf == null || buf.Length < 4) return null;
            if (propType == DEVPROP_TYPE_UINT32)
            {
                return BitConverter.ToUInt32(buf, 0);
            }
            return null;
        }

        public static Guid? GetPropertyGuid(uint devInst, DEVPROPKEY key)
        {
            uint propType;
            byte[] buf = GetPropertyRaw(devInst, key, out propType);
            if (buf == null || buf.Length < 16) return null;
            if (propType == DEVPROP_TYPE_GUID)
            {
                byte[] g = new byte[16];
                Array.Copy(buf, 0, g, 0, 16);
                return new Guid(g);
            }
            return null;
        }

        public static string GetParentDeviceId(uint devInst)
        {
            uint parent;
            if (CM_Get_Parent(out parent, devInst, 0) != CR_SUCCESS)
            {
                return null;
            }
            char[] buf = new char[512];
            if (CM_Get_Device_IDW(parent, buf, (uint)buf.Length, 0) != CR_SUCCESS)
            {
                return null;
            }
            int idx = Array.IndexOf(buf, '\0');
            return idx >= 0 ? new string(buf, 0, idx) : new string(buf);
        }
    }
}
