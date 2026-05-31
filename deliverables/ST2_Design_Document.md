# ST2 Sub-team Design Document: Data I/O and FITS/WCS Plug-ins

**Sub-team:** Apaties IV (Team Beta, Sub-team 2 — Data I/O and FITS/WCS Plug-ins)
**Authors:** Matthew Fitzgerald, Adam Ryan, Dillon Lynch, Micheal McMagh
**Version:** 1.0 | **Date:** 31 May 2026 | **Status:** Final
**Reference standards:** SWEBOK v4 Ch.3 (Software Design); ISO/IEC 25010:2023 (Maintainability); iDaVIE Plug-in ABI Contract (ST1)

---

## 1. Overview and Scope

This document specifies the **design** of the iDaVIE data plumbing — FITS read/write, WCS coordinate transforms, statistics, downsampling and source-finding — recast from the monolithic `idavie_native` DLL (3,504 LoC of C/C++) into a family of independently loadable micro-kernel plug-ins behind the ST1 kernel ABI. It realises the requirements baseline (see *ST2 Requirements Document*); it states *how* the design meets those requirements, where each unit lives, and why each structural decision was taken.

### 1.1 What this document owns — and what it does not

To keep hard boundaries with the other deliverables, this design document is the single source of truth for **plug-in decomposition, responsibilities, interfaces, design patterns, design rationale/trade-offs, and design-level diagrams** only. Everything else is referenced, never duplicated:

| Concern | Owned by | Referenced here as |
|---|---|---|
| Functional/non-functional requirements, fit criteria | *ST2 Requirements Document* | requirement IDs (FR-*, NFR-*) |
| Before/after code, dependency graphs, **CK metric deltas** | Worked refactoring examples (`/refactoring-examples/subteam2/`) | "see WE-n" |
| Coverage targets, mocking, conformance corpus | *ST2 Test Strategy* / *Conformance Test Plan* | named, not specified |
| C vtable signatures, status enum, struct layouts | ABI Contract (ST1) + ABI header samples | "contract Sec. n" |
| System C4 model, kernel layering, architecture ADRs | ST1 Architecture Overview | "ST1 owns" |
| Baseline/projected metric snapshots | Quality Guild dashboard | — |

## 2. Sub-team Architecture

ST1 owns the system architecture (client–server, micro-kernel, layer policy, the ABI itself). This section covers only **ST2's slice**: how the data plumbing is decomposed into capabilities behind that ABI, and the dependency direction that keeps the domain code engine-independent.

### 2.1 Capability decomposition and the format/operation boundary

The legacy DLL mixed three unrelated concerns. The design splits them along the contract's **data-format vs data-operation** family line (contract Sec. 8.5, Sec. 8.7):

- **Data-format plug-ins** turn an on-disk file into typed data: `FITS_IO` (`0x46495453`) with optional `FITS_EXTENSIONS` (`0x46495458`). Future formats (TIFF, VOTable) join here without touching operations.
- **Coordinate capability** maps pixels to world coordinates: `WCS_TRANSFORM` (`0x57435320`). It is a pure transform service — no file access, no statistics.
- **Data-operation plug-ins** consume in-memory `idv_array_view_t` and return derived results: `STATISTICS` (`0x53544154`), `DOWNSAMPLING` (`0x44534D50`), `SOURCE_FINDING` (`0x53524346`).

```mermaid
flowchart TB
    Host["Unity 6 client / kernel host (C#)"]
    subgraph K["Kernel plug-in ABI (ST1)"]
      direction TB
      subgraph FMT["Data-format plug-ins"]
        FITS["FITS_IO (+FITS_EXTENSIONS)"]
      end
      subgraph CRD["Coordinate capability"]
        WCS["WCS_TRANSFORM"]
      end
      subgraph OPS["Data-operation plug-ins"]
        STAT["STATISTICS"]
        DSMP["DOWNSAMPLING"]
        SRCF["SOURCE_FINDING"]
      end
    end
    CFITSIO[("CFITSIO")]
    AST[("Starlink AST")]
    OMP[("OpenMP")]

    Host -->|vtable calls| FITS & WCS & STAT & DSMP & SRCF
    FITS --> CFITSIO
    WCS --> AST
    STAT --> OMP
    DSMP --> OMP
    SRCF -.injected coord context.-> WCS
```

**Packaging.** The contract is indifferent to whether `STAT`/`DSMP`/`SRCF` ship as one DLL or three (Sec. 8.7). ST2 ships **three separate DLLs** — see decision D1 (Sec. 4.3). The legacy `DATA_ANALYSIS` umbrella ID (`0x44415441`) is retained by ST1 for backward compatibility but is not produced by this design.

### 2.2 Dependency direction (engine independence)

Every dependency points **inward toward the domain or outward only to its own third-party library** — never toward Unity. No ST2 unit links `UnityEngine` or SteamVR (constraint Sec. 4.2.3; NFR-TST-1, NFR-REU-1). The only outward links are the proven native libraries, each confined to a single adapter module (Sec. 4.3 D2). `SOURCE_FINDING` does not link AST at all: it receives an injected coordinate context (D4), so the dependency on `WCS_TRANSFORM` is a runtime, host-mediated one — not a link-time edge — and there are **no cyclic dependencies** between capabilities (constraint Sec. 4.2.2).

## 3. Per-Plug-in Design

Each capability is the facade over a set of single-responsibility modules. The full module-by-module detail lives in the three plug-in design appendices (*ST2_FitsReader_Plugin_Design*, *ST2_AstTool_WCS_Plugin_Design*, *ST2_DataAnalysis_Plugin_Design*); this section gives the design that stands on its own.

### 3.1 FITS_IO / FITS_EXTENSIONS (FitsReader)

The legacy `fits_reader.cpp` (968 LoC) was a god-class: one unit owning parsing, region I/O, header/WCS bridging, table reads, mask writes, memory management and error handling, and it exposed the raw `fitsfile*` across the boundary. The design applies SRP to split it into focused modules behind two vtables:

```mermaid
classDiagram
    class fits_io_vtable { facade: validate + delegate }
    class fits_ext_vtable { facade: HDU enumeration }
    class cfitsio_adapter { sole CFITSIO wrapper }
    class region_reader { chunked/contiguous strategy }
    class header_bridge { WCS card extraction }
    class table_reader
    class mask_writer
    class buffer_pool { handle registry }
    class error_map { CFITSIO to idv_status }
    fits_io_vtable --> region_reader
    fits_io_vtable --> table_reader
    fits_io_vtable --> mask_writer
    fits_io_vtable --> buffer_pool
    fits_ext_vtable --> header_bridge
    region_reader --> cfitsio_adapter
    header_bridge --> cfitsio_adapter
    cfitsio_adapter --> error_map
```

The `fitsfile*` is now confined to `cfitsio_adapter`; callers receive only opaque `idv_fits_file_handle_t` and buffer handles. Sub-region reads (subcube loading, FR-IO) go through `region_reader`, which selects a chunked or contiguous strategy by request size.

### 3.2 WCS_TRANSFORM (AstTool)

`ast_tool.cpp` (477 LoC) leaked `AstFrameSet*` pointers across the ABI and threw C++ exceptions across the DLL boundary (undefined behaviour into the CLR). The design wraps Starlink AST behind `ast_adapter` and exposes only opaque `idv_coordinate_frame_handle_t`. Transforms are **batched** (N points per call) rather than one-per-call, removing per-point P/Invoke overhead in the VR hot path. All AST calls are localised in one module so AST could be swapped for WCSLib by editing only the adapter (Protected Variations).

### 3.3 STATISTICS / DOWNSAMPLING / SOURCE_FINDING (DataAnalysis)

`data_analysis_tool.cpp` (1,051 LoC) combined three orthogonal domains and hard-linked AST. The design separates them into three plug-ins, each a thin facade over its own modules:

- **STATISTICS** — `stats_core`, `histogram`, `percentile`, `profile`, `zscale` (static `cdl_zscale`), `buffer_pool`. Each statistic is co-located with the data structure it owns (GRASP Information Expert).
- **DOWNSAMPLING** — `downsample_core` dispatcher + one module per strategy (`average`/`max`/`min`/`nearest`/`mask`). New strategies are added without editing existing code (OCP).
- **SOURCE_FINDING** — `find_sources`, `source_stats`, `velocity`. Velocity/W20 uses an injected `idv_coordinate_context_t` rather than a direct AST link (D4); with a null context it degrades cleanly to channel-space statistics.

## 4. Design Patterns, Rationale and Trade-offs

### 4.1 Patterns applied (SWEBOK Sec. 4.4)

| Pattern | Where | Design intent |
|---|---|---|
| **Adapter** (GoF) | `cfitsio_adapter`, `ast_adapter` | Confine volatile third-party libraries to one module; satisfy NFR-MFY-2 |
| **Facade** (GoF) | every vtable module | Validate + delegate; internals change without ABI impact |
| **Strategy** (GoF) | `region_reader`, downsampling strategies, mask modes | Open–Closed extension points (NFR-MFY-1) |
| **GRASP Information Expert** | statistics modules | Each statistic owns its data structure → high cohesion |
| **GRASP Protected Variations / Indirection** | adapters, injected coordinate context, vtable boundary | Isolate change; break the AST coupling (D4) |

Concrete before/after applications of these patterns (with CK deltas) are evidenced in the worked refactoring examples (`/refactoring-examples/subteam2/`), not reproduced here.

### 4.2 Design-rule compliance (condensed)

The design satisfies the mandatory constraints (Sec. 4.2) and SWEBOK design principles (Sec. 1.4) at the structural level; the line-by-line SOLID/GRASP audit is performed per worked example.

- **SRP** — three god-classes decomposed into focused modules (Sec. 3); each has one reason to change.
- **OCP** — new downsample strategy, mask mode, or data format adds a module/branch without modifying existing units.
- **ISP** — vtables are narrow (5–11 members per capability), enforced by the contract.
- **DIP / Sec. 4.2.4** — every public boundary is an interface (a vtable) covered by at least one test double; third-party libraries sit behind adapters.
- **No cycles (Sec. 4.2.2)** — capability dependencies form a DAG; the only inter-capability edge is the host-mediated coordinate context.
- **Engine independence (Sec. 4.2.3)** — zero `UnityEngine`/SteamVR links in any unit.

CK target thresholds these splits are designed to meet are recorded as fit criteria NFR-ANA-1/2 in the requirements document; measured deltas live in the worked examples and the Quality Guild dashboard.

### 4.3 Key design decisions and trade-offs

These are *design-level* decisions owned by ST2 (architecture-level decisions and the ABI itself are ST1 ADRs).

- **D1 — Three separate data-operation DLLs, not one.** *Chosen* over a single combined binary. Trade-off: more manifests and load calls, against independent versioning, hot-reload of one operation without restarting VR, and third-party drop-in substitution (e.g. SoFiA-2 as the source finder, FUT-6). The contract permits either (Sec. 8.7); SRP and modifiability win.
- **D2 — Thin adapter over CFITSIO/AST, not a rewrite.** *Chosen* over reimplementing FITS/WCS. Trade-off: retains a third-party dependency, against keeping decades-proven numerics and confining volatility to one module. A full rewrite was rejected as disproportionate risk for a maintainability refactor.
- **D3 — Buffer-handle output model.** *Chosen* over raw `new[]`/`IntPtr` returns. The opaque `idv_buffer_handle_t` + `get_buffer_info`/`release_buffer` pattern (contract Sec. 7.6, preferred in Sec. 9.5) eliminates the legacy `delete[] (void*)` undefined behaviour and gives every output self-describing metadata.
- **D4 — Inject coordinate context into source-finding.** *Chosen* over the legacy direct `astTranN` link. Decouples `SOURCE_FINDING` from AST (DIP), makes it unit-testable with a mock context, and lets it degrade to channel-space when no WCS is available.
- **D5 — Canonical buffer packing kept out of the shared ABI.** Agreed with ST3: buffers handed to rendering are **Z-major (frequency-fastest), tightly packed, contiguous**; this guarantee lives in the ST2↔ST3 capability handoff notes, *not* as a new field on the shared `idv_buffer_info_t` (keeps the ABI stable per ST3's request).
- **D6 — Scalar normalisation is ST2's responsibility.** Agreed with ST3: ST2 normalises non-renderable FITS types (`int16`, `int32`, `double`) to `float`/`half`/`R8` before handoff, so the renderer's shader stays single-type. See Sec. 7.

## 5. Key Sequence — Subcube Load and Statistics

An ST2-internal flow showing how the capabilities and modules collaborate for a representative use case: load a FITS cube, read a subcube, compute its statistics. (The *system-level* "load → subcube → export mask" sequence spanning all sub-teams is owned by ST1 and is not reproduced here.)

```mermaid
sequenceDiagram
    participant H as Host (C#)
    participant FIO as FITS_IO
    participant RR as region_reader
    participant CA as cfitsio_adapter
    participant BP as buffer_pool
    participant ST as STATISTICS
    H->>FIO: open_file(path, options)
    FIO->>CA: open + validate
    CA-->>FIO: idv_fits_file_handle_t
    FIO-->>H: file handle
    H->>FIO: get_dataset_info(file)
    FIO-->>H: dims, scalar_type
    H->>FIO: read_region_f32(file, region)
    FIO->>RR: delegate
    RR->>CA: chunked/contiguous read
    RR->>BP: alloc managed buffer
    RR-->>FIO: voxels (plugin-owned)
    FIO-->>H: float* + count
    H->>ST: compute_basic_stats(array_view)
    ST-->>H: min/max/mean/stddev (+NaN counts)
    H->>FIO: free_image_f32(voxels)
    H->>FIO: close_file(file)
```

## 6. Cross-cutting Design Choices

These follow the contract's models (ST1); only ST2-specific choices are recorded here.

- **Memory ownership** — conforms to the three ownership stamps and free-routine rules (contract Sec. 10). ST2 specific: each plug-in keeps a `buffer_pool` registry so `shutdown` can release every outstanding `@plugin_owned` buffer (Sec. 10.3).
- **Threading** — conforms to the contract classifications (Sec. 11; default `@worker_safe_serialised`). ST2 specific: stateless compute (statistics, transforms, downsampling) is `@worker_safe`; file open/close/write and registry mutation are `@worker_safe_serialised` (per-file mutex; CFITSIO serialised per handle). Long reads, downsampling and source-finding poll the cancellation token (Sec. 11.4).
- **Error handling** — conforms to the contract status model (Sec. 4): every non-OK path returns the authoritative `idv_status_t` code and populates the thread-local `idv_error_info_t`. ST2 specific: `error_map` translates CFITSIO/AST codes; the `category`/`message`/`source_location` fields are filled per contract Sec. 4.2. (The status enum values are the contract's, not restated here.)

## 7. Traceability and Cross-team Design Dependencies

**Traceability.** Each design unit traces to a requirement and a conformance test; the chain is maintained in the requirements document Sec. 9 and the per-plug-in appendices Sec. 13. This document adds no parallel matrix.

**Cross-team dependencies (design-relevant):**

| Dir | Counterpart | Design dependency | Status |
|---|---|---|---|
| ST1 → ST2 | Architecture | Frozen `idavie_plugin.h`, host services, conformance harness | Pending freeze |
| ST1 ↔ ST2 | Architecture | **DEP-08**: cross-plug-in handle passing is undefined (contract Sec. 9.6); WCS frame / coordinate-context handoff needs host mediation | Open (Architecture Guild) |
| ST2 → ST3 | Rendering | Buffers delivered Z-major, tightly packed, in `RFloat`/`RHalf` (volume) or `R8` (mask, labels ≤ 254), ≤ 2048/axis, ≤ 368 MB, renderer-ready (no post-processing) | Agreed (D5, D6) |
| ST2 ↔ ST3 | Rendering | Packing/scalar guarantees live in capability handoff notes, not in shared `idv_buffer_info_t` | Agreed |
| ST2 → Host | Client | C# interop layer replacing `FitsReader.cs`/`AstTool.cs`/`DataAnalysis.cs` | Not started |

Open requirements issues (DEP-08, the no-data status code) are tracked in the requirements document Sec. 8 and the integration risk register.

---

*Document owner: Sub-team 2 (Apaties IV, Team Beta). Review: ST1 Integration Lead, Quality Guild. Appendices: the three ST2 plug-in design documents. SWEBOK v4 Ch.3 (Software Design); ISO/IEC 25010:2023 Sec. 4.2.6.*
