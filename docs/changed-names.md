# Changed names

DSC's wording is being aligned with the AAPM and IAEA reports (TG-218, TG-142, MPPG 5.b, TRS-398 and others). Where a
name in an export or on the command line changes, a spreadsheet, script or batch file that uses the old name stops
working. Nothing is kept under its old name. This page lists every such change since the 2.0 beta builds, and what
to use now.

## Exports

| File | Was | Now |
|---|---|---|
| Doses vs doses results CSV | `TolerancePercent` | `DoseDifferencePercent` |
| Doses vs doses results CSV | `DistanceMm` | `DtaMm` |
| Doses vs doses results CSV | `MaximumUsed` (`NormalizationDoseUsed` in 2.0 builds of 2026-12-04) | `GlobalReferenceDoseUsed` |
| Doses vs doses results CSV | `MaximumDose` (`NormalizationDose` in 2.0 builds of 2026-12-04) | `GlobalReferenceDose` |
| Doses vs doses results CSV | `GlobalReferenceDoseUsed` cells `CAX maximum, 3 × 3 average`, `arc: 3 × 3 average about the isocentre`, `volume maximum`, `CAX not used (reason); volume maximum` | `CAX maximum`, `Isocentre (arc)`, `Volume maximum`, `Volume maximum: reason` |
| Doses vs doses results CSV | `SourceAlias`, `TargetAlias` | `ReferenceAlias`, `EvaluatedAlias` |
| Doses vs doses results CSV | `SourceFile`, `TargetFile` | `ReferenceFile`, `EvaluatedFile` |
| Doses vs doses results CSV | `SourceMU`, `TargetMU` | `ReferenceMU`, `EvaluatedMU` |
| Doses vs doses results CSV | `SourcePlan`, `TargetPlan` | `ReferencePlan`, `EvaluatedPlan` |
| Doses vs doses results CSV | `EdgeCheck` cells `source:`, `target:` | `reference:`, `evaluated:` |
| Doses vs doses | `<stem>-unmatched.csv` | `<stem>-unpaired.csv` |
| Doses vs doses unpaired CSV | `Side` values `source`, `target` | `reference`, `evaluated` |
| Doses vs doses results CSV | `Compared` | `Evaluated` |
| Doses vs doses results CSV | `PercentFailed` (% of points that failed) | `PassRatePercent` (% that passed: 100 less the old value) |
| Doses vs scans `<stem>-results.csv` | `analysed`, `pass_rate` | `evaluated`, `pass_rate_percent` |
| Scans vs scans results CSV | `Analysed` | `Evaluated` |
| Doses vs scans `<stem>-results.csv` | `d100_*`, `d200_*` | `pdd_10cm_*`, `pdd_20cm_*` |
| Scans vs scans results CSV | `{alias} chamber` | `{alias} detector` |
| Scans vs scans results CSV | `D100%`, `D200%` groups | `PDD(10 cm) %`, `PDD(20 cm) %` |
| Doses vs scans `<stem>-results.csv` | `field_size_*` | `field_width_to_sample_*` |
| Scans vs scans results CSV | `field size mm` | `field width to sample mm` |
| Doses vs doses results CSV | `Failure` | `Error` |
| Doses vs doses results CSV | `Algorithm`, values `dta` and `gamma` | `Test`, values `strict` and `gamma` |
| Doses vs scans `<stem>-results.csv` | `scan_slope_percent` | `scan_asymmetry_percent` (a left-right asymmetry of mean doses, not a slope) |
| Doses vs scans `<stem>-results.csv` | `failure` | `error` |
| Scans vs scans results CSV | `Failure` | `Error` |
| Doses vs scans `<stem>-curves.csv` | `measured`, `calculated` (fractions, 1 = 100%) | `measured_percent`, `calculated_percent` (100 times the old value) |
| Doses vs scans `<stem>-results.csv` | `session_factor` in cGy per reading unit | `session_factor` in Gy per reading unit (the old value divided by 100) |
| Every CSV | UTF-8 | UTF-8 with a byte-order mark, for Excel. A script that reads it as plain UTF-8 finds the mark in the first column's name; in Python, use `encoding="utf-8-sig"` |
| Doses vs scans `<stem>-results.csv` | `normalisation` | `normalization` |
| Scans vs scans results CSV | `Normalisation` | `Normalization` |
| Scans vs scans results CSV | `Criterion` cells, `Gamma 1%/1 mm, A reference, ...` | `Gamma 1%/1 mm/10%, global, A reference, ...` |
| Settings lines (`<stem>-settings.txt`, export headers) | `2%/2 mm gamma, measured reference, cutoff 10% profile / 10% depth dose` | `Gamma 2%/2 mm/10%, global, measured reference` (the depth-dose threshold added only when it differs) |
| Doses vs scans export | `profiles-results.csv`, `-unpaired.csv`, `-settings.txt` and `profiles-plots/`, straight into the folder | `<doses alias>-vs-<scans alias>-<time>Z/`, its files named the same, plots in `plots/<energy>/`. DSC.Profiles' files are unchanged |
| Scans vs scans export | `scans-results.csv`, `scans-unpaired.csv` and `scans-plots/`, straight into the folder | `<reference alias>-vs-<evaluated alias>-<time>Z/`, its files named the same, plots in `plots/<energy>/` |
| Scans vs scans results CSV | `A …`, `B …`, `B - A …` headings, with the aliases unchanged | `Reference …`, `Evaluated …`, `Evaluated - Reference …` |
| Doses vs scans `<stem>-results.csv` | (none) | `doses_alias`, `scans_alias`, after `row` |
| The scans tabs' unpaired CSVs | Field sizes in cm (`6 MV 30 x 30 cm`) | mm (`6 MV 300 x 300 mm`), in the figures' titles too |
| Doses vs scans `<stem>-results.csv` | `grid_mm` cells, `5/5/5`, which Excel read as a date | `5 x 5 x 5` |
| Doses vs doses results CSV | `GlobalReferenceDoseUsed` cells named only the X jaws when both pairs were off centre | `Volume maximum: X jaws -30, 70 mm off centre; Y jaws -20, 80 mm off centre` |
| Both scans results CSVs | `region_notes` (`Region notes`) cells, `the curve ends before ...` | `the reference curve ends before ...`, `the evaluated curve ends before ...` or `both curves end before ...` |

## Command line

| Program | Was | Now |
|---|---|---|
| The window | `--depth "5 cm"`, `"10 cm"`, `"20 cm"` | `--depth "50 mm"`, `"100 mm"`, `"200 mm"` |
| The window | `--export DIR` writes `DIR/<name>.csv` | It writes `DIR/<name>/<name>.csv`, with plots beside it |
| The window | `--source`, `--target` | `--reference`, `--evaluated` |
| The window | `--source-alias`, `--target-alias` | `--reference-alias`, `--evaluated-alias` |
| DSC.Profiles | `--metrics aapm` | `--metrics default` |
| DSC.Profiles | `--cutoff` | `--threshold` |
| DSC.Profiles | `--pdd-cutoff` | `--pdd-threshold` |

## In the window

These break nothing, but a guide or a habit may use the old words.

| Was | Now |
|---|---|
| *Tolerance %*, *Tol %*, *Dose %* | *Dose difference %* |
| The scans tabs' *Table*: *Beside* (2026-12-21) | *Left* (also *Above*, *Right*, *Below*); a saved *Beside* opens as *Left* |
| *Distance mm* | *DTA mm* |
| *Cutoff %*, *Thr %* | *Threshold %* (the low-dose threshold) |
| The 3D viewer page's *Threshold* | *Hide below* (the address keeps `threshold=`) |
| "cutoff" in the settings line of the scans exports | "threshold" |
| Criteria written `3% / 2 mm / 10% global gamma`, `gamma 3 % / 2 mm`, `Gamma 1%/1 mm` | One form everywhere: `Gamma 3%/2 mm/10%, global`, `Strict 3%/2 mm/10%, local` |
| A space before "%" (`3 %`) | None (`3%`) |
| *Global* and *Local* tick boxes | *% of*: *Global reference dose* or *Each point (local)*, the same on every tab |
| *Max*: *Global maximum*, *CAX maximum* (*Normalization dose* in 2.0 builds of 2026-12-04) | *Global reference dose*: *Volume maximum*, *CAX maximum (arcs: isocentre)* (*Central-axis maximum (3 × 3 mean)* in 2.0 builds to 2026-12-30) |
| *Max used* column (*Norm. dose* in 2.0 builds of 2026-12-04) | *Global ref. dose*; nothing is rescaled, it only sets what 100% is |
| *Source (reference)* and *Target* (folders, viewer doses, aliases) | *Reference* and *Evaluated*, TG-218's words |
| *Flatness by ratio (IEC 60976)*, *Symmetry by point ratio (IEC 60976)* | *… (IEC)*: taken from FauxPID, not from the standard |
| "IEC banding full field (IEC 60976)" in the settings line of the scans exports | "IEC banding full field (FauxPID's documentation)" |
| *Src MU*, *Tgt MU* | *Ref. MU*, *Eval. MU* |
| *Target box only* | *Evaluated box only* |
| *Compared* and *% failed* columns (Doses vs doses) | *Evaluated* and *Pass %* (the pass rate, as on the scans tabs) |
| *Pass rate %*, the setting on the scans tabs | *Pass rate limit %* (the result stays *Pass %*) |
| "tested", "analysed" points | "evaluated" points |
| *Chamber* column and filter | *Detector* (chambers, diodes and arrays alike) |
| *Scanned* column (the scans tabs) | *Scan direction*; when two scans differ, `reference depth up, evaluated surface down` instead of `A …, B …` |
| *D100*, *D200* in the figures' box | *PDD(10 cm)*, *PDD(20 cm)*; the settings line's D20/D10 is *PDD20,10* |
| *Dmax* in the Graphs depth list and `--depth "Dmax"` | *dmax* (a depth, lower case as the reports write it) |
| The AAPM-style metric set | The default set (only its flatness is an AAPM formula, TG-45's) |
| *Field size (FauxPID, to the sample)*, *Field width (interpolated)* | *Field width, to the sample (FauxPID)*, *Field width (FWHM)* |
| A figure's "Dose (% of max)" axis with *Scale by session PDD* | "Dose (% of PDD max)": 100% is the session's PDD at dmax |
| Engine: *Reference: every point, one thread* | *Hand-written original (slow, for checking)* |
| Engine: *CPU, one thread* | *Processor, one thread per pair* |
| Engine: *CPU, several threads* | *Processor, several threads per pair* |
| Engine: *Graphics card (OpenCL)* | *Graphics card* (settings.json keeps `HandWritten`, `SingleThread`, `MultiThread` and `OpenCl`) |
| *Failure* column | *Error* (a pair that couldn't be compared; *Failed* counts points) |
| *Applies to: Both*, *Photon*, *Electron* | *Photons and electrons*, *Photons*, *Electrons* |
| Field sizes and Graphs depths in cm (*10 x 10 cm*, *5 cm*) | mm (*100 x 100 mm*, *50 mm*), as everywhere else |
| British -ise spelling (*normalised*, *analysed*) | IAEA's -ize (*normalized*, *analyzed*), with *isocentre* and *colour* kept |
| Graphs axes "Crossplane x from the axis", "Inplane z from the axis" | "Crossplane position", "Inplane position" (the 3D viewer's x, y, z are the beam's frame) |
| 3D viewer page: "Reference … Gy, source max" | "Global reference dose … Gy, volume maximum"; a click's dose is "% of volume maximum" |
| *Export results (CSV)* on every tab, and `--export DIR`: files straight into the folder | *Export results*: a new folder for each export inside it. Doses vs doses adds plots (`--export-plots none` for the CSV files alone) |
| Scans vs scans *Set A*, *Set B* and *Reference set* | *Reference* and *Evaluated*, as on Doses vs doses. For the other way round, swap the folders |
| *Save plots of listed pairs*: images straight into the folder | Into a new folder inside it, filed by energy |
| Doses vs doses *Unmatched* tab, and "unmatched" in the status line | *Unpaired* and "unpaired", as on the scans tabs |
