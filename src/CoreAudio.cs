// SPDX-License-Identifier: MPL-2.0
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace GameStereoRoute
{
    // The values match the Core Audio EDataFlow and ERole enumerations, because the COM interfaces below receive them as is.
    internal enum Flow { Playback, Recording }
    internal enum Role { Console, Multimedia, Communications }

    internal sealed class Endpoint
    {
        internal string Id, Name, Bus;
        internal Guid Container;
        internal uint FormFactor;

        // BTHHFENUM is the bus that exposes a Bluetooth headset's Hands-Free Profile endpoints.
        internal bool HandsFree { get { return Bus.StartsWith("BTHHF", StringComparison.OrdinalIgnoreCase); } }

        // 1 is Speakers in the Core Audio EndpointFormFactor enumeration.
        internal bool IsSpeakers { get { return FormFactor == 1; } }

        internal bool SharesDevice(Endpoint other)
        {
            // Windows groups unrelated built-in devices under the system container.
            return other != null && (Audio.Same(Id, other.Id) ||
                (Container != Guid.Empty && Container != SystemContainer && Container == other.Container));
        }
        static readonly Guid SystemContainer = new Guid("00000000-0000-0000-ffff-ffffffffffff");
        public override string ToString() { return Name; }
    }

    internal static class Audio
    {
        const int NotFound = unchecked((int)0x80070490);   // HRESULT of ERROR_NOT_FOUND
        const int ActiveDevices = 1;                        // DEVICE_STATE_ACTIVE
        const int ReadAccess = 0;                           // STGM_READ

        static readonly IMMDeviceEnumerator Enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();

        // Compares two endpoint ids.
        internal static bool Same(string a, string b) { return String.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        // The id of the default device, or null when Windows has none for this flow and role.
        internal static string Default(Flow flow, Role role)
        {
            IMMDevice dev;
            int hr = Enumerator.GetDefaultAudioEndpoint(flow, role, out dev);
            if (hr == NotFound) return null;
            Marshal.ThrowExceptionForHR(hr);
            try { string id; dev.GetId(out id); return id; }
            finally { Marshal.ReleaseComObject(dev); }
        }

        internal static List<Endpoint> List(Flow flow)
        {
            IMMDeviceCollection collection;
            Enumerator.EnumAudioEndpoints(flow, ActiveDevices, out collection);
            var result = new List<Endpoint>();
            try
            {
                int count;
                collection.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IMMDevice dev;
                    collection.Item(i, out dev);
                    try
                    {
                        IPropertyStore props;
                        dev.OpenPropertyStore(ReadAccess, out props);
                        try
                        {
                            var item = new Endpoint();
                            dev.GetId(out item.Id);
                            item.Name = (string)Read(props, FriendlyName) ?? item.Id;
                            item.Container = (Guid)(Read(props, ContainerId) ?? Guid.Empty);
                            item.FormFactor = (uint)(Read(props, FormFactor) ?? 0u);
                            item.Bus = (string)Read(props, EnumeratorName) ?? "";
                            result.Add(item);
                        }
                        finally { Marshal.ReleaseComObject(props); }
                    }
                    finally { Marshal.ReleaseComObject(dev); }
                }
            }
            finally { Marshal.ReleaseComObject(collection); }

            // The pickers show only names, so a repeated name gets a number to tell the devices apart.
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Endpoint item in result)
                if (!names.Add(item.Name))
                {
                    string name = item.Name;
                    int number = 2;
                    do { item.Name = name + " (" + number++ + ")"; } while (!names.Add(item.Name));
                }
            return result;
        }

        internal static void Set(string id, Role role)
        {
            var policy = (IPolicyConfig)new PolicyConfigClient();
            try { policy.SetDefaultEndpoint(id, role); }
            finally { Marshal.ReleaseComObject(policy); }
        }

        // PKEY_Device_FriendlyName, PKEY_Device_EnumeratorName, PKEY_Device_ContainerId and PKEY_AudioEndpoint_FormFactor.
        static readonly PropertyKey FriendlyName = new PropertyKey("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
        static readonly PropertyKey EnumeratorName = new PropertyKey("a45c254e-df1c-4efd-8020-67d146a850e0", 24);
        static readonly PropertyKey ContainerId = new PropertyKey("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c", 2);
        static readonly PropertyKey FormFactor = new PropertyKey("1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 0);

        // Returns a string, Guid or uint depending on the property, or null for a missing or unsupported value.
        static object Read(IPropertyStore props, PropertyKey key)
        {
            PropVariant v;
            props.GetValue(ref key, out v);
            try
            {
                switch ((VarEnum)v.Type)
                {
                    case VarEnum.VT_LPWSTR: return Marshal.PtrToStringUni(v.Pointer);
                    case VarEnum.VT_CLSID: return Marshal.PtrToStructure(v.Pointer, typeof(Guid));
                    case VarEnum.VT_UI4: return v.Number;
                    default: return null;
                }
            }
            finally { PropVariantClear(ref v); }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PropertyKey
        {
            public Guid Format;
            public uint Id;
            public PropertyKey(string format, uint id) { Format = new Guid(format); Id = id; }
        }
        [StructLayout(LayoutKind.Explicit, Size = 24)]
        struct PropVariant
        {
            [FieldOffset(0)] internal ushort Type;
            [FieldOffset(8)] internal IntPtr Pointer;
            [FieldOffset(8)] internal uint Number;
        }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant value);

        // The interfaces are named as in the Windows SDK. Only the methods this app calls are declared in full.
        // A method without parameters is never called and only holds its place in the native vtable order.
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator {}
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints(Flow flow, int stateMask, out IMMDeviceCollection collection);
            [PreserveSig] int GetDefaultAudioEndpoint(Flow flow, Role role, out IMMDevice endpoint);
        }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            void GetCount(out int count);
            void Item(int index, out IMMDevice device);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            void Activate();
            void OpenPropertyStore(int access, out IPropertyStore props);
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }
        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            void GetCount();
            void GetAt();
            void GetValue(ref PropertyKey key, out PropVariant value);
        }

        // IPolicyConfig is undocumented.
        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfigClient {}
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            void GetMixFormat(); void GetDeviceFormat(); void ResetDeviceFormat(); void SetDeviceFormat();
            void GetProcessingPeriod(); void SetProcessingPeriod(); void GetShareMode(); void SetShareMode();
            void GetPropertyValue(); void SetPropertyValue();
            void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, Role role);
        }
    }
}
