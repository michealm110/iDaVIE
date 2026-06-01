/*
 * WE3 — BEFORE (annotated extract from VolumeDataSetRenderer.cs)
 *
 * Reproduces SaveMask and its two internal helpers as they appear in the
 * iDaVIE production codebase (lines 1290–1378).  Inline annotations identify
 * each SOLID/GRASP violation.
 *
 * Source: Assets/Scripts/VolumeData/VolumeDataSetRenderer.cs
 */

using System;
using System.Text.RegularExpressions;
using UnityEngine;                  // [VIO-1] Unity dependency in domain/persistence code
using iDaVIE.Utilities;            // ToastNotification — UI concern in domain method

// [VIO-2] VolumeDataSetRenderer is a god-class (WMC=142, CBO=44, LCOM=96%).
// This partial class extract shows only the mask-persistence responsibility.
public partial class VolumeDataSetRenderer : MonoBehaviour
{
    // ===========================================================================
    // VIOLATION SUMMARY for SaveMask and helpers
    //
    //  VIO-1  Unity coupling       UnityEngine and ToastNotification used directly
    //                              in the persistence method.  Not testable outside
    //                              Unity Play-mode.
    //
    //  VIO-2  SRP violation        A renderer class owns CFITSIO file I/O, path
    //                              building (Regex), toast notifications, and
    //                              undo-stack management.  Five reasons to change.
    //
    //  VIO-3  OCP violation        Three hardcoded save branches
    //                              (new file / save-copy / overwrite existing).
    //                              Adding a fourth mode (export) edits this method.
    //
    //  VIO-4  DIP violation        SaveMask calls FitsReader static class directly —
    //                              no interface, no seam for injection or mocking.
    //
    //  VIO-5  Creator misplaced    InitialiseMask (line 1158) creates _maskDataSet
    //                              (owns initialisation data) but the Creator role
    //                              belongs to a dedicated service, not the renderer.
    //
    //  VIO-6  Don't Talk to Strangers
    //                              PaintMask (line 1183) reaches two levels deep:
    //                              _maskDataSet.RegionCube.width/height/depth
    // ===========================================================================

    // ── Fields relevant to the mask group ────────────────────────────────────
    private VolumeDataSet _maskDataSet;             // direct field — no interface
    private string        _maskSavedPath;
    private bool          _maskSaved = false;
    private MaskMode      _maskMode  = MaskMode.Disabled;

    // ── InitialiseMask (line 1158) ────────────────────────────────────────────
    // [VIO-2] Renderer allocates a VolumeDataSet, sets GPU texture dimensions,
    //         mutates the feature set, and triggers a re-crop — four responsibilities.
    // [VIO-5] Creator pattern: the renderer does not have the data needed to
    //         create a VolumeDataSet — that belongs to a dedicated service.
    public void InitialiseMask()
    {
        _maskDataSet = new VolumeDataSet();             // [VIO-5] misplaced Creator
        // ... allocate GPU Texture3D, initialise feature mask flags, re-crop ...
        Debug.Log("[VolumeDataSetRenderer] Mask initialised.");  // [VIO-1]
    }

    // ── PaintMask (line 1183) ─────────────────────────────────────────────────
    // [VIO-6] Reaches two levels deep into _maskDataSet's internal RegionCube.
    // [VIO-2] Rendering class performing voxel mutation logic.
    private void PaintMask(Vector3Int centre, int radius, short sourceId)
    {
        int w = _maskDataSet.RegionCube.width;      // [VIO-6] two-level reach
        int h = _maskDataSet.RegionCube.height;     // [VIO-6]
        int d = _maskDataSet.RegionCube.depth;      // [VIO-6]
        // ... paint sphere of voxels ...
    }

    // ── SaveMask (line 1290) — primary worked example ─────────────────────────
    /// <summary>
    /// Saves the current mask to a FITS file.
    /// </summary>
    // [VIO-2] Three different responsibilities in one method:
    //         path building, CFITSIO write dispatch, toast notification.
    // [VIO-3] Three branches — adding a fourth mode (e.g. export) edits this method.
    // [VIO-4] Calls static FitsReader — no interface, untestable.
    public void SaveMask()
    {
        if (_maskDataSet == null)
        {
            // [VIO-1] Toast notification (UI) in domain/persistence method
            ToastNotification.ShowError("No mask loaded.");
            return;
        }

        // [VIO-2] Path building with Regex inside the renderer
        var baseName = Regex.Replace(_dataSet.FileName,
            @"\.(fits|fit|FITS|FIT)$", "_mask.fits");

        if (!_maskSaved)
        {
            // ── Branch A: write a brand-new mask file ─────────────────────────
            // [VIO-3A] New-file branch — OCP: adding a format variant edits here
            // [VIO-4A] Static call — no interface
            int status = FitsReader.SaveSubMask(
                _dataSet.FitsPtr,
                _maskDataSet.MaskData,
                _maskDataSet.FirstPixel,
                _maskDataSet.LastPixel,
                baseName,
                exporting: false);

            if (status != 0)
            {
                // [VIO-1] Unity / UI call inside persistence logic
                Debug.LogError($"[SaveMask] CFITSIO error {status}");
                ToastNotification.ShowError($"Mask save failed (status {status}).");
                return;
            }

            _maskSavedPath = baseName;
            _maskSaved     = true;

            // [VIO-1]
            ToastNotification.Show("Mask saved to " + baseName);
        }
        else if (_maskSavedPath != null &&
                 !_maskSavedPath.Equals(_dataSet.FileName, StringComparison.OrdinalIgnoreCase))
        {
            // ── Branch B: save a copy next to the data cube ───────────────────
            // [VIO-3B] Save-copy branch — a second distinct save policy
            // [VIO-4B] Static call again
            string copyPath = _maskSavedPath + "_copy.fits";
            int status = FitsReader.SaveSubMask(
                _dataSet.FitsPtr,
                _maskDataSet.MaskData,
                _maskDataSet.FirstPixel,
                _maskDataSet.LastPixel,
                copyPath,
                exporting: true);

            if (status != 0)
            {
                Debug.LogError($"[SaveMask] Copy failed, status {status}");    // [VIO-1]
                ToastNotification.ShowError("Mask copy failed.");               // [VIO-1]
                return;
            }

            // [VIO-1]
            ToastNotification.Show("Mask copy saved to " + copyPath);
        }
        else
        {
            // ── Branch C: overwrite the existing mask file ────────────────────
            // [VIO-3C] Overwrite branch — third distinct policy
            // [VIO-4C] Static call
            int status = FitsReader.SaveSubMask(
                _maskDataSet.FitsPtr,
                _maskDataSet.MaskData,
                _maskDataSet.FirstPixel,
                _maskDataSet.LastPixel,
                fileName: null,     // null = overwrite in-place
                exporting: false);

            if (status != 0)
            {
                Debug.LogError($"[SaveMask] Overwrite failed, status {status}");  // [VIO-1]
                ToastNotification.ShowError("Mask overwrite failed.");             // [VIO-1]
                return;
            }

            // [VIO-1]
            ToastNotification.Show("Mask overwritten.");
        }
    }

    // ── FinishBrushStroke (line 1230) ─────────────────────────────────────────
    // [VIO-2] Cross-couples to MomentMapRenderer — moment-map recomputation
    //         should be event-driven, not directly pushed by the renderer.
    public void FinishBrushStroke()
    {
        _undoStack.Push(TakeSnapshot());
        _redoStack.Clear();
        // [VIO-2] Direct cross-call to a sibling renderer
        _momentMapRenderer.CalculateMomentMaps();
    }

    // Stubs for fields referenced above (actual declarations span the full file)
    private VolumeDataSet      _dataSet;
    private MomentMapRenderer  _momentMapRenderer;
    private System.Collections.Generic.Stack<object> _undoStack = new();
    private System.Collections.Generic.Stack<object> _redoStack = new();
    private object TakeSnapshot() => null;

    public enum MaskMode { Disabled = 0, Enabled = 1, Inverted = 2, Isolated = 3 }
}

// Stubs for types referenced above
public class VolumeDataSet
{
    public string  FileName   { get; }
    public IntPtr  FitsPtr    { get; }
    public IntPtr  MaskData   { get; }
    public int[]   FirstPixel { get; }
    public int[]   LastPixel  { get; }
    public Bounds  RegionCube { get; }  // <-- Law of Demeter violation site
}

public static class FitsReader           // [VIO-4] static class — no interface seam
{
    public static int SaveSubMask(IntPtr fitsPtr, IntPtr maskData,
        int[] firstPix, int[] lastPix, string fileName, bool exporting) => 0;
}

public class MomentMapRenderer           { public void CalculateMomentMaps() { } }
public static class ToastNotification    { public static void Show(string s) { }
                                          public static void ShowError(string s) { } }
