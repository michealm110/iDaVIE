// MaskEditService — after refactoring
// Realises IMaskMutationService and IMaskStateCapture.
// No UnityEngine dependency; fully unit-testable in pure C#.

using System;
using System.Collections.Generic;
using System.Numerics;
using iDaVIE.Data;

namespace iDaVIE.Data
{
    /// <summary>
    /// Owns the mask buffer lifecycle: allocation, editing, undo, and FITS persistence.
    /// Extracted from VolumeDataSetRenderer.SaveMask / InitialiseMask / PaintMask (WE3).
    /// </summary>
    public sealed class MaskEditService : IMaskMutationService, IMaskStateCapture
    {
        private readonly IFitsMaskWriter _maskWriter;

        private IntPtr   _maskBuffer;
        private string   _maskFilePath;
        private bool     _maskEverSaved;
        private string   _cubePath;
        private (long X, long Y, long Z) _dims;

        private readonly Stack<MaskSnapshot> _undoStack = new();
        private readonly Stack<MaskSnapshot> _redoStack = new();

        // IMaskMutationService display state
        public MaskMode MaskMode     { get; set; } = MaskMode.Disabled;
        public bool     DisplayMask  { get; set; }
        public short    NewSourceId  { get; set; }
        public short    CursorSource { get; private set; }

        public MaskEditService(IFitsMaskWriter maskWriter, string cubePath)
        {
            _maskWriter = maskWriter ?? throw new ArgumentNullException(nameof(maskWriter));
            _cubePath   = cubePath   ?? throw new ArgumentNullException(nameof(cubePath));
        }

        // ── Lifecycle ────────────────────────────────────────────────────────

        public void InitialiseMask()
        {
            // Allocate flat Int16 mask buffer; dimensions supplied by caller at construction
            // time (or via a separate SetDimensions call before the first edit).
            // No Unity types; no GPU allocation (the renderer reads the buffer separately).
            long totalVoxels = _dims.X * _dims.Y * _dims.Z;
            if (_maskBuffer != IntPtr.Zero)
                System.Runtime.InteropServices.Marshal.FreeHGlobal(_maskBuffer);

            _maskBuffer    = System.Runtime.InteropServices.Marshal.AllocHGlobal(
                                 (IntPtr)(totalVoxels * sizeof(short)));
            _maskEverSaved = false;
            _maskFilePath  = null;
            _undoStack.Clear();
            _redoStack.Clear();
        }

        // ── Editing ──────────────────────────────────────────────────────────

        public void ApplyBrush(BrushStroke stroke)
        {
            PushUndo();
            foreach (var v in stroke.Voxels)
                SetVoxel(stroke.Axis, stroke.SliceIndex, v.U, v.V, stroke.Config.SourceId);
        }

        public void FinishStroke()
        {
            // Called by VolumeDataSetRenderer after the user lifts the controller.
            // Subsequent ApplyBrush calls start a new undoable unit.
            // The renderer fires the MomentMapRecalculationRequested event here
            // instead of directly calling _momentMapRenderer — decoupled via event.
        }

        public void PaintPolygon(int axis, int sliceIndex,
            IReadOnlyList<Vector2> polygon, PaintConfig config)
        {
            PushUndo();
            // ... rasterise polygon onto the slice and apply voxels ...
        }

        public void Undo()
        {
            if (_undoStack.Count == 0) return;
            _redoStack.Push(TakeSnapshot());
            RestoreSnapshot(_undoStack.Pop());
        }

        public void Redo()
        {
            if (_redoStack.Count == 0) return;
            _undoStack.Push(TakeSnapshot());
            RestoreSnapshot(_redoStack.Pop());
        }

        // ── Persistence (SaveMask — primary refactored method) ───────────────

        /// <summary>
        /// Flushes the mask buffer to a FITS file.
        /// Returns 0 on success, non-zero CFITSIO status code on failure.
        /// </summary>
        /// <remarks>
        /// SRP: Only this class knows the mask file path — callers pass a bool flag,
        ///      not a path they don't own.
        ///
        /// OCP: Save behaviour is extended by supplying a different IFitsMaskWriter
        ///      implementation, not by editing this method.
        ///
        /// DIP: Delegates to IFitsMaskWriter; no FitsReader static dependency.
        ///      Callers and tests inject a MockFitsMaskWriter without CFITSIO on disk.
        /// </remarks>
        public int SaveMask(bool overwrite)
        {
            if (_maskBuffer == IntPtr.Zero)
                return -1; // mask not initialised

            // Derive path from cube file name if saving for the first time
            if (!_maskEverSaved || _maskFilePath == null)
            {
                _maskFilePath  = DeriveMaskPath(_cubePath);
                _maskEverSaved = true;

                // Branch A: new file
                int statusA = _maskWriter.SaveSubMask(
                    fitsPtr:    IntPtr.Zero,   // new file — no existing handle
                    maskData:   _maskBuffer,
                    firstPix:   new[] { 1, 1, 1 },
                    lastPix:    new[] { (int)_dims.X, (int)_dims.Y, (int)_dims.Z },
                    fileName:   _maskFilePath,
                    exporting:  false);
                return statusA;
            }

            if (overwrite)
            {
                // Branch B: overwrite existing file
                int statusB = _maskWriter.SaveSubMask(
                    fitsPtr:    IntPtr.Zero,
                    maskData:   _maskBuffer,
                    firstPix:   new[] { 1, 1, 1 },
                    lastPix:    new[] { (int)_dims.X, (int)_dims.Y, (int)_dims.Z },
                    fileName:   null,          // null = update in-place
                    exporting:  false);
                return statusB;
            }
            else
            {
                // Branch C: save a copy alongside the data cube
                string copyPath = _maskFilePath.Replace(".fits", "_copy.fits");
                int statusC = _maskWriter.SaveSubMask(
                    fitsPtr:    IntPtr.Zero,
                    maskData:   _maskBuffer,
                    firstPix:   new[] { 1, 1, 1 },
                    lastPix:    new[] { (int)_dims.X, (int)_dims.Y, (int)_dims.Z },
                    fileName:   copyPath,
                    exporting:  true);
                return statusC;
            }
        }

        // ── Queries ──────────────────────────────────────────────────────────

        public IReadOnlyList<SourceEntry> GetMaskedSources()
        {
            // Walk the mask buffer and collect unique non-zero source IDs with counts.
            var counts = new Dictionary<short, long>();
            // ... scan _maskBuffer ...
            var result = new List<SourceEntry>(counts.Count);
            foreach (var (id, count) in counts)
                result.Add(new SourceEntry(id, count));
            return result;
        }

        // ── IMaskStateCapture ────────────────────────────────────────────────

        public MaskStateDto Capture()
        {
            // RLE-encode the buffer; schema versioned for forward compatibility.
            byte[] rle = RleEncode(_maskBuffer, _dims);
            return new MaskStateDto
            {
                SchemaVersion = 1,
                RleData       = rle,
                SizeX         = _dims.X,
                SizeY         = _dims.Y,
                SizeZ         = _dims.Z,
            };
        }

        public void Restore(MaskStateDto dto)
        {
            if (dto.SchemaVersion != 1)
                throw new InvalidOperationException(
                    $"Unsupported MaskStateDto schema version {dto.SchemaVersion}.");
            InitialiseMask();
            RleDecode(dto.RleData, _maskBuffer);
        }

        // ── Private helpers ──────────────────────────────────────────────────

        private void SetVoxel(int axis, int slice, int u, int v, short sourceId) { /* ... */ }
        private void PushUndo() => _undoStack.Push(TakeSnapshot());
        private MaskSnapshot TakeSnapshot() => new(_maskBuffer, _dims);
        private void RestoreSnapshot(MaskSnapshot s) { /* copy s.Data back to _maskBuffer */ }

        private static string DeriveMaskPath(string cubePath) =>
            System.Text.RegularExpressions.Regex.Replace(
                cubePath, @"\.(fits|fit|FITS|FIT)$", "_mask.fits");

        private static byte[] RleEncode(IntPtr buf, (long X, long Y, long Z) dims) => Array.Empty<byte>();
        private static void   RleDecode(byte[] rle, IntPtr buf) { }

        private readonly record struct MaskSnapshot(IntPtr Data, (long X, long Y, long Z) Dims);
    }
}
