/*
 * WE1 - AFTER
 * PrototypeFitsPluginApi - C# adapter over the ST2 prototype FITS_IO plug-in.
 *
 * This replaces the old idavie_native P/Invoke bridge in the worked example.
 * The production host may generate this code from the ABI header; this excerpt
 * shows the shape explicitly so FitsMaskWriter depends on the prototype ABI.
 */

using System;
using System.Runtime.InteropServices;

namespace DataIO.Fits
{
    public enum IdvStatus : int
    {
        Ok = 0,
        InvalidArgument = -1,
        Unsupported = -5
    }

    public enum IdvScalarType : int
    {
        Int16 = 3
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IdvRegionRequest
    {
        public const int MaxAxes = 8;

        public uint StructSize;
        public uint PartIndex;
        public uint AxisCount;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = MaxAxes)]
        public long[] Start;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = MaxAxes)]
        public long[] End;

        public IdvScalarType OutputType;

        public static IdvRegionRequest FromInclusiveOneBasedPixels(int[] firstPix, int[] lastPix)
        {
            if (firstPix == null) throw new ArgumentNullException(nameof(firstPix));
            if (lastPix == null) throw new ArgumentNullException(nameof(lastPix));
            if (firstPix.Length != lastPix.Length) throw new ArgumentException("Pixel range dimensions differ.");
            if (firstPix.Length == 0 || firstPix.Length > MaxAxes) throw new ArgumentOutOfRangeException(nameof(firstPix));

            var request = new IdvRegionRequest
            {
                StructSize = (uint)Marshal.SizeOf<IdvRegionRequest>(),
                PartIndex = 0,
                AxisCount = (uint)firstPix.Length,
                Start = new long[MaxAxes],
                End = new long[MaxAxes],
                OutputType = IdvScalarType.Int16
            };

            for (int axis = 0; axis < firstPix.Length; axis++)
            {
                request.Start[axis] = firstPix[axis] - 1L;
                request.End[axis] = lastPix[axis] - 1L;
            }

            return request;
        }
    }

    public interface IFitsIoCapability
    {
        IdvStatus WriteMaskSubcube(
            IntPtr fitsFile,
            in IdvRegionRequest region,
            IntPtr maskData,
            long maskVoxelCount);
    }

    public sealed class PrototypeFitsPluginApi : IFitsIoCapability, IDisposable
    {
        private const uint FitsCapabilityId = 0x46495453;

        private readonly IntPtr _library;
        private readonly WriteMaskSubcubeDelegate _writeMaskSubcube;
        private readonly IntPtr _pluginHandle;
        private bool _disposed;

        public PrototypeFitsPluginApi(string pluginLibraryPath, IntPtr pluginHandle)
        {
            _library = NativeLibrary.Load(pluginLibraryPath);
            _pluginHandle = pluginHandle;

            IntPtr entryPtr = NativeLibrary.GetExport(_library, "idv_plugin_entry");
            var entry = Marshal.GetDelegateForFunctionPointer<PluginEntryDelegate>(entryPtr);
            IntPtr manifestPtr = entry();
            var manifest = Marshal.PtrToStructure<PluginManifest>(manifestPtr);
            IntPtr fitsTable = FindCapabilityTable(manifest, FitsCapabilityId);
            var fitsIo = Marshal.PtrToStructure<FitsIoV1>(fitsTable);

            _writeMaskSubcube = Marshal.GetDelegateForFunctionPointer<WriteMaskSubcubeDelegate>(
                fitsIo.WriteMaskSubcube);
        }

        public IdvStatus WriteMaskSubcube(
            IntPtr fitsFile,
            in IdvRegionRequest region,
            IntPtr maskData,
            long maskVoxelCount)
        {
            return _writeMaskSubcube(_pluginHandle, fitsFile, in region, maskData, maskVoxelCount);
        }

        public void Dispose()
        {
            if (_disposed) return;
            NativeLibrary.Free(_library);
            _disposed = true;
        }

        private static IntPtr FindCapabilityTable(PluginManifest manifest, uint capabilityId)
        {
            int descriptorSize = Marshal.SizeOf<CapabilityDescriptor>();
            for (int i = 0; i < manifest.CapabilityCount; i++)
            {
                IntPtr descriptorPtr = IntPtr.Add(manifest.Capabilities, i * descriptorSize);
                var descriptor = Marshal.PtrToStructure<CapabilityDescriptor>(descriptorPtr);
                if (descriptor.Id == capabilityId)
                    return descriptor.FunctionTable;
            }

            throw new InvalidOperationException("FITS_IO capability not advertised by plug-in.");
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IntPtr PluginEntryDelegate();

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate IdvStatus WriteMaskSubcubeDelegate(
            IntPtr plugin,
            IntPtr file,
            in IdvRegionRequest region,
            IntPtr maskData,
            long maskVoxelCount);

        [StructLayout(LayoutKind.Sequential)]
        private struct IdvVersion
        {
            public ushort Major;
            public ushort Minor;
            public ushort Patch;
            public ushort Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PluginManifest
        {
            public uint StructSize;
            public IdvVersion ContractVersion;
            public IdvVersion PluginVersion;
            public IntPtr PluginId;
            public IntPtr DisplayName;
            public IntPtr Vendor;
            public IntPtr LicenseSpdx;
            public uint CapabilityCount;
            public IntPtr Capabilities;
            public IntPtr Initialise;
            public IntPtr Shutdown;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CapabilityDescriptor
        {
            public uint StructSize;
            public uint Id;
            public IdvVersion CapabilityVersion;
            public uint FunctionTableSize;
            public IntPtr FunctionTable;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FitsIoV1
        {
            public uint StructSize;
            public IntPtr OpenFile;
            public IntPtr CloseFile;
            public IntPtr GetDatasetInfo;
            public IntPtr ReadHeader;
            public IntPtr ReadRegionF32;
            public IntPtr ReadRegionTyped;
            public IntPtr ReadTableColumn;
            public IntPtr WriteMaskSubcube;
            public IntPtr FreeImageF32;
            public IntPtr GetBufferInfo;
            public IntPtr ReleaseBuffer;
        }
    }
}
