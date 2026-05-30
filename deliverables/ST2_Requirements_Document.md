# ST2 Sub-team Requirements Document: Data I/O and FITS/WCS Plug-ins

**Sub-team:** Apaties IV (Team Beta, Sub-team 2 — Data I/O and FITS/WCS Plug-ins)
**Authors:** Matthew Fitzgerald, Adam Ryan, Dillon Lynch, Micheal McMagh
**Version:** 1.0 | **Date:** 30 May 2026 | **Status:** Final
**Reference standards:** SWEBOK v4 Ch.1 (Software Requirements); ISO/IEC 25010:2023 (Maintainability); iDaVIE Plug-in ABI Contract (ST1)

---

## 1. Purpose and Scope (SWEBOK §1 Fundamentals, §4 Specification)

This document elicits, classifies and prioritises the requirements for the iDaVIE **data plumbing** — FITS read/write, WCS coordinate transforms, statistics, downsampling and source-finding — recast from the monolithic `idavie_native` DLL into independently loadable micro-kernel plug-ins behind ABI Contract. It is the requirements baseline for the three ST2 plug-in design documents (FitsReader, AstTool/WCS, DataAnalysis); it states *what* and *why*, the design docs state *how*.

**Scope boundary (system vs. software requirements, SWEBOK §1.9; derived requirements, §1.10):** architecturally significant *system* requirements (the kernel boundary, layer rule, plug-in ABI) are owned by ST1. This document records the **component-level** requirements ST2 derives from them, plus the maintainability NFRs translated into **testable architectural drivers** (LO2). Rendering, interaction and persistence concerns are out of scope and reach ST2 only as declared interface contracts.

## 2. Stakeholders and Requirement Sources (Elicitation — SWEBOK §2; §2.1 Requirements Sources)

| Stakeholder | Interest | Elicitation source |
|---|---|---|
| iDaVIE maintainer panel | Maintainable, migratable data layer | Published iDaVIE descriptions; README; roadmap |
| Astronomers (MeerKAT/MUSE) | Correct FITS/WCS; large-cube performance | Legacy behaviour; FITS/WCS standards |
| ST1 (Architecture) | ABI conformance; layer rule; no cycles | ABI Contract; Architecture Guild |
| ST3/ST4 (Render/Interaction) | Texture scalar types; downsampled buffers; axis order | Cross-sub-team state contracts |
| Quality Guild | CK/ISO 25010 thresholds met | Assignment §7; CI dashboard |

**Sources of record:** legacy source (`fits_reader.cpp` ~968 LoC, `ast_tool.cpp` 478 LoC, `data_analysis_tool.cpp` ~1050 LoC, `cdl_zscale.cc`); FITS standard, Calabretta & Greisen (2002), Greisen et al. (2006); ISO/IEC 25010:2023; ABI Contract.

## 3. Current-Behaviour Baseline (documented from published descriptions — §6.2 RE)

| Legacy unit | Behaviour today | Maintainability deficiency (as-is) |
|---|---|---|
| FitsReader | Open/read FITS, header/region reads, mask write, table columns | God-class (WMC≈36, LCOM≈0.78); `fitsfile*` leaks across ABI; memory leaks; no thread safety |
| AstTool (WCS) | FITS→AST frames; pixel↔world; spectral; format/distance | WMC≈32, CBO 8; C++ exceptions & raw `AstFrameSet*` cross ABI; single-point O(N) transforms |
| DataAnalysis | Stats, downsampling, source-finding, z-scale | One DLL, 3 unrelated domains (WMC 16); `astTranN` hard-linked; `delete[](void*)` UB; OMP data races |

## 4. Functional Requirements (SWEBOK §1.4 Functional Requirements; §1.2 Categories)

The data layer MUST provide the following capability groups, stated as observable behaviour independent of the realising design (no ABI identifiers or vtable detail here). These groups are the **authoritative** functional baseline; the design documents elaborate each into per-function requirements and conformance tests that trace *back* to the IDs below.

| ID | Functional requirement (behaviour) |
|---|---|
| FR-IO | Read FITS datasets: open/close, query dataset metadata, read header cards, read arbitrary sub-regions (native type and as float32), read table columns, write int16 mask sub-cubes |
| FR-EXT | Multi-extension access: enumerate HDUs, report per-HDU metadata, read raw per-HDU headers (HDU selection beyond HDU 0) |
| FR-WCS | Coordinate transforms: parse FITS WCS into a frame, batch pixel↔world transforms, create/transform spectral & alternate-spectral frames, format coordinates, query/set attributes, compute angular/spectral distance |
| FR-STAT | Statistics: min/max/mean/stddev with NaN handling, histogram, exact percentiles, 1D profile along any axis, IRAF z-scale contrast limits |
| FR-DSMP | Downsampling: crop and downsample 3D volumes with selectable strategies (average/max/min/nearest/mask), cancellation, caller-specified output type |
| FR-SRCF | Source finding: label sources within a mask volume; per-source voxel count, centroid, flux, peak, spectral profile, W20, velocity |
| FR-GEN | Behaviour preservation: every capability reproduces the observable result of its legacy function (corrective refactoring only — no functional regression) |

## 5. Non-Functional Requirements as Testable Architectural Drivers (LO2 core; SWEBOK §1.5 Nonfunctional Requirements, §1.7 Quality of Service Constraints, §4.3 Acceptance Criteria-Based Specification)

Each ISO/IEC 25010:2023 maintainability sub-characteristic is translated into a measurable driver with a fit criterion and a verification method. Thresholds are the assignment §7 CK suite and ISO metric families.

| ID | Sub-char. | Requirement (architectural driver) | Fit criterion (measurable) | Verification |
|---|---|---|---|---|
| NFR-MOD-1 | Modularity | Each capability is an independently loadable plug-in with no shared global state | Loads/unloads in isolation; **0** namespace & assembly cycles | NDepend/DV8; load test |
| NFR-MOD-2 | Modularity | Low inter-module coupling | CBO ≤ 14 domain (per-module ≤ 3 target); fan-in/out bounded | Understand; CK report |
| NFR-REU-1 | Reusability | Domain code depends only on `idavie_plugin.h` (+ one 3rd-party lib) | **Zero** Unity/SteamVR link deps; ABI semver, ABI-stable within major | Link audit; ABI diff |
| NFR-REU-2 | Reusability | Interfaces are narrow (ISP) | Public vtable ≤ 7 members per capability | Header review |
| NFR-ANA-1 | Analysability | Bounded class/method complexity | WMC ≤ 20 domain / ≤ 40 adapters; LCOM ≤ 0.5; RFC ≤ 50 | SonarQube; Understand |
| NFR-ANA-2 | Analysability | Structured, traceable diagnostics | Every error → typed `idv_status_t` + thread-local `idv_error_info_t`; cause traceable in ≤ 2 hops | Code review; error tests |
| NFR-MFY-1 | Modifiability | New data-format/strategy is localised | New sub-format or downsample strategy touches **≤ 1** module | Change-impact (DV8) |
| NFR-MFY-2 | Modifiability | Volatile libs isolated behind adapters | CFITSIO/AST confined to `*_adapter.c`; substitution edits adapter only | Dependency graph |
| NFR-MFY-3 | Modifiability | Forward-compatible ABI | All structs lead with `struct_size`; zero-init unused; static-asserted layout | Conformance tests |
| NFR-TST-1 | Testability | Domain testable without the engine | **0** Unity/SteamVR deps; runs headless via `dlopen`/`LoadLibrary` | CI (no Unity) |
| NFR-TST-2 | Testability | High covered, mockable logic | ≥ 70% domain branch/line (≥ 90% targeted); coordinate context mockable/nullable | Coverage gate |
| NFR-PERF-1 | (Support) | Performance not regressed by refactor | 256³ within 2× raw CFITSIO; stats 1024³ ≤ 2s/4-core; downsample 2048³÷4 ≤ 5s | Google Benchmark |

## 6. Future / Roadmap Requirements Catalogue (assignment §6.2 RE; prioritised per SWEBOK §7.2)

| ID | Requirement | Priority |
|---|---|---|
| FUT-1 | Subcube loading (region request without full-cube read) | Must |
| FUT-2 | HDU selection beyond HDU 0 (`FITS_EXTENSIONS`) | Must |
| FUT-3 | MUSE / NIRSpec / MIRI compatibility (multi-extension, spectral WCS) | Should |
| FUT-4 | Streaming / chunked progressive read | Should |
| FUT-5 | VOTable + TIFF as additional data-format plug-ins | Could |
| FUT-6 | Third-party source-finder (e.g. SoFiA-2) as drop-in plug-in | Could |

## 7. Constraints and Assumptions (SWEBOK §1.6 Technology Constraints)

**Constraints:** (C1) conform to ABI Contract; (C2) no C++ types/exceptions across the ABI; (C3) domain code MUST NOT transitively depend on `UnityEngine`/SteamVR (§4.2.3); (C4) plug-in ABI semantically versioned and ABI-stable within a major version (§4.2.5); (C5) no circular dependencies (fail condition, §4.2.2); (C6) every public API boundary expressed as an interface and covered by at least one test double (§4.2.4). **Assumptions:** ST1 freezes `idavie_plugin.h`, `idv_host_services_t`, buffer model and the conformance harness; cross-plug-in handle passing will be resolved by ST1 (see open issue DEP-08).

## 8. Open Requirements Issues (SWEBOK §3.4 Addressing Conflict in Requirements)

- **DEP-08 (cross-plug-in data dependency):** WCS frame creation and per-source statistics both need data produced by another plug-in, which the contract forbids passing directly (clause §9.6). Resolution — host materialises the bytes, or the contract adds a handle-rehydration step — is owned by the Architecture Guild and tracked in the integration risk register. (Affected functions: `create_frame_from_header`, `compute_source_stats`.)
- **No-data status code:** the contract lacks a distinct status for the "no valid data" (all-NaN) case, which currently degrades to a generic precondition failure; a dedicated code is requested from ST1. (Proposed: `IDV_STATUS_NO_DATA`, minor version bump.)

## 9. Validation and Traceability (SWEBOK §5 Validation, §7.3 Requirements Tracing)

**Validation:** requirements reviewed at the Architecture Guild and Sprint reviews; NFR fit criteria validated by the CI metric dashboard; FRs validated by conformance, round-trip/parity and property-based tests. **Traceability chain (maintained in each design doc §13):** functional requirement group (this doc §4) and ISO 25010 sub-characteristic → NFR driver (this doc §5) → architectural decision/module → per-function FR + vtable function (design doc) → conformance test ID. Design docs reference *up* to this baseline; this document does not depend on them. Requirements are versioned with the document; changes flow through the same review.

---

*Document owner: Sub-team 2 (Apaties IV, Team Beta). Review: ST1 Integration Lead, Quality Guild. SWEBOK v4 Ch.1 (Software Requirements); ISO/IEC 25010:2023 §4.2.6.*
