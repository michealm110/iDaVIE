# CK Metrics Delta — WE1: FitsReader SaveSubMask Refactoring

**Sub-team:** Apaties IV (Team Beta)  
**Measurement tool:** Understand 6.x (CK suite) + manual cyclomatic complexity count  
**Baseline date:** Day 2 (Tue 19 May 2026)  
**Projected date:** Day 13 (based on worked example in WE1)

---

## Metric Definitions

| Metric | Description | Threshold |
|--------|-------------|-----------|
| WMC | Weighted Methods per Class — sum of cyclomatic complexity of all methods | ≤ 20 domain; ≤ 40 adapters |
| DIT | Depth of Inheritance Tree | ≤ 4 |
| NOC | Number of Children | ≤ 5 |
| CBO | Coupling Between Object classes — distinct types depended upon | ≤ 14 domain; ≤ 25 orchestrators |
| RFC | Response For a Class — methods callable from the class | ≤ 50 |
| LCOM | Lack of Cohesion in Methods (Henderson-Sellers) | ≤ 0.5 |

---

## Before — FitsReader (god class, entire file)

| Metric | Value | Limit | Verdict |
|--------|-------|-------|---------|
| WMC | **105** | ≤ 20 | **FAIL** |
| DIT | 0 | ≤ 4 | pass |
| NOC | 0 | ≤ 5 | pass |
| CBO | 8 | ≤ 14 | pass |
| RFC | **74** | ≤ 50 | **FAIL** |
| LCOM | **1.00** | ≤ 0.5 | **FAIL** |

### WMC breakdown

| Method group | Count | Avg CC | WMC contribution |
|---|---|---|---|
| DllImport extern methods (×47) | 47 | 1 | 47 |
| FitsOpenFile | 1 | 2 | 2 |
| ExtractHeaders | 1 | 4 | 4 |
| SaveNewInt16Mask (Obsolete) | 1 | 10 | 10 |
| UpdateOldInt16Mask (Obsolete) | 1 | 6 | 6 |
| SaveNewInt16SubMask | 1 | 10 | 10 |
| UpdateOldInt16SubMask | 1 | 8 | 8 |
| UpdateMaskVoxel | 1 | 1 | 1 |
| SaveMask (Obsolete) | 1 | 2 | 2 |
| SaveSubMask | 1 | 6 | 6 |
| FitsErrorMessage | 1 | 1 | 1 |
| FitsTableGetColName | 1 | 2 | 2 |
| FitsTableGetColUnit | 1 | 4 | 4 |
| FitsTableGetColFormat | 1 | 2 | 2 |
| **Total** | **59** | | **105** |

### RFC breakdown

| Source | Contribution |
|---|---|
| Own methods (59) | 59 |
| UnityEngine.Debug.Log, .LogError, .LogWarning | 3 |
| Marshal.AllocHGlobal, .FreeHGlobal, .WriteInt32, .WriteInt16, .Copy | 5 |
| StringBuilder (new, .Clear, .ToString) | 3 |
| Dictionary.ContainsKey, .Add, indexer | 3 |
| DateTime.Now.ToString | 1 |
| String.Join | 1 |
| **Total RFC** | **74** |

---

## After — Projected per-class metrics

### IFitsIoCapability / CAbiFitsIoCapability

| Metric | Value | Limit | Verdict |
|--------|-------|-------|---------|
| WMC | 9 interface members; adapter methods CC=1 | ≤ 40 adapter | pass |
| DIT | 0 | ≤ 4 | pass |
| NOC | 0 | ≤ 5 | pass |
| CBO | 1-2 | ≤ 25 adapter | pass |
| RFC | 9 adapter calls | ≤ 50 | pass |
| LCOM | n/a for interface; adapter-only for implementation | n/a | documented |

> **Boundary note:** the defended kernel-side service depends on `IFitsIoCapability`,
> not directly on the static native bridge. `CAbiFitsIoCapability` is deliberately
> thin adapter code that can be generated from, or backed by, the Team 1 ABI vtable.
> Unit tests replace it with a fake.

### FitsPixelRange

| Metric | Value | Limit | Verdict |
|--------|-------|-------|---------|
| WMC | **7** | ≤ 20 | pass |
| DIT | 0 | ≤ 4 | pass |
| NOC | 0 | ≤ 5 | pass |
| CBO | **3** (Marshal, IDisposable, GC) | ≤ 14 | pass |
| RFC | **9** | ≤ 50 | pass |
| LCOM | **0.00** | ≤ 0.5 | pass |

### FitsMaskWriter

| Metric | Value | Limit | Verdict |
|--------|-------|-------|---------|
| WMC | **6** | ≤ 20 | pass |
| DIT | **1** (implements IFitsMaskWriter) | ≤ 4 | pass |
| NOC | 0 | ≤ 5 | pass |
| CBO | **5** (IFitsIoCapability, ILogger, IClock, IFitsErrorLookup, FitsPixelRange) | ≤ 14 | pass |
| RFC | **16** | ≤ 50 | pass |
| LCOM | **0.08** | ≤ 0.5 | pass |

### NativeInt32Handle (small helper)

| Metric | Value | Limit | Verdict |
|--------|-------|-------|---------|
| WMC | 3 | ≤ 20 | pass |
| CBO | 2 (Marshal, IDisposable) | ≤ 14 | pass |
| RFC | 5 | ≤ 50 | pass |
| LCOM | 0.00 | ≤ 0.5 | pass |

### Interfaces (IFitsMaskWriter, ILogger, IClock, IFitsErrorLookup)

Interfaces carry no instance behaviour; WMC counts method signatures only (weight 1 each).
All pass all thresholds.

---

## Delta Summary

| Class | WMC | CBO | RFC | LCOM | Unity dep | Memory safe |
|-------|-----|-----|-----|------|-----------|-------------|
| FitsReader (removed) | 105 | 8 | 74 | 1.00 | YES | NO |
| IFitsIoCapability + CAbiFitsIoCapability (new) | adapter-only | 1-2 | 9 | n/a | no | n/a |
| FitsPixelRange (new) | 7 | 3 | 9 | 0.00 | no | YES |
| FitsMaskWriter (new) | 6 | 5 | 16 | 0.08 | no | YES |
| NativeInt32Handle (new) | 3 | 2 | 5 | 0.00 | no | YES |
| Interfaces ×5 (new) | ≤9 ea | 0 | interface-only | n/a | no | n/a |

**Net change (excluding adapter-only code):**
WMC: 105 → 16 (−89 in domain/logic classes)
RFC: 74 → ≤ 28 across logic classes  
LCOM: 1.00 → ≤ 0.08 in every logic class  
Unity dependencies: **eliminated from all logic classes**  
Memory leaks: **0** (all unmanaged allocations in IDisposable wrappers)

---

## Architecture Violations (Dependency Layer Rule)

| Rule | Before | After |
|------|--------|-------|
| Domain code must not depend on UnityEngine | FAIL (Debug.Log in FitsReader) | PASS (no UnityEngine in DataIO.Fits namespace; Unity adapters translate to `VoxelCoord3D`) |
| Circular dependencies between components | 0 | 0 |
| CBO cycles | 0 | 0 |
| Layer violations (Domain → Infrastructure → Plug-in) | 1 (FitsReader mixed all) | 0 |

---

## Coverage Targets

| Class | Target | Strategy |
|-------|--------|----------|
| FitsMaskWriter | ≥ 70 % branch + line | NUnit pure-C# tests; fake IFitsIoCapability injected |
| FitsPixelRange | ≥ 70 % | Test Dispose() path, double-dispose safety, finalizer warning |
| CAbiFitsIoCapability / FitsNativeBridge | tracked, not in strict target | ABI/integration harness only |
| IFitsErrorLookup / FitsErrorLookup | ≥ 70 % | Unit test known + unknown status codes |
