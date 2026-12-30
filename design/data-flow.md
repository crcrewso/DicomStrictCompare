# Data flow

How doses move through a comparison, from folders to CSV rows. The diagrams are [Mermaid](https://mermaid.js.org),
which GitHub draws in place. **A change to any step shown here updates its diagram in the same commit** (AGENTS.md).

| Section | Pipeline | Starts in |
|---|---|---|
| 1 | Doses vs doses, end to end | `ComparisonRunner.Run` |
| 2 | Reading and comparing the pairs | `BatchComparer.CompareMany` |
| 3 | The strict test | `ComparisonSetup.For`, `PointRules.Evaluate` |
| 4 | Gamma, on the processor and the graphics card | `GammaShell.CompareMany`, `OpenClGamma.ComputeMany` |
| 5 | The engines | `DoseComparers.Create` |
| 6 | Doses vs scans | `ProfileBatch.Run` |
| 7 | Scans vs scans | `ScanSetBatch.Run` |

The 3D viewer has its own note, [difference-viewer.md](difference-viewer.md). **The code says source and target** where the
window and the guide say reference and evaluated. The guide's [comparison page](../docs/comparison.md) gives both tests' formulas.

## 1. Doses vs doses, end to end

`ComparisonRunner.Run` (apps/DSC.Shared), behind the Doses vs doses tab and the program's `--run`.

```mermaid
flowchart TD
    folders["Reference and evaluated folders"] --> read
    read["RTFolderReader.Read, each folder once<br/>recursive, dose headers only, plans whole<br/>dose to plan by SOPInstanceUID"] --> modality
    modality["Every criterion for photons only, or electrons only?<br/>the other modality's doses are left out and counted"] --> match
    match["DoseMatcher.Match<br/>PlanUidAndBeamName: plan UID / beam name<br/>PlanLabelAndBeamName: plan label / beam name (the default)<br/>Identifier: patient / plan label / beam name<br/>BeamParameters: what the beam delivers, no names (a preview)<br/>+ the dose's algorithm: AlgorithmTokens on plan label and beam name,<br/>else the folder's Algorithm box"] --> pairs
    match --> unmatched["Unmatched doses reported, never guessed<br/>ambiguous keys: every reference x evaluated pairing becomes a pair"]
    machine["MachineSettings file: engine, threads, reading<br/>plus the comparison's global reference dose and GPU float (RunSettings)"] --> engine
    pairs["Matched pairs"] --> engine["DoseComparers.Create(ComparerSettings)"]
    engine --> batch["BatchComparer.CompareMany<br/>(diagram 2)"]
    batch --> rows["ResultRow per pair and criterion<br/>live as each pair finishes (PairDone)"]
    match --> checks["HeaderChecks.For, once per pair:<br/>the two files and plans against each other"] --> rows
    rows --> export["DoseExport, into a folder of its own:<br/>results CSV, unpaired CSV, plots by plan and beam"]
```

## 2. Inside `BatchComparer.CompareMany`

Each pair is read once for every criterion. With no read queue, each worker reads its own pair, then compares it.

```mermaid
flowchart TD
    pairs["Pairs and criteria"] --> budget["Thread budget: BatchComparer.Threads<br/>or CpuTopology.PhysicalCores"]
    budget --> atonce["Pairs at once: as many as half the free memory holds,<br/>less one reader and the held pairs with a read queue,<br/>up to the budget (2 for MultiThread and GPU).<br/>A pair is its two grids, plus 13 bytes a source voxel with gamma"]
    atonce --> mode{"Read queue set?"}
    mode -- no --> workers["Workers, each reads then compares<br/>scheduled by the OS"]
    mode -- yes --> readers["QueueThatFits: readers + held + workers within half the free memory;<br/>held trimmed before readers, no queue if fewer than 2 fit beside the workers"] --> channel["Bounded queue, M pairs held"] --> workers
    workers --> load
    subgraph load["Load, once per pair"]
        applies["Criteria that apply to the beam<br/>(AppliesTo: Photon, Electron, Both)"] --> src["Reference grid: DoseGridReader<br/>array from the batch's GridPool"]
        src --> max["ReferenceMaximum<br/>GlobalMax, or CaxMax when the jaws are on axis"]
        max --> tgt{"Evaluated box only,<br/>and no gamma criterion?"}
        tgt -- yes --> part["Partial read: union of the criteria's boxes<br/>plus the edge-check rows; the rest holds 1e300"]
        tgt -- no --> whole["Whole target grid<br/>array from the GridPool, as is a partial read's"]
        part --> scale
        whole --> scale["Paired by beam parameters with different MU:<br/>evaluated dose x reference MU / evaluated MU"]
        scale --> same["Byte-identical? (SkipIdenticalPairs)<br/>a partial read that matches so far reads the rest first"]
    end
    load --> evaluate
    subgraph evaluate["Evaluate"]
        edges["JawEdgeCheck, source and target"] --> identical{"Identical?"}
        identical -- "yes: no engine runs,<br/>every voxel counts as passing" --> counted["Counts per criterion"]
        identical -- no --> dta["Strict criteria together:<br/>comparer.CompareAll (one GPU upload)"]
        dta --> gamma["Gamma criteria together: OpenClGamma.ComputeMany with the OpenCL engine,<br/>else, or when the card can't, GammaShell.CompareMany; one search per distance<br/>(diagram 4)<br/>outcome keeps counts and maximum, values only with KeepGammaValues"]
        gamma --> counted
    end
    evaluate --> pool["Both grids back to the GridPool (WC2)<br/>reused by a later pair of the same size;<br/>kept and lent together stay within pairs at once"]
    pool --> worst{"Pairing of an ambiguous key?"}
    worst -- "yes, held until its last pairing" --> keep["Worst per criterion kept: failure, then % failed,<br/>then failed points; Candidates = pairings"]
    worst -- no --> done
    keep --> done
    done["PairDone: the pair's outcomes, as it finishes (D30)<br/>runner turns them into rows; RowBatcher adds them to the grid every 250 ms"]
    done --> outcomes["ComparisonOutcome per criterion<br/>sorted by key, then criterion"]
    outcomes --> final["Grid replaced by the final rows in this order<br/>(what the CSV holds)"]
```

## 3. One strict comparison

`ComparisonSetup.For`, then `PointRules.Evaluate` at every sample point. These are `HandWrittenComparer`'s rules, in
the same order and in double, so every engine gives its counts exactly.

```mermaid
flowchart TD
    grids["Reference and evaluated grids"] --> region["Overlap region: the larger origin, the smaller end"]
    region --> step["Step: the coarser spacing per axis<br/>trim (default 0) shrinks the region"]
    step --> lattice["Sample lattice over the region"]
    lattice --> box["Threshold box: source voxels at or above threshold,<br/>plus min(1 cm, 2 voxels); points outside are counted, not visited"]
    box --> point["Each sample point"]
    point --> s["Reference dose at the point (trilinear)"]
    s --> thr{"Below threshold x max?"}
    thr -- yes --> below["Not compared"]
    thr -- no --> diff{"Dose difference within tolerance?<br/>global: tolerance x max<br/>local: tolerance x source dose"}
    diff -- yes --> pass["Passed"]
    diff -- no --> usedta{"DTA distance set?"}
    usedta -- no --> fail["Failed"]
    usedta -- yes --> nb["Reference dose at +d and -d along each axis,<br/>where that stays inside the region"]
    nb --> range{"Evaluated dose between the lowest<br/>and highest of those?"}
    range -- yes --> pass
    range -- no --> fail
```

"Max" is the global reference dose from diagram 2. A point with no neighbour inside the region fails.

## 4. Gamma

A port of pymedphys' search: rings of points at growing distances around each reference point ("shells"), reading the
evaluated dose at each. Criteria with the same distance look at the same places, so they share one search.

```mermaid
flowchart TD
    in["A pair's gamma criteria"] --> group["Group by distance, step and cap: one search each<br/>(the card takes at most 8 criteria at a time)"]
    group --> schedule["SearchSchedule: distances from the nearest approach of the two grids<br/>to the cap x DTA, in steps of a tenth of DTA<br/>(the cap is 1.1 in the program's runs)"]
    schedule --> card{"OpenCL engine, and<br/>the card can take the pair?"}
    card -- no --> cpu["GammaShell on the processor, in double,<br/>rows of the grid in parallel"]
    card -- yes --> gpu["OpenClGamma on the card, in single precision,<br/>both doses sent once per pair, work in pieces of about 40 ms"]
    cpu --> point
    gpu --> point
    subgraph point["Each reference point"]
        low{"Below every<br/>criterion's threshold?"} -- yes --> skip["Not analyzed"]
        low -- no --> shell["Next shell: the smallest dose difference on it<br/>gives each open criterion a gamma; the lowest is kept"]
        shell --> stop{"Could a farther shell<br/>still lower it?"}
        stop -- "yes" --> shell
        stop -- "no: the distance alone, or the least difference<br/>the doses around allow, is already as large" --> best["Gamma, or not analyzed<br/>when no shell reached the evaluated grid"]
    end
    best --> near{"On the card, and near 1, or decided by<br/>a sample on the grid's very edge?"}
    near -- yes --> again["Computed again by GammaShell, in double"] --> counts
    near -- no --> counts["Analyzed, passed (gamma 1 or less) and largest gamma, per criterion"]
```

- **Stopping early changes no result.** `DoseSurroundings` (and `nearest` in the card's code) bounds the smallest dose
  difference anywhere still to be searched. `ShellPatches` skips parts of a shell the same way.
- **On the card,** several shells run at a time over the points still searching, and finished points leave the list between.
- **When the card fails** partway, that pair and every later one use the processor, and the run says so.
- **Memory:** buffers and arrays are reused from pair to pair, and a pair's doses leave the card when it's done.
- **The scans tabs** use the plain search along the line (`GammaShell.Compute` in 1D).

## 5. The engines

```mermaid
flowchart LR
    settings["ComparerSettings<br/>Kind, Threads, Precision, UseThresholdBox, Device"] --> create["DoseComparers.Create"]
    create --> hw["HandWritten<br/>every point, one thread: the original"]
    create --> st["SingleThread<br/>threshold box, one thread"]
    create --> mt["MultiThread<br/>threshold box, Threads lines at once<br/>scheduled by the OS"]
    create --> gpu["OpenCL<br/>GpuUpload: the box only, once per pair<br/>double by default"]
    topo["CpuTopology: physical cores with an L3,<br/>no SMT siblings, capped at ProcessorCount"] -. default Threads .-> mt
    topo -. default budget .-> st
    hw === rule["Every engine must give HandWritten's counts exactly in double<br/>(DoseComparerEquivalenceTests)"]
```

**HandWritten is the original, validated by hand and kept easy to understand first.** Every strict test traces back to it: the
other engines through `DoseComparerEquivalenceTests`, the scans' one-dimensional rule through
`ComparisonRulesTests`. It's the default, and a user can always choose it to check a result.

An engine is for the strict test. Gamma follows it only this far: OpenCL runs gamma on the card, and the other three on
the processor (diagram 4).

Float on the GPU engines is a user's choice and may differ from the reference on a few points in millions.

## 6. Doses vs scans

`ProfileBatch.Run` (DSC.Library/Profiles), behind the Doses vs scans tab and `tools/DSC.Profiles`.

```mermaid
flowchart TD
    scans["Scans folder: every *.mcc, recursive<br/>MCCParser, MCCMeasurementMapper: a Profile per scan"] --> fixes
    fixes["ScanHeaderFixes (dsc-header-fixes.json in the scans folder, or --header-fixes):<br/>a person's corrections to energy, FFF, field and its centre, SSD, depth, wedge,<br/>applied as if the header had said them; the scan keeps what the file said"] --> offsets
    offsets["DepthOffsets, when set: a fixed offset by detector type and modality"] --> session
    session["Per measuring session, from every scan: its PDD's dmax (for Scale by session PDD),<br/>its field centre, and its depth dose for wedge angles"] --> check
    check["ScanHeaderCheck: the curve against its own header<br/>(field between the penumbrae within 15%; a photon field called open<br/>level within 3%); a flag carried on the scan's rows, nothing else changes"] --> pair
    doses["Doses folder: RTFolderReader, headers only<br/>optional plan-label filter"] --> pair
    pair["ScanDoseMatching.Match<br/>field on the tank axes (jaws turned by the collimator, or the applicator),<br/>energy, FFF, EDW angle and IN/OUT, SSD if the plan has one<br/>then the finest grid of each algorithm (ChooseFinest)"] --> unpaired["Unpaired scans, with the closest miss"]
    pair --> group["Pairs grouped by dose; doses at once:<br/>physical cores, capped by half the free memory"]
    group --> load["DoseGridReader.Read, once per dose;<br/>only the voxels round each scan's line are kept"]
    load --> frame["PhantomFrame.For: axis = isocentre x, z;<br/>surface = entry point, else plan SSD, else scan SSD, else the dose;<br/>the dose's surface checked against it"]
    frame --> sample["DoseLineSampler: the dose at the scan's positions<br/>(trilinear, as the engine); outside the grid dropped and counted"]
    sample --> shift{"Depth dose and<br/>a shift search?"}
    shift -- yes --> best["Read the dose at depth + s, best fit from 5 to 50 mm deep,<br/>points above 85% of the maximum"] --> norm
    shift -- no --> norm["Normalize both: depth dose to max;<br/>profile to CAX, or max when CAX &lt; 80% of max;<br/>or by the session's PDD, when set"]
    norm --> test{"Test"}
    test -- gamma --> gamma["GammaShell in 1D: reference points;<br/>evaluated side on an even grid (dose nodes, or the scan interpolated)"]
    test -- strict --> strict["HandWrittenComparer's rule along the line:<br/>dose difference, else the reference's range at +-distance"]
    gamma --> extra
    strict --> extra["Constancy over the central 80% of the reference field;<br/>FauxPID metrics or depth-dose metrics, both sides"]
    extra --> csv["ProfileBatchReport: results, unpaired, curves and settings files"]
    extra --> figure["DSC.Plots.ProfilePlot: curves above, gamma or dose difference per point below"]
    figure --> files["ProfilePlotExport (--plots / --plots-failing):<br/>one PNG or SVG per pair, named in the results' plot column"]
    csv --> cli["DSC.Profiles"]
    files --> cli
    csv --> tab["Doses vs scans tab: its own doses and scans folders;<br/>rows filtered, the chosen pair's figure on screen;<br/>Save plot, Save plots of listed pairs, Export results"]
    files --> tab
```

**A changed criterion needs no new run.** Each row keeps the dose voxels it used, so `ProfileBatch.Rescore` compares again
without reading a file.

The Doses vs scans tab (`ScanRows`, `ScanComparisonViewModel`) runs `ProfileBatch.Run` as `DSC.Profiles` does. It writes the same files through the same `ProfileBatchReport` and `ProfilePlotExport`, so a row on
screen, its plot file and its CSV line share a number. What the tab shows and what it saves are one figure, drawn by
`ProfilePlot`. After a run, the tab hands the freed grids back to the system (`ScanRows.ReleaseGrids`).

Pairing trusts the scan's header, so `ScanHeaderCheck` checks the header against the curve first (2026-11-17, after the
TrueBeamA "low res wedges" scans, whose headers all say open 10 x 10). A scan that disagrees is still paired and compared
as its header says; the disagreement goes into the results' `header_check` column, the unpaired file, the tab's Header
column ("check"; "fixed" for a scan with a header fix) and its "Header disagrees" and "Header fixed" filters. A person corrects a wrong header with a header fix (`ScanHeaderFixes`, the
tab's *Fix scan header...*), kept beside the scans and applied before the check, so a right fix clears the flag.

## 7. Scans vs scans

`ScanSetBatch.Run` (DSC.Library/Profiles), behind the Scans vs scans tab. In the code, set A is the reference and set B the
evaluated.

```mermaid
flowchart TD
    a["Reference scans folder"] --> read
    b["Evaluated scans folder"] --> read
    read["Each folder: every *.mcc, its own header fixes,<br/>then depth offsets, for depth doses only"] --> key
    key["PairKey: beam (modality, energy, FFF, field, SSD, angles, wedge)<br/>and curve (type, depth, off-axis position, angle);<br/>IN or OUT for a profile along a wedge"] --> pair
    pair["Every reference scan with every evaluated scan of the same key;<br/>more than one candidate: each is a row"] --> unpaired["Unpaired scans of either set,<br/>with what the nearest beam differs in"]
    pair --> shift["Depth dose with a shift search: evaluated read at depth + s, best fit kept"]
    shift --> overlap["Only where both curves have points"]
    overlap --> norm["Normalize both the same way:<br/>depth dose to max; profile to CAX, or both to max"]
    norm --> test["Gamma in 1D (evaluated on an even grid) or the strict rule along the line"]
    test --> extra["Constancy, metrics and wedge angles for each side,<br/>each about its own session's field centre"]
    key --> check["ScanHeaderCheck, each scan"] --> rows
    extra --> rows["ScanSetPairRow, sorted by file and scan number"]
    rows --> tab["Scans vs scans tab: table, the chosen pair's figure, export"]
```

Which cores all of these use: [core-selection.md](core-selection.md).
