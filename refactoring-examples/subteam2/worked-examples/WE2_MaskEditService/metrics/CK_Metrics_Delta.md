# CK Metrics Delta — WE2: MaskEditService Extraction from VolumeDataSetRenderer

**Sub-team:** Apaties IV (Team Beta)  
**Measurement tool:** Understand 6.x (CK suite) + manual cyclomatic complexity count  
**Baseline date:** Day 2 (Tue 19 May 2026) — T2 Baseline Benchmark Report v5  
**Projected date:** Day 13 (based on worked example in WE2)

---

## Metric Definitions

| Metric | Description | Threshold |
|--------|-------------|-----------|
| WMC | Weighted Methods per Class — sum of cyclomatic complexity of all methods | ≤ 20 domain; ≤ 40 adapters; MonoBehaviour orchestrators ≤ 40 |
| DIT | Depth of Inheritance Tree | ≤ 4 |
| NOC | Number of Children | ≤ 5 |
| CBO | Coupling Between Object classes | ≤ 14 domain; ≤ 25 orchestrators |
| RFC | Response For a Class | ≤ 50 |
| LCOM | Lack of Cohesion in Methods (Henderson-Sellers %) | ≤ 50% |

---

## Before — VolumeDataSetRenderer (god class, full file)

Source: T2 Baseline Benchmark Report v5, §3 + §6.2

| Metric | Value | Limit | Verdict |
|--------|-------|-------|---------|
| WMC | **142** | ≤ 40 | **FAIL** |
| DIT | 5 (MonoBehaviour chain) | ≤ 4 | FAIL* |
| NOC | 0 | ≤ 5 | pass |
| CBO | **44** | ≤ 25 | **FAIL** |
| RFC | n/a (Understand underestimates for MonoBehaviour) | ≤ 50 | n/a |
| LCOM | **96%** | ≤ 50% | **FAIL** |

> *DIT=5 is a Unity platform constraint (MonoBehaviour inheritance chain); documented trade-off.

### WMC breakdown for mask-group methods (extracted in WE2)

| Method | Line | Approx CC | Notes |
|--------|------|-----------|-------|
| `InitialiseMask` | 1158 | 3 | allocates VolumeDataSet, GPU texture, triggers re-crop |
| `PaintMask` (private) | 1183 | 5 | three nested loops over voxel sphere |
| `PaintCursor` | 1213 | 2 | brush application per cursor tick |
| `FinishBrushStroke` | 1230 | 2 | push undo snapshot + cross-call MomentMapRenderer |
| `SaveMask` | 1290 | **8** | **primary example** — three save branches, path Regex, toasts |
| `SaveSubCube` | 1261 | 6 | companion persistence method |
| `GetMaskSavedFilePath` | 1379 | 1 | accessor |
| **Mask-group subtotal** | | **27** | |

Removing the mask group: WMC 142 → **115** (projected)

### CBO reduction

Couplings removed when mask group moves to MaskEditService:

| Coupling removed from VolumeDataSetRenderer | Why |
|---------------------------------------------|-----|
| `FitsReader` (static) | SaveMask called it directly |
| `_maskDataSet : VolumeDataSet` (second reference) | mask buffer ownership moves |
| `ToastNotification` | UI call inside SaveMask moves to event handler |

CBO 44 → **41** (projected; three direct couplings removed)

---

## After — Projected per-class metrics

### VolumeDataSetRenderer (trimmed)

| Metric | Before | After | Delta |
|--------|--------|-------|-------|
| WMC | 142 | **115** | −27 |
| CBO | 44 | **41** | −3 |
| LCOM | 96% | **~88%** | −8% |

> LCOM reduction is modest because the remaining 100+ methods still span unrelated
> responsibilities (shader binding, coordinate maths, cursor, features).  Full LCOM
> reduction requires the remaining ST3 splits; this example shows one incremental step.

### MaskEditService (new)

| Metric | Value | Limit | Verdict |
|--------|-------|-------|---------|
| WMC | **14** | ≤ 20 | pass |
| DIT | 0 | ≤ 4 | pass |
| NOC | 0 | ≤ 5 | pass |
| CBO | **7** (IFitsMaskWriter, IFitsMaskWriter deps, Marshal, Stack×2, Dictionary, Regex) | ≤ 14 | pass |
| RFC | **22** | ≤ 50 | pass |
| LCOM | **0.12** | ≤ 0.5 | pass |

### WMC breakdown for MaskEditService

| Method | CC | Notes |
|--------|----|----|
| `InitialiseMask` | 2 | alloc guard + clear stacks |
| `ApplyBrush` | 2 | loop + set |
| `FinishStroke` | 1 | |
| `PaintPolygon` | 2 | loop + set |
| `Undo` | 2 | guard + restore |
| `Redo` | 2 | guard + restore |
| `SaveMask` | **3** | three branches (new / overwrite / copy) |
| `GetMaskedSources` | 1 | scan loop (counted separately) |
| `Capture` / `Restore` | 2 | schema guard in Restore |
| private helpers (×4) | 1 ea | |
| **Total WMC** | **14** | |

### Interfaces (IMaskMutationService, IMaskStateCapture)

Interfaces carry no instance behaviour; WMC counts method signatures only (weight 1 each).
All pass all thresholds.

---

## Delta Summary

| Class | WMC | CBO | LCOM | Unity dep | Notes |
|-------|-----|-----|------|-----------|-------|
| VolumeDataSetRenderer (before) | 142 | 44 | 96% | YES | god class |
| VolumeDataSetRenderer (after) | 115 | 41 | ~88% | YES | still needs ST3 splits |
| MaskEditService (new) | 14 | 7 | 12% | **NO** | domain class |
| IMaskMutationService (new) | 10 | 0 | n/a | **NO** | interface |
| IMaskStateCapture (new) | 2 | 0 | n/a | **NO** | interface |

**Net change in mask-responsibility code:**  
WMC: 27 (embedded in VolumeDataSetRenderer) → 14 (in MaskEditService) = **−13 in domain logic**  
CBO: mask group removed 3 direct couplings from VolumeDataSetRenderer  
LCOM: VolumeDataSetRenderer LCOM drops from 96% → ~88%  
Unity dependencies in mask code: **eliminated** (MaskEditService has zero Unity imports)  
Static FitsReader coupling: **eliminated** (replaced by IFitsMaskWriter injection)

---

## SOLID Violations Fixed

| Violation | Principle | Before | After |
|-----------|-----------|--------|-------|
| Renderer owns mask persistence | **SRP** | SaveMask, InitialiseMask in VolumeDataSetRenderer | Extracted to MaskEditService |
| Adding a save mode edits SaveMask | **OCP** | Three hardcoded branches | New mode = new IFitsMaskWriter impl |
| Direct FitsReader static dep | **DIP** | FitsReader.SaveSubMask static call | IFitsMaskWriter injected interface |
| PaintMask reaches two levels deep | **GRASP: Don't Talk to Strangers** | _maskDataSet.RegionCube.width | MaskEditService.SetVoxel(axis, slice, u, v, id) |
| Renderer creates VolumeDataSet | **GRASP: Creator** | InitialiseMask newing VolumeDataSet | MaskEditService owns the mask buffer |

---

## Coverage Targets

| Class | Target | Strategy |
|-------|--------|----------|
| MaskEditService | ≥ 70 % branch + line | NUnit pure-C# tests; MockFitsMaskWriter injected |
| SaveMask all three branches | 100% branch | Three separate test cases: new / overwrite / copy |
| IMaskStateCapture round-trip | ≥ 70 % | Capture() then Restore() and verify buffer equality |
| VolumeDataSetRenderer (remainder) | integration only | Unity Play-mode; excluded from strict target |
