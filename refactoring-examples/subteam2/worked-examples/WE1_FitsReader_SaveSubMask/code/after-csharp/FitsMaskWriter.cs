/*
 * WE1 — AFTER
 * FitsMaskWriter — mask persistence, no Unity dependency.
 *
 * Replaces the mask-saving responsibility that was embedded in the static
 * FitsReader god class. This class preserves the caller-facing SaveSubMask seam
 * but delegates persistence to the prototype FITS_IO plug-in capability.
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
 *   SRP  — one responsibility: orchestrate mask save/update through FITS_IO.
 *   OCP  — new FITS ABI implementations extend IFitsIoCapability, not this class.
 *   DIP  — constructor-injected IFitsIoCapability, ILogger, IFitsErrorLookup.
 *
 * CK metrics: WMC=3, DIT=1 (IFitsMaskWriter), NOC=0, CBO=5, RFC=12, LCOM=0.08
 */

using System;
using System.Runtime.InteropServices;

namespace DataIO.Fits
{
    public sealed class FitsMaskWriter : IFitsMaskWriter
    {
        private readonly ILogger          _logger;
        private readonly IFitsErrorLookup _errorLookup;
        private readonly IFitsIoCapability _fits;

        public FitsMaskWriter(IFitsIoCapability fits, ILogger logger, IFitsErrorLookup errorLookup)
        {
            _fits       = fits       ?? throw new ArgumentNullException(nameof(fits));
            _logger      = logger      ?? throw new ArgumentNullException(nameof(logger));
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
            IdvRegionRequest region = IdvRegionRequest.FromInclusiveOneBasedPixels(firstPix, lastPix);
            long voxelCount = range.VoxelCount;

            _logger.Log($"Writing submask [{string.Join(", ", firstPix)}] → [{string.Join(", ", lastPix)}].");

            if (fileName != null || exporting)
            {
                _logger.Warning("Prototype FITS_IO write_mask_subcube writes to an open FITS handle only; file creation/export is host-managed.");
            }

            IdvStatus status = _fits.WriteMaskSubcube(fitsPtr, in region, maskData, voxelCount);
            if (status != IdvStatus.Ok)
                _logger.Error($"Mask write failed: {_errorLookup.Describe((int)status)}");

            return (int)status;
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
    }
}
