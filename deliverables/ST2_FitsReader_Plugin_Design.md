# ST2 Plug-in Design Document: FitsReader

**Sub-team:** Apaties IV (Team Beta, Sub-team 2 — Data I/O and FITS/WCS Plug-ins)
**Authors:** Matthew Fitzgerald, Adam Ryan, Dillon Lynch, Micheal McMagh
**Version:** 1.1 | **Date:** 31 May 2026 | **Status:** Final
**Role:** Detailed appendix to the [ST2 Design Document](ST2_Design_Document.md) (Sec. 3.1); requirements baseline in the [ST2 Requirements Document](ST2_Requirements_Document.md). Status codes, error model, ownership and threading classifications are the iDaVIE Plug-in ABI Contract's (ST1); this document applies them.

## 1. Overview

Refactors legacy `FitsReader` (`fits_reader.cpp` ~968 LoC, `.h` ~251, `FitsReader.cs` ~731 with 40+ DllImports) into a micro-kernel plug-in (iDaVIE Plug-in ABI Contract, ST1). Exposes `FITS_IO` and `FITS_EXTENSIONS` via C ABI vtables. Resolves coupling, testability, modifiability, hot-reload, and portability problems of the monolithic `idavie_native` DLL.

## 2. Traceability to Assignment Brief

ISO/IEC 25010:2023 maintainability (NFR drivers: ST2 Requirements Document Sec. 5; SWEBOK v4 Ch.3 design principles cited inline): **Modularity** -- standalone library, two capabilities, SRP modules (Sec. 3.1.4--5). **Analysability** -- structured errors, host logging, traceable deps. **Modifiability** -- CFITSIO behind adapter (Sec. 3.1.7), strategy pattern, `struct_size` guards. **Testability** -- no Unity deps, vtable via `dlopen`. **Reusability** -- adapter/header bridge reusable (Sec. 3.1.6).

## 3. Requirements

### Functional Requirements

| ID | Requirement | Vtable |
|---|---|---|
| FR-1 | Open FITS file (RO/RW), return handle | `io.open_file` |
| FR-2 | Close file, release CFITSIO resources | `io.close_file` |
| FR-3 | Query dataset metadata | `io.get_dataset_info` |
| FR-4 | Read header as 80-char card buffer | `io.read_header` |
| FR-5 | Read sub-region as float32 | `io.read_region_f32` |
| FR-6 | Read sub-region preserving type | `io.read_region_typed` |
| FR-7 | Read table column | `io.read_table_column` |
| FR-8 | Write int16 mask sub-cube | `io.write_mask_subcube` |
| FR-9 | Free float32 array | `io.free_image_f32` |
| FR-10/11 | Query/release buffer handle | `io.get_buffer_info` / `io.release_buffer` |
| FR-12/13 | HDU count and per-HDU info | `ext.get_hdu_count` / `ext.get_hdu_info` |
| FR-14/15 | Read raw HDU headers / release | `ext.read_raw_header_cards` / `ext.release_buffer` |
| FR-16 | WCS header for AST (spectral axis swap) | Internal: `header_bridge` |
| FR-17 | Write moment maps with derived WCS | Internal: `mask_writer` |
| FR-18/19 | Empty mask array / copy image section | Host-side |
| FR-20 | Read/update header keys | `read_header`; write deferred |

### Non-Functional Requirements

NFR-1: Independent load/unload, no state after `shutdown()`. NFR-2: SRP modules, traceable in <=2 hops. NFR-3: New sub-format changes <=1 module; CBO<=3. NFR-4: Testable without Unity; headless CI. NFR-5/6: Adapter replaceable; zero Unity link deps. NFR-7/8: Zero leaks (ASan/Valgrind); uniform signatures. NFR-9/10: 256^3 within 2x CFITSIO; all errors mapped.

## 4. Current Codebase Analysis

**God-class:** `fits_reader.cpp` -- 968 lines, 36 functions, 7 concerns (WMC=36, CBO=8+, LCOM~0.78, RFC~52). **Memory leaks:** `FitsReadSubImageFloat` leaks `dataarray` on error; `FitsWriteNewCopySubImageInt16` leaks `firstPix` in all paths. **CFITSIO leakage:** `fitsfile*` exposed across ABI; C# must understand CFITSIO internals. **No thread safety:** mutable `fitsfile*` state causes data races under concurrency. Also: per-iteration heap alloc, Windows-specific constructs, duplicate spectral axis check.

## 5. Architecture

**Capabilities:** `FITS_IO` (0x46495453), `FITS_EXTENSIONS` (0x46495458). **Identity:** `za.ac.idia.idavie.fits_reader`, v1.0.0, contract v2.0.0, LGPL-3.0-or-later. **Modules:** `entry.c` (lifecycle), `fits_io_vtable.c`/`fits_ext_vtable.c` (facades), `cfitsio_adapter.c` (sole CFITSIO wrapper), `region_reader.c` (chunking), `header_bridge.c` (WCS/AST), `table_reader.c`, `mask_writer.c`, `buffer_pool.c` (slab cache), `error_map.c`.

```
entry.c -> fits_io_vtable.c -> {cfitsio_adapter, region_reader, table_reader,
        |                       mask_writer, buffer_pool, error_map} -> [CFITSIO]
        +> fits_ext_vtable.c -> {cfitsio_adapter, header_bridge, buffer_pool}
        +> [Host: log, alloc/free, is_cancelled]
```

## 6. ABI Binding

### Entry Point and Manifest

```c
IDV_API const idv_plugin_manifest_t* IDV_CALL idv_plugin_entry(void);
```
```c
/* entry.c */

static idv_fits_io_v1_t s_fits_io_vtable = {
    .struct_size        = sizeof(idv_fits_io_v1_t),
    .open_file          = impl_open_file,
    .close_file         = impl_close_file,
    .get_dataset_info   = impl_get_dataset_info,
    .read_header        = impl_read_header,
    .read_region_f32    = impl_read_region_f32,
    .read_region_typed  = impl_read_region_typed,
    .read_table_column  = impl_read_table_column,
    .write_mask_subcube = impl_write_mask_subcube,
    .free_image_f32     = impl_free_image_f32,
    .get_buffer_info    = impl_get_buffer_info,
    .release_buffer     = impl_release_buffer,
};

static idv_fits_extension_v1_t s_fits_ext_vtable = {
    .struct_size            = sizeof(idv_fits_extension_v1_t),
    .get_hdu_count          = impl_get_hdu_count,
    .get_hdu_info           = impl_get_hdu_info,
    .read_raw_header_cards  = impl_read_raw_header_cards,
    .release_buffer         = impl_ext_release_buffer,
};

static idv_capability_descriptor_t s_capabilities[2] = {
    {
        .struct_size          = sizeof(idv_capability_descriptor_t),
        .id                   = IDV_CAPABILITY_FITS_IO,       /* 0x46495453 'FITS' */
        .capability_version   = 1,
        .function_table_size  = sizeof(idv_fits_io_v1_t),
        .function_table       = (void*)&s_fits_io_vtable,
    },
    {
        .struct_size          = sizeof(idv_capability_descriptor_t),
        .id                   = IDV_CAPABILITY_FITS_EXTENSIONS, /* 0x46495458 'FITX' */
        .capability_version   = 1,
        .function_table_size  = sizeof(idv_fits_extension_v1_t),
        .function_table       = (void*)&s_fits_ext_vtable,
    },
};

static idv_plugin_manifest_t s_manifest = {
    .struct_size        = sizeof(idv_plugin_manifest_t),
    .contract_version   = { 2, 0, 0 },
    .plugin_version     = { 1, 0, 0 },
    .plugin_id          = "za.ac.idia.idavie.fits_reader",
    .display_name       = "iDaVIE FITS Reader",
    .vendor             = "IDIA Visualisation Lab",
    .license_spdx       = "LGPL-3.0-or-later",
    .capability_count   = 2,
    .capabilities       = s_capabilities,
    .initialise         = plugin_initialise,
    .shutdown           = plugin_shutdown,
};

IDV_API const idv_plugin_manifest_t* IDV_CALL idv_plugin_entry(void)
{
    return &s_manifest;
}
```

### FITS_IO Vtable (0x46495453)

```c
typedef void* idv_fits_file_handle_t;

typedef struct idv_fits_io_v1_s {
    uint32_t struct_size;

    /* Opens a FITS file, returns opaque handle. @worker_safe_serialised */
    idv_status_t (IDV_CALL *open_file)(
        idv_plugin_handle_t plugin,
        const char* path_utf8,
        int32_t path_byte_length,
        const idv_open_options_t* options,
        idv_fits_file_handle_t* out_file);

    /* Closes a file handle, flushes and releases CFITSIO resources. @worker_safe_serialised */
    idv_status_t (IDV_CALL *close_file)(
        idv_plugin_handle_t plugin,
        idv_fits_file_handle_t file);

    /* Fills caller-allocated info struct with dataset metadata. @worker_safe */
    idv_status_t (IDV_CALL *get_dataset_info)(
        idv_plugin_handle_t plugin,
        idv_fits_file_handle_t file,
        idv_dataset_info_t* out_info);

    /* Returns all header cards as a plugin-owned buffer of 80-char records. @worker_safe */
    idv_status_t (IDV_CALL *read_header)(
        idv_plugin_handle_t plugin,
        idv_fits_file_handle_t file,
        idv_buffer_handle_t* out_header_cards);

    /* Reads sub-region as float32; caller frees via free_image_f32. @worker_safe */
    idv_status_t (IDV_CALL *read_region_f32)(
        idv_plugin_handle_t plugin,
        idv_fits_file_handle_t file,
        const idv_region_request_t* request,
        float** out_voxels,
        int64_t* out_voxel_count);

    /* Reads sub-region preserving native type via buffer handle. @worker_safe */
    idv_status_t (IDV_CALL *read_region_typed)(
        idv_plugin_handle_t plugin,
        idv_fits_file_handle_t file,
        const idv_region_request_t* request,
        idv_buffer_handle_t* out_buffer);

    /* Reads a single table column by index via buffer handle. @worker_safe */
    idv_status_t (IDV_CALL *read_table_column)(
        idv_plugin_handle_t plugin,
        idv_fits_file_handle_t file,
        uint32_t column_index,
        idv_buffer_handle_t* out_column_data);

    /* Writes int16 mask data to a sub-region. @worker_safe_serialised */
    idv_status_t (IDV_CALL *write_mask_subcube)(
        idv_plugin_handle_t plugin,
        idv_fits_file_handle_t file,
        const idv_region_request_t* region,
        const int16_t* mask_data,
        int64_t mask_voxel_count);

    /* Frees a float32 array returned by read_region_f32. @worker_safe */
    idv_status_t (IDV_CALL *free_image_f32)(
        idv_plugin_handle_t plugin,
        float* voxels);

    /* Queries metadata for a plugin-owned buffer handle. @worker_safe */
    idv_status_t (IDV_CALL *get_buffer_info)(
        idv_plugin_handle_t plugin,
        idv_buffer_handle_t buffer,
        idv_buffer_info_t* out_info);

    /* Releases a plugin-owned buffer handle. @worker_safe */
    idv_status_t (IDV_CALL *release_buffer)(
        idv_plugin_handle_t plugin,
        idv_buffer_handle_t buffer);
} idv_fits_io_v1_t;
```

### FITS_EXTENSIONS Vtable (0x46495458)

```c
typedef struct idv_fits_hdu_info_s {
    uint32_t struct_size;
    uint32_t hdu_index;
    int32_t hdu_type;              /* CFITSIO HDU type: 0=IMAGE, 1=ASCII_TBL, 2=BINARY_TBL */
    idv_dataset_kind_t kind;       /* IMAGE=1, VOLUME=2, TABLE=3, MIXED=4 */
    idv_scalar_type_t scalar_type; /* FLOAT32=1, FLOAT64=2, INT16=3, etc. */
    uint32_t axis_count;
    int64_t axis_lengths[IDV_MAX_AXES];
} idv_fits_hdu_info_t;

typedef struct idv_fits_extension_v1_s {
    uint32_t struct_size;

    /* Returns HDU count. @worker_safe */
    idv_status_t (IDV_CALL *get_hdu_count)(
        idv_plugin_handle_t plugin,
        idv_fits_file_handle_t file,
        uint32_t* out_count);

    /* Fills caller-allocated struct with per-HDU metadata. @worker_safe */
    idv_status_t (IDV_CALL *get_hdu_info)(
        idv_plugin_handle_t plugin,
        idv_fits_file_handle_t file,
        uint32_t hdu_index,
        idv_fits_hdu_info_t* out_info);

    /* Reads raw 80-char header cards for a specific HDU. @worker_safe */
    idv_status_t (IDV_CALL *read_raw_header_cards)(
        idv_plugin_handle_t plugin,
        idv_fits_file_handle_t file,
        uint32_t hdu_index,
        idv_buffer_handle_t* out_cards);

    /* Releases a buffer handle from this capability. @worker_safe */
    idv_status_t (IDV_CALL *release_buffer)(
        idv_plugin_handle_t plugin,
        idv_buffer_handle_t buffer);
} idv_fits_extension_v1_t;
```

ABI rules: all structs begin with `uint32_t struct_size`; no C++ types; fixed-width integers; `IDV_CALL`=`__cdecl`/default; ownership annotated on every parameter; strings are UTF-8 with byte length.

## 7. Design Principles and Patterns

**SRP (Sec. 3.1.3--4):** 10 modules averaging WMC=5.1, CBO=1.9, LCOM~0.08, RFC~7.4 (legacy: 36/8+/0.78/52). **Adapter (Sec. 3.2.2):** `cfitsio_adapter.c` wraps all CFITSIO; replacing it requires changes only here. **Facade:** vtable modules validate and delegate; internals can change without ABI impact. **Strategy:** `region_reader.c` dispatches chunked vs contiguous reads; future strategies plug in transparently. **Information Expert:** each module owns its data (`cfitsio_adapter`=`fitsfile*`, `header_bridge`=spectral type table, `buffer_pool`=allocation registry). **Protected Variations (Sec. 3.1.5):** CFITSIO instability encapsulated behind stable adapter. **Uniformity (Sec. 3.1.9):** all vtable functions share the same parameter/return pattern.

## 8. Worked Refactoring Example

**Before** (legacy `FitsReadSubImageFloat`, lines 463--546, key excerpt showing the leak):

```cpp
float* dataarray = new float[nelem];                    // allocated here
for (long z = startPix[zAxis]; z <= finalPix[zAxis]; z += slicesInChunk) {
    long* sliceStartPix = new long[dims];               // per-iteration heap alloc
    long* sliceFinalPix = new long[dims];
    if (fits_read_subset(...) != 0) {
        delete[] sliceStartPix; delete[] sliceFinalPix;
        return success;                                  // BUG: dataarray LEAKED
    }
    delete[] sliceStartPix; delete[] sliceFinalPix;
}
*array = dataarray;
```

**After** (refactored across `fits_io_vtable.c` and `region_reader.c`):

```c
/* fits_io_vtable.c -- facade: validate then delegate */
static idv_status_t IDV_CALL impl_read_region_f32(
    idv_plugin_handle_t plugin, idv_fits_file_handle_t file,
    const idv_region_request_t* request, float** out_voxels, int64_t* out_voxel_count) {
    if (!file || !request || !out_voxels || !out_voxel_count)
        return IDV_STATUS_INVALID_ARGUMENT;
    return region_read_f32(((plugin_state_t*)plugin)->services,
                           (file_entry_t*)file, request, out_voxels, out_voxel_count);
}
/* region_reader.c -- strategy dispatch, leak-free */
idv_status_t region_read_f32(const idv_host_services_t* svc, file_entry_t* entry,
    const idv_region_request_t* req, float** out_voxels, int64_t* out_count) {
    int64_t total = region_voxel_count(req);
    float* buf = (float*)buffer_pool_alloc(total * sizeof(float));
    if (!buf) return IDV_STATUS_OUT_OF_MEMORY;
    idv_status_t st = needs_chunking(req)
        ? chunked_read_f32(svc, entry, req, buf, total)
        : contiguous_read_f32(entry, req, buf, total);
    if (st != IDV_STATUS_OK) { buffer_pool_free(buf); return st; }  // no leak
    *out_voxels = buf; *out_count = total; return IDV_STATUS_OK;
}
```

Leak fixed, heap churn eliminated, CFITSIO confined to adapter, cancellation added. Per-module CK: WMC~5, CBO=2, RFC~8 (legacy: 36/8+/52).

## 9. Memory Ownership Model

`@borrowed` = caller retains. `@caller_owned` = caller allocated, plug-in fills. `@plugin_owned` = plug-in allocated, caller frees via release. All inputs are `@borrowed`. `open_file` -> `out_file` freed by `close_file`. `read_region_f32` -> `out_voxels` freed by `free_image_f32`. All buffer handles (`read_header`, `read_region_typed`, `read_table_column`, `read_raw_header_cards`) freed by `release_buffer`. On `shutdown()`, plug-in closes all files, releases all buffers, frees all internal state.

## 10. Error Handling Strategy

`error_map.c` maps CFITSIO codes via `cfitsio_status_to_idv(int)`: 0=`OK`; 104,202=`NOT_FOUND`; 105--110=`IO_ERROR`; 112=`PRECONDITION_FAILED`; 113=`OUT_OF_MEMORY`; 114--115=`INVALID_ARGUMENT`; 211--264=`FORMAT_ERROR`; 301--323=`INVALID_ARGUMENT`; all other=`IO_ERROR`. Errors logged via `svc->log` with CFITSIO code. All functions validate arguments first and provide the strong error guarantee (outputs unmodified, no leaks on failure).

**Thread-local `idv_error_info_t` (contract Sec. 4.2):** Every non-OK return path populates the thread-local `idv_error_info_t` (`struct_size`, `status`, `plugin_specific`, `category` UTF-8, `message` UTF-8, `source_location`) before returning. The host retrieves the most-recent error via `idv_plugin_last_error(plugin)`, which returns a pointer valid until the next call into the same plug-in on the same thread. Implementation is shared across the ST2 plug-ins via a common `error_state.c` module.

## 11. Threading Model

`initialise`/`shutdown`: `@main_thread_only`. `open_file`/`close_file`/`write_mask_subcube`: `@worker_safe_serialised` (per-file mutex). All others: `@worker_safe`. `buffer_pool` uses lock-free slab cache with concurrent hash map. CFITSIO serialised per-file-handle in `cfitsio_adapter.c`.

## 12. Test Strategy

Unit (per-module, Google Test), integration (full vtable sequences, synthetic FITS), conformance (Sec. 12 8 categories, ST1 harness), fuzz (libFuzzer/AFL + ASan), performance (256^3/512^3 vs raw CFITSIO, Google Benchmark). CI: GitHub Actions (MSVC/GCC 12+/Clang 15+), sanitisers on Linux, 90% coverage. Corpus: synthetic (f32/i16/2D/multi-ext/spectral/table/empty) + real (MeerKAT, MUSE).

## 13. Traceability Matrix

| FR | Vtable | Module(s) | Test |
|---|---|---|---|
| 1--2 | `io.open/close_file` | cfitsio_adapter | Lifecycle, Memory |
| 3--4 | `io.get_dataset_info/read_header` | cfitsio_adapter, buffer_pool | Round-trip, Buffer |
| 5--6 | `io.read_region_f32/typed` | region_reader, cfitsio_adapter, buffer_pool | Round-trip, Threading |
| 7--8 | `io.read_table_column/write_mask` | table/mask_writer, cfitsio_adapter | Round-trip |
| 9--11 | `io.free/buffer_info/release` | buffer_pool | Memory, Buffer |
| 12--15 | `ext.*` | cfitsio_adapter, header_bridge, buffer_pool | Round-trip, Buffer |
| 16--20 | Internal / host-side | header_bridge, mask_writer | Unit, Integration |

## 14. Risk Register

| Risk | L/I | Mitigation |
|---|---|---|
| CFITSIO `sizeof(long)` on Windows (>2B voxels) | M/H | Chunked strategy + large-cube tests |
| CFITSIO non-reentrant build | M/M | Per-file mutexes regardless of build |
| v2 contract structs change before ST1 final | M/H | `struct_size` guards + static assertions + conformance tests |
| Buffer pool exhaustion | L/H | 2 GB ceiling; `OUT_OF_MEMORY` |
| C# wrapper marshalling bugs | M/M | Generated from header; full-path integration tests |

## 15. Cross-Team Dependencies

| ID | Direction | Need | Blocking |
|---|---|---|---|
| D-1/2 | ST1->ST2 | Final `idavie_plugin.h` + `idv_host_services_t` layout | Yes |
| D-3 | ST1->ST2 | Conformance test harness | Yes |
| D-6/7 | ST3<->ST2 | Texture handoff agreed (ST3 response): `read_region_f32` output is RFloat-ready; renderer expects Z-major, tightly-packed, contiguous buffers; `int16`/`int32` typed reads normalised to float before texture handoff; <=2048 voxels/axis. See Design Doc D5/D6. | Resolved |
| P-1/3/5 | ST2->Others | Contract feedback; buffer metadata; reference implementation | -- |

---

*Owner: ST2 (Apaties IV, Team Beta). SWEBOK v4 Ch.3; ISO/IEC 25010:2023 Sec. 4.2.6.*
