# Worked Example 2 — VolumeDataSetRenderer: MaskEditService Extraction

**Sub-team:** Apaties IV (Team Beta, Sub-team 10)  
**Work package:** Data I/O and FITS/WCS Plug-ins (Section 6.2)  
**Sprint:** 2 — Design and Worked Refactoring  
**Date:** 28 May 2026  
**Focus file:** `Assets/Scripts/VolumeData/VolumeDataSetRenderer.cs` (1402 LOC)  
**Target methods:** `SaveMask` (line 1290), `InitialiseMask` (line 1158), `PaintMask` (line 1183)

---

## 1. Problem Statement

`VolumeDataSetRenderer` is a Unity `MonoBehaviour` god class with **WMC=142, CBO=44, LCOM=96%** (T2 Baseline Benchmark Report v5, §6.2). It combines at least five unrelated responsibilities in a single class:

| Responsibility | Example methods |
|---|---|
| Shader parameter binding (per-frame render loop) | `Update` (CC=18), `OnRenderObject` |
| Coordinate-system maths | `ConvertWorldPositionToDataCubePosition`, `GetVoxelPositionDataSpace` |
| Cursor / region / video-cursor state | `SetCursorPosition`, `SetRegionPosition`, `ClearRegion` |
| **Mask editing and persistence** | `InitialiseMask`, `PaintMask`, `SaveMask`, `FinishBrushStroke` |
| Feature & selection cross-cuts | `SelectFeature`, `CropToFeature` |

This worked example focuses on the **mask editing and persistence** group (sections 2.5 and 2.7 of `refactor_plan.md`) — the responsibilities that belong to the ST2 Data I/O sub-team, not to ST3's rendering engine.

Four concrete defects are visible in `SaveMask` (line 1290, ~90 LOC):

1. **SRP violation (confirmed):** A renderer class owns CFITSIO file I/O, file-path construction via `Regex`, toast notification dispatch, and undo-stack management — four distinct reasons to change.

2. **OCP violation (confirmed):** Three hardcoded save branches (new file / save-copy / overwrite) are embedded in the method body. Adding a fourth save mode (e.g. cloud export) requires editing this method.

3. **DIP violation (confirmed):** `SaveMask` calls `FitsReader.SaveSubMask` via a static class — no interface, no seam for injection or test doubles. The method cannot be unit-tested without a real CFITSIO library on disk.

4. **GRASP Creator misplaced (confirmed):** `InitialiseMask` (line 1158) creates a `VolumeDataSet` object and allocates a GPU texture. The renderer does not have the data needed to be the Creator; a dedicated service should own this.

---

## 2. Selected Methods

### 2.1 SaveMask (primary example)

```csharp
// VolumeDataSetRenderer.cs lines 1290–1378 (BEFORE — see code/before-csharp/)
public void SaveMask()
{
    if (_maskDataSet == null)
    {
        ToastNotification.ShowError("No mask loaded.");   // [VIO-1] UI in persistence
        return;
    }

    var baseName = Regex.Replace(_dataSet.FileName,       // [VIO-2] path logic here
        @"\.(fits|fit|FITS|FIT)$", "_mask.fits");

    if (!_maskSaved)                                      // [VIO-3A] Branch A: new file
    {
        int status = FitsReader.SaveSubMask(              // [VIO-4] static dep
            _dataSet.FitsPtr, _maskDataSet.MaskData,
            _maskDataSet.FirstPixel, _maskDataSet.LastPixel,
            baseName, exporting: false);
        // ...
    }
    else if (/* copy condition */)                        // [VIO-3B] Branch B: save-copy
    {
        int status = FitsReader.SaveSubMask(...);
        // ...
    }
    else                                                  // [VIO-3C] Branch C: overwrite
    {
        int status = FitsReader.SaveSubMask(...);
        // ...
    }
}
```

**Annotation key:**
- `[VIO-1]` — Unity / UI call (`ToastNotification`) inside domain/persistence code
- `[VIO-2]` — Path-building logic (`Regex`) in a renderer method
- `[VIO-3A/B/C]` — Three hardcoded save policies; OCP failure (extending = editing)
- `[VIO-4]` — Direct static call to `FitsReader`; DIP failure; untestable

See `code/before-csharp/VolumeDataSetRenderer_SaveMask_annotated.cs` for the full annotated extract.

### 2.2 InitialiseMask (secondary)

```csharp
// line 1158 (BEFORE)
public void InitialiseMask()
{
    _maskDataSet = new VolumeDataSet();    // [VIO-5] Creator misplaced
    // ... allocate GPU Texture3D, mutate feature set, re-crop ...
    Debug.Log("[VolumeDataSetRenderer] Mask initialised.");  // [VIO-1] Unity dep
}
```

### 2.3 PaintMask (secondary)

```csharp
// line 1183 (BEFORE)
private void PaintMask(Vector3Int centre, int radius, short sourceId)
{
    int w = _maskDataSet.RegionCube.width;   // [VIO-6] two-level reach
    int h = _maskDataSet.RegionCube.height;  // Don't Talk to Strangers
    // ...
}
```

---

## 3. Baseline CK Metrics

### VolumeDataSetRenderer (whole class, Day 2 snapshot)

| Metric | Value | Threshold | Verdict |
|--------|-------|-----------|---------|
| WMC | **142** | ≤ 40 | FAIL |
| DIT | 5 (MonoBehaviour chain†) | ≤ 4 | FAIL† |
| NOC | 0 | ≤ 5 | pass |
| CBO | **44** | ≤ 25 | FAIL |
| LCOM | **96%** | ≤ 50% | FAIL |

†DIT=5 is a Unity platform constraint; documented as an accepted trade-off.

### Mask-group WMC breakdown

| Method | Line | CC |
|--------|------|----|
| `InitialiseMask` | 1158 | 3 |
| `PaintMask` | 1183 | 5 |
| `PaintCursor` | 1213 | 2 |
| `FinishBrushStroke` | 1230 | 2 |
| `SaveMask` | 1290 | **8** |
| `SaveSubCube` | 1261 | 6 |
| `GetMaskSavedFilePath` | 1379 | 1 |
| **Mask-group total** | | **27** |

---

## 4. Target Architecture

The refactoring applies four SOLID principles to the mask group:

### 4.1 Single Responsibility — extract MaskEditService

```
MaskEditService         (owns: mask buffer, undo/redo stack, FITS persistence, path logic)
IMaskMutationService    (interface: consumed by VolumeDataSetRenderer, ST4, ST6)
IMaskStateCapture       (interface: consumed by ST7 for workspace snapshots)
```

`VolumeDataSetRenderer` retains the render loop and cursor state but no longer owns any mask-file concerns.

### 4.2 Open/Closed — IFitsMaskWriter for save modes

`SaveMask` in `MaskEditService` delegates all CFITSIO writes to an injected `IFitsMaskWriter` (introduced in WE1). Adding a new save mode means supplying a different `IFitsMaskWriter` implementation — `MaskEditService` itself does not change.

### 4.3 Dependency Inversion — interface injection

`MaskEditService` depends on `IFitsMaskWriter`, not on the static `FitsReader` class. Unity-side callers inject a concrete `FitsMaskWriter`; tests inject a `MockFitsMaskWriter` without CFITSIO on disk.

### 4.4 GRASP Creator — correct placement

`MaskEditService` creates and owns the mask buffer because it holds the data needed to do so (dimensions, format, lifecycle). `VolumeDataSetRenderer` no longer acts as an improper creator.

### 4.5 GRASP Don't Talk to Strangers — encapsulation

`PaintMask` no longer reaches two levels deep (`_maskDataSet.RegionCube.width`). `MaskEditService.SetVoxel(axis, slice, u, v, id)` is a tell-don't-ask call; the service encapsulates all dimension knowledge.

---

## 5. After Code (Refactored)

Full source files are in `code/after-csharp/`. Key excerpts follow.

### 5.1 MaskEditService.SaveMask — clean, Unity-free

```csharp
// code/after-csharp/MaskEditService.cs  (key excerpt)
public int SaveMask(bool overwrite)
{
    if (_maskBuffer == IntPtr.Zero) return -1;

    if (!_maskEverSaved || _maskFilePath == null)
    {
        _maskFilePath  = DeriveMaskPath(_cubePath);
        _maskEverSaved = true;
        return _maskWriter.SaveSubMask(     // Branch A: new file
            IntPtr.Zero, _maskBuffer,
            new[] { 1, 1, 1 },
            new[] { (int)_dims.X, (int)_dims.Y, (int)_dims.Z },
            _maskFilePath, exporting: false);
    }

    if (overwrite)
        return _maskWriter.SaveSubMask(     // Branch B: overwrite
            IntPtr.Zero, _maskBuffer,
            new[] { 1, 1, 1 },
            new[] { (int)_dims.X, (int)_dims.Y, (int)_dims.Z },
            fileName: null, exporting: false);

    string copyPath = _maskFilePath.Replace(".fits", "_copy.fits");
    return _maskWriter.SaveSubMask(         // Branch C: copy
        IntPtr.Zero, _maskBuffer,
        new[] { 1, 1, 1 },
        new[] { (int)_dims.X, (int)_dims.Y, (int)_dims.Z },
        copyPath, exporting: true);
}
```

`_maskWriter` is constructor-injected — no `FitsReader`, no `UnityEngine`, no `ToastNotification`.  
Toast notifications stay in `VolumeDataSetRenderer`, which calls `_maskService.SaveMask(overwrite)` and handles the return code.

### 5.2 VolumeDataSetRenderer after — mask methods removed

```csharp
// VolumeDataSetRenderer — after (excerpt)
public class VolumeDataSetRenderer : MonoBehaviour
{
    private IMaskMutationService _maskService;  // injected

    public void OnSaveButtonPressed(bool overwrite)
    {
        int status = _maskService.SaveMask(overwrite);
        if (status != 0)
            ToastNotification.ShowError($"Mask save failed (status {status}).");
        else
            ToastNotification.Show("Mask saved.");
    }

    public void FinishBrushStroke()
    {
        _maskService.FinishStroke();
        MomentMapsRecalculationRequested?.Invoke();  // event, not direct call
    }
}
```

---

## 6. After CK Metrics (Projected)

### VolumeDataSetRenderer (after mask extraction)

| Metric | Before | After | Delta |
|--------|--------|-------|-------|
| WMC | 142 | **115** | −27 |
| CBO | 44 | **41** | −3 |
| LCOM | 96% | **~88%** | −8% |

> Full LCOM reduction requires the remaining ST3 class splits (shader binding, coordinate service, feature cross-cuts). This example shows one incremental step.

### MaskEditService (new)

| Metric | Value | Limit | Verdict |
|--------|-------|-------|---------|
| WMC | **14** | ≤ 20 | pass |
| DIT | 0 | ≤ 4 | pass |
| NOC | 0 | ≤ 5 | pass |
| CBO | **7** | ≤ 14 | pass |
| RFC | **22** | ≤ 50 | pass |
| LCOM | **12%** | ≤ 50% | pass |

### Summary Delta Table

| Class | WMC Δ | CBO Δ | LCOM Δ | Unity dep? |
|-------|--------|--------|---------|------------|
| VolumeDataSetRenderer | −27 | −3 | −8% | still yes (MonoBehaviour) |
| MaskEditService (new) | +14 | +7 | — | **no** |
| IMaskMutationService (new) | +10 | +0 | — | **no** |
| IMaskStateCapture (new) | +2 | +0 | — | **no** |

Net: **−13 WMC** in mask-domain logic; **zero Unity dependencies** in `MaskEditService`; static `FitsReader` coupling **eliminated**.

---

## 7. Dependency Graph

```
VolumeDataSetRenderer  (Unity MonoBehaviour — render layer)
        │  depends on
        ▼
IMaskMutationService  ◄── implemented by ── MaskEditService
                                                  │
                                          IFitsMaskWriter (from WE1)
                                          Stack<MaskSnapshot> (undo)
                                          (no UnityEngine, no FitsReader)

ST7 Persistence  ──► IMaskStateCapture ◄── also implemented by ── MaskEditService

ST4 Gesture  ──► IMaskMutationService.ApplyBrush
ST6 Desktop  ──► IMaskMutationService.PaintPolygon
```

No circular dependencies. `MaskEditService` depends only on its own namespace and `IFitsMaskWriter` — no back-edges into the rendering layer.

---

## 8. SOLID and GRASP Compliance

| Principle | Before | After |
|-----------|--------|-------|
| **SRP** | VolumeDataSetRenderer has 5 responsibilities | MaskEditService has 1 (mask lifecycle) |
| **OCP** | Adding save mode = editing SaveMask | Adding save mode = new IFitsMaskWriter impl |
| **LSP** | N/A | N/A (no inheritance introduced) |
| **ISP** | VolumeDataSetRenderer exposes all methods to all callers | IMaskMutationService exposes only what ST4/ST6 need; IMaskStateCapture is a separate interface for ST7 |
| **DIP** | SaveMask depends on static FitsReader | MaskEditService depends on IFitsMaskWriter abstraction |
| **GRASP Creator** | VolumeDataSetRenderer creates VolumeDataSet (wrong) | MaskEditService creates and owns the mask buffer (correct) |
| **GRASP Don't Talk to Strangers** | PaintMask: _maskDataSet.RegionCube.width | SetVoxel(axis, slice, u, v, id) — no two-level reach |
| **GRASP Information Expert** | Mask dimensions scattered across VolumeDataSet + Renderer | MaskEditService holds _dims: the one object that knows the buffer shape |

---

## 9. Testability Impact

| Test scenario | Before | After |
|---|---|---|
| SaveMask — new file branch | Requires CFITSIO + Unity Play-mode | Pure C# unit test, MockFitsMaskWriter |
| SaveMask — overwrite branch | As above | Separate test case, MockFitsMaskWriter |
| SaveMask — copy branch | As above | Separate test case, MockFitsMaskWriter |
| Undo/Redo correctness | Not testable (buffer inside MonoBehaviour) | NUnit snapshot equality test |
| GetMaskedSources count | Not testable | Inject known buffer, assert result list |
| IMaskStateCapture round-trip | Not testable | Capture() then Restore(); assert buffer equality |

Branch/line coverage target for `MaskEditService`: ≥ 70%.  
`VolumeDataSetRenderer` (Unity-bound) excluded from strict coverage; integration-tested in Play-mode.

---

## 10. Files in This Worked Example

```
WE2_MaskEditService/
├── WE2_Design_Document.md           ← this file
├── diagrams/
│   ├── before_VolumeDataSetRenderer_mask.puml
│   └── after_MaskEditService.puml
├── code/
│   ├── before-csharp/
│   │   └── VolumeDataSetRenderer_SaveMask_annotated.cs
│   └── after-csharp/
│       ├── IMaskMutationService.cs
│       └── MaskEditService.cs
└── metrics/
    └── CK_Metrics_Delta.md
```
