# ST2 Plug-in Design Document: AstTool (WCS Transform)

**Sub-team:** Apaties IV (Team Beta, Sub-team 2 — Data I/O and FITS/WCS Plug-ins)
**Authors:** Matthew Fitzgerald, Adam Ryan, Dillon Lynch, Micheal McMagh
**Version:** 1.1 | **Date:** 31 May 2026 | **Status:** Final
**SWEBOK Reference:** SWEBOK v4, Chapter 3 -- Software Design
**Quality Model:** ISO/IEC 25010:2023 -- Maintainability
**Role:** Detailed appendix to the [ST2 Design Document](ST2_Design_Document.md) (Sec. 3.2); requirements baseline in the [ST2 Requirements Document](ST2_Requirements_Document.md). Status codes, error model, ownership and threading classifications are the ABI Contract's (ST1).

---

## 1. Overview
This document specifies the design for refactoring the legacy `AstTool` native code (in the monolithic `idavie_native` DLL) into a micro-kernel plug-in conforming to the iDaVIE Plug-in ABI Contract (ST1). The plug-in registers `WCS_TRANSFORM` (ID `0x57435320`) and wraps Starlink AST for FITS header parsing, bidirectional pixel/world transforms, spectral frame support, coordinate formatting, distance computation, and attribute queries. It replaces `ast_tool.cpp` (477 lines), `ast_tool.h`, and `AstTool.cs`. **ADR-006:** MUST NOT depend on CFITSIO, Unity, or compute statistics; MUST NOT leak AST pointers; MUST be independently loadable.

## 2. Traceability to Assignment Brief
**ISO 25010 Maintainability:** Modularity (independent library, single-responsibility modules), Reusability (only `idavie_plugin.h` + AST), Analysability (no global state, CK metrics quantified), Modifiability (AST behind adapter; `struct_size` versioning), Testability (C ABI tests, published WCS reference values). **SWEBOK v4 Ch.3:** Abstraction (opaque handles), Separation of Concerns (six modules), Encapsulation (AST types never cross ABI), Coupling minimisation (CBO 8->2), Cohesion maximisation (LCOM 0.74->0.05), Uniformity (`(plugin,handle,request,out)->idv_status_t`), Completeness (all legacy functions mapped).

## 3. Requirements
### 3.1 Functional Requirements
| ID | Requirement | Source |
|---|---|---|
| FR-01 | Parse FITS header cards into opaque coordinate frame handle; apply NCP-to-SIN fix transparently | `InitAstFrameSet()`, `FixNcpHeaders()` |
| FR-02 | Optionally inject/override `RESTFREQ` in header during frame creation (Hz) | `InitAstFrameSet()` |
| FR-03 | Batch transform N points from pixel to world space | `Transform()`, `Transform3D()` |
| FR-04 | Batch transform N points from world to pixel space (inverse) | `Transform3D()` with `forward=0` |
| FR-05 | Create alternate spectral frame (system, standard of rest, rest frequency) | `GetAltSpecSet()`, `SpectralTransform()` |
| FR-06 | Transform points through alternate spectral frame | `SpectralTransform()` |
| FR-07 | Format coordinate value for display (sexagesimal for RA/Dec, units for spectral) | `Format()` |
| FR-08 | Query named frame attribute as string | `GetString()`, `HasAttribute()` |
| FR-09 | Set named frame attribute from string value | `SetString()`, `Set()` |
| FR-10 | Compute angular separation and spectral distance between two points | `Distance1D()`, `Distance2D()` |
| FR-11 | Destroy coordinate frame handle, releasing all resources | `DeleteObject()` |
| FR-12 | Manage plug-in-allocated output buffers (query info, release) | Contract Sec. 10 |
| FR-13 | Normalise world coordinates (e.g. RA wrapping into 0--360) | `Norm()` |
| FR-14 | Support coordinate spaces: PIXEL, WORLD, SPECTRAL, ALTERNATE_SPECTRAL | Contract enum |

### 3.2 Non-Functional Requirements
| ID | Sub-characteristic | Requirement |
|---|---|---|
| NFR-01 | Modularity | Load/unload independently of FitsReader and DataAnalysis plug-ins; no shared global state |
| NFR-02 | Modifiability | AST encapsulated behind adapter; replacing with WCSLib changes only `ast_adapter.c` |
| NFR-03 | Testability | All transforms testable via C ABI without Unity/SteamVR; round-trip against published WCS values |
| NFR-04 | Analysability | No mutable global state; deterministic outputs; CK metrics quantified |
| NFR-05 | Reusability | Depends only on `idavie_plugin.h` and AST; no Unity/CFITSIO types |
| NFR-06 | Performance | Batch 10,000 points < 50 ms single-core; no per-point call overhead |
| NFR-07 | Thread Safety | `@worker_safe` functions safe on independent handles; read-only sharing after creation |
| NFR-08 | ABI Stability | Open-struct pattern (`struct_size` first field) for forward-compatible extension |
| NFR-09 | Error Resilience | No C++ exceptions across ABI boundary; all errors via `idv_status_t` |

## 4. Current Codebase Analysis
**God-class:** `ast_tool.cpp` (477 lines) combines all concerns -- creation, transforms, spectral, formatting, attributes, distance, memory -- coupled to AST types, `std::regex`, and Unity marshalling. CK metrics: WMC ~32, CBO 8, LCOM 0.74.

**Top 3 problems:** (1) **Exceptions at ABI boundary** -- `new[]` (`std::bad_alloc`) and `std::regex` (`std::regex_error`) propagate across DLL boundary into Unity CLR (UB). (2) **Raw AST pointer leakage** -- `AstFrameSet*`/`AstFrame*` cross ABI as `IntPtr`, violating ADR-006. (3) **Single-point transform** -- `Transform3D()` transforms one point per call; O(N) P/Invoke overhead in VR. Additional: `astBegin` without `astEnd`, `delete[]` on AST-allocated memory, use-after-free in `SpectralTransform()`, `Clear()` calls `astSet` instead of `astClear`.

## 5. Architecture
**Capability:** `IDV_CAPABILITY_WCS_TRANSFORM` (`0x57435320`), vtable `idv_wcs_transform_v1_t`, version 1. **Modules:** `entry.c` (manifest/lifecycle), `wcs_vtable.c` (vtable wiring), `wcs_context.c` (frame create/destroy, NCP fix), `wcs_transform.c` (batch transforms), `wcs_spectral.c` (spectral frames), `wcs_format.c` (formatting/attributes/distance), `ast_adapter.c` (AST abstraction layer), `buffer_pool.c` (output buffers).

```
idavie_plugin.h -> entry.c -> wcs_vtable.c -> {wcs_context, wcs_transform, wcs_spectral, wcs_format}.c -> ast_adapter.c + buffer_pool.c -> Starlink AST (libast)
```
**External dependencies:** Only `idavie_plugin.h` and Starlink AST. No CFITSIO, Unity, SteamVR, OpenMP, or cminpack.

## 6. ABI Binding
### 6.1 Entry Point and Manifest
```c
static idv_capability_descriptor_t s_capabilities[] = {{
    .struct_size          = sizeof(idv_capability_descriptor_t),
    .id                   = IDV_CAPABILITY_WCS_TRANSFORM,  /* 0x57435320 */
    .capability_version   = 1,
    .function_table_size  = sizeof(idv_wcs_transform_v1_t),
    .function_table       = (void*)&s_wcs_vtable,
}};

static idv_plugin_manifest_t s_manifest = {
    .struct_size        = sizeof(idv_plugin_manifest_t),
    .contract_version   = { 2, 0, 0 },
    .plugin_version     = { 1, 0, 0 },
    .plugin_id          = "za.ac.idia.idavie.wcs_transform",
    .display_name       = "iDaVIE WCS Transform (AST)",
    .vendor             = "IDIA Visualisation Lab",
    .license_spdx       = "LGPL-3.0-or-later",
    .capability_count   = 1,
    .capabilities       = s_capabilities,
    .initialise         = plugin_initialise,
    .shutdown           = plugin_shutdown,
};

IDV_API const idv_plugin_manifest_t* IDV_CALL idv_plugin_entry(void) { return &s_manifest; }
```

### 6.2 WCS_TRANSFORM Capability Vtable (v2 Contract -- Verbatim)
```c
typedef void* idv_coordinate_frame_handle_t;
typedef struct idv_spectral_frame_request_s {
    uint32_t struct_size;
    const char* system_utf8;              // e.g. "FREQ", "VELO", "WAVE"
    int32_t system_byte_length;
    const char* standard_of_rest_utf8;    // e.g. "LSRK", "BARY", "TOPO"
    int32_t standard_of_rest_byte_length;
    double rest_frequency_hz;             // 0.0 = use header default
} idv_spectral_frame_request_t;
typedef struct idv_wcs_transform_v1_s {
    uint32_t struct_size;
    /* Parse FITS header cards into an opaque coordinate frame.
       header_cards is produced by FitsReader and passed as an opaque
       buffer handle. The host mediates lifecycle via get_buffer_info and
       release_buffer; no AST type crosses the ABI boundary. */
    idv_status_t (IDV_CALL *create_frame_from_header)(
        idv_plugin_handle_t plugin, idv_buffer_handle_t header_cards,
        const idv_dataset_info_t* dataset_info, idv_coordinate_frame_handle_t* out_frame);
    /* Create alternate spectral frame from source frame */
    idv_status_t (IDV_CALL *create_alternate_spectral_frame)(
        idv_plugin_handle_t plugin, idv_coordinate_frame_handle_t source_frame,
        const idv_spectral_frame_request_t* request, idv_coordinate_frame_handle_t* out_frame);
    /* Destroy a frame handle, releasing all resources */
    idv_status_t (IDV_CALL *destroy_frame)(
        idv_plugin_handle_t plugin, idv_coordinate_frame_handle_t frame);
    /* Batch transform N points between coordinate spaces */
    idv_status_t (IDV_CALL *transform_points)(
        idv_plugin_handle_t plugin, idv_coordinate_frame_handle_t frame,
        const idv_coordinate_transform_request_t* request, idv_buffer_handle_t* out_points);
    /* Format a coordinate value for display */
    idv_status_t (IDV_CALL *format_coordinate)(
        idv_plugin_handle_t plugin, idv_coordinate_frame_handle_t frame,
        uint32_t axis, double value,
        char* out_buffer, int32_t buffer_capacity, int32_t* out_written);
    /* Query a named frame attribute */
    idv_status_t (IDV_CALL *get_attribute)(
        idv_plugin_handle_t plugin, idv_coordinate_frame_handle_t frame,
        const char* attribute_name_utf8, int32_t attribute_name_byte_length,
        char* out_buffer, int32_t buffer_capacity, int32_t* out_written);
    /* Set a named frame attribute */
    idv_status_t (IDV_CALL *set_attribute)(
        idv_plugin_handle_t plugin, idv_coordinate_frame_handle_t frame,
        const char* attribute_name_utf8, int32_t attribute_name_byte_length,
        const char* value_utf8, int32_t value_byte_length);
    /* Compute angular/spectral distance between two points */
    idv_status_t (IDV_CALL *compute_distance)(
        idv_plugin_handle_t plugin, idv_coordinate_frame_handle_t frame,
        const idv_coordinate_point_t* start, const idv_coordinate_point_t* end,
        idv_distance_result_t* out_distance);
    /* Query buffer layout information */
    idv_status_t (IDV_CALL *get_buffer_info)(
        idv_plugin_handle_t plugin, idv_buffer_handle_t buffer, idv_buffer_info_t* out_info);
    /* Release a plugin-owned buffer */
    idv_status_t (IDV_CALL *release_buffer)(
        idv_plugin_handle_t plugin, idv_buffer_handle_t buffer);
} idv_wcs_transform_v1_t;
```

### 6.3 Legacy Mapping
`InitAstFrameSet`->`create_frame_from_header`, `GetAltSpecSet`->`create_alternate_spectral_frame`, `Transform`/`Transform3D`->`transform_points`, `SpectralTransform`->`create_alternate_spectral_frame`+`transform_points`, `Format`->`format_coordinate`, `GetString`/`HasAttribute`->`get_attribute`, `SetString`/`Set`/`Clear`->`set_attribute`, `Distance1D`/`Distance2D`->`compute_distance`, `Norm`->`transform_points`(WORLD->WORLD), `DeleteObject`->`destroy_frame`, `FreeAstMemory`->`release_buffer`, `AstEnd`->`shutdown`. Eliminated: `GetAstFrame`, `Copy`, `Invert`, `Show`, `Dump` (internal/debug).

## 7. Design Principles and Patterns
**Pure Function Pattern** -- All vtable functions are pure w.r.t. global state; only the explicitly-passed frame handle is mutable. Enables deterministic testing and safe concurrency. Exception: `set_attribute` mutates the frame (`@worker_safe_serialised`).

**Adapter Pattern (GoF)** -- `ast_adapter.c` bridges iDaVIE ABI and AST semantics: `idv_status_t` vs `astStatus`, `@plugin_owned` vs `astBegin`/`astEnd`, UTF-8+length vs null-terminated, AOS vs SOA arrays, space enums vs boolean `forward`.

**Handle/Opaque Pointer** -- `idv_coordinate_frame_handle_t` (`void*`) points internally to `wcs_frame_context_t` with `AstFrameSet*`, optional alt spectral set, axis count, and magic sentinel `0x57435346` for validation.

**Protected Variations (GRASP)** -- All AST calls localised in `ast_adapter.c`; other modules protected from AST changes or library substitution.

**CK Metrics:** WMC 32->4-8/module, CBO 8->2, LCOM 0.74->0.05, RFC 35->6-10/module.

## 8. Worked Refactoring Example
### 8.1 Before: Legacy Transform3D
```cpp
/* ast_tool.cpp lines 350-380 -- single-point, exception-unsafe */
int Transform3D(AstFrameSet* frameSetPtr, double xIn, double yIn, double zIn,
                const int forward, double* xOut, double* yOut, double* zOut) {
    if (!frameSetPtr) return -1;
    int nDims = astGetI(frameSetPtr, "Naxes");
    double *input = new double[nDims];   // std::bad_alloc risk across ABI
    double *output = new double[nDims];
    input[0]=xIn; input[1]=yIn; input[2]=zIn;
    for (int i=3; i<nDims; i++) input[i]=1;
    astTranN(frameSetPtr, 1, nDims, 1, input, forward, nDims, 1, output);
    if (!astOK) { astClearStatus; delete[] input; delete[] output; return -1; }
    *xOut=output[0]; *yOut=output[1]; *zOut=output[2];
    delete[] input; delete[] output; return 0;
}
```

Problems: `new[]` throws across ABI (UB), single-point O(N) overhead, raw `AstFrameSet*` crosses ABI, ad-hoc `-1` errors, boolean `forward` flag.

### 8.2 After: Refactored transform_points
```c
/* wcs_transform.c */
static idv_status_t IDV_CALL impl_transform_points(
    idv_plugin_handle_t plugin, idv_coordinate_frame_handle_t frame,
    const idv_coordinate_transform_request_t* request, idv_buffer_handle_t* out_points) {
    if (!frame || !request || !out_points) return IDV_STATUS_INVALID_ARGUMENT;
    if (request->struct_size < sizeof(*request)) return IDV_STATUS_VERSION_MISMATCH;
    if (request->point_count == 0 || !request->input_points) return IDV_STATUS_INVALID_ARGUMENT;
    wcs_frame_context_t* ctx = (wcs_frame_context_t*)frame;
    if (ctx->magic != 0x57435346u) return IDV_STATUS_INVALID_ARGUMENT;

    int forward; AstFrameSet* fs = ctx->frameset;
    switch (request->from_space) {
        case IDV_COORDINATE_PIXEL:
            if (request->to_space != IDV_COORDINATE_WORLD) return IDV_STATUS_UNSUPPORTED;
            forward = 1; break;
        case IDV_COORDINATE_WORLD:
            if (request->to_space == IDV_COORDINATE_PIXEL) forward = 0;
            else if (request->to_space == IDV_COORDINATE_WORLD)
                return impl_normalise_points(ctx, request, out_points);
            else return IDV_STATUS_UNSUPPORTED;
            break;
        case IDV_COORDINATE_SPECTRAL:
        case IDV_COORDINATE_ALTERNATE_SPECTRAL: {
            int is_fwd = (request->from_space == IDV_COORDINATE_SPECTRAL);
            idv_coordinate_space_t expect = is_fwd ? IDV_COORDINATE_ALTERNATE_SPECTRAL : IDV_COORDINATE_SPECTRAL;
            if (request->to_space != expect) return IDV_STATUS_UNSUPPORTED;
            if (!ctx->alt_spec_set) return IDV_STATUS_PRECONDITION_FAILED;
            fs = ctx->alt_spec_set; forward = is_fwd; break; }
        default: return IDV_STATUS_INVALID_ARGUMENT;
    }
    output_buffer_t* buf = buffer_alloc(request->point_count, ctx->axis_count);
    if (!buf) return IDV_STATUS_OUT_OF_MEMORY;
    idv_status_t st = ast_adapter_transform_batch(fs, ctx->axis_count,
        request->point_count, request->input_points, buf->data, forward);
    if (st != IDV_STATUS_OK) { buffer_free(buf); return st; }
    *out_points = (idv_buffer_handle_t)buf;
    return IDV_STATUS_OK;
}
```

Improvements: pure C/`malloc` (no exceptions), N-point batch (O(1) overhead), opaque handle with magic validation, typed `idv_status_t` codes, explicit `from_space`/`to_space` semantics, plugin-owned buffer. NCP fix separated into `wcs_context.c::apply_ncp_to_sin_fix()` using `strstr`/`memcpy` (no `std::regex`). CK metrics for `wcs_transform.c`: WMC 6 (-81%), CBO 2 (-75%), LCOM 0.05 (-93%), RFC 8 (-77%).

## 9. Memory Ownership Model
| Function | Input Ownership | Output Ownership | Allocation |
|---|---|---|---|
| `create_frame_from_header` | `header_cards`, `dataset_info`: @borrowed | `out_frame`: @plugin_owned (must `destroy_frame`) | `malloc` + AST allocator |
| `create_alternate_spectral_frame` | `source_frame`, `request`: @borrowed | `out_frame`: @plugin_owned (must `destroy_frame`) | `malloc` + `astCopy`/`astConvert` |
| `destroy_frame` | `frame`: @plugin_owned (consumed) | -- | `free` + `astAnnul` |
| `transform_points` | `frame`, `request`, `input_points`: @borrowed | `out_points`: @plugin_owned (must `release_buffer`) | `malloc` for buffer |
| `format_coordinate` | `frame`: @borrowed | `out_buffer`: @caller_owned | No plug-in alloc |
| `get_attribute` | `frame`, `attr_name`: @borrowed | `out_buffer`: @caller_owned | No plug-in alloc |
| `set_attribute` | `frame`, strings: @borrowed | -- | Modifies AST in-place |
| `compute_distance` | `frame`, `start`/`end`: @borrowed | `out_distance`: @caller_owned | No plug-in alloc |
| `get_buffer_info` | `buffer`: @borrowed | `out_info`: @caller_owned | No alloc |
| `release_buffer` | `buffer`: @plugin_owned (consumed) | -- | `free` |

**AST memory:** Local `astBegin`/`astEnd` per `create_frame_from_header`; `AstFrameSet` exported via `astExport`. `destroy_frame` calls `astAnnul`. Temporaries freed when local context closes. Eliminates the legacy long-lived global context.

## 10. Error Handling Strategy
| AST Condition | Mapped `idv_status_t` |
|---|---|
| `astStatus != 0` after `astRead` / `astTranN` | `IDV_STATUS_FORMAT_ERROR` |
| `astRead` returns `AST__NULL` or non-FrameSet | `IDV_STATUS_FORMAT_ERROR` |
| `astConvert` returns NULL | `IDV_STATUS_UNSUPPORTED` |
| `!astHasAttribute(frame, attr)` | `IDV_STATUS_UNSUPPORTED` or `IDV_STATUS_PRECONDITION_FAILED` depending on call site |
| NULL handle or magic sentinel mismatch | `IDV_STATUS_INVALID_ARGUMENT` |
| `malloc` returns NULL | `IDV_STATUS_OUT_OF_MEMORY` |
| `struct_size` too small | `IDV_STATUS_VERSION_MISMATCH` |

`astClearStatus` called after every failing AST call to prevent sticky accumulation. All allocation via `malloc`/`free`; NCP fix via `strstr`/`memcpy`. No C++ exceptions cross the ABI.

**Thread-local `idv_error_info_t` (contract Sec. 4.2):** Every non-OK return path populates the thread-local `idv_error_info_t` (`struct_size`, `status`, `plugin_specific`, `category` UTF-8, `message` UTF-8, `source_location`) before returning. The host retrieves the most-recent error via `idv_plugin_last_error(plugin)`, which returns a pointer valid until the next call into the same plug-in on the same thread. Implementation is shared across the ST2 plug-ins via a common `error_state.c` module.

## 11. Threading Model
All vtable functions are `@worker_safe` (AST uses thread-local status; read-only operations on frames are concurrency-safe) **except** `set_attribute` which is `@worker_safe_serialised` (mutates the AST frame; host must ensure exclusive access on shared handles). After creation, frames are immutable for WCS mapping. `destroy_frame` consumes the handle -- no concurrent access permitted.

## 12. Test Strategy
| Category | Description | Pass Criteria |
|---|---|---|
| Handshake | Verify manifest, capability `0x57435320`, vtable size | Non-NULL manifest, correct `contract_version`, 1 capability |
| Layout | Verify `struct_size`, all function pointers non-NULL | `struct_size >= sizeof(...)`, no NULLs |
| Lifecycle | Create/destroy frames in arbitrary order | ASan/Valgrind clean, no leaks or use-after-free |
| Error | NULL handles, zero-size structs, invalid spaces, malformed headers | Correct `idv_status_t` codes, no crash |
| Memory | Release all `@plugin_owned` outputs; verify no double-free | `release_buffer`/`destroy_frame` succeed |
| Threading | 16 concurrent `transform_points` on shared handle | ThreadSanitizer clean, results match serial |
| Round-trip | pixel->world->pixel; residual < 1e-9 deg (RA/Dec), < 1 Hz (freq) | Values from Calabretta & Greisen (2002), Greisen et al. (2006) |
| Buffer handle | `get_buffer_info` on transform output matches request | Correct point_count and axis_count |
| NCP fix | Header with `-NCP`, CRVAL2=45.0 | `-SIN` applied, PV2_2=1.0, correct RA/Dec |
| Spectral conversion | FREQ/LSRK -> VELO/BARY | Correct velocity values |
| Batch parity | Same point as N=1 and within N=100 | Bit-identical results |

**CI:** CMake + CTest, no Unity dependency, ASan/TSan/UBSan, >90% line coverage via `gcov`/`llvm-cov`.

## 13. Traceability Matrix
| FR/NFR | Vtable Function(s) | Test Categories |
|---|---|---|
| FR-01/02 | `create_frame_from_header` | handshake, error, round-trip, NCP fix |
| FR-03/04/13/14 | `transform_points` (all space combos) | round-trip, batch parity, buffer handle, error |
| FR-05/06 | `create_alternate_spectral_frame` + `transform_points` | lifecycle, round-trip, spectral |
| FR-07/08/09 | `format_coordinate`, `get_attribute`, `set_attribute` | round-trip, error, lifecycle |
| FR-10 | `compute_distance` | round-trip |
| FR-11/12 | `destroy_frame`, `get_buffer_info`, `release_buffer` | lifecycle, memory, buffer handle |
| NFR-01/06/07/09 | All functions | handshake, layout, batch parity, threading, error |

## 14. Risk Register
| ID | Risk | L/I | Mitigation |
|---|---|---|---|
| R-01 | AST not fully thread-safe for concurrent read on shared FrameSets | M/H | ThreadSanitizer in CI; clone FrameSet per-thread if races detected |
| R-02 | NCP fix incorrect at extreme declinations (near-zero or near-90 `tan(CRVAL2)`) | L/H | Test CRVAL2 = 0.1, 45.0, 89.9; clamp to avoid div-by-zero |
| R-03 | `struct_size` versioning: host calls uninitialised function pointer on extension | M/M | Zero-init vtable; mandatory `struct_size` check before field access |
| R-05 | ABI contract types (`idv_dataset_info_t`, `idv_buffer_info_t`) not yet finalised by ST1 | H/M | Use `struct_size` for version tolerance; request early freeze from ST1 |
| R-07 | Legacy C# callers depend on specific `AstTool.cs` signatures | H/M | Migration guide mapping old P/Invoke to vtable calls (Sec. 6.3) |

## 15. Cross-Team Dependencies
| ID | Dependency | Team/Owner | Status |
|---|---|---|---|
| DEP-01/02/06 | Vtable signature, frame handle typedef, transform request | ST1 | Resolved |
| DEP-03/04/05 | `idv_dataset_info_t`, buffer semantics, host services | ST1 | Pending |
| DEP-07 | Conformance test harness (Sec. 12) | ST1 | Pending |
| DEP-08 | FITS header card extraction format: `create_frame_from_header` receives an opaque buffer handle produced by the FitsReader plug-in. The host mediates access through `get_buffer_info`/`release_buffer`; no AST type leaks across the ABI. | FitsReader team + ST1 | Resolved in ABI v2 |
| DEP-09 | Host-side C# adapter replacing `AstTool.cs` | Host/Unity team | Pending |
**Deliverables:** Compiled `.dll`/`.so` (Sprint 3), migration guide (Sprint 2, Sec. 6.3), conformance test results (Sprint 3).

---

*Document owner: Sub-team 2 (Apaties IV, Team Beta). Review: ST1 Integration Lead.*
