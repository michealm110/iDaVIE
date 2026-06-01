/*
 * WE1 — AFTER
 * FitsMaskWriter — mask persistence, no Unity dependency.
 *
 * Replaces the mask-saving responsibility that was embedded in the static
 * FitsReader god class.  This class contains the same observable behaviour as
 * the original SaveSubMask / SaveNewInt16SubMask / UpdateOldInt16SubMask methods
 * but with four improvements:
 *
 *   1. Memory safety  — uses FitsPixelRange (IDisposable) so fPix/lPix are
 *                       always freed via using-blocks (fixes VIO-3A..3E).
 *   2. No Unity coupling — UnityEngine is not imported; logging goes through
 *                       ILogger (fixes VIO-1).
 *   3. Testable       — implements IFitsMaskWriter; mock substitute available
 *                       in pure C# NUnit tests (fixes VIO-4).
 *   4. Safe error lookup — delegates to IFitsErrorLookup.Describe() which
 *                       never throws for unknown CFITSIO codes (fixes VIO-5).
 *
 * SOLID:
 *   SRP  — one responsibility: orchestrate mask save/update via CFITSIO.
 *   OCP  — new file formats extend FitsNativeBridge, not this class.
 *   DIP  — constructor-injected ILogger, IClock, IFitsErrorLookup.
 *
 * CK metrics: WMC=6, DIT=1 (IFitsMaskWriter), NOC=0, CBO=5, RFC=16, LCOM=0.08
 */

using System;
using System.Runtime.InteropServices;

namespace DataIO.Fits
{
    public sealed class FitsMaskWriter : IFitsMaskWriter
    {
        private readonly ILogger          _logger;
        private readonly IClock           _clock;
        private readonly IFitsErrorLookup _errorLookup;

        public FitsMaskWriter(ILogger logger, IClock clock, IFitsErrorLookup errorLookup)
        {
            _logger      = logger      ?? throw new ArgumentNullException(nameof(logger));
            _clock       = clock       ?? throw new ArgumentNullException(nameof(clock));
            _errorLookup = errorLookup ?? throw new ArgumentNullException(nameof(errorLookup));
        }

        // ── IFitsMaskWriter ──────────────────────────────────────────────────────

        /// <inheritdoc/>
        public int SaveSubMask(
            IntPtr fitsPtr,
            IntPtr maskData,
            int[] firstPix,
            int[] lastPix,
            string fileName,
            bool exporting)
        {
            // FitsPixelRange owns the unmanaged allocations.
            // The using-block guarantees Dispose() is called on every path —
            // success, early return, and exception.  Fixes VIO-3A..3E.
            using var range = new FitsPixelRange(firstPix, lastPix);

            _logger.Log($"Writing submask [{string.Join(", ", firstPix)}] → [{string.Join(", ", lastPix)}].");

            if (fileName != null)
            {
                return exporting
                    ? ExportToNewFile(fitsPtr, maskData, range, fileName)
                    : SaveNewSubMaskInternal(fitsPtr, maskData, range, fileName);
            }

            return UpdateSubMaskInternal(fitsPtr, maskData, range);
        }

        /// <inheritdoc/>
        public bool UpdateMaskVoxel(IntPtr maskDataPtr, long[] maskDims, VoxelCoord3D location, short value)
        {
            // 0-based index (CFITSIO uses 1-based; this direct-pointer operation is 0-based)
            long x = location.X - 1;
            long y = location.Y - 1;
            long z = location.Z - 1;
            long index = x + y * maskDims[0] + z * (maskDims[0] * maskDims[1]);
            Marshal.WriteInt16(new IntPtr(maskDataPtr.ToInt64() + index * sizeof(short)), value);
            return true;
        }

        // ── Private helpers ──────────────────────────────────────────────────────

        private int ExportToNewFile(
            IntPtr fitsPtr, IntPtr maskData, FitsPixelRange range, string fileName)
        {
            _logger.Log($"Exporting mask to new file {fileName}.");
            int status = 0;
            var timestamp = _clock.UtcNow.ToString("MM/dd/yyyy HH:mm:ss");

            FitsNativeBridge.FitsWriteNewCopySubImageInt16(
                fileName, fitsPtr,
                range.FirstPixPtr, range.LastPixPtr,
                maskData, timestamp, out status);

            if (status != 0)
                _logger.Error($"Export failed: {_errorLookup.Describe(status)}");

            return status;
            // range.Dispose() called by using-block in SaveSubMask — no leak
        }

        private int SaveNewSubMaskInternal(
            IntPtr fitsPtr, IntPtr maskData, FitsPixelRange range, string fileName)
        {
            _logger.Log($"Saving mask file {fileName} for the first time.");
            IntPtr maskPtr = IntPtr.Zero;
            int status = 0;

            // keyValue lives only in this scope — freed at end or on early return
            using var keyValueHandle = new NativeInt32Handle();

            if (FitsNativeBridge.FitsCreateFile(out maskPtr, fileName, out status) != 0)
            {
                _logger.Error($"Fits create file error {_errorLookup.Describe(status)}");
                return status;
            }
            if (FitsNativeBridge.FitsCopyHeader(fitsPtr, maskPtr, out status) != 0)
            {
                _logger.Error($"Fits copy header error {_errorLookup.Describe(status)}");
                return status;
            }

            keyValueHandle.WriteInt32(16);
            if (FitsNativeBridge.FitsUpdateKey(maskPtr, 21, "BITPIX", keyValueHandle.Ptr, null, out status) != 0)
            {
                _logger.Error($"Fits update BITPIX error {_errorLookup.Describe(status)}");
                return status;
            }

            keyValueHandle.WriteInt32(3);
            if (FitsNativeBridge.FitsUpdateKey(maskPtr, 21, "NAXIS", keyValueHandle.Ptr, null, out status) != 0)
            {
                _logger.Error($"Fits update NAXIS error {_errorLookup.Describe(status)}");
                return status;
            }

            if (FitsNativeBridge.FitsDeleteKey(maskPtr, "BUNIT", out status) != 0)
            {
                _logger.Warning("BUNIT key not found — skipping delete.");
                status = 0;
            }

            if (FitsNativeBridge.FitsWriteSubImageInt16(
                    maskPtr, range.FirstPixPtr, range.LastPixPtr, maskData, out status) != 0)
            {
                _logger.Error($"Fits write subset error {_errorLookup.Describe(status)}");
                FitsNativeBridge.FitsCloseFile(maskPtr, out status);
                return status;
            }

            var ts = _clock.UtcNow.ToString("MM/dd/yyyy HH:mm:ss");
            if (FitsNativeBridge.FitsWriteHistory(maskPtr, $"Edited by iDaVIE at {ts}", out status) != 0)
            {
                _logger.Error("Error writing history.");
                return status;
            }

            if (FitsNativeBridge.FitsFlushFile(maskPtr, out status) != 0)
            {
                _logger.Error($"Fits flush file error {_errorLookup.Describe(status)}");
                return status;
            }

            if (FitsNativeBridge.FitsCloseFile(maskPtr, out status) != 0)
            {
                _logger.Error($"Fits close file error {_errorLookup.Describe(status)}");
                return status;
            }

            return status;
        }

        private int UpdateSubMaskInternal(IntPtr fitsPtr, IntPtr maskData, FitsPixelRange range)
        {
            _logger.Log("Overwriting existing mask file.");
            int status = 0;

            using var keyValueHandle = new NativeInt32Handle();
            keyValueHandle.WriteInt32(3);

            if (FitsNativeBridge.FitsUpdateKey(fitsPtr, 21, "NAXIS", keyValueHandle.Ptr, null, out status) != 0)
            {
                _logger.Error($"Fits update key error {_errorLookup.Describe(status)}");
                return status;
            }

            _logger.Log("Keys updated, writing data.");
            if (FitsNativeBridge.FitsWriteSubImageInt16(
                    fitsPtr, range.FirstPixPtr, range.LastPixPtr, maskData, out status) != 0)
            {
                _logger.Error($"Fits write image error {_errorLookup.Describe(status)}");
                FitsNativeBridge.FitsCloseFile(fitsPtr, out status);
                return status;
            }

            var ts = _clock.UtcNow.ToString("MM/dd/yyyy HH:mm:ss");
            if (FitsNativeBridge.FitsWriteHistory(fitsPtr, $"Edited by iDaVIE at {ts}", out status) != 0)
            {
                _logger.Error("Error writing history.");
                return status;
            }

            if (FitsNativeBridge.FitsFlushFile(fitsPtr, out status) != 0)
            {
                _logger.Error($"Fits flush file error {_errorLookup.Describe(status)}");
                return status;
            }

            return status;
        }
    }

    // ── Small helper — owns a single Marshal.AllocHGlobal(sizeof(int)) ──────────

    /// <summary>
    /// Owns a single unmanaged int-sized allocation.
    /// Extracted to avoid the repeated AllocHGlobal/FreeHGlobal pattern
    /// that has the same leak risk as fPix/lPix in the original code.
    /// </summary>
    internal sealed class NativeInt32Handle : IDisposable
    {
        public IntPtr Ptr { get; }
        private bool _disposed;

        public NativeInt32Handle() => Ptr = Marshal.AllocHGlobal(sizeof(int));

        public void WriteInt32(int value) => Marshal.WriteInt32(Ptr, value);

        public void Dispose()
        {
            if (_disposed) return;
            Marshal.FreeHGlobal(Ptr);
            _disposed = true;
            GC.SuppressFinalize(this);
        }

        ~NativeInt32Handle() => Dispose();
    }
}
