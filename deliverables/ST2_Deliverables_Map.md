# ST2 Deliverables Map and Document Boundaries

**Sub-team:** Apaties IV (Team Beta, Sub-team 2 — Data I/O and FITS/WCS Plug-ins)
**Authors:** Matthew Fitzgerald, Adam Ryan, Dillon Lynch, Micheal McMagh
**Version:** 1.0 | **Date:** 31 May 2026 | **Status:** Living index

---

## 1. Purpose

This is the index for Sub-team 2's deliverable set. It exists to keep **hard boundaries** between documents: every fact has exactly one home (a single source of truth), and every other document reaches it by a one-way link rather than copying it. Read this first to know *which* document to open and *what* it is allowed to contain. It is not itself a deliverable — it is a navigation and anti-duplication aid.

## 2. Deliverable register

**Assignment-derived reference (not itself a deliverable):**

| Artefact | Document | Role |
|---|---|---|
| ST2 assignment extract and working brief | [ST2_Assignment_Extract.md](ST2_Assignment_Extract.md) | Source-of-truth extract for ST2 scope, learning outcomes, SWEBOK context, constraints and deliverable traceability |

| Deliverable | Document | Spec ref | Budget | Status |
|---|---|---|---|---|
| Requirements document | [ST2_Requirements_Document.md](ST2_Requirements_Document.md) | Sec. 9.2(1) | 1–2 pp | Final |
| Sub-team design document | [ST2_Design_Document.md](ST2_Design_Document.md) | Sec. 9.2(2) | 5–10 pp | Final |
| Plug-in design — FitsReader *(appendix)* | [ST2_FitsReader_Plugin_Design.md](ST2_FitsReader_Plugin_Design.md) | Sec. 6.2 | — | Final |
| Plug-in design — AstTool/WCS *(appendix)* | [ST2_AstTool_WCS_Plugin_Design.md](ST2_AstTool_WCS_Plugin_Design.md) | Sec. 6.2 | — | Final |
| Plug-in design — DataAnalysis *(appendix)* | [ST2_DataAnalysis_Plugin_Design.md](ST2_DataAnalysis_Plugin_Design.md) | Sec. 6.2 | — | Final |
| Worked refactoring examples (code + CK deltas) | [../refactoring-examples/subteam2/](../refactoring-examples/subteam2/README.md) | Sec. 9.2(3), Sec. 10.3 | ×2 | In progress |
| C ABI binding header sample | [../refactoring-examples/subteam2/abi-prototype/include/idv_plugin_abi.h](../refactoring-examples/subteam2/abi-prototype/include/idv_plugin_abi.h) | Sec. 6.2 | — | In progress |
| Test strategy | `ST2_Test_Strategy.md` | Sec. 9.2(4) | 2–4 pp | Pending |
| Conformance test plan | `ST2_Conformance_Test_Plan.md` | Sec. 6.2 | — | Pending |
| Kanban snapshot / stand-up notes | (board export / shared file) | Sec. 9.2(5–6) | — | Continuous |

**External, referenced (not owned by ST2):**

| Artefact | Document | Owner |
|---|---|---|
| Plug-in ABI Contract | [Plugin_ABI_Contract_v2.docx](Plugin_ABI_Contract_v2.docx) | ST1 |
| Texture handoff agreement | [SUBTEAM3_TEXTURE_HANDOFF_RESPONSE.md](SUBTEAM3_TEXTURE_HANDOFF_RESPONSE.md) | ST3 |
| Architecture overview (C4 + ADR log) | *team-level (T3)* | ST1 |
| Metrics dashboard / Integration & Metrics report | *team-level (T6/T7)* | Quality Guild |

## 3. Boundary matrix — what each document owns and defers

| Document | Owns (single source of truth) | Does NOT contain → where it lives |
|---|---|---|
| [Requirements](ST2_Requirements_Document.md) | FR groups, NFR drivers + fit criteria, constraints, roadmap, open issues | *How* the design works → [Design](ST2_Design_Document.md); metric numbers → examples/dashboard |
| [Design](ST2_Design_Document.md) | Plug-in decomposition, responsibilities, interfaces, patterns, design rationale/trade-offs, design diagrams | Requirements → [Requirements](ST2_Requirements_Document.md); before/after code + CK deltas → [examples](../refactoring-examples/subteam2/README.md); vtable signatures/enums → [ABI Contract](Plugin_ABI_Contract_v2.docx); system C4/ADRs → ST1 |
| Plug-in appendices | Per-module detail, full ABI binding, per-plug-in traceability | Cross-plug-in narrative → [Design](ST2_Design_Document.md) |
| [Worked examples](../refactoring-examples/subteam2/README.md) | Before/after UML, dependency graphs, **CK metric deltas**, the actual code transformation, per-example SOLID/GRASP audit | Design rationale → [Design](ST2_Design_Document.md) |
| Test strategy / conformance plan | Coverage targets, mocking, dependency isolation, corpus, conformance categories | Design → [Design](ST2_Design_Document.md) |
| [Assignment extract](ST2_Assignment_Extract.md) | Assignment-derived ST2 scope, constraints, LO/SWEBOK context, deliverable checklist | Detailed requirements → [Requirements](ST2_Requirements_Document.md); design decisions → [Design](ST2_Design_Document.md); ABI specifics → [ABI Contract](Plugin_ABI_Contract_v2.docx) |
| [ABI Contract](Plugin_ABI_Contract_v2.docx) *(ST1)* | C vtable signatures, `idv_status_t` enum, struct layouts, ownership/threading/error models | ST2 application of the model → [Design](ST2_Design_Document.md) Sec. 6 |

## 4. Reference direction (one-way only)

Requirements is upstream; nothing it depends on points back down into design. Design references requirements, the contract, and the worked examples. Worked examples and appendices are referenced *by* design, never the reverse.

```mermaid
flowchart LR
    REQ[Requirements] --> DES[Design]
    ABI[(ABI Contract — ST1)] --> DES
    ST3[(Texture handoff — ST3)] --> DES
    DES --> WE[Worked examples]
    DES --> APP[Plug-in appendices]
    DES --> TST[Test strategy / conformance]
    WE -. CK deltas .-> DASH[(Metrics dashboard — Quality Guild)]
```

If a link would need to point "backwards" (e.g. the requirements document citing a design module), that is a boundary violation — move the fact to its correct home instead.

## 5. Anti-duplication rules

1. **CK metrics** appear only in the worked examples and the Quality Guild dashboard. The design states *targets* by referencing requirement NFR-ANA-1/2; it shows no metric tables.
2. **`idv_status_t` values, struct layouts and vtable signatures** are the [ABI Contract](Plugin_ABI_Contract_v2.docx)'s. No ST2 document restates the enum; documents that drift from the contract are corrected toward the contract.
3. **Functional/non-functional requirements** are stated once, in [Requirements](ST2_Requirements_Document.md). Other documents cite IDs (FR-*, NFR-*).
4. **Texture/packing guarantees** (Z-major, tightly packed, RFloat/RHalf/R8, ≤ 2048/axis, ≤ 368 MB) live in the [ST3 handoff](SUBTEAM3_TEXTURE_HANDOFF_RESPONSE.md) and are captured as design decisions D5/D6 in [Design](ST2_Design_Document.md); they are *not* added to the shared `idv_buffer_info_t`.
5. **Open issues** (DEP-08, no-data status code) are tracked once, in [Requirements](ST2_Requirements_Document.md) Sec. 8 and the integration risk register.

## 6. Maintenance

When a fact changes, update its single home and let the links carry it. New deliverables are added to Sec. 2 with a link and a one-line ownership entry in Sec. 3. Status values: *Pending* → *In progress* → *Final*.

---

*Document owner: Sub-team 2 (Apaties IV, Team Beta). This index governs document boundaries for the ST2 deliverable set.*
