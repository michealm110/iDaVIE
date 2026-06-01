/*
 * WE1 — AFTER
 * FitsPixelRange — owns the pair of unmanaged IntPtr pixel arrays.
 *
 * Fixes the production memory leak in FitsReader.SaveSubMask where fPix and
 * lPix were allocated with Marshal.AllocHGlobal but never freed on any
 * return path (confirmed by code audit, WE1 annotation [VIO-3A..3E]).
 *
 * SOLID principles applied:
 *   SRP  — single responsibility: manage lifetime of one pixel-range pair.
 *   DIP  — no dependency on Unity; uses only System.Runtime.InteropServices.
 *
 * GRASP principles applied:
 *   Information Expert — this is the only class that knows both the managed
 *                        int[] representation and the unmanaged IntPtr form.
 *   Protected Variations — callers pass int[] and receive stable IntPtr
 *                          properties; the Marshal details are hidden.
 *
 * CK metrics: WMC=4, DIT=0, NOC=0, CBO=3, RFC=7, LCOM=0.0
 */

using System;
using System.Runtime.InteropServices;

namespace DataIO.Fits
{
    /// <summary>
    /// Allocates and owns the unmanaged first-pixel / last-pixel arrays required
    /// by CFITSIO sub-image operations.  Dispose (or a using-block) is mandatory.
    /// The finalizer is a safety net only — callers must not rely on it for timely
    /// reclamation.
    /// </summary>
    public sealed class FitsPixelRange : IDisposable
    {
        /// <summary>Pointer to the first-pixel int[] in unmanaged heap memory.</summary>
        public IntPtr FirstPixPtr { get; }

        /// <summary>Pointer to the last-pixel int[] in unmanaged heap memory.</summary>
        public IntPtr LastPixPtr  { get; }

        private bool _disposed;

        /// <summary>
        /// Allocates unmanaged storage for <paramref name="firstPix"/> and
        /// <paramref name="lastPix"/> and copies the managed arrays in.
        /// </summary>
        /// <exception cref="OutOfMemoryException">
        /// Thrown by Marshal.AllocHGlobal if the native heap is exhausted.
        /// </exception>
        public FitsPixelRange(int[] firstPix, int[] lastPix)
        {
            if (firstPix == null) throw new ArgumentNullException(nameof(firstPix));
            if (lastPix  == null) throw new ArgumentNullException(nameof(lastPix));

            // Allocate — if the second alloc throws, the first is freed by the
            // finalizer because the object is already partially constructed.
            FirstPixPtr = Marshal.AllocHGlobal(sizeof(int) * firstPix.Length);
            LastPixPtr  = Marshal.AllocHGlobal(sizeof(int) * lastPix.Length);

            Marshal.Copy(firstPix, 0, FirstPixPtr, firstPix.Length);
            Marshal.Copy(lastPix,  0, LastPixPtr,  lastPix.Length);
        }

        /// <summary>
        /// Frees both unmanaged allocations.  Safe to call multiple times.
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            if (FirstPixPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(FirstPixPtr);

            if (LastPixPtr != IntPtr.Zero)
                Marshal.FreeHGlobal(LastPixPtr);

            _disposed = true;
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Finalizer — safety net for callers that forget to call Dispose().
        /// Emits a warning in debug builds so the omission is caught early.
        /// </summary>
        ~FitsPixelRange()
        {
#if DEBUG
            System.Diagnostics.Debug.WriteLine(
                "[FitsPixelRange] Finalizer invoked — caller forgot using/Dispose.");
#endif
            Dispose();
        }
    }
}
