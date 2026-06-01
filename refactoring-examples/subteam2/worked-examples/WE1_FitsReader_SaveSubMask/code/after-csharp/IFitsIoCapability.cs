/*
 * WE1 - AFTER
 * Kernel-side C# abstraction over the FITS_IO plug-in capability.
 *
 * This is the public boundary used by FitsMaskWriter. Production code adapts it
 * to the Team 1 C ABI vtable; tests replace it with a fake implementation.
 */

using System;

namespace DataIO.Fits
{
    public interface IFitsIoCapability
    {
        int CreateFile(out IntPtr file, string fileName, out int status);
        int CopyHeader(IntPtr sourceFile, IntPtr targetFile, out int status);
        int UpdateKey(IntPtr file, int dataType, string keyName, IntPtr value, string comment, out int status);
        int DeleteKey(IntPtr file, string keyName, out int status);
        int WriteSubImageInt16(IntPtr file, IntPtr firstPixel, IntPtr lastPixel, IntPtr data, out int status);
        int WriteNewCopySubImageInt16(string newFileName, IntPtr sourceFile, IntPtr firstPixel, IntPtr lastPixel, IntPtr data, string history, out int status);
        int WriteHistory(IntPtr file, string history, out int status);
        int FlushFile(IntPtr file, out int status);
        int CloseFile(IntPtr file, out int status);
    }

    /// <summary>
    /// Transitional implementation that adapts the existing P/Invoke symbols to
    /// the kernel-side FITS_IO capability interface. In the final host this class
    /// is generated from, or directly backed by, the ABI vtable.
    /// </summary>
    public sealed class CAbiFitsIoCapability : IFitsIoCapability
    {
        public int CreateFile(out IntPtr file, string fileName, out int status) =>
            FitsNativeBridge.FitsCreateFile(out file, fileName, out status);

        public int CopyHeader(IntPtr sourceFile, IntPtr targetFile, out int status) =>
            FitsNativeBridge.FitsCopyHeader(sourceFile, targetFile, out status);

        public int UpdateKey(IntPtr file, int dataType, string keyName, IntPtr value, string comment, out int status) =>
            FitsNativeBridge.FitsUpdateKey(file, dataType, keyName, value, comment, out status);

        public int DeleteKey(IntPtr file, string keyName, out int status) =>
            FitsNativeBridge.FitsDeleteKey(file, keyName, out status);

        public int WriteSubImageInt16(IntPtr file, IntPtr firstPixel, IntPtr lastPixel, IntPtr data, out int status) =>
            FitsNativeBridge.FitsWriteSubImageInt16(file, firstPixel, lastPixel, data, out status);

        public int WriteNewCopySubImageInt16(string newFileName, IntPtr sourceFile, IntPtr firstPixel, IntPtr lastPixel, IntPtr data, string history, out int status) =>
            FitsNativeBridge.FitsWriteNewCopySubImageInt16(newFileName, sourceFile, firstPixel, lastPixel, data, history, out status);

        public int WriteHistory(IntPtr file, string history, out int status) =>
            FitsNativeBridge.FitsWriteHistory(file, history, out status);

        public int FlushFile(IntPtr file, out int status) =>
            FitsNativeBridge.FitsFlushFile(file, out status);

        public int CloseFile(IntPtr file, out int status) =>
            FitsNativeBridge.FitsCloseFile(file, out status);
    }
}

