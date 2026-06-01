/*
 * WE1 — BEFORE (annotated extract from FitsReader.cs)
 *
 * This file reproduces SaveSubMask and its two internal helpers exactly as they
 * appear in the iDaVIE production codebase.  Inline annotations identify each
 * SOLID/GRASP violation and the confirmed memory leak.
 *
 * Source: Assets/Scripts/PluginInterface/FitsReader.cs
 */

using System;
using System.Runtime.InteropServices;
using UnityEngine;           // [VIO-1] Unity dependency in domain/data-layer code

public class FitsReader       // [VIO-2] God class: 59 methods across 5 responsibilities
{
    // ===========================================================================
    // VIOLATION SUMMARY for SaveSubMask and helpers
    //
    //  VIO-1  Unity coupling    UnityEngine imported; Debug.Log/Error called in
    //                           the data-layer.  Untestable outside Play-mode.
    //
    //  VIO-2  SRP violation     FitsReader handles P/Invoke bridge, file lifecycle,
    //                           header I/O, mask persistence, and error codes in one
    //                           static class.
    //
    //  VIO-3  Memory leak       Marshal.AllocHGlobal called for fPix / lPix in
    //                           SaveSubMask (lines A/B).  No return path calls
    //                           Marshal.FreeHGlobal.  Confirmed production bug.
    //
    //  VIO-4  No DIP / no seam  FitsReader is static; callers (VolumeDataSet,
    //                           CanvassDesktop) cannot substitute a test double.
    //
    //  VIO-5  KeyNotFoundException  FitsErrorMessage indexes ErrorCodes[status]
    //                           without a bounds check; unknown CFITSIO status codes
    //                           throw at runtime.
    // ===========================================================================

    /// <summary>
    /// Checks which variant of the mask save functions to use.
    /// </summary>
    // [VIO-2] This method orchestrates saving logic AND handles memory allocation AND
    //         performs logging — three distinct responsibilities.
    public static int SaveSubMask(IntPtr fitsPtr, IntPtr maskData,
        int[] firstPix, int[] lastPix, string fileName, bool exporting)
    {
        bool isNewFile = fileName != null;

        // [VIO-3A] Unmanaged heap allocation — start of leaked lifetime
        IntPtr fPix = Marshal.AllocHGlobal(sizeof(int) * firstPix.Length);

        // [VIO-3B] Unmanaged heap allocation — start of leaked lifetime
        IntPtr lPix = Marshal.AllocHGlobal(sizeof(int) * lastPix.Length);

        Marshal.Copy(firstPix, 0, fPix, firstPix.Length);
        Marshal.Copy(lastPix,  0, lPix, lastPix.Length);

        // [VIO-1] Direct Unity Debug call — cannot be captured or suppressed in tests
        Debug.Log("Writing submask from first pixel [" +
                  String.Join(", ", firstPix) + "] and end pixel [" +
                  String.Join(", ", lastPix) + "].");

        if (isNewFile)
        {
            if (exporting)
            {
                // [VIO-1] Direct Unity Debug call
                Debug.Log("Attempting to export mask to a new file " + fileName + ".");
                int status = 0;
                var historyTimeStamp = DateTime.Now.ToString("MM/dd/yyyy HH:mm:ss");

                FitsWriteNewCopySubImageInt16(fileName, fitsPtr, fPix, lPix,
                    maskData, historyTimeStamp, out status);

                if (status != 0)
                {
                    // [VIO-1] Direct Unity Debug call
                    // [VIO-5] FitsErrorMessage(status) throws KeyNotFoundException if
                    //         status is not a key in the ErrorCodes dictionary
                    Debug.LogError($"Fits save new copy error {FitsErrorMessage(status)}, see plugin log for details.");
                }

                // [VIO-3C] LEAK: fPix and lPix are never freed on this return path
                return status;
            }
            else
            {
                // [VIO-1] Direct Unity Debug call
                Debug.Log("Saving mask file " + fileName + " for the first time.");

                // [VIO-3D] LEAK: fPix and lPix are never freed on this return path
                return SaveNewInt16SubMask(fitsPtr, maskData, fPix, lPix, fileName);
            }
        }
        else
        {
            // [VIO-1] Direct Unity Debug call
            Debug.Log("Overwriting existing mask file " + fileName + ".");

            // [VIO-3E] LEAK: fPix and lPix are never freed on this return path
            return UpdateOldInt16SubMask(fitsPtr, maskData, fPix, lPix);
        }

        // Marshal.FreeHGlobal(fPix) — NEVER REACHED
        // Marshal.FreeHGlobal(lPix) — NEVER REACHED
    }

    // ---------------------------------------------------------------------------
    // SaveNewInt16SubMask — also leaks keyValue if FitsDeleteKey returns non-zero
    // ---------------------------------------------------------------------------

    public static int SaveNewInt16SubMask(IntPtr cubeFitsPtr, IntPtr maskData,
        IntPtr firstPix, IntPtr lastPix, string fileName)
    {
        IntPtr maskPtr = IntPtr.Zero;

        // [VIO-3F] keyValue is allocated; freed at end, but if an early return
        //          fires (lines with 'return status') keyValue is leaked.
        IntPtr keyValue = Marshal.AllocHGlobal(sizeof(int));
        int status = 0;

        if (FitsCreateFile(out maskPtr, fileName, out status) != 0)
        {
            // [VIO-1] Unity Debug call
            Debug.LogError($"Fits create file error {FitsErrorMessage(status)}");
            // [VIO-3F] keyValue leaked here
            return status;
        }
        if (FitsCopyHeader(cubeFitsPtr, maskPtr, out status) != 0)
        {
            // [VIO-1] Unity Debug call
            Debug.LogError($"Fits copy file error {FitsErrorMessage(status)}");
            // [VIO-3F] keyValue leaked here
            return status;
        }

        Marshal.WriteInt32(keyValue, 16);
        if (FitsUpdateKey(maskPtr, 21, "BITPIX", keyValue, null, out status) != 0)
        {
            Debug.LogError($"Fits update key error {FitsErrorMessage(status)}");
            return status;
        }

        Marshal.WriteInt32(keyValue, 3);
        if (FitsUpdateKey(maskPtr, 21, "NAXIS", keyValue, null, out status) != 0)
        {
            Debug.LogError($"Fits update key error {FitsErrorMessage(status)}");
            return status;
        }

        if (FitsDeleteKey(maskPtr, "BUNIT", out status) != 0)
        {
            // [VIO-1]
            Debug.LogWarning("Could not delete fits unit key. It probably does not exist!");
            status = 0;
        }

        if (FitsWriteSubImageInt16(maskPtr, firstPix, lastPix, maskData, out status) != 0)
        {
            // [VIO-1]
            Debug.LogError("Fits write subset error " + FitsErrorMessage(status));
            FitsCloseFile(maskPtr, out status);
            return status;
        }

        var historyTimeStamp = DateTime.Now.ToString("MM/dd/yyyy HH:mm:ss");
        if (FitsWriteHistory(maskPtr, $"Edited by iDaVIE at {historyTimeStamp}", out status) != 0)
        {
            Debug.LogError("Error writing history!");
            return status;
        }

        if (FitsFlushFile(maskPtr, out status) != 0)
        {
            Debug.LogError($"Fits flush file error {FitsErrorMessage(status)}");
            return status;
        }

        if (FitsCloseFile(maskPtr, out status) != 0)
        {
            Debug.LogError($"Fits close file error {FitsErrorMessage(status)}");
            return status;
        }

        // keyValue freed here — but only on the success path
        if (keyValue != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(keyValue);
            keyValue = IntPtr.Zero;
        }
        return status;
    }

    // ---------------------------------------------------------------------------
    // UpdateOldInt16SubMask — multiple Debug.Log calls; same keyValue leak pattern
    // ---------------------------------------------------------------------------

    public static int UpdateOldInt16SubMask(IntPtr oldMaskPtr,
        IntPtr maskDataToSave, IntPtr firstPix, IntPtr lastPix)
    {
        // [VIO-1] Unity Debug calls in domain layer
        Debug.Log("Overwriting old mask");
        int status = 0;
        IntPtr keyValue = Marshal.AllocHGlobal(sizeof(int));
        Marshal.WriteInt32(keyValue, 3);
        if (FitsUpdateKey(oldMaskPtr, 21, "NAXIS", keyValue, null, out status) != 0)
        {
            Debug.LogError($"Fits update key error {FitsErrorMessage(status)}");
            // [VIO-3F] keyValue leaked
            return status;
        }
        Debug.Log("Keys updated, writing data.");
        if (FitsWriteSubImageInt16(oldMaskPtr, firstPix, lastPix, maskDataToSave, out status) != 0)
        {
            Debug.LogError($"Fits write image error {FitsErrorMessage(status)}");
            FitsCloseFile(oldMaskPtr, out status);
            // [VIO-3F] keyValue leaked
            return status;
        }
        Debug.Log("Writing data complete, writing history.");
        var historyTimeStamp = DateTime.Now.ToString("MM/dd/yyyy HH:mm:ss");
        if (FitsWriteHistory(oldMaskPtr, $"Edited by iDaVIE at {historyTimeStamp}", out status) != 0)
        {
            Debug.LogError("Error writing history!");
            // [VIO-3F] keyValue leaked
            return status;
        }
        Debug.Log("Writing history complete, flushing buffer.");
        if (FitsFlushFile(oldMaskPtr, out status) != 0)
        {
            Debug.LogError($"Fits flush file error {FitsErrorMessage(status)}");
            return status;
        }
        if (keyValue != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(keyValue);
        }
        return status;
    }

    // Stubs required for the file to compile (actual DllImport declarations
    // are in the real legacy FitsReader.cs; the after-code replaces this bridge
    // with PrototypeFitsPluginApi over the ST2 FITS_IO plug-in prototype.
    [DllImport("idavie_native")] static extern int FitsCreateFile(out IntPtr fptr, string filename, out int status);
    [DllImport("idavie_native")] static extern int FitsCloseFile(IntPtr fptr, out int status);
    [DllImport("idavie_native")] static extern int FitsFlushFile(IntPtr fptr, out int status);
    [DllImport("idavie_native")] static extern int FitsCopyHeader(IntPtr infptr, IntPtr outfptr, out int status);
    [DllImport("idavie_native")] static extern int FitsWriteSubImageInt16(IntPtr fptr, IntPtr cornerMin, IntPtr cornerMax, IntPtr array, out int status);
    [DllImport("idavie_native")] static extern int FitsWriteNewCopySubImageInt16(string newFileName, IntPtr fptr, IntPtr cornerMin, IntPtr cornerMax, IntPtr array, string historyTimeStamp, out int status);
    [DllImport("idavie_native")] static extern int FitsWriteHistory(IntPtr fptr, string history, out int status);
    [DllImport("idavie_native")] static extern int FitsUpdateKey(IntPtr fptr, int datatype, string keyname, IntPtr value, string comment, out int status);
    [DllImport("idavie_native")] static extern int FitsDeleteKey(IntPtr fptr, string keyname, out int status);

    // [VIO-5] No bounds check — throws KeyNotFoundException for unknown status codes
    public static string FitsErrorMessage(int status)
        => $"#{status} {ErrorCodes[status]}";

    static System.Collections.Generic.Dictionary<int, string> ErrorCodes
        = new System.Collections.Generic.Dictionary<int, string>
        {
            { 104, "could not open the named file" },
            { 105, "could not create the named file" },
            // ... (full table in real FitsReader.cs)
        };
}
