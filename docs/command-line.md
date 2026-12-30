# Command line

The window takes options, so a run can be started from a script and checked by its exported CSV. Two tools go further,
DSC.Profiles and DSC.Resample. They aren't in the release file: run them from the source.

All three take `--version`, which prints the version, the build number (the commit's first 7 characters, as GitHub
shows it) and the whole commit, then exits:

```text
DicomStrictCompare 2.0.0, build 1927dde
commit 1927ddee062197ae399aba0a8ff0ec5c1c3de170
```

The same line is on the Settings tab under *About*, and at the foot of every Help page.

## The window

```text
DicomStrictCompare [options]
```

An option the window doesn't know is ignored, so the window still opens. It stays open when a run finishes.

**What a script can't set:**

- **The criteria and the global reference dose.** A scripted run always uses the ones the window starts with; `--gamma` adds
  one more.
- **The scans tabs' criterion,** or anything on Scans vs scans. `--export` is for Doses vs doses only. To script scans, use
  [DSC.Profiles](#dsc-profiles), which sets and exports everything.

The engine, threads, algorithm names and the rest of the Settings tab come from this user's saved settings, which these options don't change. Each exported row
names its criterion, global reference dose and build, so a script can check that nothing changed.

### Doses vs doses

`--reference DIR`
: The reference folder of RT Doses and their RT Plans, sub-folders included.

`--evaluated DIR`
: The folder under test.

`--reference-alias NAME`, `--evaluated-alias NAME`
: Short names for the two sides, used in the results and the export's file name.

`--match uid|label|patient|params`
: How doses pair. `label` (the default): the plan label and beam name under any patient. `patient`: the patient,
  plan label and beam name. `uid`: the plan UID, ignoring Eclipse's save time, and the beam name; only from the command
  line, as the window doesn't offer it. `params` (a preview: the matching is settled, the tooling around it
  unfinished): what each beam delivers, whatever it is called
  ([Matching by beam parameters](#matching-by-beam-parameters)). Two planning systems give the same plans different UIDs, so their folders pair by `label` or `params`.

`--beam-match "SETTINGS"`
: The beam-parameter match's settings, as the *Parameters…* window sets them; it implies `--match params`. `one` or
  `many` for the pairing, `scale-mu` to scale the evaluated dose by reference MU / evaluated MU where they differ, then
  any parameters to change: `-` before one not to use, `!` after one that must match,
  `=` and a tolerance, `~` for the loose choice (names: a trailing number on the evaluated side is ignored; jaws: an
  MLC field may match a jaw field). Each parameter named is set in full, so `mu=2` alone makes MU one that may be
  dropped. The names: `image`, `energy`, `applicator`, `wedge`, `blocks`, `gantry`, `collimator`, `couch`, `jaws`,
  `mlc`, `isocentre`, `depth` (isocentre depth on the CAX), `mu`, `grid`, `algorithm`, `machine`, `plan`, `beam`. For example
  `--beam-match "many; jaws!~, -machine, plan~"`. The window saves the same text with its settings.

`--gamma`
: Adds a 3%/3 mm global gamma criterion, 10% threshold, to the three the window starts with.

`--gpu-float`
: Ticks *Float on the graphics card*, for the graphics-card engine.

`--run`
: With `--reference` and `--evaluated`, runs the comparison as the window opens.

`--export DIR`
: With `--run`, writes the Doses vs doses results into a new folder inside `DIR` when the run finishes: the CSV files and
  the plots (see {doc}`results`).

`--export-plots all|failing|none`
: Which pairs' depth doses `--export` draws. All, unless given. Inplane and crossplane plots are drawn from the window only.

`--show-graphs`
: With `--run`, opens the Graphs tab once the run finishes.

`--curve DepthDose|Crossplane|Inplane|Cylinder|Planes`, `--depth "dmax"|"50 mm"|"100 mm"|"200 mm"|"All depths"`
: The curve and depth the Graphs tab draws.

### Doses vs scans

`--scans DIR`
: Opens the Doses vs scans tab with this folder of PTW `.mcc` scans. With a doses folder too, it runs.

`--doses DIR`
: The doses folder for that tab. Without it, `--reference` is used.

`--doses-alias NAME`, `--scans-alias NAME`
: The two sides' names on that tab: Calculated and Measured unless given.

`--exclude REGEX`
: Scan folders to skip, as DSC.Profiles' `--exclude`.

### 3D viewer

`--viewer REFERENCE EVALUATED`
: Opens these two RT Dose files in the difference viewer, on the *3D viewer* tab (inside Doses vs doses).

### Example

```text
DicomStrictCompare --reference old --evaluated new --reference-alias AAA15 --evaluated-alias AAA18 --match label --run --export results
```

(dsc-profiles)=
## DSC.Profiles

Water-tank scans against calculated doses, from the command line: the same comparison, and the same files, as the
Doses vs scans tab. **Its defaults are looser on the criterion and stricter on the verdict:** 2%/2 mm where the tab starts
at 1%/1 mm, and every point must pass where the tab asks for 95%.

It runs from the source, with the [.NET 10 SDK](https://dotnet.microsoft.com/):

```text
git clone https://github.com/crcrewso/DicomStrictCompare
dotnet run --project DicomStrictCompare/DicomStrictCompare/tools/DSC.Profiles -- <scansDir> <dosesDir> <outputDir> [options]
```

Below, `DSC.Profiles` stands for that `dotnet run` line.

```text
DSC.Profiles <scansDir> <dosesDir> <outputDir> [options]
```

Every PTW `.mcc` scan under `scansDir` is paired with every RT Dose under `dosesDir` whose plan beam is the same field.
The dose is read along the scan's line and the two are compared. An unknown option stops it, with exit code 2.

| Option | Default | Meaning |
|---|---|---|
| `--dose %` | 2 | Dose-difference criterion, % of the reference maximum (of each reference point with `--local`) |
| `--distance mm` | 2 | Distance-to-agreement (DTA) criterion |
| `--test gamma\|strict` | gamma | Gamma (pymedphys' method), or the strict test: dose difference, else agreement within the distance. With distance 0, dose difference only |
| `--reference measured\|calculated` | measured | The curve whose points are evaluated, and whose maximum the percentages are of |
| `--local` | off | Dose difference as a % of each reference point |
| `--threshold %` | 10 | Low-dose threshold: profile points below this % of the reference maximum aren't evaluated |
| `--pdd-threshold %` | 10 | The same, for depth doses |
| `--max-gamma N` | inf | Where the gamma search stops (pymedphys' `max_gamma`) |
| `--interp N` | 10 | Gamma's interpolation fraction (pymedphys' `interp_fraction`) |
| `--session-pdd` | off | Scale each measuring session's curves (same file, detector and beam) by its PDD at dmax, not each curve on its own; with `--depth-shift`, the PDD's shift applies to its profiles ([how](#session-pdd)) |
| `--depth-offsets cp,ce,dp,de` | none | Fixed depth offsets in mm, at most 10 either way, negative toward the surface, for cylindrical chamber photons, electrons, diode photons, electrons (`-1.65,-1.38,0,0`); added to each scan's depth as it is read, as the Settings tab's *Depth offsets* |
| `--depth-shift mm[,step]` | off | Search a depth-dose shift of ± mm, in steps (default 0.1 mm); the best fit by mean squared difference from 5 to 50 mm deep, over points at least 85% of the maximum |
| `--plans REGEX` | all | Only doses whose plan label matches |
| `--exclude REGEX` | none | Skip folders that match (the window's *Skip folders*) |
| `--threads N` | physical cores | Doses loaded at once; fewer if the largest grids wouldn't fit in half the free memory |
| `--doses-alias NAME`, `--scans-alias NAME` | Calculated, Measured | What the two sides are called in the results and plots |
| `--curves` | off | Also write every compared curve, point by point |
| `--stem NAME` | profiles | The output files' names begin with it |
| `--plots` | off | An image of every compared pair, in `<stem>-plots/` |
| `--plots-failing` | off | The same, only for pairs that fail |
| `--plot-format png\|svg` | png | |
| `--plot-size WxH` | 1200x900 | Pixels, at least 100x100 |
| `--header-fixes FILE` | the scans folder's `dsc-header-fixes.json` | Corrections to scan headers |
| `--no-header-fixes` | off | Use the scan files' headers as they are |
| `--keep-ignored` | off | Compare the pairs in the scans folder's `dsc-ignored-pairs.json` too (see {ref}`Leaving out a problematic pair <ignored-pairs>`) |
| `--newest-only` | off | Leave out scans measured again since, and copies ({ref}`Scans measured more than once <repeated-scans>`). Without it they are compared, and marked in the `repeat` column |
| `--metrics default\|all\|NAME,NAME` | default | The profile metrics in the results: `default` is field width, CAX offset, flatness by variance, symmetry by CAX point difference and wedge angle; names are the column stems (see {doc}`results`) |
| `--iec-banding full\|half` | full | The IEC metrics' region: on the full field, as FauxPID's documentation states it, or per half-field, as its code does |
| `--metrics-about cax\|session` | cax | Measured metrics about the nominal CAX, or about each session's field centre (one shift per session and axis) |

A pair passes only when every evaluated point passes; the tool has no pass-rate option. The window's *Pass rate limit %* is 95
by default. It writes `<stem>-results.csv`, `<stem>-unpaired.csv`, `<stem>-settings.txt`, and with `--curves`,
`<stem>-curves.csv` (see {doc}`results`).

## DSC.Resample

Resamples RT Dose grids, to test the comparison on coarser grids.

```text
DSC.Resample survey <file|dir>...
DSC.Resample resample <sourceDir> <destinationDir> [--mm 5] [--parallel 3] [--overwrite]
DSC.Resample verify <sourceDir> <resampledDir> [--sample 12] [--seed 1]
```

`survey`
: One line per RT Dose (`RD*.dcm` under a folder): transfer syntax, grid and voxel encoding.

`resample`
: Every `RD*.dcm` under the source, resampled trilinearly to `--mm` spacing, written under the destination at the same
  relative path. `RP*.dcm` and `*.toml` files are copied beside them. `--parallel` files at once. Files already written
  are skipped unless `--overwrite`, so an interrupted run can be resumed.

`verify`
: A random sample (`--sample`, from `--seed`) of resampled files against their sources. Every node is
  re-interpolated and must agree within the rounding. The fine and coarse grids are also compared at 0.1% with no
  distance, and must fail nowhere.
