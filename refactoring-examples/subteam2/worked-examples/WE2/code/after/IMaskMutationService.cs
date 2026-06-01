// Resolved interface shape — iDaVIE.Data namespace
// Source of truth: refactored/info/shared_interfaces.md on worked_refactor branch
// Changes from ST2 submission: GetMaskedSources() added; BrushStroke uses ST6 shape;
// namespace changed from DataIO.Fits to iDaVIE.Data; CartesianCoord uses int X,Y,Z.

using System.Collections.Generic;
using System.Numerics;

namespace iDaVIE.Data
{
    public interface IMaskMutationService
    {
        void ApplyBrush(BrushStroke stroke);
        void FinishStroke();

        void PaintPolygon(
            int                    axis,
            int                    sliceIndex,
            IReadOnlyList<Vector2> polygon,
            PaintConfig            config);

        void Undo();
        void Redo();

        void InitialiseMask();

        int SaveMask(bool overwrite);

        IReadOnlyList<SourceEntry> GetMaskedSources();

        MaskMode MaskMode     { get; set; }
        bool     DisplayMask  { get; set; }
        short    NewSourceId  { get; set; }
        short    CursorSource { get; }
    }

    // ST6 BrushStroke shape (resolution: use ST6 design)
    public readonly record struct BrushStroke(
        int                            Axis,
        int                            SliceIndex,
        IReadOnlyList<VoxelCoord2D>    Voxels,
        StrokePaintConfig              Config
    );

    public readonly record struct VoxelCoord2D(int U, int V);

    public readonly record struct StrokePaintConfig(short SourceId, bool Additive);

    public readonly record struct PaintConfig(short SourceId, bool Additive);

    public readonly record struct SourceEntry(short SourceId, long VoxelCount);

    public enum MaskMode { Disabled = 0, Enabled = 1, Inverted = 2, Isolated = 3 }
}
