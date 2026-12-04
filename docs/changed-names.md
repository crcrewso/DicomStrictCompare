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

## Command line

| Program | Was | Now |
|---|---|---|
| DSC.Profiles | `--cutoff` | `--threshold` |
| DSC.Profiles | `--pdd-cutoff` | `--pdd-threshold` |

## In the windows

These break nothing, but a guide or a habit may use the old words.

| Was | Now |
|---|---|
| *Tolerance %*, *Tol %*, *Dose %* | *Dose difference %* |
| *Distance mm* | *DTA mm* |
| *Cutoff %*, *Thr %* | *Threshold %* (the low-dose threshold) |
| The 3D viewer page's *Threshold* | *Hide below* (the address keeps `threshold=`) |
| "cutoff" in the settings line of the scans exports | "threshold" |
