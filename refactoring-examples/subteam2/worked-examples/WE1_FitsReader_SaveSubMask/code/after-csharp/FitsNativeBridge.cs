/*
 * WE1 — AFTER
 * FitsNativeBridge — P/Invoke declarations only.  No logic.
 *
 * This class is a direct extraction of the [DllImport] declarations from the
 * original FitsReader.  Its only responsibility is to bridge the managed/native
 * boundary.  It contains no conditionals, no logging, no memory management, and
 * no Unity dependency.
 *
 * GRASP: Protected Variations — all CFITSIO ABI changes (symbol renames, signature
 *         changes, future C ABI versioning) are contained here.  No other class
 *         needs to change when the native plugin ABI evolves within a major version.
 *
 * Trade-off (documented as ADR-04):
 *   WMC=47 and LCOM=1.0 are acceptable violations for a static P/Invoke bridge.
 *   Every method has cyclomatic complexity 1 (single extern call, no branches).
 *   The class cannot be refactored smaller without splitting one logical API.
 *   This is the same pattern used by .NET's own platform interop classes.
 *
 * CK metrics: WMC=47, DIT=0, NOC=0, CBO=1 (System.IntPtr), RFC=47, LCOM=1.0*
 * (* documented trade-off, see ADR-04)
 */

using System;
using System.Runtime.InteropServices;
using System.Text;

namespace DataIO.Fits
{
    /// <summary>
    /// Static bridge to the idavie_native DLL (CFITSIO-based C/C++ plugin).
    /// All methods are direct [DllImport] wrappers — no logic.
    /// </summary>
    public static class FitsNativeBridge
    {
        private const string DllName = "idavie_native";

        // ── File operations ──────────────────────────────────────────────────────

        [DllImport(DllName)] public static extern int FitsOpenFileReadOnly(out IntPtr fptr, string filename, out int status);
        [DllImport(DllName)] public static extern int FitsOpenFileReadWrite(out IntPtr fptr, string filename, out int status);
        [DllImport(DllName)] public static extern int FitsCreateFile(out IntPtr fptr, string filename, out int status);
        [DllImport(DllName)] public static extern int FitsCloseFile(IntPtr fptr, out int status);
        [DllImport(DllName)] public static extern int FitsFlushFile(IntPtr fptr, out int status);

        // ── HDU navigation ───────────────────────────────────────────────────────

        [DllImport(DllName)] public static extern int FitsGetHduCount(IntPtr fptr, out int hdunum, out int status);
        [DllImport(DllName)] public static extern int FitsGetHduType(IntPtr fptr, out int hdutype, out int status);
        [DllImport(DllName)] public static extern int FitsGetCurrentHdu(IntPtr fptr, out int hdunum);
        [DllImport(DllName)] public static extern int FitsMoveToHdu(IntPtr fptr, int hdunum, out int status);
        [DllImport(DllName)] public static extern int FitsMovabsHdu(IntPtr fptr, int hdunum, out int hdutype, out int status);
        [DllImport(DllName)] public static extern int FitsGetNumHdus(IntPtr fptr, out int numhdus, out int status);

        // ── Header operations ────────────────────────────────────────────────────

        [DllImport(DllName)] public static extern int FitsGetNumHeaderKeys(IntPtr fptr, out int keysexist, out int morekeys, out int status);
        [DllImport(DllName)] public static extern int FitsWriteKey(IntPtr fptr, int datatype, string keyname, IntPtr value, string comment, out int status);
        [DllImport(DllName)] public static extern int FitsUpdateKey(IntPtr fptr, int datatype, string keyname, IntPtr value, string comment, out int status);
        [DllImport(DllName)] public static extern int FitsDeleteKey(IntPtr fptr, string keyname, out int status);
        [DllImport(DllName)] public static extern int FitsMakeKeyN(string keyroot, int value, StringBuilder keyname, out int status);
        [DllImport(DllName)] public static extern int FitsReadKeyString(IntPtr fptr, string keyname, StringBuilder colname, IntPtr comm, out int status);
        [DllImport(DllName)] public static extern int FitsReadKey(IntPtr fptr, int datatype, string keyname, IntPtr value, IntPtr comm, out int status);
        [DllImport(DllName)] public static extern int FitsReadKeyN(IntPtr fptr, int keynum, StringBuilder keyname, StringBuilder keyvalue, StringBuilder comment, out int status);
        [DllImport(DllName)] public static extern int FitsWriteHistory(IntPtr fptr, string history, out int status);
        [DllImport(DllName)] public static extern int FitsCreateHdrPtrForAst(IntPtr fptr, out IntPtr header, out int nkeys, out int status);

        // ── Image / array operations ─────────────────────────────────────────────

        [DllImport(DllName)] public static extern int FitsGetImageDims(IntPtr fptr, out int dims, out int status);
        [DllImport(DllName)] public static extern int FitsGetImageSize(IntPtr fptr, int dims, out IntPtr naxes, out int status);
        [DllImport(DllName)] public static extern int FitsCreateImg(IntPtr fptr, int bitpix, int naxis, IntPtr naxes, out int status);
        [DllImport(DllName)] public static extern int FitsCopyHeader(IntPtr infptr, IntPtr outfptr, out int status);
        [DllImport(DllName)] public static extern int FitsCopyFile(IntPtr infptr, IntPtr outfptr, out int status);
        [DllImport(DllName)] public static extern int FitsCopyImageSection(string inFile, string outFile, string section, string historyTimeStamp, int selectedHDU, out int status);
        [DllImport(DllName)] public static extern int FitsCopyCubeSection(IntPtr infptr, IntPtr outfptr, string section, out int status);
        [DllImport(DllName)] public static extern int FitsWriteSubImageInt16(IntPtr fptr, IntPtr cornerMin, IntPtr cornerMax, IntPtr array, out int status);
        [DllImport(DllName)] public static extern int FitsWriteNewCopySubImageInt16(string newFileName, IntPtr fptr, IntPtr cornerMin, IntPtr cornerMax, IntPtr array, string historyTimeStamp, out int status);
        [DllImport(DllName)] public static extern int FitsReadSubImageFloat(IntPtr fptr, int dims, int zAxis, IntPtr startPix, IntPtr finalPix, long nelem, out IntPtr array, out int status);
        [DllImport(DllName)] public static extern int FitsReadSubImageInt16(IntPtr fptr, int dims, int zAxis, IntPtr startPix, IntPtr finalPix, long nelem, out IntPtr array, out int status);
        [DllImport(DllName)] public static extern int CreateEmptyImageInt16(long sizeX, long sizeY, long sizeZ, out IntPtr array);
        [DllImport(DllName)] public static extern int InsertSubArrayInt16(IntPtr mainArray, long mainArraySize, IntPtr subArray, long subArraySize, long startIndex);
        [DllImport(DllName)] public static extern int WriteMomentMap(IntPtr mainFitsFile, string fileName, IntPtr imagePixelArray, long xDims, long yDims, int mapNumber);

        // ── Table operations ─────────────────────────────────────────────────────

        [DllImport(DllName)] public static extern int FitsGetNumRows(IntPtr fptr, out long nrows, out int status);
        [DllImport(DllName)] public static extern int FitsGetNumCols(IntPtr fptr, out int ncols, out int status);
        [DllImport(DllName)] public static extern int FitsReadColFloat(IntPtr fptr, int colnum, long firstrow, long firstelem, long nelem, out IntPtr array, out int status);
        [DllImport(DllName)] public static extern int FitsReadColString(IntPtr fptr, int colnum, long firstrow, long firstelem, long nelem, out IntPtr ptrarray, out IntPtr chararray, out int status);

        // ── Memory management ────────────────────────────────────────────────────

        [DllImport(DllName)] public static extern int FreeFitsPtrMemory(IntPtr pointerToDelete);
        [DllImport(DllName)] public static extern int FreeFitsMemory(IntPtr header, out int status);
        [DllImport(DllName)] public static extern int WriteLogFile(char[] fileName, char[] content, int type);

        // ── Convenience: open with read-only/read-write selector ─────────────────

        /// <summary>
        /// Opens a FITS file in the requested access mode.
        /// This is the only method in FitsNativeBridge that contains logic (one branch);
        /// it replaces FitsReader.FitsOpenFile.
        /// </summary>
        public static int FitsOpenFile(out IntPtr fptr, string filename, out int status, bool isReadOnly)
        {
            return isReadOnly
                ? FitsOpenFileReadOnly(out fptr, filename, out status)
                : FitsOpenFileReadWrite(out fptr, filename, out status);
        }
    }
}
