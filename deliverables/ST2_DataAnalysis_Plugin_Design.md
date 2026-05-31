# ST2 Plug-in Design Document: DataAnalysis Refactoring

**Sub-team:** Apaties IV (Team Beta, Sub-team 2 — Data I/O and FITS/WCS Plug-ins)
**Authors:** Matthew Fitzgerald, Adam Ryan, Dillon Lynch, Micheal McMagh
**Version:** 1.1 | **Date:** 31 May 2026 | **Status:** Final
**Reference standards:** ISO/IEC 25010:2023, SWEBOK v4 (Ch. 3 Software Design)
**ABI baseline:** iDaVIE Plug-in ABI Contract (Sub-team 1)
**Role:** Detailed appendix to the [ST2 Design Document](ST2_Design_Document.md) (Sec. 3.3); requirements baseline in the [ST2 Requirements Document](ST2_Requirements_Document.md). Status codes, error model, ownership and threading classifications are the ABI Contract's (ST1).

---

## 1. Overview

This document specifies refactoring of the legacy `DataAnalysis` native code from the monolithic `idavie_native` DLL into three independently loadable C/C++ micro-kernel plug-ins conforming to the iDaVIE Plug-in ABI Contract (ST1).

**Legacy codebase:** `DataAnalysis.cs` (253 lines, 16 native bindings), `data_analysis_tool.cpp` (1051 lines, statistics + downsampling + source finding + memory management), and `cdl_zscale.cc` (IRAF z-scale algorithm).

**The Three-Way Split:**

| Plug-in Binary | Capability Constant | Hex Code | vtable Struct |
|---|---|---|---|
| `idv_plugin_statistics` | `IDV_CAPABILITY_STATISTICS` | `0x53544154` | `idv_statistics_v1_t` |
| `idv_plugin_downsampling` | `IDV_CAPABILITY_DOWNSAMPLING` | `0x44534D50` | `idv_downsampling_v1_t` |
| `idv_plugin_source_finding` | `IDV_CAPABILITY_SOURCE_FINDING` | `0x53524346` | `idv_source_finding_v1_t` |

**Rationale:** SRP (orthogonal concerns), independent versioning, hot-reload without VR restart, testability without Unity/SteamVR, and third-party substitution (e.g., SoFiA-2 as drop-in source finder).

---

## 2. Traceability to Assignment Brief

| ISO 25010 Sub-char. | Legacy Deficiency | Refactored Improvement |
|---|---|---|
| **Modularity** | 16 functions in one DLL | Three independent libraries; zero coupling |
| **Reusability** | `GetSourceStats` calls `astTranN` directly | Coordinate conversion via injected `idv_coordinate_context_t` |
| **Analysability** | God-class; `FreeDataAnalysisMemory` frees any pointer | Focused vtables (5-7 functions); typed buffer handles |
| **Modifiability** | Adding downsample strategy edits monolithic DLL | Enum + one branch in downsampling plug-in only |
| **Testability** | No conformance tests; raw `IntPtr` | Every function returns `idv_status_t`; `idv_buffer_info_t` metadata |

**SWEBOK v4:** Abstraction (vtable), Separation of Concerns (three-way split), Encapsulation (OpenMP/pools hidden), Coupling minimised (kernel handles), Cohesion maximised, Uniformity (shared lifecycle/error model).

---

## 3. Requirements

### 3.1 Statistics (STAT)

| ID | Requirement | vtable Function |
|---|---|---|
| FR-STAT-01 | Min/max/mean/stddev, NaN skip, finite/NaN counts | `compute_basic_stats` |
| FR-STAT-02 | Histogram (caller bins/range, max inclusive in last bin) | `compute_histogram` |
| FR-STAT-03 | Exact percentiles (sort-based) | `compute_percentiles` |
| FR-STAT-04 | 1D profile along any axis | `extract_profile` |
| FR-STAT-05 | Z-scale (IRAF) contrast limits | `compute_zscale` |
| FR-STAT-06/07 | Buffer metadata query / release | `get_buffer_info` / `release_buffer` |

### 3.2 Downsampling (DSMP)

| ID | Requirement | vtable Function |
|---|---|---|
| FR-DSMP-01 | Crop+downsample 3D; avg/max/min/nearest/mask strategies; NaN skip; partial blocks | `downsample` |
| FR-DSMP-02 | Cancellation via token | `downsample` |
| FR-DSMP-03 | Caller-specified output scalar type | `downsample` |
| FR-DSMP-04/05 | Buffer metadata / release | `get_buffer_info` / `release_buffer` |

### 3.3 Source Finding (SRCF)

| ID | Requirement | vtable Function |
|---|---|---|
| FR-SRCF-01 | Identify non-zero mask labels; per-label bounding boxes | `find_sources` |
| FR-SRCF-02 | Per-source: voxel count, centroid, flux, peak, spectral profile, W20, velocity | `compute_source_stats` |
| FR-SRCF-03 | Connectivity field (6/18/26); initial impl uses pre-labelled masks | `find_sources` |
| FR-SRCF-04 | Optional `idv_coordinate_context_t` for velocity; no AST dependency | `compute_source_stats` |
| FR-SRCF-05/06 | Buffer metadata / release (incl. embedded spectral profiles) | `get_buffer_info` / `release_buffer` |

### 3.4 Non-Functional Requirements

| ID | Requirement |
|---|---|
| NFR-01 | Stats on 1024^3 cube <= 2s (4-core) |
| NFR-02 | Downsample 2048^3 by 4 <= 5s |
| NFR-03 | Forward-compatible structs (`struct_size` first, zero-init unused) |
| NFR-04 | No UB on NaN-only input; well-defined error status |
| NFR-05 | Windows (MSVC), Linux (GCC 11+), macOS (Clang 15+) |
| NFR-06 | Array accesses validated against `idv_array_view_t` dimensions |
| NFR-07 | CK targets: WMC<=12, DIT=0, CBO<=3, LCOM<=0.5 (Henderson-Sellers) per plug-in |

---

## 4. Current Codebase Analysis

**God-class:** `data_analysis_tool.cpp` (1051 lines), 16 functions, three unrelated domains, no modular decomposition.

**Top deficiencies:** (1) **SRP violation** -- stats, downsampling, source finding, memory management in one unit. (2) **AST coupling** -- `GetSourceStats` calls `astTranN` directly; entire DLL fails to load if AST unavailable. (3) **Raw pointers, no metadata** -- six `new[]` returns, `delete[] (void*)` UB, no size tracking. (4) **NaN bugs** -- `FindStats` divides by total count; `GetPercentileValuesFromData` sorts without NaN filter. (5) **Data races** -- `FindStats` writes inside `#pragma omp parallel` without sync.

**CK Metrics (Legacy):** WMC=16, CBO=5, LCOM=8, RFC=16.

---

## 5. Architecture

**Statistics modules:** `stats_core.c`, `histogram.c`, `percentile.c`, `profile.c`, `zscale.c`, `buffer_pool.c`, `plugin_entry.c`. Deps: OpenMP, cdl_zscale (static).

**Downsampling modules:** `downsample_core.c` (dispatcher), `strategy_{average,max,min,nearest,mask}.c`, `buffer_pool.c`, `plugin_entry.c`. Deps: OpenMP.

**Source Finding modules:** `find_sources.c`, `source_stats.c`, `velocity.c` (kernel coord handle), `buffer_pool.c`, `plugin_entry.c`. Deps: kernel coordinate API only. **AST removed.**

```
idv_plugin_statistics       --> OpenMP, cdl_zscale (static), kernel host_services
idv_plugin_downsampling     --> OpenMP, kernel host_services
idv_plugin_source_finding   --> kernel host_services (coord transform)  -/-> AST [REMOVED]
```

---

## 6. ABI Binding

### 6.1 Shared Types

Key shared types from the v2 contract: `idv_array_view_t` (struct_size, `@borrowed` data pointer, byte_length, scalar_type, axis_count, axis_lengths/strides arrays up to `IDV_MAX_AXES=8`). `idv_buffer_handle_t` (opaque `void*`). `idv_buffer_info_t` (byte_length, scalar_type, element_count, axis_count, axis_lengths). `idv_status_t` (`int32_t`, contract Sec. 4.1): `IDV_STATUS_OK=0`, `IDV_STATUS_CANCELLED=1`; errors are negative: `IDV_STATUS_INVALID_ARGUMENT=-1`, `IDV_STATUS_OUT_OF_MEMORY=-3`, `IDV_STATUS_UNSUPPORTED=-5`, `IDV_STATUS_PRECONDITION_FAILED=-6`, `IDV_STATUS_VERSION_MISMATCH=-7`, `IDV_STATUS_CAPABILITY_CONFLICT=-8`, `IDV_STATUS_THREAD_AFFINITY_ERROR=-9`, `IDV_STATUS_FORMAT_ERROR=-10`, `IDV_STATUS_PLUGIN_INTERNAL_ERROR=-100`. For unsupported scalar/shape cases, use `IDV_STATUS_UNSUPPORTED`; for invalid or double-released handles, use `IDV_STATUS_PRECONDITION_FAILED`; for malformed or incompatible serialized data, use `IDV_STATUS_FORMAT_ERROR`. `idv_cancellation_token_t` and `idv_plugin_handle_t` are nullable opaque `void*` handles.

### 6.2 Statistics vtable (`IDV_CAPABILITY_STATISTICS = 0x53544154`)

Supporting structs: `idv_basic_stats_t` (min/max/mean/stddev/finite_count/nan_count), `idv_histogram_request_t` (bin_count, min/max range), `idv_zscale_result_t` (z1, z2), `idv_profile_request_t` (axis index, position array).

```c
typedef struct idv_statistics_v1_s {
    uint32_t struct_size;

    // Compute min, max, mean, stddev, finite/NaN counts
    idv_status_t (IDV_CALL *compute_basic_stats)(
        idv_plugin_handle_t plugin,
        const idv_array_view_t* input,
        idv_basic_stats_t* out_stats);

    // Compute histogram into a plug-in-owned buffer of uint64_t[bin_count]
    idv_status_t (IDV_CALL *compute_histogram)(
        idv_plugin_handle_t plugin,
        const idv_array_view_t* input,
        const idv_histogram_request_t* request,
        idv_buffer_handle_t* out_histogram);

    // Compute exact percentile values; caller allocates out_values[percentile_count]
    idv_status_t (IDV_CALL *compute_percentiles)(
        idv_plugin_handle_t plugin,
        const idv_array_view_t* input,
        const double* percentiles,
        uint32_t percentile_count,
        double* out_values);

    // Extract 1D profile along specified axis into plug-in-owned buffer
    idv_status_t (IDV_CALL *extract_profile)(
        idv_plugin_handle_t plugin,
        const idv_array_view_t* input,
        const idv_profile_request_t* request,
        idv_buffer_handle_t* out_profile);

    // Compute IRAF z-scale contrast limits
    idv_status_t (IDV_CALL *compute_zscale)(
        idv_plugin_handle_t plugin,
        const idv_array_view_t* input,
        idv_zscale_result_t* out_zscale);

    // Query metadata for a plug-in-owned buffer
    idv_status_t (IDV_CALL *get_buffer_info)(
        idv_plugin_handle_t plugin,
        idv_buffer_handle_t buffer,
        idv_buffer_info_t* out_info);

    // Release a plug-in-owned buffer; handle invalid after call
    idv_status_t (IDV_CALL *release_buffer)(
        idv_plugin_handle_t plugin,
        idv_buffer_handle_t buffer);

} idv_statistics_v1_t;
```

Manifest: `plugin_id: "za.ac.idia.idavie.statistics"`, capability `0x53544154`, interface version 1, `contract_version: {2,0,0}`.

### 6.3 Downsampling vtable (`IDV_CAPABILITY_DOWNSAMPLING = 0x44534D50`)

Supporting types: `idv_downsample_strategy_t` enum (AVERAGE=1, MAX=2, MIN=3, NEAREST=4, MASK_MODE=5), `idv_downsample_request_t` (crop_start/end, per-axis factors, strategy, output_type, cancel_token).

```c
typedef struct idv_downsampling_v1_s {
    uint32_t struct_size;

    // Crop and downsample a 3D volume with selected strategy
    idv_status_t (IDV_CALL *downsample)(
        idv_plugin_handle_t plugin,
        const idv_array_view_t* input,
        const idv_downsample_request_t* request,
        idv_buffer_handle_t* out_buffer);

    // Query metadata for a plug-in-owned buffer
    idv_status_t (IDV_CALL *get_buffer_info)(
        idv_plugin_handle_t plugin,
        idv_buffer_handle_t buffer,
        idv_buffer_info_t* out_info);

    // Release a plug-in-owned buffer
    idv_status_t (IDV_CALL *release_buffer)(
        idv_plugin_handle_t plugin,
        idv_buffer_handle_t buffer);

} idv_downsampling_v1_t;
```

Manifest: `plugin_id: "za.ac.idia.idavie.downsampling"`, capability `0x44534D50`, interface version 1.

### 6.4 Source Finding vtable (`IDV_CAPABILITY_SOURCE_FINDING = 0x53524346`)

Supporting structs: `idv_source_info_t` (bbox_min/max[3], label), `idv_source_stats_t` (source, voxel_count, centroid[3], flux_sum, peak_value, channel/velocity vsys/w20, spectral_profile handle), `idv_source_finding_request_t` (background_label, connectivity, flags, cancel_token), `idv_coordinate_context_t` (frame handle, spectral_axis). `idv_coordinate_context_t.frame` is an `idv_coordinate_frame_handle_t` produced by the WCS plug-in and mediated by the kernel; the DataAnalysis plug-in consumes it through the WCS callback surface rather than linking AST directly.

```c
typedef struct idv_source_finding_v1_s {
    uint32_t struct_size;

    // Find all labelled sources in a mask volume; returns plug-in-owned buffer of idv_source_info_t[]
    idv_status_t (IDV_CALL *find_sources)(
        idv_plugin_handle_t plugin,
        const idv_array_view_t* mask,
        const idv_source_finding_request_t* request,
        idv_buffer_handle_t* out_sources);

    // Compute detailed per-source statistics; spectral_profile in out_stats is plug-in-owned
    idv_status_t (IDV_CALL *compute_source_stats)(
        idv_plugin_handle_t plugin,
        const idv_array_view_t* data,
        const idv_array_view_t* mask,
        const idv_source_info_t* source,
        const idv_coordinate_context_t* coordinates,
        idv_source_stats_t* out_stats);

    // Query metadata for a plug-in-owned buffer
    idv_status_t (IDV_CALL *get_buffer_info)(
        idv_plugin_handle_t plugin,
        idv_buffer_handle_t buffer,
        idv_buffer_info_t* out_info);

    // Release a plug-in-owned buffer
    idv_status_t (IDV_CALL *release_buffer)(
        idv_plugin_handle_t plugin,
        idv_buffer_handle_t buffer);

} idv_source_finding_v1_t;
```

Manifest: `plugin_id: "za.ac.idia.idavie.source_finding"`, capability `0x53524346`, interface version 1.

---

## 7. Design Principles and Patterns

**SRP:** Each plug-in has exactly one reason to change. No cross-plug-in recompilation needed.

**Strategy Pattern (GoF):** Downsampling dispatches on `idv_downsample_strategy_t` enum, replacing the legacy boolean template (two strategies only). Open to extension.

**Template Method (GoF):** Statistics define an algorithm skeleton; element access varies by `scalar_type`. Legacy only accepted `float*`.

**Facade (GoF):** Each vtable hides OpenMP, buffer pools, NaN logic, and type dispatch behind 5-7 function pointers.

**GRASP Information Expert / Protected Variations:** Each plug-in owns domain knowledge. `idv_coordinate_context_t` decouples source finding from AST. `idv_downsample_strategy_t` is a future variation point.

**CK Metrics (Refactored, Henderson-Sellers LCOM):** Stats: WMC=7, CBO=2, LCOM=0.08. Downsample: WMC=3, CBO=1, LCOM=0.05. SourceFind: WMC=4, CBO=1, LCOM=0.06. All within target ≤0.5. Legacy: WMC=16, CBO=5, LCOM=0.85 (H-S; was CK=8).

---

## 8. Worked Refactoring Example

**Before** (legacy `DataCropAndDownsample`): 13-parameter function with 1-based coords, `bool maxDownsampling`, raw `float**` return, separate `MaskCropAndDownsample` duplicating logic, `delete[] (void*)` UB.

**After** (v2 vtable call):

```c
idv_downsample_request_t request = {0};
request.struct_size = sizeof(request);
request.crop_start[0] = 100;  request.crop_end[0] = 500;  request.factor[0] = 4;
request.strategy = IDV_DOWNSAMPLE_AVERAGE;
request.output_type = IDV_SCALAR_FLOAT32;
idv_buffer_handle_t output = NULL;
idv_status_t status = vtable->downsample(plugin, &input_view, &request, &output);
// Query with get_buffer_info, use, then release_buffer
```

Improvements: 0-based half-open intervals, self-describing output, extensible strategy enum, unified float/mask path, typed lifecycle, cancellation. **CK (downsample):** WMC 16->3 (-81%), CBO 5->1 (-80%), LCOM 8->1 (-88%).

**AST decoupling** (`GetSourceStats`): Legacy directly calls `astTranN` (hard link-time dep). Refactored receives an `idv_coordinate_context_t` whose `frame` handle is produced by the WCS plug-in and mediated by the kernel. The plug-in calls the WCS vtable's `transform_points` through a kernel-provided callback — no AST include/link, graceful NaN on NULL context, mockable for testing. If `coordinates` is NULL, source stats degrade to channel-space (no velocity/W20).

---

## 9. Memory Ownership Model

Annotations (the contract's three ownership stamps): `@borrowed` (call-duration only), `@caller_owned` (caller allocates), `@plugin_owned` (caller must `release_buffer`).

| Function | Plug-in-owned outputs (must release) |
|---|---|
| `compute_histogram` | `out_histogram` (uint64_t[bin_count]) |
| `extract_profile` | `out_profile` (double[axis_length]) |
| `downsample` | `out_buffer` (downsampled volume) |
| `find_sources` | `out_sources` (idv_source_info_t[]) |
| `compute_source_stats` | `out_stats->spectral_profile` only (rest is @caller_owned) |

All inputs are `@borrowed`. All `out_stats`/`out_zscale`/`out_values`/`out_info` are `@caller_owned`. Legacy `FreeDataAnalysisMemory` called `delete[] (void*)` (UB) with no registry. The v2 model uses opaque handles, per-plug-in registries, and returns `IDV_STATUS_PRECONDITION_FAILED` on invalid/released handles (contract Sec. 12).

---

## 10. Error Handling Strategy

| Legacy Behaviour | v2 Status Code |
|---|---|
| Crop/param out of bounds, NULL ptr, bin_count==0, percentile OOB | `IDV_STATUS_INVALID_ARGUMENT` (-1) |
| `struct_size` too small (version mismatch) | `IDV_STATUS_VERSION_MISMATCH` (-7) |
| `malloc`/`new` NULL (crash) | `IDV_STATUS_OUT_OF_MEMORY` (-3) |
| Unsupported scalar type | `IDV_STATUS_UNSUPPORTED` (-5) |
| Cancellation token signalled | `IDV_STATUS_CANCELLED` (1) |
| All values NaN (garbage stats) | `IDV_STATUS_PRECONDITION_FAILED` (-6) (fields=NaN) |
| Double-release of buffer handle | `IDV_STATUS_PRECONDITION_FAILED` (-6) |

**Principles:** No exceptions across ABI. Validate early, fail fast. No partial results. Deterministic NaN. Idempotent release. Logging via `svc->log`.

**Thread-local `idv_error_info_t` (contract Sec. 4.2):** Every non-OK return path populates the thread-local `idv_error_info_t` (`struct_size`, `status`, `plugin_specific`, `category` UTF-8, `message` UTF-8, `source_location`) before returning. The host retrieves the most-recent error via `idv_plugin_last_error(plugin)`, which returns a pointer valid until the next call into the same plug-in on the same thread. Implementation is shared across the ST2 plug-ins via a common `error_state.c` module.

---

## 11. Threading Model

Kernel serialises vtable calls unless `@worker_safe`. No persistent threads; OpenMP scoped to individual calls.

| Function | Classification | Notes |
|---|---|---|
| `compute_basic_stats`, `compute_histogram`, `compute_percentiles`, `extract_profile`, `compute_zscale`, `downsample`, `compute_source_stats` | `@worker_safe` | Stateless; internal OpenMP |
| `find_sources` | `@worker_safe_serialised` | `unordered_map` not concurrent-safe |
| `get_buffer_info` (all) | `@worker_safe` | Read-only registry (shared lock) |
| `release_buffer` (all) | `@worker_safe_serialised` | Mutates registry (exclusive lock) |

Buffer registries protected by read-write locks. Legacy fix: result writes moved after parallel region.

---

## 12. Test Strategy

Conformance tests run without Unity/SteamVR via `dlopen`/`LoadLibrary`. CI: Windows/Linux/macOS. Coverage: 100% vtable functions, 90% lines. All data programmatically generated.

| Capability | Test IDs | Coverage |
|---|---|---|
| STAT | T-STAT-01..03 | Basic stats, NaN handling, all-NaN error |
| STAT | T-STAT-04..07 | Histogram bins/edges, percentiles exact/NaN |
| STAT | T-STAT-08..12 | Profile X/Y/Z, invalid axis, z-scale |
| STAT | T-STAT-13/14 | Buffer lifecycle, double-release returns `IDV_STATUS_PRECONDITION_FAILED` |
| DSMP | T-DSMP-01..05 | All 5 strategies on 8^3 by factor 2 |
| DSMP | T-DSMP-06..09 | Partial blocks, NaN blocks, crop+downsample, identity |
| DSMP | T-DSMP-10..13 | Invalid crop, cancellation, output type, buffer lifecycle |
| SRCF | T-SRCF-01..04 | Find sources, background skip, single/empty mask |
| SRCF | T-SRCF-05..10 | Stats, centroid, spectral profile, W20, coord context |
| SRCF | T-SRCF-11..13 | No-data error, spectral/catalogue buffer lifecycle |

---

## 13. Traceability Matrix

| Requirement | vtable Function | Tests |
|---|---|---|
| FR-STAT-01 | `compute_basic_stats` | T-STAT-01..03 |
| FR-STAT-02 | `compute_histogram` | T-STAT-04/05 |
| FR-STAT-03 | `compute_percentiles` | T-STAT-06/07 |
| FR-STAT-04 | `extract_profile` | T-STAT-08..11 |
| FR-STAT-05 | `compute_zscale` | T-STAT-12 |
| FR-STAT-06/07 | `get_buffer_info`/`release_buffer` | T-STAT-13/14 |
| FR-DSMP-01..03 | `downsample` | T-DSMP-01..12 |
| FR-DSMP-04/05 | `get_buffer_info`/`release_buffer` | T-DSMP-13 |
| FR-SRCF-01/03 | `find_sources` | T-SRCF-01..04 |
| FR-SRCF-02/04 | `compute_source_stats` | T-SRCF-05..10 |
| FR-SRCF-05/06 | `get_buffer_info`/`release_buffer` | T-SRCF-11..13 |

---

## 14. Risk Register

| ID | Risk | Prob | Impact | Mitigation |
|---|---|---|---|---|
| R-01 | ABI contract changes after implementation begins | Med | High | Pin at v2.0.0; negotiate change freeze; `struct_size` for forward compat |
| R-02 | OpenMP unavailable on macOS (Clang default) | Med | Med | Serial fallback when `_OPENMP` undefined; CI tests both paths |
| R-03 | Coordinate context API not finalised by kernel team | Med | High | Implement without velocity first; `coordinates` is nullable by design |
| R-04 | Buffer handle exhaustion from unreleased buffers | Low | Med | Watermark warnings; `idv_plugin_shutdown` releases all with warning |
| R-05 | Struct layout mismatch between C and C# (padding) | Low | High | `#pragma pack(push, 8)` per contract Sec. 9.3 (matching C# `StructLayout(Pack=8)`); compile-time `static_assert` on struct sizes and field offsets |

---

## 15. Cross-Team Dependencies

| Dependency | From | Status |
|---|---|---|
| v2 ABI contract (vtables, status codes, buffer model) | ST1 | Received |
| `idv_host_services_t` logging API | ST1 | Awaited (using `fprintf(stderr)`) |
| Kernel-mediated WCS coordinate transform | ST1 | Awaited (nullable `coordinates` allows deferral; degrades to channel-space stats) |
| `idv_cancellation_token_t` polling API | ST1 | Awaited (additive) |
| Conformance test harness / CI loader | ST1 | Awaited |
| C# interop layer update | ST6 (Desktop GUI / Client Shell) | Not started |
| Rendering: downsampled buffers must be renderer-ready (ST3 response) — Z-major, tightly packed, normalised to RFloat/RHalf; mask labels in [0,255] (<=254 sources); <=2048/axis, <=368 MB/cube. See Design Doc D5/D6. | ST3 (Rendering) | Agreed |

**Provided:** Three plug-in shared libraries, JSON manifests, conformance test suite.

---

*End of document.*
