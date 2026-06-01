/*
 * WE1 — AFTER
 * Interface seam for mask-writing operations.
 *
 * Applying: DIP (callers depend on this, not on static FitsReader)
 *           ISP (only mask-relevant operations; callers do not see P/Invoke bridge)
 *
 * CK: WMC=2, CBO=0, RFC=2, LCOM=N/A
 */

using System;

namespace DataIO.Fits
{
    /// <summary>
    /// Unity-free voxel coordinate used at ST2 public boundaries.
    /// Unity adapters can translate from UnityEngine.Vector3Int before calling this API.
    /// </summary>
    public readonly record struct VoxelCoord3D(int X, int Y, int Z);

    /// <summary>
    /// Abstracts mask save/update operations over a FITS file.
    /// Implement with FitsMaskWriter for production; MockFitsMaskWriter for tests.
    /// </summary>
    public interface IFitsMaskWriter
    {
        /// <summary>
        /// Persists a sub-region of a mask.  Decides whether to create a new file
        /// or overwrite an existing one based on <paramref name="fileName"/>.
        /// </summary>
        /// <param name="fitsPtr">Open fitsfile* handle to the source cube.</param>
        /// <param name="maskData">Pointer to the Int16 mask data in unmanaged memory.</param>
        /// <param name="firstPix">First voxel [x, y, z] of the sub-region (1-based CFITSIO convention).</param>
        /// <param name="lastPix">Last voxel [x, y, z] of the sub-region (1-based CFITSIO convention).</param>
        /// <param name="fileName">Target file path, or null to overwrite the existing open mask.</param>
        /// <param name="exporting">True when writing a fresh copy; false when writing in-place.</param>
        /// <returns>0 on success; CFITSIO error code on failure.</returns>
        int SaveSubMask(
            IntPtr fitsPtr,
            IntPtr maskData,
            int[] firstPix,
            int[] lastPix,
            string fileName,
            bool exporting);

        /// <summary>
        /// Writes a single voxel value directly into the in-memory mask buffer
        /// without going through CFITSIO.
        /// </summary>
        bool UpdateMaskVoxel(IntPtr maskDataPtr, long[] maskDims, VoxelCoord3D location, short value);
    }
}
