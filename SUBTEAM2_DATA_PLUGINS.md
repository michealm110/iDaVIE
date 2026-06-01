# Sub-team 2: Data I/O and FITS/WCS Plug-ins

This document captures the current behaviour of the data plumbing in iDaVIE and starts to frame how it can be refactored into kernel plug-ins. The first section focuses only on the current code: `FitsReader`, `AstTool`, and `DataAnalysis`.

## Executive Summary

Sub-team 2 owns the data plumbing refactor. The current iDaVIE implementation exposes FITS I/O, WCS coordinate handling, and numerical data analysis through Unity-facing static wrappers over a single native library, `idavie_native`. The target design moves those responsibilities behind a server-side micro-kernel plug-in ABI.

The proposed architecture separates the data layer into three plug-in capability families:

- Data-format plug-ins: FITS, TIFF, VOTable, and future formats. These parse external files/streams and return typed buffers plus metadata.
- Coordinate-system plug-ins: WCS/AST-style coordinate interpretation and transformations. These consume metadata and return coordinate frames or transformed values.
- Data-operation plug-ins: statistics, downsampling, source-finding, profiles, and z-scale. These consume typed buffers and metadata and return derived results.

The central boundary is:

```text
file/stream format knowledge
  -> typed buffers + metadata
coordinate metadata
  -> coordinate context
typed buffers + metadata + coordinate context
  -> derived results
```

This keeps Unity, rendering, CFITSIO, AST, and numerical algorithms from being directly tangled together. It also allows additional formats such as TIFF or VOTable to reuse the same data-format ABI rather than requiring new one-off native APIs.

## Assignment Coverage

This document currently addresses the Sub-team 2 brief as follows:

| Assignment expectation | Coverage in this document |
| --- | --- |
| Document current `FitsReader`, `AstTool`, and `DataAnalysis` behaviour | `Current Data Plumbing`, `FitsReader`, `AstTool`, `DataAnalysis` |
| Recast `FitsReader`, `AstTool`, and `DataAnalysis` as independently loadable plug-ins behind the kernel ABI | `Draft ABI Direction`, `Software Architecture Coverage` |
| Boundary between data-format and data-operation plug-ins | `Data-format Capability ABI Proposal`, `Data-operation Capability ABI Proposal` |
| FITS, VOTable, TIFF format boundary | FITS/TIFF/VOTable format sections and optional extension APIs |
| WCS coordinate transformations as a Unity-independent plug-in | `Coordinate-system Capability ABI Proposal` |
| Single Responsibility split of `FitsReader` | `FitsReader Responsibility Split` |
| Adapter for legacy CFITSIO/AstLib bindings | `CFITSIO Adapter Boundary`, coordinate-system AST notes |
| Strategy pattern for downsampling | `Downsampling Operation Plug-in` |
| Worked refactoring example | `Worked Refactoring Example: FITS Subcube Read` |
| Conformance test plan | `Conformance Test Plan` |
| Dependencies on Sub-team 1 and Sub-team 3 | `Cross-sub-team Dependencies` |
| Diagrams | `Diagrams` |

## Current Data Plumbing

The current project does not yet have three independent data plug-ins. Instead, the Unity/C# application calls into native code through a plugin-interface layer in `Assets/Scripts/PluginInterface`.

Two binding styles are present:

- `FitsReader` and `AstTool` use direct `DllImport("idavie_native")` declarations.
- `DataAnalysis` uses `[PluginAttr("idavie_native")]` and `[PluginFunctionAttr(...)]`, with `NativePluginLoader` resolving native function pointers into C# delegates at runtime.

The native implementation is built as one shared library, `idavie_native`, from the C++ sources in `native_plugins_cmake`. That library combines FITS I/O, WCS/AST coordinate handling, data analysis, and z-scale support.

## FitsReader

`FitsReader` is the FITS file access layer. It wraps native CFITSIO-backed operations and exposes them to the Unity application as static C# methods.

Its main responsibilities are:

- Opening, creating, flushing, and closing FITS files.
- Moving between HDUs and querying HDU counts/types.
- Reading image dimensions and image sizes.
- Reading FITS headers and individual header keys.
- Extracting all header keys into a C# dictionary.
- Reading FITS image data, including rectangular subimages/subcubes.
- Reading FITS table columns as floats or strings.
- Writing image data, mask data, subimages, copied sections, history entries, and header keys.
- Creating empty int16 mask images.
- Updating individual voxels in loaded mask memory.
- Freeing unmanaged memory returned by native FITS operations.
- Converting FITS status codes into human-readable messages.

In the current loading flow, `VolumeDataSet` uses `FitsReader` to open a FITS file, create a header pointer suitable for AST/WCS use, read the cube dimensions, validate the requested subset, load either float image data or int16 mask data, and then close the file. For non-mask datasets, the header is also extracted into a dictionary for later parsing.

The class is therefore doing more than one job. It is not only a FITS reader. It also handles parts of writing, masking, header extraction, subcube selection, error-message mapping, unmanaged-memory ownership, and some low-level in-memory mask editing.

Important source files:

- `Assets/Scripts/PluginInterface/FitsReader.cs`
- `native_plugins_cmake/fits_reader.h`
- `native_plugins_cmake/fits_reader.cpp`

## AstTool

`AstTool` is the WCS/coordinate transformation layer. It wraps native calls to the AST library and exposes them as static C# methods.

Its main responsibilities are:

- Creating an AST `FrameSet` from a FITS header.
- Retrieving individual AST frames.
- Creating alternate spectral coordinate frames.
- Transforming coordinates between pixel/voxel space and world/physical coordinate space.
- Transforming spectral coordinates between systems and units.
- Formatting coordinate values for display.
- Reading, setting, and clearing AST/WCS attributes.
- Normalising coordinate values.
- Computing one-dimensional and two-dimensional distances in coordinate frames.
- Copying, inverting, deleting, and freeing AST objects.

In the current loading flow, `VolumeDataSet` calls `AstTool.InitAstFrameSet` after `FitsReader` has produced a FITS header pointer. The resulting frame set is stored on the dataset and used later for cursor positioning, coordinate display, spectral profile labelling, feature placement, and conversions between frequency and velocity. The code also creates an alternate spectral frame so the application can work with frequency-like axes and velocity-like axes.

`AstTool` is mostly an adapter over AST/WCS operations, but the public API is still Unity-facing because Unity classes call it directly. The transformations themselves are good candidates for a pure kernel plug-in interface because they do not inherently need `UnityEngine` types.

Important source files:

- `Assets/Scripts/PluginInterface/AstTool.cs`
- `native_plugins_cmake/ast_tool.h`
- `native_plugins_cmake/ast_tool.cpp`

## DataAnalysis

`DataAnalysis` is the numerical data-processing layer. It wraps native functions that operate directly on FITS data arrays and mask arrays held in unmanaged memory.

Its main responsibilities are:

- Finding minimum, maximum, mean, and standard deviation values.
- Building histograms.
- Computing percentile values from either raw data or histograms.
- Reading individual float or int16 voxel values.
- Extracting X, Y, and Z profiles through a cube.
- Cropping and downsampling float data cubes.
- Cropping and downsampling int16 mask cubes.
- Finding masked sources in a 3D mask volume.
- Computing source statistics from image data and mask data.
- Producing spectral profile data for sources.
- Computing z-scale display limits.
- Freeing unmanaged memory returned by native analysis operations.

The class also defines the C# versions of the native `SourceInfo` and `SourceStats` structures. `SourceInfo` captures the bounding box and mask value for a masked source. `SourceStats` extends that into derived measurements such as voxel count, centroid, flux sum, peak value, systemic channel/velocity, W20 values, and a pointer to the spectral profile.

In the current loading flow, `VolumeDataSet` uses `DataAnalysis.FindStats` and `DataAnalysis.GetHistogram` immediately after loading non-mask FITS data. For mask datasets, it calls `DataAnalysis.GetMaskedSourceArray` to discover masked sources, then `GetSourceStats` to calculate statistics for each source. Other UI and rendering paths use `DataAnalysis` for percentile scaling, z-scale, profile extraction, downsampling, and voxel lookup.

Unlike `FitsReader` and `AstTool`, this class already uses a more explicit plugin-loader pattern through attributes and delegates. However, it still binds to the same `idavie_native` library and is consumed through static calls from Unity-facing code.

Important source files:

- `Assets/Scripts/PluginInterface/DataAnalysis.cs`
- `native_plugins_cmake/data_analysis_tool.h`
- `native_plugins_cmake/data_analysis_tool.cpp`

## Current Shape Summary

The current implementation is best described as a Unity application with a native plugin-interface layer. It is not yet a micro-kernel data architecture.

The practical split today is:

- `FitsReader`: gets bytes and metadata in and out of FITS files.
- `AstTool`: interprets FITS/WCS metadata and transforms coordinates.
- `DataAnalysis`: computes derived numerical results from loaded data and masks.

The key maintainability issue for Sub-team 2 is that these responsibilities are exposed as static, Unity-consumed APIs over one native library. The target refactor should move them toward independently loadable kernel plug-ins with explicit contracts, clear memory ownership, Unity-independent tests, and a stable ABI agreed with Sub-team 1.

## Draft ABI Direction

Status after Team 1 review: `Plugin_ABI_Contract_v2.docx` is now the authoritative kernel ABI contract. The ABI sketches below should be read as Sub-team 2 design input and historical rationale, not as the contract to implement directly.

Team 1's v2 contract confirms the main Sub-team 2 architectural split:

- FITS I/O is a concrete capability: `IDV_CAPABILITY_FITS_IO`.
- FITS-specific extras are an optional companion capability: `IDV_CAPABILITY_FITS_EXTENSIONS`.
- WCS/AST coordinate handling is a separate capability: `IDV_CAPABILITY_WCS_TRANSFORM`.
- Numerical operations are separate capabilities: `IDV_CAPABILITY_STATISTICS`, `IDV_CAPABILITY_DOWNSAMPLING`, and `IDV_CAPABILITY_SOURCE_FINDING`.
- `IDV_CAPABILITY_DATA_ANALYSIS` remains as a legacy umbrella capability, not the preferred new operation boundary.

The implementation work for Sub-team 2 should therefore target Team 1's `idavie_plugin.h` names, structs, status codes, and vtables. Any example code in this document that uses earlier names such as `idv_plugin_get_descriptor`, `IDV_CAPABILITY_DATA_FORMAT`, `IDV_CAPABILITY_DATA_OPERATION`, or `IDV_CAPABILITY_OPERATION_STATISTICS` is superseded by the v2 ABI.

An ABI, or Application Binary Interface, is the compiled-code contract between the kernel and native plug-ins. For this proposal, the ABI should be plain C rather than C++ or C#, because C is the most stable common boundary for independently compiled native libraries.

The ABI should separate two concerns:

- A general kernel plug-in contract that every plug-in must implement.
- Capability-specific contracts for plug-ins that provide FITS I/O, WCS transforms, statistics, downsampling, and so on.

This means the kernel should not call arbitrary exported functions discovered by name. It should load a plug-in, verify its descriptor, check ABI compatibility, initialise it, then obtain a table of function pointers for the capability it needs.

### General Kernel Plug-in ABI

Superseded design note: the earlier proposal used several exported functions. Team 1's v2 ABI now requires exactly one exported symbol:

```c
IDV_API const idv_plugin_manifest_t* IDV_CALL idv_plugin_entry(void);
```

The returned manifest contains contract version, plug-in version, identity, capability descriptors, and lifecycle function pointers. Each advertised capability descriptor points at a versioned function table, and every function in those tables receives `idv_plugin_handle_t plugin` as its first argument.

Earlier suggested exported functions were:

Suggested exported functions:

```c
idv_status idv_plugin_get_descriptor(idv_plugin_descriptor* out_descriptor);
idv_status idv_plugin_initialize(const idv_kernel_services* services, idv_plugin_handle* out_plugin);
idv_status idv_plugin_get_capability(idv_plugin_handle plugin, idv_capability_id capability, void** out_api);
idv_status idv_plugin_shutdown(idv_plugin_handle plugin);
```

The descriptor should identify the plug-in and its compatibility surface:

```c
typedef struct idv_version {
    uint16_t major;
    uint16_t minor;
    uint16_t patch;
} idv_version;

typedef struct idv_plugin_descriptor {
    uint32_t struct_size;
    const char* plugin_id;       /* Example: "org.idavie.fits.cfitsio" */
    const char* display_name;    /* Example: "CFITSIO FITS plug-in" */
    idv_version plugin_version;
    idv_version abi_version;
    uint32_t capability_count;
    const idv_capability_id* capabilities;
} idv_plugin_descriptor;
```

The general ABI should standardise:

- Version negotiation: the kernel rejects plug-ins with incompatible major ABI versions.
- Capability discovery: plug-ins advertise what they provide instead of the kernel assuming it from the file name.
- Error handling: all functions return an `idv_status`, with a separate way to retrieve detailed error text.
- Memory ownership: allocated memory must be released through the allocator/free function specified by the ABI.
- Lifecycle: plug-ins are explicitly initialised and shut down.
- Logging/observability: plug-ins should report warnings and errors through kernel services, not `printf` or Unity logging.
- Threading expectations: the descriptor or capability metadata should state whether the plug-in is thread-safe, re-entrant, or single-threaded.

### Shared ABI Types

The ABI should use fixed-width types and opaque handles. It should avoid exposing C++ classes, STL containers, Unity types, or AST/CFITSIO internal pointers directly across the kernel boundary.

Team 1's v2 contract now defines the shared types to use in implementation:

- `idv_status_t`: signed `int32_t` enum, with `IDV_STATUS_OK = 0`, `IDV_STATUS_CANCELLED = 1`, and failures as negative values.
- `idv_plugin_handle_t`, `idv_fits_file_handle_t`, `idv_coordinate_frame_handle_t`, `idv_buffer_handle_t`, and `idv_cancellation_token_t`: opaque `void*` handles.
- `idv_dataset_info_t`, `idv_open_options_t`, `idv_region_request_t`, `idv_array_view_t`, `idv_mutable_array_view_t`, and `idv_buffer_info_t`: shared structs for data movement across capabilities.
- `IDV_MAX_AXES = 8`, signed `int64_t` axis lengths and coordinates, and 0-based inclusive region bounds.

The earlier sketch below used unsigned status values and unsigned dimensions. That should not be copied into implementation.

Example shared types:

```c
typedef uint32_t idv_status;
typedef uint32_t idv_capability_id;
typedef struct idv_plugin_t* idv_plugin_handle;
typedef struct idv_dataset_t* idv_dataset_handle;
typedef struct idv_buffer_t* idv_buffer_handle;

enum {
    IDV_OK = 0,
    IDV_ERR_INVALID_ARGUMENT = 1,
    IDV_ERR_UNSUPPORTED = 2,
    IDV_ERR_IO = 3,
    IDV_ERR_FORMAT = 4,
    IDV_ERR_OUT_OF_MEMORY = 5,
    IDV_ERR_INTERNAL = 6
};
```

Using opaque handles lets the FITS plug-in keep CFITSIO details private. The kernel and client code should not know whether a dataset is backed by CFITSIO, memory-mapped I/O, a stream, or a future remote source.

### Memory Ownership Rule

The ABI should have one simple rule: whoever allocates across the ABI must provide the matching free operation.

For plug-in allocated buffers, the plug-in should either:

- return an `idv_buffer_handle` that is later released through `release_buffer`, or
- allocate through a kernel-provided allocator in `idv_kernel_services`.

This matters because the current code returns unmanaged pointers from native code and requires C# callers to remember whether to call `FreeFitsPtrMemory`, `FreeFitsMemory`, `FreeDataAnalysisMemory`, or AST cleanup functions. The refactored ABI should make ownership visible in the function signatures.

## Data-format Capability ABI Proposal

Status after Team 1 review: this section's architectural rule still stands, but the proposed generic `IDV_CAPABILITY_DATA_FORMAT` vtable is not in Team 1's v2 registry. The concrete v2 capability for current Sub-team 2 implementation is `IDV_CAPABILITY_FITS_IO`, with optional `IDV_CAPABILITY_FITS_EXTENSIONS`.

The unresolved point to clarify with Team 1 is how future TIFF and VOTable base loading should be represented. Team 1 registered `IDV_CAPABILITY_TIFF_EXTENSIONS` and `IDV_CAPABILITY_VOTABLE_EXTENSIONS`, but the v2 document does not define full base TIFF/VOTable vtables equivalent to FITS I/O. It also uses `IDV_CAPABILITY_DATA_ANALYSIS` as a legacy data-analysis umbrella, so it should not be casually reused as a generic data-format capability without an explicit Team 1 decision.

The primary capability should be a reusable data-format boundary where possible. FITS, VOTable, TIFF, and future data sources should all plug into the kernel through common concepts such as dataset info, metadata, typed buffers, region reads, table columns, and explicit buffer release.

A data-format plug-in's job is to understand an external representation and expose typed datasets, metadata, dimensions, tables, and readable regions through a stable kernel-facing contract.

Data-format plug-ins should not own WCS transformations or statistical calculations. Those belong to separate WCS and data-operation capabilities. A format plug-in may expose metadata needed by those plug-ins, but it should not perform their work.

### Generic Data-format Capability

Superseded design note: the generic data-format API below was our proposed unifying shape. Team 1 v2 instead defines `idv_fits_io_v1_t` for FITS with these functions:

- `open_file`, `close_file`, `get_dataset_info`, `read_header`.
- `read_region_f32` for legacy-style float region reads.
- `read_region_typed` for typed buffer-handle reads.
- `read_table_column` and `write_mask_subcube`.
- `free_image_f32`, `get_buffer_info`, and `release_buffer`.

The same concepts still inform future TIFF/VOTable design, but the names below are not the v2 ABI.

```c
#define IDV_CAPABILITY_DATA_FORMAT 0x44415441u /* "DATA" */

typedef struct idv_data_format_api_v1 {
    uint32_t struct_size;
    idv_version api_version;

    idv_status (*open_dataset)(
        const char* path,
        const idv_open_options* options,
        idv_dataset_handle* out_dataset);

    idv_status (*close_dataset)(
        idv_dataset_handle dataset);

    idv_status (*get_dataset_info)(
        idv_dataset_handle dataset,
        idv_dataset_info* out_info);

    idv_status (*read_header)(
        idv_dataset_handle dataset,
        idv_header_block* out_header);

    idv_status (*read_region)(
        idv_dataset_handle dataset,
        const idv_region_request* request,
        idv_buffer_handle* out_buffer);

    idv_status (*read_table_column)(
        idv_dataset_handle dataset,
        const idv_table_column_request* request,
        idv_buffer_handle* out_buffer);

    idv_status (*write_mask_subcube)(
        idv_dataset_handle dataset,
        const idv_mask_write_request* request);

    idv_status (*release_buffer)(
        idv_buffer_handle buffer);

    idv_status (*get_last_error)(
        idv_dataset_handle dataset,
        idv_error_info* out_error);
} idv_data_format_api_v1;
```

This is intentionally a function table rather than many free-floating exported symbols. The kernel asks for the data-format API once, verifies the `struct_size` and `api_version`, and then calls through that table.

The generic API should handle unsupported operations cleanly. For example, a TIFF plug-in may support `read_region` but return `IDV_ERR_UNSUPPORTED` for `read_table_column`. A VOTable plug-in may support table access but not image-region reads.

### Generic Data-format Structures

The data-format API needs explicit request/response structures so signatures stay stable as options grow.

Examples:

```c
typedef enum idv_open_mode {
    IDV_OPEN_READ_ONLY = 0,
    IDV_OPEN_READ_WRITE = 1
} idv_open_mode;

typedef enum idv_dataset_kind {
    IDV_DATASET_IMAGE = 1,
    IDV_DATASET_VOLUME = 2,
    IDV_DATASET_TABLE = 3,
    IDV_DATASET_MIXED = 4
} idv_dataset_kind;

typedef struct idv_open_options {
    uint32_t struct_size;
    idv_open_mode mode;
    uint32_t selected_part;      /* Format-specific part index, e.g. FITS HDU or TIFF image index */
    uint32_t flags;
} idv_open_options;

typedef enum idv_scalar_type {
    IDV_SCALAR_FLOAT32 = 1,
    IDV_SCALAR_FLOAT64 = 2,
    IDV_SCALAR_INT16 = 3,
    IDV_SCALAR_INT32 = 4,
    IDV_SCALAR_UINT8 = 5
} idv_scalar_type;

typedef struct idv_dataset_info {
    uint32_t struct_size;
    idv_dataset_kind kind;
    idv_scalar_type scalar_type;
    uint32_t axis_count;
    uint64_t axis_lengths[8];
    uint32_t part_count;
    uint32_t capability_flags;
} idv_dataset_info;

typedef struct idv_region_request {
    uint32_t struct_size;
    uint32_t part_index;
    uint32_t axis_count;
    uint64_t start[8];           /* 0-based inclusive */
    uint64_t end[8];             /* 0-based inclusive */
    idv_scalar_type output_type;
} idv_region_request;

typedef struct idv_buffer_info {
    uint32_t struct_size;
    void* data;
    uint64_t byte_length;
    idv_scalar_type scalar_type;
    uint32_t axis_count;
    uint64_t axis_lengths[8];
} idv_buffer_info;
```

The proposed ABI should pick one coordinate convention and document it across all format plug-ins. A 0-based inclusive convention is natural for C/C#/Unity callers. Format adapters can translate internally to their library conventions, such as CFITSIO's one-based FITS pixel indexing.

### FITS as a Data-format Plug-in

The FITS plug-in should implement Team 1's `IDV_CAPABILITY_FITS_IO` capability. In that role:

- `selected_part` maps to a FITS HDU.
- `part_count` maps to the number of HDUs.
- `read_header` exposes FITS header cards as structured metadata.
- `read_region` reads image regions or subcubes from image HDUs.
- `read_table_column` reads columns from ASCII or binary table HDUs.
- `write_mask_subcube` handles FITS-specific mask/subimage writes.

Some FITS-specific behaviours may still need an optional extension capability. For example, detailed HDU metadata, FITS card preservation, or CFITSIO-specific diagnostics are not necessarily useful for TIFF or VOTable.

```c
#define IDV_CAPABILITY_FITS_EXTENSIONS 0x46495458u /* "FITX" */

typedef struct idv_fits_extension_api_v1 {
    uint32_t struct_size;
    idv_version api_version;

    idv_status (*get_hdu_count)(
        idv_dataset_handle dataset,
        uint32_t* out_count);

    idv_status (*get_hdu_info)(
        idv_dataset_handle dataset,
        uint32_t hdu_index,
        idv_fits_hdu_info* out_info);

    idv_status (*read_raw_header_cards)(
        idv_dataset_handle dataset,
        uint32_t hdu_index,
        idv_buffer_handle* out_cards);
} idv_fits_extension_api_v1;
```

This keeps the base FITS I/O ABI focused while still allowing FITS-specific features where they are genuinely needed. Team 1's v2 `IDV_CAPABILITY_FITS_EXTENSIONS` currently covers HDU count, HDU info, raw header-card reads, and buffer release.

### TIFF as a Data-format Plug-in

A TIFF plug-in should also implement the generic data-format capability. In that role:

- `selected_part` maps to a TIFF image directory, page, or stack index.
- `part_count` maps to the number of images/pages in the TIFF container.
- `get_dataset_info` exposes whether the TIFF is a single 2D image, a multi-page image stack, or a volume-like stack.
- `read_header` exposes TIFF tags and image metadata as structured metadata.
- `read_region` reads a 2D region or a stack region when the TIFF is multi-page.
- `read_table_column` normally returns `IDV_ERR_UNSUPPORTED`.
- `write_mask_subcube` normally returns `IDV_ERR_UNSUPPORTED` unless the plug-in explicitly supports TIFF mask export.

A TIFF plug-in should not require a separate full ABI. Most useful TIFF behaviour fits the generic data-format contract. Optional TIFF extensions are only needed for TIFF-specific metadata and image layout details that the generic API cannot express.

```c
#define IDV_CAPABILITY_TIFF_EXTENSIONS 0x54494658u /* "TIFX" */

typedef struct idv_tiff_extension_api_v1 {
    uint32_t struct_size;
    idv_version api_version;

    idv_status (*get_page_count)(
        idv_dataset_handle dataset,
        uint32_t* out_count);

    idv_status (*get_page_info)(
        idv_dataset_handle dataset,
        uint32_t page_index,
        idv_tiff_page_info* out_info);

    idv_status (*read_tag_block)(
        idv_dataset_handle dataset,
        uint32_t page_index,
        idv_buffer_handle* out_tags);
} idv_tiff_extension_api_v1;
```

Candidate TIFF-specific metadata includes compression type, photometric interpretation, tiling/strip layout, samples per pixel, bits per sample, planar configuration, and page-level tags. Those are useful for diagnostics and advanced import decisions, but they should not be required by the common data-format ABI.

### VOTable as a Data-format Plug-in

A VOTable plug-in should implement the generic data-format capability, but it will use the table-oriented parts of that API more heavily than the image-region parts. In that role:

- `selected_part` maps to a VOTable `RESOURCE`/`TABLE` selection or a flattened table index.
- `part_count` maps to the number of readable tables.
- `get_dataset_info` reports `IDV_DATASET_TABLE` or `IDV_DATASET_MIXED`.
- `read_header` exposes document-level metadata, table metadata, field definitions, units, UCDs, and linked resources as structured metadata.
- `read_table_column` reads typed table columns.
- `read_region` normally returns `IDV_ERR_UNSUPPORTED`, unless the plug-in maps table rows into a rectangular row range operation.
- `write_mask_subcube` returns `IDV_ERR_UNSUPPORTED`.

Most VOTable behaviour can fit the generic data-format contract if table metadata and columns are represented well. Optional VOTable extensions are useful for astronomy-specific table semantics that should not be forced onto FITS or TIFF.

```c
#define IDV_CAPABILITY_VOTABLE_EXTENSIONS 0x564f5458u /* "VOTX" */

typedef struct idv_votable_extension_api_v1 {
    uint32_t struct_size;
    idv_version api_version;

    idv_status (*get_resource_count)(
        idv_dataset_handle dataset,
        uint32_t* out_count);

    idv_status (*get_table_schema)(
        idv_dataset_handle dataset,
        uint32_t table_index,
        idv_table_schema* out_schema);

    idv_status (*read_params)(
        idv_dataset_handle dataset,
        uint32_t resource_or_table_index,
        idv_buffer_handle* out_params);

    idv_status (*read_links)(
        idv_dataset_handle dataset,
        uint32_t resource_or_table_index,
        idv_buffer_handle* out_links);
} idv_votable_extension_api_v1;
```

Candidate VOTable-specific metadata includes `RESOURCE`, `TABLE`, `FIELD`, `PARAM`, `GROUP`, `LINK`, units, UCDs, UTypes, array sizes, null handling, and external data references. These details matter for Virtual Observatory interoperability, but they should remain an optional extension over the generic table-reading contract.

## Data-operation Capability ABI Proposal

Data-operation plug-ins should sit on the other side of the boundary from data-format plug-ins. They should not know how to open FITS, TIFF, or VOTable files. They should operate on typed buffers, dataset metadata, masks, and coordinate metadata supplied by the kernel.

Status after Team 1 review: this boundary is now explicitly represented in the v2 ABI. Use Team 1's concrete capability IDs and vtable names:

| ST2 operation concept | Team 1 v2 capability |
| --- | --- |
| Statistics, histograms, percentiles, profiles, z-scale | `IDV_CAPABILITY_STATISTICS` / `idv_statistics_v1_t` |
| Crop/downsample strategy operations | `IDV_CAPABILITY_DOWNSAMPLING` / `idv_downsampling_v1_t` |
| Labelled-source discovery and source statistics | `IDV_CAPABILITY_SOURCE_FINDING` / `idv_source_finding_v1_t` |

The earlier generic `IDV_CAPABILITY_DATA_OPERATION` sketch below is not part of v2. It should be retained only as rationale for why the concrete operation capabilities should not be folded into FITS I/O.

The common rule is:

```text
data-format plug-in: external file/stream -> typed buffer + metadata
data-operation plug-in: typed buffer + metadata -> derived result
```

This lets one statistics plug-in work on data that originally came from FITS, TIFF, a VOTable table column, a stream, or a future remote service.

### Generic Data-operation Capability

The generic operation capability can identify an operation plug-in and expose metadata about which operation families it supports.

```c
#define IDV_CAPABILITY_DATA_OPERATION 0x4f50534eu /* "OPSN" */

typedef enum idv_operation_family {
    IDV_OPERATION_STATISTICS = 1,
    IDV_OPERATION_DOWNSAMPLING = 2,
    IDV_OPERATION_SOURCE_FINDING = 3,
    IDV_OPERATION_PROFILE = 4,
    IDV_OPERATION_ZSCALE = 5
} idv_operation_family;

typedef struct idv_data_operation_api_v1 {
    uint32_t struct_size;
    idv_version api_version;

    idv_status (*get_operation_families)(
        uint32_t* out_count,
        const idv_operation_family** out_families);

    idv_status (*get_last_error)(
        idv_error_info* out_error);
} idv_data_operation_api_v1;
```

Specific operation families should then be exposed as separate capability APIs. This avoids forcing every operation plug-in to implement every algorithm.

### Shared Operation Input Types

Operation plug-ins need a common way to describe input arrays without depending on a file format.

```c
typedef struct idv_array_view {
    uint32_t struct_size;
    const void* data;
    uint64_t byte_length;
    idv_scalar_type scalar_type;
    uint32_t axis_count;
    uint64_t axis_lengths[8];
    int64_t strides_bytes[8];    /* 0 means tightly packed/default */
} idv_array_view;

typedef struct idv_mutable_array_view {
    uint32_t struct_size;
    void* data;
    uint64_t byte_length;
    idv_scalar_type scalar_type;
    uint32_t axis_count;
    uint64_t axis_lengths[8];
    int64_t strides_bytes[8];
} idv_mutable_array_view;
```

The operation ABI should treat arrays as 0-based and format-neutral. A source-finding plug-in should not need to know whether the mask came from a FITS HDU or was painted by the Unity client.

### Statistics Operation Plug-in

The statistics plug-in should provide calculations such as min/max, mean, standard deviation, histograms, percentiles, profiles, and z-scale. This corresponds to a large part of the current `DataAnalysis` behaviour.

Team 1's v2 ABI calls this capability `IDV_CAPABILITY_STATISTICS`, not `IDV_CAPABILITY_OPERATION_STATISTICS`, and its vtable is `idv_statistics_v1_t`.

```c
#define IDV_CAPABILITY_OPERATION_STATISTICS 0x53544154u /* "STAT" */

typedef struct idv_basic_stats {
    uint32_t struct_size;
    double min_value;
    double max_value;
    double mean_value;
    double stddev_value;
    uint64_t finite_count;
    uint64_t nan_count;
} idv_basic_stats;

typedef struct idv_histogram_request {
    uint32_t struct_size;
    uint32_t bin_count;
    double min_value;
    double max_value;
} idv_histogram_request;

typedef struct idv_statistics_api_v1 {
    uint32_t struct_size;
    idv_version api_version;

    idv_status (*compute_basic_stats)(
        const idv_array_view* input,
        idv_basic_stats* out_stats);

    idv_status (*compute_histogram)(
        const idv_array_view* input,
        const idv_histogram_request* request,
        idv_buffer_handle* out_histogram);

    idv_status (*compute_percentiles)(
        const idv_array_view* input,
        const double* percentiles,
        uint32_t percentile_count,
        double* out_values);

    idv_status (*extract_profile)(
        const idv_array_view* input,
        const idv_profile_request* request,
        idv_buffer_handle* out_profile);

    idv_status (*compute_zscale)(
        const idv_array_view* input,
        idv_zscale_result* out_zscale);

    idv_status (*release_buffer)(
        idv_buffer_handle buffer);
} idv_statistics_api_v1;
```

This plug-in should not open FITS files, know about HDUs, or create Unity textures. It receives arrays and returns numerical results.

### Downsampling Operation Plug-in

The downsampling plug-in should reduce a data cube or mask cube according to a requested strategy. This should replace the current split between `DataCropAndDownsample` and `MaskCropAndDownsample` with an explicit strategy model.

Team 1's v2 ABI calls this capability `IDV_CAPABILITY_DOWNSAMPLING`, not `IDV_CAPABILITY_OPERATION_DOWNSAMPLING`, and its vtable is `idv_downsampling_v1_t`.

```c
#define IDV_CAPABILITY_OPERATION_DOWNSAMPLING 0x44534d50u /* "DSMP" */

typedef enum idv_downsample_strategy {
    IDV_DOWNSAMPLE_AVERAGE = 1,
    IDV_DOWNSAMPLE_MAX = 2,
    IDV_DOWNSAMPLE_MIN = 3,
    IDV_DOWNSAMPLE_NEAREST = 4,
    IDV_DOWNSAMPLE_MASK_MODE = 5
} idv_downsample_strategy;

typedef struct idv_downsample_request {
    uint32_t struct_size;
    uint64_t crop_start[8];      /* 0-based inclusive */
    uint64_t crop_end[8];        /* 0-based inclusive */
    uint32_t factor[8];
    idv_downsample_strategy strategy;
    idv_scalar_type output_type;
} idv_downsample_request;

typedef struct idv_downsampling_api_v1 {
    uint32_t struct_size;
    idv_version api_version;

    idv_status (*downsample)(
        const idv_array_view* input,
        const idv_downsample_request* request,
        idv_buffer_handle* out_buffer);

    idv_status (*release_buffer)(
        idv_buffer_handle buffer);
} idv_downsampling_api_v1;
```

The Strategy pattern belongs here. The request names the downsampling strategy, while the plug-in owns the algorithm. FITS, TIFF, or VOTable plug-ins should not duplicate downsampling logic.

### Source-finding Operation Plug-in

The source-finding plug-in should identify and describe regions of interest in mask or intensity data. In the current project, this overlaps with `GetMaskedSources`, `GetSourceStats`, `SourceInfo`, and `SourceStats`.

Team 1's v2 ABI calls this capability `IDV_CAPABILITY_SOURCE_FINDING`, not `IDV_CAPABILITY_OPERATION_SOURCE_FINDING`, and its vtable is `idv_source_finding_v1_t`.

```c
#define IDV_CAPABILITY_OPERATION_SOURCE_FINDING 0x53524346u /* "SRCF" */

typedef struct idv_source_info {
    uint32_t struct_size;
    uint64_t min[3];
    uint64_t max[3];
    int32_t label;
} idv_source_info;

typedef struct idv_source_stats {
    uint32_t struct_size;
    idv_source_info source;
    uint64_t voxel_count;
    double centroid[3];
    double flux_sum;
    double peak_value;
    double channel_vsys;
    double channel_w20;
    double velocity_vsys;
    double velocity_w20;
    idv_buffer_handle spectral_profile;
} idv_source_stats;

typedef struct idv_source_finding_request {
    uint32_t struct_size;
    int32_t background_label;
    uint32_t connectivity;       /* Example: 6, 18, or 26 for 3D masks */
    uint32_t flags;
} idv_source_finding_request;

typedef struct idv_source_finding_api_v1 {
    uint32_t struct_size;
    idv_version api_version;

    idv_status (*find_sources)(
        const idv_array_view* mask,
        const idv_source_finding_request* request,
        idv_buffer_handle* out_sources);

    idv_status (*compute_source_stats)(
        const idv_array_view* data,
        const idv_array_view* mask,
        const idv_source_info* source,
        const idv_coordinate_context* coordinates,
        idv_source_stats* out_stats);

    idv_status (*release_buffer)(
        idv_buffer_handle buffer);
} idv_source_finding_api_v1;
```

The source-finding plug-in may optionally consume coordinate context supplied by the WCS plug-in, for example when converting channel statistics into velocity statistics. That dependency should be expressed through neutral metadata or handles from the kernel, not by calling `AstTool` directly or depending on Unity classes.

### Mapping From Current DataAnalysis

Current `DataAnalysis` functions can be grouped into candidate operation capabilities:

- Statistics: `FindMaxMin`, `FindStats`, `GetHistogram`, `GetPercentileValuesFromHistogram`, `GetPercentileValuesFromData`, `GetZScale`.
- Profiles: `GetXProfile`, `GetYProfile`, `GetZProfile`.
- Voxel lookup: `GetVoxelFloatValue`, `GetVoxelInt16Value`.
- Downsampling: `DataCropAndDownsample`, `MaskCropAndDownsample`.
- Source-finding and source stats: `GetMaskedSources`, `GetSourceStats`, `SourceInfo`, `SourceStats`.
- Memory cleanup: `FreeDataAnalysisMemory`.

In the target design, these should be split into capability-focused operation plug-ins or operation APIs. They should operate on `idv_array_view` inputs and return structured results or owned buffers with explicit release functions.

## Coordinate-system Capability ABI Proposal

`AstTool` should not be forced into either the data-format category or the data-operation category. Architecturally, it is a coordinate-system plug-in: it interprets coordinate metadata and provides transformations between coordinate spaces.

Status after Team 1 review: this is now `IDV_CAPABILITY_WCS_TRANSFORM` with vtable `idv_wcs_transform_v1_t`. The earlier `IDV_CAPABILITY_COORDINATE_SYSTEM` name below is superseded.

The WCS/coordinate plug-in should sit between data-format plug-ins and data-operation/rendering consumers:

```text
FITS data-format plug-in
  -> exposes FITS headers and axis metadata
WCS coordinate plug-in
  -> builds coordinate frames from metadata
  -> transforms voxel/pixel coordinates to world/spectral coordinates
Data-operation/rendering/client code
  -> consumes transformed coordinates or neutral coordinate context
```

The FITS plug-in should expose header metadata. The WCS plug-in should interpret that metadata. This keeps CFITSIO/FITS concerns separate from AST/WCS concerns and allows a future WCS implementation to be replaced without changing FITS I/O.

### Generic Coordinate-system Capability

The coordinate-system API should operate on structured metadata and opaque coordinate-frame handles. It should not expose AST library types directly.

```c
#define IDV_CAPABILITY_COORDINATE_SYSTEM 0x434f4f52u /* "COOR" */

typedef struct idv_coordinate_frame_t* idv_coordinate_frame_handle;

typedef enum idv_coordinate_space {
    IDV_COORDINATE_PIXEL = 1,
    IDV_COORDINATE_WORLD = 2,
    IDV_COORDINATE_SPECTRAL = 3,
    IDV_COORDINATE_ALTERNATE_SPECTRAL = 4
} idv_coordinate_space;

typedef struct idv_coordinate_point {
    uint32_t struct_size;
    uint32_t axis_count;
    double values[8];
} idv_coordinate_point;

typedef struct idv_coordinate_transform_request {
    uint32_t struct_size;
    idv_coordinate_space from_space;
    idv_coordinate_space to_space;
    uint32_t point_count;
    const idv_coordinate_point* input_points;
} idv_coordinate_transform_request;

typedef struct idv_coordinate_api_v1 {
    uint32_t struct_size;
    idv_version api_version;

    idv_status (*create_frame_from_metadata)(
        const idv_header_block* header,
        const idv_dataset_info* dataset_info,
        idv_coordinate_frame_handle* out_frame);

    idv_status (*create_alternate_spectral_frame)(
        idv_coordinate_frame_handle source_frame,
        const idv_spectral_frame_request* request,
        idv_coordinate_frame_handle* out_frame);

    idv_status (*transform_points)(
        idv_coordinate_frame_handle frame,
        const idv_coordinate_transform_request* request,
        idv_buffer_handle* out_points);

    idv_status (*format_coordinate)(
        idv_coordinate_frame_handle frame,
        uint32_t axis,
        double value,
        idv_buffer_handle* out_text);

    idv_status (*get_attribute)(
        idv_coordinate_frame_handle frame,
        const char* attribute_name,
        idv_buffer_handle* out_value);

    idv_status (*set_attribute)(
        idv_coordinate_frame_handle frame,
        const char* attribute_name,
        const char* value);

    idv_status (*compute_distance)(
        idv_coordinate_frame_handle frame,
        const idv_coordinate_point* start,
        const idv_coordinate_point* end,
        idv_distance_result* out_distance);

    idv_status (*destroy_frame)(
        idv_coordinate_frame_handle frame);

    idv_status (*release_buffer)(
        idv_buffer_handle buffer);
} idv_coordinate_api_v1;
```

This API is the target shape for the current `AstTool` responsibilities. The concrete implementation may still use the Starlink AST library internally, but AST objects should remain private to the plug-in.

### Coordinate Metadata Boundary

The coordinate-system plug-in needs metadata from data-format plug-ins. For FITS, that metadata is primarily the FITS header cards that encode WCS information. For other formats, it may be different metadata.

The boundary should be:

- Data-format plug-ins expose metadata in `idv_header_block` or equivalent structured metadata.
- The coordinate plug-in decides whether it can build a coordinate frame from that metadata.
- The kernel passes the resulting `idv_coordinate_frame_handle` or a derived neutral `idv_coordinate_context` to consumers that need it.

The coordinate plug-in should not:

- Open FITS files itself.
- Depend on CFITSIO.
- Depend on Unity types.
- Compute statistics or source-finding results.
- Leak AST pointers into the kernel ABI.

### Mapping From Current AstTool

Current `AstTool` functions can be grouped into candidate coordinate-system API areas:

- Frame lifecycle: `InitAstFrameSet`, `GetAstFrame`, `DeleteObject`, `Copy`, `Invert`, `AstEnd`, `FreeAstMemory`.
- Alternate spectral frames: `GetAltSpecSet`, `SpectralTransform`.
- Coordinate transforms: `Transform`, `Transform3D`, `Norm`.
- Formatting and attributes: `Format`, `GetString`, `SetString`, `Set`, `Clear`, `HasAttribute`, `Dump`, `Show`.
- Distances: `Distance1D`, `Distance2D`.

In the target design, Unity-facing code should not call these native functions directly. The kernel should expose coordinate services through a stable coordinate-system capability, and the Unity client should receive already-transformed values or call through a client/server service contract.

## Software Architecture Coverage

The Sub-team 2 architecture can now be expressed as three plug-in categories behind the kernel ABI:

```text
Kernel plug-in ABI
  Data-format capability
    FITS plug-in
    TIFF plug-in
    VOTable plug-in
  Coordinate-system capability
    WCS/AST plug-in
  Data-operation capability
    Statistics plug-in
    Downsampling plug-in
    Source-finding plug-in
```

This satisfies the architectural intent of recasting the current C/C++ data plumbing as kernel plug-ins:

- `FitsReader` becomes primarily a FITS implementation of the generic data-format capability, with optional FITS extension capability.
- `AstTool` becomes a WCS/coordinate-system capability plug-in.
- `DataAnalysis` is split into data-operation capabilities such as statistics, downsampling, profiles, z-scale, and source-finding.

The main architectural boundary is that format plug-ins produce typed buffers and metadata; coordinate plug-ins interpret coordinate metadata; operation plug-ins compute derived results from buffers and neutral metadata. None of these plug-ins should depend on Unity, SteamVR, or rendering classes.

## FitsReader Responsibility Split

The current `FitsReader` class is a broad static wrapper over FITS-related native functions. In the target design, it should become a FITS data-format plug-in with smaller internal components. These components do not need to be separately loadable plug-ins. They are source-level modules inside one FITS plug-in library.

The deployment boundary remains one independently loadable FITS plug-in:

```text
idavie_fits_plugin.dll / idavie_fits_plugin.so
```

Inside that plug-in, the implementation can be split by responsibility:

```text
fits_plugin.c/.cpp          public kernel ABI entry points and capability table
fits_session.c/.cpp         open/close lifecycle and CFITSIO file handle ownership
fits_hdu_index.c/.cpp       HDU enumeration, selection, type, dimensions, names
fits_header_reader.c/.cpp   FITS header/card extraction and metadata conversion
fits_image_reader.c/.cpp    image, region, and subcube reads
fits_table_reader.c/.cpp    ASCII/binary table inspection and column reads
fits_mask_writer.c/.cpp     mask/subimage writes and FITS history updates
fits_error.c/.cpp           CFITSIO status to idv_status/error-info mapping
fits_buffer.c/.cpp          owned buffers, allocation, release, shape/type metadata
```

### Internal Collaboration

A typical subcube load should flow through these components:

```text
Kernel
  -> idv_fits_io_v1_t.open_file(path, options)
    -> fits_plugin
      -> fits_session opens the file with CFITSIO
      -> fits_hdu_index selects and describes the requested HDU
      -> fits_header_reader exposes metadata for WCS and UI consumers

Kernel
  -> idv_fits_io_v1_t.read_region_typed(file, request)
    -> fits_plugin validates the request
      -> fits_hdu_index confirms the selected part is an image HDU
      -> fits_image_reader translates 0-based ABI coordinates to FITS/CFITSIO coordinates
      -> fits_buffer creates an owned typed output buffer
      -> fits_error maps any CFITSIO failure into standard ABI errors
```

The public ABI stays format-neutral. CFITSIO remains an internal dependency of the FITS plug-in:

```text
Kernel ABI -> FITS plug-in internals -> CFITSIO -> FITS file
```

The kernel, Unity client, WCS plug-in, and data-operation plug-ins should not include CFITSIO headers, call CFITSIO functions, or receive CFITSIO pointers.

### Component Responsibilities

`fits_plugin` owns the ABI surface. It exports `idv_plugin_entry`, reports manifest/capability metadata, returns the `idv_fits_io_v1_t` function table through the Team 1 v2 manifest, and routes calls to the internal modules.

`fits_session` owns file lifetime. It wraps the native `fitsfile*` pointer, enforces read-only/read-write mode, closes files reliably, and prevents callers from using a closed session.

`fits_hdu_index` owns FITS part discovery. It maps the generic `selected_part` / `part_index` concept to FITS HDUs, records HDU type, dimensions, table shape, and optional names, and hides FITS one-based HDU numbering behind the ABI's chosen convention.

`fits_header_reader` owns metadata extraction. It reads raw FITS cards and converts them into `idv_header_block` metadata for the kernel and WCS plug-in.

`fits_image_reader` owns image and subcube reads. It validates region requests, checks dimensionality and scalar type conversion, translates the ABI's 0-based inclusive coordinates to CFITSIO calls, and fills an owned output buffer.

`fits_table_reader` owns table access. It inspects ASCII/binary table HDUs, exposes table schema information through generic table metadata, and reads typed columns into owned buffers.

`fits_mask_writer` owns FITS-specific writes. It handles mask/subimage write operations, header updates, history entries, and any FITS-specific rules needed when saving edited masks.

`fits_error` owns error translation. It converts CFITSIO status codes and plugin validation failures into `idv_status` plus detailed `idv_error_info`.

`fits_buffer` owns memory returned across the ABI. It records pointer, byte length, scalar type, dimensions, and release behaviour so callers do not need to know whether the memory came from CFITSIO, `malloc`, or a kernel allocator.

### CFITSIO Adapter Boundary

The assignment calls for an Adapter around legacy CFITSIO/AstLib bindings. For FITS, the adapter boundary is the set of internal modules that translate between the proposed ABI and CFITSIO:

- `fits_session` adapts `fits_open_file`, `fits_create_file`, `fits_close_file`, and `fits_flush_file`.
- `fits_hdu_index` adapts `fits_get_num_hdus`, `fits_movabs_hdu`, and HDU type/dimension queries.
- `fits_header_reader` adapts key/card reads.
- `fits_image_reader` adapts image-region reads.
- `fits_table_reader` adapts table column reads.
- `fits_mask_writer` adapts image/subimage writes and header updates.
- `fits_error` adapts CFITSIO status codes to the kernel error model.

This is still a CFITSIO-backed FITS implementation. The maintainability improvement is that CFITSIO becomes a private implementation detail of the FITS plug-in rather than a dependency implied by Unity-facing static methods.

The executable prototype now includes a first-pass version of this boundary under `refactoring-examples/subteam2/abi-prototype`:

- `abi-prototype/src/fits_cfitsio_plugin.cpp` owns the Team 1 v2 `idv_plugin_entry` manifest and `IDV_CAPABILITY_FITS_IO` vtable.
- `abi-prototype/src/cfitsio_adapter.h` and `abi-prototype/src/cfitsio_adapter.cpp` hide `fitsfile*`, CFITSIO status codes, one-based CFITSIO coordinates, and `fits_hdr2str` memory rules behind a small C++ adapter.
- The default test still uses `fits_lite_plugin.cpp` because this environment does not have CFITSIO installed. When CFITSIO is available, `make -C refactoring-examples/subteam2/abi-prototype test-cfitsio` runs the same ABI harness against the CFITSIO-backed plug-in.

### Target Benefits

This split improves maintainability in several ways:

- Modularity: FITS file lifecycle, HDU indexing, headers, image reads, table reads, writes, errors, and buffers can change independently.
- Analysability: each module has a small reason to change and maps to a clear part of the FITS workflow.
- Modifiability: adding support for HDU selection beyond HDU 0, streaming reads, or new scalar types affects targeted modules rather than a broad wrapper class.
- Testability: internal modules can be tested with a reference FITS corpus without Unity.
- Reusability: the generic data-format ABI can be reused by TIFF and VOTable plug-ins while FITS keeps only its format-specific internals.

### FITS Plug-in Responsibilities

Through Team 1's `IDV_CAPABILITY_FITS_IO` API, the FITS plug-in should own:

- FITS file open/close lifecycle.
- HDU enumeration and selection.
- Header extraction as structured metadata.
- Image shape and data type inspection.
- Subcube reads.
- FITS table column reads.
- FITS mask/subimage writes where the operation is format-specific.
- Translation from CFITSIO status codes into `idv_status` and detailed error information.
- Translation between the ABI coordinate convention and CFITSIO conventions.

The FITS plug-in should not own:

- WCS coordinate transformations. It should expose headers for the WCS plug-in.
- Statistics, histograms, percentile calculations, source stats, or downsampling. These should move to data-operation plug-ins.
- Unity texture creation or rendering concerns. It should return typed buffers and metadata only.
- Unity logging or UI error messages. It should return errors to the kernel.

### Mapping From Current FitsReader

Current `FitsReader` functions can be grouped into candidate FITS API areas:

- File lifecycle: `FitsOpenFileReadOnly`, `FitsOpenFileReadWrite`, `FitsCreateFile`, `FitsCloseFile`, `FitsFlushFile`.
- HDU inspection: `FitsGetHduCount`, `FitsGetCurrentHdu`, `FitsMovabsHdu`, `FitsGetHduType`, `FitsGetNumHdus`.
- Header access: `FitsGetNumHeaderKeys`, `FitsReadKey`, `FitsReadKeyN`, `FitsCreateHdrPtrForAst`, `ExtractHeaders`.
- Image access: `FitsGetImageDims`, `FitsGetImageSize`, `FitsReadSubImageFloat`, `FitsReadSubImageInt16`.
- Table access: `FitsGetNumRows`, `FitsGetNumCols`, `FitsReadColFloat`, `FitsReadColString`.
- Write operations: `FitsCopyHeader`, `FitsCopyFile`, `FitsCopyImageSection`, `FitsWriteSubImageInt16`, `FitsWriteHistory`, `FitsWriteKey`, `FitsUpdateKey`, `FitsDeleteKey`, `WriteMomentMap`.
- Memory cleanup: `FreeFitsPtrMemory`, `FreeFitsMemory`.

In the target design, these should not simply be copied one-for-one. The ABI should group them by use case and make ownership explicit through handles, request structures, and release functions.

## Worked Refactoring Example: FITS Subcube Read

This example uses the current float subcube loading path in `VolumeDataSet` and `FitsReader.FitsReadSubImageFloat`.

### Before: Current Shape

In the current implementation, the Unity-side dataset loader prepares FITS pixel coordinates and calls the native FITS wrapper directly.

Simplified current flow:

```csharp
int[] startPix = new int[cubeDimensions];
int[] finalPix = new int[cubeDimensions];

for (var i = 0; i < cubeDimensions; i++)
{
    if (i < 3)
    {
        startPix[i] = subBounds[i * 2];
        finalPix[i] = subBounds[(i * 2) + 1];
    }
    else
    {
        startPix[i] = 1;
        finalPix[i] = 1;
    }
}

IntPtr startPixPtr = Marshal.AllocHGlobal(sizeof(int) * startPix.Length);
IntPtr finalPixPtr = Marshal.AllocHGlobal(sizeof(int) * finalPix.Length);

Marshal.Copy(startPix, 0, startPixPtr, startPix.Length);
Marshal.Copy(finalPix, 0, finalPixPtr, finalPix.Length);

FitsReader.FitsReadSubImageFloat(
    fptr,
    cubeDimensions,
    index2,
    startPixPtr,
    finalPixPtr,
    numberDataPoints,
    out fitsDataPtr,
    out status);
```

The relevant code is in `Assets/Scripts/VolumeData/VolumeDataSet.cs`, where `VolumeDataSet` builds `startPix`/`finalPix`, allocates unmanaged arrays, calls `FitsReader.FitsReadSubImageFloat`, logs the FITS error, closes the file on failure, and later stores the returned pointer as `FitsData`.

Maintainability issues in the current shape:

- `VolumeDataSet` knows too much about FITS pixel coordinate construction.
- Unity-facing code allocates unmanaged coordinate arrays just to call the native FITS function.
- FITS one-based indexing leaks into application code.
- Error handling is coupled to `Debug.Log` and `FitsReader.FitsErrorMessage`.
- Memory ownership is unclear at the call site: coordinate buffers are manually allocated and the returned data pointer must later be released with the right native free function.
- The current cleanup guard appears inverted in this path: it checks `if (startPixPtr == IntPtr.Zero)` before freeing, when freeing only makes sense for non-zero pointers.
- The call cannot be tested without the Unity-side loader and the current native wrapper shape.

### After: Target Shape

In the target design, Unity does not call `FitsReadSubImageFloat` directly. The kernel asks the FITS data-format plug-in to read a region through the generic `read_region` operation.

Target flow:

```text
Unity client
  -> server/kernel load-subcube request
    -> data-format capability: read_region(dataset, request)
      -> FITS plug-in
        -> fits_hdu_index validates selected HDU/part
        -> fits_image_reader translates ABI coordinates to CFITSIO coordinates
        -> fits_buffer owns the returned data
        -> fits_error maps CFITSIO status to idv_status
    -> kernel receives idv_buffer_handle + idv_buffer_info
```

Target request shape:

```c
idv_region_request request = {
    .struct_size = sizeof(idv_region_request),
    .part_index = selected_hdu,
    .axis_count = 3,
    .start = { x0, y0, z0 },
    .end = { x1, y1, z1 },
    .output_type = IDV_SCALAR_FLOAT32
};

idv_buffer_handle buffer = NULL;
idv_status status = data_format_api->read_region(dataset, &request, &buffer);
```

The FITS plug-in translates the request internally:

```text
idv_region_request
  0-based inclusive start/end
  format-neutral scalar type
    -> fits_image_reader
      validates dimensionality
      validates selected HDU is an image
      converts to CFITSIO one-based pixel coordinates
      calls CFITSIO
      returns owned idv_buffer_handle
```

### Memory Ownership After Refactor

The caller receives an `idv_buffer_handle`, not a raw unmanaged pointer. The only valid way to release it is through the owning API:

```c
idv_buffer_info info;
idv_status status = idv_get_buffer_info(buffer, &info);

/* use info.data / info.axis_lengths / info.scalar_type */

data_format_api->release_buffer(buffer);
```

This makes ownership explicit:

- The FITS plug-in owns allocation details.
- The kernel/client receives a handle with typed metadata.
- The matching `release_buffer` function is attached to the API that created the buffer.
- CFITSIO allocation details do not leak outside the plug-in.

### Responsibility Movement

| Current responsibility | Current location | Target location |
| --- | --- | --- |
| Build FITS pixel bounds | `VolumeDataSet` | Kernel request builder uses format-neutral `idv_region_request` |
| Translate pixel convention | Mixed into caller/native expectations | `fits_image_reader` |
| Validate selected HDU is readable image data | Caller plus native wrapper | `fits_hdu_index` and `fits_image_reader` |
| Allocate coordinate arrays | Unity/C# caller | Removed from public path |
| Allocate returned data | Native wrapper | `fits_buffer` |
| Free returned data | Caller must remember correct free function | `release_buffer` on owning API |
| Map CFITSIO errors | `FitsReader` / Unity log path | `fits_error` into `idv_status` and `idv_error_info` |

### Why This Is Better

This refactor does not change the underlying FITS capability. It changes the boundary and ownership model.

The concrete benefits are:

- `VolumeDataSet` no longer needs FITS-specific coordinate and memory handling.
- The FITS plug-in becomes testable without Unity.
- Coordinate convention is documented once at the ABI boundary.
- Memory ownership is tied to handles and release functions.
- CFITSIO remains replaceable behind the `fits_image_reader` adapter.
- The same `read_region` shape can be implemented by TIFF or future volume formats.

## Conformance Test Plan

Conformance tests should prove that a plug-in correctly implements the kernel ABI and its declared capabilities. These tests should run outside Unity so the native plug-ins can be validated in CI without loading a Unity scene.

The test suite should be split into two levels:

- Kernel ABI conformance tests that every plug-in must pass.
- Capability conformance tests for data-format, coordinate-system, and data-operation plug-ins.

### Kernel ABI Conformance

Every native plug-in should pass these tests before it is accepted by the kernel:

- Exports exactly one required entry point: `idv_plugin_entry`.
- Returns an `idv_plugin_manifest_t` with valid `struct_size`, `contract_version`, `plugin_version`, `plugin_id`, lifecycle function pointers, and capability descriptors.
- Provides capability descriptors with known Team 1 v2 capability IDs and correct function-table sizes.
- Rejects incompatible ABI major versions.
- Initialises and shuts down cleanly more than once.
- Rejects unknown or unsupported capability IDs during host binding.
- Does not crash when passed null pointers or invalid handles; it should return `IDV_STATUS_INVALID_ARGUMENT` or `IDV_STATUS_PRECONDITION_FAILED`.
- Reports detailed errors through `idv_error_info_t` and `idv_plugin_last_error`.
- Releases all buffers and handles through the matching release/destroy functions.
- Uses Team 1's buffer-handle lifecycle: every returned `idv_buffer_handle_t` can be queried with `get_buffer_info` and released with the matching `release_buffer`.

### Data-format Plug-in Conformance

These tests apply to FITS, TIFF, VOTable, and any future data-format plug-in. A plug-in may return `IDV_ERR_UNSUPPORTED` for operations that do not apply to its format, but supported operations must behave consistently.

Required tests:

- Open and close a valid dataset.
- Reject a missing, corrupt, or unsupported file with a clear error.
- Report dataset kind, scalar type, axis count, axis lengths, part count, and capability flags.
- Read metadata through `read_header`.
- Read a valid region or table column where supported.
- Reject out-of-bounds region requests.
- Reject unsupported scalar conversions clearly.
- Return owned buffers with correct byte length, scalar type, dimensions, and release behaviour.
- Release buffers repeatedly in valid lifecycle order without leaks or double-free behaviour.

FITS-specific conformance tests:

- Open FITS files with primary HDU only.
- Open FITS files with multiple image/table HDUs.
- Select an HDU beyond HDU 0.
- Read a 3D float cube subregion.
- Read an int16 mask subregion.
- Read FITS table float and string columns.
- Preserve and expose WCS-relevant header cards.
- Translate CFITSIO status failures into `idv_status` and `idv_error_info`.

Property-based FITS read/write tests:

- Generated cube round-trip: for generated small 2D/3D arrays, writing through the FITS plug-in and reading back through the same generic data-format API should preserve shape, scalar type, and values within the documented tolerance.
- Generated subcube round-trip: for generated crop bounds inside a known cube, `read_region` should return exactly the slice implied by the bounds and should not shift axes or transpose data.
- Generated mask round-trip: for generated int16 mask labels, writing a mask/subimage region and reading the same region back should preserve label values and background values.
- Header preservation: for generated required metadata keys, write/read should preserve required values, units, and WCS-relevant cards unless a documented normalisation rule applies.
- HDU isolation: writing to one image/mask HDU should not change unrelated HDUs, table extensions, or primary header metadata.
- Bounds rejection: generated out-of-bounds regions should always return a validation error and should never return partial unchecked data.
- Scalar conversion contract: generated scalar conversion requests should either preserve values within tolerance or return `IDV_ERR_UNSUPPORTED`; silent truncation should be treated as failure.
- Open/close lifecycle: generated sequences of open, read, close, and invalid-after-close operations should never crash and should return deterministic status codes.

TIFF-specific conformance tests:

- Open a single-page TIFF as an image dataset.
- Open a multi-page TIFF as a stack or mixed dataset where supported.
- Read a 2D region.
- Expose TIFF tags through metadata or the TIFF extension capability.
- Return `IDV_ERR_UNSUPPORTED` for table reads unless a TIFF variant explicitly supports them.

VOTable-specific conformance tests:

- Open a valid VOTable XML document.
- Enumerate readable tables.
- Read table schema and typed columns.
- Expose units, UCDs, UTypes, params, and links where present.
- Return `IDV_ERR_UNSUPPORTED` for image-region reads unless the plug-in explicitly maps row ranges to `read_region`.

### Coordinate-system Plug-in Conformance

The WCS/coordinate plug-in should be tested with metadata blocks, not with Unity objects.

Required tests:

- Build a coordinate frame from a valid FITS WCS header.
- Reject metadata that does not contain enough coordinate information.
- Transform pixel/voxel coordinates to world/spectral coordinates.
- Transform world/spectral coordinates back to pixel/voxel coordinates within a documented tolerance.
- Format coordinate values consistently with requested axis formatting.
- Create alternate spectral frames where rest frequency and units are available.
- Return clear errors when spectral conversion requires missing metadata.
- Destroy coordinate frames without leaking AST resources.

Property-based WCS tests:

- Round-trip transform: `pixel -> world -> pixel` should recover the original coordinate within tolerance.
- Monotonic spectral axis: adjacent valid spectral channels should transform consistently according to the axis metadata.
- Normalisation stability: normalising already-normalised coordinates should not produce large changes.

### Data-operation Plug-in Conformance

Operation plug-ins should be tested with synthetic arrays and known expected results. They should not open files.

Statistics tests:

- Compute min, max, mean, and standard deviation for known arrays.
- Ignore or count NaN values according to the documented rule.
- Produce correct histogram bin counts.
- Compute percentile values for small known arrays.
- Extract X/Y/Z profiles from known 3D arrays.
- Compute z-scale for representative image planes.

Downsampling tests:

- Downsample a known 3D float cube using average, max, min, and nearest strategies.
- Downsample a known int16 mask cube using mask-mode strategy.
- Reject invalid crop bounds and zero factors.
- Preserve expected output dimensions and scalar type.

Source-finding tests:

- Identify labelled sources in a synthetic 3D mask.
- Ignore the configured background label.
- Compute bounding boxes for each source.
- Compute source voxel count, centroid, flux sum, and peak value from paired data/mask arrays.
- Generate a spectral profile for a known labelled source.
- Use coordinate context for velocity-derived fields when provided, and return a clear partial-result/error state when it is absent.

### Reference Corpus

The conformance suite should use a small reference corpus committed or downloaded by CI:

- Synthetic FITS cube with known dimensions, values, and WCS header.
- Synthetic FITS mask with labelled sources.
- FITS file with multiple HDUs, including at least one image HDU and one table HDU.
- Public astronomy FITS cube representative of real-world WCS metadata.
- TIFF single image.
- TIFF multi-page stack.
- VOTable with numeric/string columns, units, UCDs, params, and links.

Synthetic files are important because expected answers are known exactly. Public files are important because they catch real-world metadata variation.

### Reference Corpus Proposal

The corpus should be deliberately small enough for CI but broad enough to exercise the plug-in boundaries. The suite should combine local synthetic files, public tutorial files, and at least one real 3D cube source.

Local files already present in this repository:

| File | Role in corpus | Tests covered |
| --- | --- | --- |
| `Data/SampleData/test_volume.fits` | Small local FITS volume fixture | Basic open/close, image dimensions, region reads, scalar conversion, histogram/statistics smoke tests |
| `Data/SampleData/test_catalog.fits` | Local FITS catalog/table-like fixture | HDU/table handling, column reads, metadata extraction |
| `Data/SampleData/test_featureset.xml` | Local VOTable/XML-like fixture | VOTable parser smoke test, feature table import/export compatibility |

Recommended public files:

| Source | Candidate file | Why include it |
| --- | --- | --- |
| Astropy Data Server | `tutorials/FITS-images/HorseHead.fits` | Small public 2D FITS image. Astropy's FITS image tutorial uses it and shows it has a primary image plus a table HDU, which is useful for mixed HDU tests. URL: `http://data.astropy.org/tutorials/FITS-images/HorseHead.fits` |
| Astropy Data Server | `tutorials/FITS-cubes/reduced_TAN_C14.fits` | Public reduced HI FITS cube used by Astropy's FITS cube tutorial. Useful for 3D cube reads and WCS round-trip tests. URL: `http://data.astropy.org/tutorials/FITS-cubes/reduced_TAN_C14.fits` |
| Astropy Data Server | `tutorials/FITS-tables/chandra_events.fits` | Public FITS table/event-list fixture. Useful for binary table column reads and table metadata. URL: `https://data.astropy.org/tutorials/FITS-tables/chandra_events.fits` |
| Astropy Data Server | `photometry/spitzer_example_catalog.xml` | Public VOTable/XML catalog fixture listed by Astropy. Useful for VOTable table/schema/metadata tests. URL: `https://data.astropy.org/photometry/spitzer_example_catalog.xml` |
| HEASARC OGIP samples | OGIP events/images/rates/spectra sample directories | Public standards-oriented FITS examples covering event lists, images, light curves, spectra, and response matrices. Useful as a broader compatibility set. Start page: `https://heasarc.gsfc.nasa.gov/docs/heasarc/ofwg/ofwg_samples.html` |
| ESO MUSE public products | MUSE pipeline-processed 3D data cubes | Real-world 3D FITS science products with two spatial axes and one spectral axis, plus error extensions. Useful for realistic WCS/spectral-axis and multi-extension tests. Start page: `https://www.eso.org/sci/publications/announcements/sciann16035.html` |

Recommended synthetic generated files:

| Fixture | Contents | Expected assertions |
| --- | --- | --- |
| `synthetic_cube_wcs.fits` | Small 4x4x4 or 8x8x8 float32 cube with simple linear WCS header | Exact min/max/mean, exact subcube values, predictable pixel-to-world transform |
| `synthetic_mask_sources.fits` | Small int16 mask cube with two or three labelled sources and background 0 | Exact source count, bounding boxes, voxel counts, centroids |
| `synthetic_multi_hdu.fits` | Primary HDU, image extension, mask extension, binary table extension | HDU selection beyond HDU 0, image/table branch coverage |
| `synthetic_bad_header.fits` | Valid data with missing or malformed WCS keywords | WCS plug-in rejects metadata cleanly without breaking data-format reads |
| `synthetic_roundtrip.fits` | Generated data written through the FITS plug-in and read back | Read/write round-trip and metadata preservation |

Selection rationale:

- Local fixtures keep the fast CI path independent of the network.
- Synthetic fixtures provide exact expected results.
- Astropy public files provide stable, well-known FITS/VOTable examples.
- HEASARC OGIP files add standards-oriented coverage for event lists, images, light curves, and spectra.
- ESO MUSE cubes represent the future compatibility requirement for real integral-field spectroscopic 3D FITS data.

### CI Isolation Strategy

The plug-in conformance suite should run as a native or plain .NET test job, not as Unity play-mode tests.

Recommended CI shape:

```text
build native plug-ins
  -> run ABI loader tests
  -> run data-format conformance tests
  -> run WCS conformance tests
  -> run data-operation conformance tests
  -> publish coverage/leak/diagnostic report
```

Unity integration tests can still exist later, but they should not be the first line of defence for plug-in correctness. The plug-in contract should be testable before rendering, UI, VR input, or scene lifecycle code is involved.

To keep the plug-in tests isolated from Unity:

- Tests should load native plug-in libraries through a small test harness that implements the kernel ABI loader.
- The test harness should provide fake or minimal `idv_kernel_services` for logging, allocation, and error reporting.
- Tests should use local files and generated temporary files, not Unity `Resources`, scenes, prefabs, or `Application.dataPath`.
- Test assertions should operate on ABI handles, buffer metadata, and raw array contents.
- Unity-specific conversion, texture upload, and UI behaviour should be covered separately by Sub-team 3/client integration tests.
- CI should be able to run the conformance suite on a machine without a Unity editor installation.

## Cross-sub-team Dependencies

Sub-team 2 owns the data plumbing, but it cannot define every boundary in isolation. The data plug-in design depends most directly on Sub-team 1 and Sub-team 3.

### Dependency on Sub-team 1: Architecture and Micro-kernel Core

Sub-team 1 owns the kernel boundary, the plug-in ABI, the layer dependency policy, and the integration spine. With `Plugin_ABI_Contract_v2.docx`, Sub-team 2 should now treat Team 1's v2 ABI as the contract to implement against. The ABI sketches in this document are design history and rationale unless they are explicitly restated using Team 1's names.

Sub-team 2 needs these decisions from Sub-team 1:

- Confirmation that `Plugin_ABI_Contract_v2.docx` is the current source of truth and whether the final header will be named `idavie_plugin.h`.
- Clarification of the future base capability for TIFF and VOTable loading. The v2 registry includes `TIFX` and `VOTX` extension IDs but does not yet define base TIFF/VOTable I/O vtables.
- Confirmation of whether `IDV_CAPABILITY_DATA_ANALYSIS` is only a legacy umbrella or may be used as a compatibility alias for combined `STAT`, `DSMP`, and `SRCF`.
- Final `sizeof` / `_Alignof` expectations for exported structs on the supported platform.
- CI architecture rules for preventing Unity/SteamVR dependencies in kernel plug-ins and for running `tests/plugin_conformance/v2`.
- Plug-in packaging and discovery convention: file names, search paths, manifests, signing if required.

Sub-team 2 should deliver these items back to Sub-team 1:

- Implementations or prototypes for `IDV_CAPABILITY_FITS_IO`, `IDV_CAPABILITY_FITS_EXTENSIONS`, `IDV_CAPABILITY_WCS_TRANSFORM`, `IDV_CAPABILITY_STATISTICS`, `IDV_CAPABILITY_DOWNSAMPLING`, and `IDV_CAPABILITY_SOURCE_FINDING`.
- Data-layer feedback on `idv_dataset_info_t`, `idv_open_options_t`, `idv_region_request_t`, `idv_array_view_t`, `idv_buffer_info_t`, and coordinate structs.
- Memory ownership cases that the ABI must support, especially large cube buffers and spectral profiles.
- Error cases specific to data plug-ins, such as unsupported HDU type, malformed WCS, invalid crop bounds, scalar conversion failure, and out-of-bounds reads.
- Conformance-test expectations for plug-in admission.

Open integration questions for Sub-team 1:

- Is `release_buffer` deliberately repeated on each capability API for v2, or should a later minor/major introduce a global buffer-release API?
- Should `idv_header_block` preserve raw key order and comments, or only structured key/value metadata?
- Is `read_header` expected to return raw 80-byte FITS cards only, or should a later shared metadata struct exist for TIFF/VOTable and parsed FITS metadata?
- How should long-running FITS reads participate in cancellation, since `idv_region_request_t` does not currently carry a cancellation token while downsampling and source-finding requests do?
- Are plug-in APIs synchronous for v2, with async/job handles deferred to a later major?

### Dependency on Sub-team 3: Rendering Engine

Sub-team 3 owns volume rendering, 3D texture management, colour mapping, foveated rendering, and the Unity 6 SRP migration. Sub-team 2 must provide data in a shape that the rendering layer can consume without binding rendering code to FITS, CFITSIO, AST, or `DataAnalysis`.

Sub-team 2 needs these decisions from Sub-team 3:

- Supported Unity texture formats for volume data and masks.
- Required scalar types and conversion rules, for example float32 data and int16/uint16 masks.
- Maximum texture dimensions and memory budget assumptions.
- Required axis ordering for texture upload.
- Whether rendering expects tightly packed buffers or can consume strided buffers.
- Whether downsampling should produce renderer-ready buffers or domain-level buffers later converted by a texture manager.
- How partial/streamed subcube loading should be represented to the renderer.
- Whether mask data and image data need different alignment, padding, or normalisation rules.

Sub-team 2 should deliver these items back to Sub-team 3:

- `idv_buffer_info` shape: scalar type, axis count, axis lengths, byte length, and pointer.
- Documented coordinate convention and axis ordering.
- Downsampling output guarantees.
- Mask buffer semantics: label values, background value, and source label range.
- Metadata needed for rendering labels, axes, colour maps, and spectral display.
- Expected error states when data cannot fit rendering constraints.

Open integration questions for Sub-team 3:

- Does the renderer consume raw scientific values, normalised values, or both?
- Where should GPU-oriented conversion happen: data-operation plug-in, kernel service, or rendering texture manager?
- What is the handoff type between server/kernel and Unity client: raw buffer, shared memory, serialized chunk, or transport message?
- How should progressive/streaming cube loading update textures without blocking rendering?
- Does the renderer need WCS-transformed coordinates per voxel, per cursor position, or only on demand?

### Daily Sync Topics

The assignment calls for a daily sync with Sub-team 3 for texture interop. Suggested recurring topics:

- Current agreed buffer format and axis ordering.
- Current max cube/texture budget.
- Downsampling strategy and output dimensions.
- Mask label format and update granularity.
- Subcube/streaming assumptions.
- Any rendering blocker caused by data shape or metadata ambiguity.

## Diagrams

These diagrams are intentionally text-based so they can be version-controlled and refined with the rest of the proposal.

### Component Diagram

```mermaid
flowchart LR
    UnityClient["Unity 6 Client\nRendering, UI, interaction"]
    KernelApi["Server/Kernel API\nclient-server boundary"]
    Kernel["Micro-kernel\nlifecycle, registry, policy"]
    PluginHost["Plug-in Host\nload, verify, dispatch"]

    DataFormat["Data-format Capability"]
    Coordinate["Coordinate-system Capability"]
    DataOps["Data-operation Capability"]

    Fits["FITS Plug-in\nCFITSIO adapter"]
    Tiff["TIFF Plug-in"]
    Votable["VOTable Plug-in"]
    Wcs["WCS/AST Plug-in\nAST adapter"]
    Stats["Statistics Plug-in"]
    Downsample["Downsampling Plug-in"]
    SourceFinding["Source-finding Plug-in"]

    UnityClient --> KernelApi
    KernelApi --> Kernel
    Kernel --> PluginHost

    PluginHost --> DataFormat
    PluginHost --> Coordinate
    PluginHost --> DataOps

    DataFormat --> Fits
    DataFormat --> Tiff
    DataFormat --> Votable

    Coordinate --> Wcs

    DataOps --> Stats
    DataOps --> Downsample
    DataOps --> SourceFinding

    Fits -. exposes metadata .-> Wcs
    Fits -. returns typed buffers .-> Stats
    Fits -. returns typed buffers .-> Downsample
    Fits -. returns masks/data .-> SourceFinding
    Wcs -. coordinate context .-> SourceFinding
```

Key point: the Unity client does not call CFITSIO, AST, `FitsReader`, `AstTool`, or `DataAnalysis` directly. It talks to a service boundary; the kernel uses plug-in capabilities behind that boundary.

### Plug-in Data Flow

```mermaid
flowchart TD
    A["External file or stream\nFITS / TIFF / VOTable"]
    B["Data-format plug-in\nparse format"]
    C["Typed buffer\nidv_buffer_handle"]
    D["Structured metadata\nidv_header_block / idv_dataset_info"]
    E["Coordinate plug-in\nbuild WCS frame"]
    F["Coordinate context\nframe handle / transformed values"]
    G["Data-operation plug-in\nstats/downsample/source finding"]
    H["Derived result\nhistogram, reduced cube, source stats"]
    I["Rendering/client handoff\ntexture upload or UI data"]

    A --> B
    B --> C
    B --> D
    D --> E
    E --> F
    C --> G
    D --> G
    F --> G
    G --> H
    C --> I
    H --> I
    F --> I
```

This diagram shows the intended boundary between format knowledge and algorithmic operations. File-format code produces buffers and metadata. Operation code consumes buffers and metadata. Coordinate code interprets WCS-like metadata and provides coordinate context.

### Sequence Diagram: Load FITS Subcube

```mermaid
sequenceDiagram
    participant Client as Unity Client
    participant Kernel as Kernel Service
    participant Host as Plug-in Host
    participant Fits as FITS Plug-in
    participant Wcs as WCS Plug-in
    participant Ops as Data-operation Plug-in
    participant Render as Rendering Layer

    Client->>Kernel: LoadSubcube(path, selectedHdu, bounds)
    Kernel->>Host: Resolve data-format capability for FITS
    Host-->>Kernel: idv_data_format_api_v1
    Kernel->>Fits: open_dataset(path, options)
    Fits-->>Kernel: idv_dataset_handle
    Kernel->>Fits: get_dataset_info(dataset)
    Fits-->>Kernel: idv_dataset_info
    Kernel->>Fits: read_header(dataset)
    Fits-->>Kernel: idv_header_block
    Kernel->>Host: Resolve coordinate-system capability
    Host-->>Kernel: idv_coordinate_api_v1
    Kernel->>Wcs: create_frame_from_metadata(header, dataset_info)
    Wcs-->>Kernel: idv_coordinate_frame_handle
    Kernel->>Fits: read_region(dataset, region_request)
    Fits-->>Kernel: idv_buffer_handle + idv_buffer_info
    Kernel->>Host: Resolve statistics capability
    Host-->>Kernel: idv_statistics_api_v1
    Kernel->>Ops: compute_basic_stats(array_view)
    Ops-->>Kernel: idv_basic_stats
    Kernel->>Render: Provide buffer metadata and values for texture upload
    Kernel-->>Client: Dataset loaded + metadata + stats
```

The sequence keeps the current runtime intent but changes the ownership boundaries. `VolumeDataSet` no longer builds FITS pixel arrays or directly owns CFITSIO-oriented calls.

### Sequence Diagram: Source Statistics from Mask

```mermaid
sequenceDiagram
    participant Client as Unity Client
    participant Kernel as Kernel Service
    participant Host as Plug-in Host
    participant Fits as FITS Plug-in
    participant Wcs as WCS Plug-in
    participant Source as Source-finding Plug-in

    Client->>Kernel: Load mask and compute source stats
    Kernel->>Fits: read_region(mask dataset, mask bounds)
    Fits-->>Kernel: mask idv_buffer_handle
    Kernel->>Fits: read_region(image dataset, same bounds)
    Fits-->>Kernel: image idv_buffer_handle
    Kernel->>Wcs: create or reuse coordinate frame
    Wcs-->>Kernel: coordinate context
    Kernel->>Source: find_sources(mask array_view, request)
    Source-->>Kernel: source list buffer
    loop each source
        Kernel->>Source: compute_source_stats(image, mask, source, coordinate context)
        Source-->>Kernel: idv_source_stats
    end
    Kernel-->>Client: Source list and source statistics
```

This sequence separates mask/image loading from source statistics. The source-finding plug-in receives arrays and coordinate context; it does not open FITS files or call AST directly.

### Internal FITS Plug-in Diagram

```mermaid
flowchart TD
    PublicAbi["fits_plugin\nkernel ABI + capability table"]
    Session["fits_session\nfile lifecycle"]
    Hdu["fits_hdu_index\nHDU map and selection"]
    Header["fits_header_reader\nmetadata extraction"]
    Image["fits_image_reader\nimage/subcube reads"]
    Table["fits_table_reader\ntable columns"]
    Mask["fits_mask_writer\nmask/subimage writes"]
    Buffer["fits_buffer\nowned output buffers"]
    Error["fits_error\nstatus mapping"]
    Cfitsio["CFITSIO\nexternal library"]

    PublicAbi --> Session
    PublicAbi --> Hdu
    PublicAbi --> Header
    PublicAbi --> Image
    PublicAbi --> Table
    PublicAbi --> Mask
    PublicAbi --> Error

    Image --> Buffer
    Table --> Buffer
    Header --> Buffer

    Session --> Cfitsio
    Hdu --> Cfitsio
    Header --> Cfitsio
    Image --> Cfitsio
    Table --> Cfitsio
    Mask --> Cfitsio
    Error --> Cfitsio
```

This diagram is the proposed Single Responsibility split for `FitsReader`. The modules are internal to one FITS plug-in library; they are not separate deployable plug-ins.

## Refinement Backlog

This draft is now broad enough to support the Sub-team 2 design document. The remaining work is refinement rather than new architectural discovery:

- Update the executable prototype in `refactoring-examples/subteam2/abi-prototype` to implement Team 1's v2 ABI: `idv_plugin_entry`, `idv_plugin_manifest_t`, capability descriptors, signed `idv_status_t`, and handle-first vtable calls.
- Replace earlier proposed ABI names with Team 1 v2 names throughout the final report, especially `IDV_CAPABILITY_FITS_IO`, `IDV_CAPABILITY_WCS_TRANSFORM`, `IDV_CAPABILITY_STATISTICS`, `IDV_CAPABILITY_DOWNSAMPLING`, and `IDV_CAPABILITY_SOURCE_FINDING`.
- Ask Sub-team 1 to clarify the base TIFF/VOTable loading story, because v2 defines `TIFX`/`VOTX` extension IDs but no full TIFF/VOTable I/O vtables.
- Validate `idv_buffer_info_t`, scalar types, axis ordering, buffer ownership, and downsampling outputs with Sub-team 3.
- Replace placeholder C types such as `idv_header_block`, `idv_table_schema`, and local `idv_error_info` sketches with Team 1 v2 shared definitions or clearly mark them as future extensions.
- Convert the Mermaid diagrams into the required final report notation if the team standardises on PlantUML, Mermaid, or draw.io XML.
- Add concrete file names for the reference corpus once the team chooses sample FITS, TIFF, and VOTable files.
- Trim or move superseded ABI samples into an appendix if the final design document has a page limit.
