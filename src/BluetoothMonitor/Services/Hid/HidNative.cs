using System.Runtime.InteropServices;
using System.Text;

namespace BluetoothMonitor.Services.Hid;

/// <summary>SetupAPI / HID 的原生调用封装。仅支持 Windows。</summary>
internal static class HidNative
{
    public const uint GENERIC_READ = 0x80000000;
    public const uint GENERIC_WRITE = 0x40000000;
    public const uint FILE_SHARE_READ = 0x00000001;
    public const uint FILE_SHARE_WRITE = 0x00000002;
    public const uint OPEN_EXISTING = 3;

    private const int DIGCF_PRESENT = 0x02;
    private const int DIGCF_DEVICEINTERFACE = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    public struct SpDeviceInterfaceData
    {
        public int CbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HiddAttributes
    {
        public int Size;
        public ushort VendorID;
        public ushort ProductID;
        public ushort VersionNumber;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HidpCaps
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

    [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll")] private static extern bool HidD_GetAttributes(IntPtr device, ref HiddAttributes attributes);
    [DllImport("hid.dll")] private static extern bool HidD_GetPreparsedData(IntPtr device, out IntPtr data);
    [DllImport("hid.dll")] private static extern bool HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")] private static extern int HidP_GetCaps(IntPtr preparsedData, ref HidpCaps caps);
    [DllImport("hid.dll", CharSet = CharSet.Unicode)]
    private static extern bool HidD_GetProductString(IntPtr device, StringBuilder buffer, int bufferLength);
    [DllImport("hid.dll", CharSet = CharSet.Unicode)]
    private static extern bool HidD_GetManufacturerString(IntPtr device, StringBuilder buffer, int bufferLength);

    [DllImport("setupapi.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, int flags);
    [DllImport("setupapi.dll", CharSet = CharSet.Auto)]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, int memberIndex, ref SpDeviceInterfaceData deviceInterfaceData);
    [DllImport("setupapi.dll", CharSet = CharSet.Auto)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SpDeviceInterfaceData deviceInterfaceData, IntPtr deviceInterfaceDetailData, int detailSize, out int requiredSize, IntPtr deviceInfoData);
    [DllImport("setupapi.dll")]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern IntPtr CreateFile(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadFile(IntPtr file, byte[] buffer, int bytesToRead, out int bytesRead, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(IntPtr file, byte[] buffer, int bytesToWrite, out int bytesWritten, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CloseHandle(IntPtr handle);

    public static IntPtr Open(string path)
    {
        var handle = CreateFile(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
            IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        return handle == new IntPtr(-1) ? IntPtr.Zero : handle;
    }

    public static bool TryWrite(IntPtr handle, byte[] data)
        => WriteFile(handle, data, data.Length, out _, IntPtr.Zero);

    /// <summary>同步读。HID 中断读取用 overlapped 拿不到数据，必须同步。</summary>
    public static bool TryRead(IntPtr handle, int length, int timeoutMs, out byte[]? data)
    {
        var buffer = new byte[length];
        var readCount = -1;
        var completed = false;

        var worker = new Thread(() =>
        {
            if (ReadFile(handle, buffer, length, out var read, IntPtr.Zero))
            {
                readCount = read;
                completed = true;
            }
        })
        {
            IsBackground = true
        };

        worker.Start();
        if (!worker.Join(timeoutMs) || !completed || readCount <= 0)
        {
            data = null;
            return false;
        }

        if (readCount == length)
        {
            data = buffer;
        }
        else
        {
            var trimmed = new byte[readCount];
            Array.Copy(buffer, trimmed, readCount);
            data = trimmed;
        }

        return true;
    }

    /// <summary>枚举全部 HID 顶层集合。无法打开的接口会跳过（被独占或已移除）。</summary>
    public static List<HidDeviceInfo> Enumerate()
    {
        var results = new List<HidDeviceInfo>();
        HidD_GetHidGuid(out var hidGuid);

        var set = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == new IntPtr(-1)) return results;

        try
        {
            var did = new SpDeviceInterfaceData { CbSize = Marshal.SizeOf(typeof(SpDeviceInterfaceData)) };
            var index = 0;

            while (SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, index, ref did))
            {
                index++;

                var detailSize = IntPtr.Size == 8 ? 8 : 6;
                var detail = Marshal.AllocHGlobal(2048);
                try
                {
                    Marshal.WriteInt32(detail, detailSize);
                    if (!SetupDiGetDeviceInterfaceDetail(set, ref did, detail, 2048, out _, IntPtr.Zero)) continue;

                    var path = Marshal.PtrToStringAuto(new IntPtr(detail.ToInt64() + 4));
                    if (string.IsNullOrEmpty(path)) continue;

                    var info = Describe(path);
                    if (info is not null) results.Add(info);
                }
                finally
                {
                    Marshal.FreeHGlobal(detail);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        return results;
    }

    private static HidDeviceInfo? Describe(string path)
    {
        var handle = Open(path);
        if (handle == IntPtr.Zero) return null;

        try
        {
            var attributes = new HiddAttributes { Size = Marshal.SizeOf(typeof(HiddAttributes)) };
            var hasAttributes = HidD_GetAttributes(handle, ref attributes);

            var product = new StringBuilder(260);
            var manufacturer = new StringBuilder(260);
            HidD_GetProductString(handle, product, 260);
            HidD_GetManufacturerString(handle, manufacturer, 260);

            ushort usage = 0, usagePage = 0;
            int inputLen = 0, outputLen = 0, featureLen = 0;

            if (HidD_GetPreparsedData(handle, out var preparsed))
            {
                var caps = new HidpCaps();
                if (HidP_GetCaps(preparsed, ref caps) >= 0)
                {
                    usage = caps.Usage;
                    usagePage = caps.UsagePage;
                    inputLen = caps.InputReportByteLength;
                    outputLen = caps.OutputReportByteLength;
                    featureLen = caps.FeatureReportByteLength;
                }

                HidD_FreePreparsedData(preparsed);
            }

            if (!hasAttributes) return null;

            return new HidDeviceInfo
            {
                Path = path,
                VendorId = attributes.VendorID,
                ProductId = attributes.ProductID,
                Product = product.ToString().Trim(),
                Manufacturer = manufacturer.ToString().Trim(),
                UsagePage = usagePage,
                Usage = usage,
                InputReportLength = inputLen,
                OutputReportLength = outputLen,
                FeatureReportLength = featureLen
            };
        }
        catch
        {
            return null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }
}
