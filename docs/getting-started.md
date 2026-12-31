# Getting started

## Download

Each [release](https://github.com/crcrewso/DicomStrictCompare/releases) has one file per operating system: `DSC-v2-Beta.exe` for Windows and `DSC-v2-Beta.AppImage` for Linux.
Nothing is installed: put the file where you like and run it.

The licences of what the programs carry are published beside them: `LICENSE.txt` (DicomStrictCompare's own, the
PolyForm Shield License 1.0.0), `LICENSE-AGPL-FALLBACK.md` and `LICENSE-AGPL-3.0.txt` (its fallback to the AGPL),
`THIRD-PARTY-NOTICES.md` and `THIRD-PARTY-LICENSES.txt`.

**Check the download** against `SHA256SUMS.txt`, published beside the files:

- Windows (PowerShell): `Get-FileHash .\DSC-v2-Beta.exe`, and compare the *Hash* it prints with the file's line in
  `SHA256SUMS.txt` (upper or lower case doesn't matter)
- Linux: `sha256sum -c SHA256SUMS.txt --ignore-missing`

GitHub also records where each file was built: `gh attestation verify <file> --repo crcrewso/DicomStrictCompare`.

### Windows

- **Windows 10 or 11, 64-bit.**
- **The difference viewer** uses WebView2, which Windows 10 and 11 already have.
- **The graphics-card engine** uses OpenCL, which comes with the graphics driver.
- **The exe isn't signed yet,** so Windows may show *Windows protected your PC*. Check the checksum, then choose
  *More info*, *Run anyway*.

### Linux

- **x86-64,** with GTK 3.
- **The difference viewer** needs WebKitGTK (for example `libwebkit2gtk-4.0` or `-4.1`, from the distribution).
- **The graphics-card engine** needs the vendor's OpenCL package, for example `intel-opencl-icd`.
- **Make the file runnable:** `chmod +x DSC-v2-Beta.AppImage`, then run it.
- **If it won't start for want of FUSE,** run it with `--appimage-extract-and-run`.

### Help

*Help (F1)*, at the top right of every tab, or F1 where the system passes it on, opens this guide in your browser at the part for the tab
you're on. It's carried inside the program and served from your own computer, so it works offline.

### Where it keeps things

| | Windows | Linux |
|---|---|---|
| **Settings** | `%APPDATA%\DicomStrictCompare\settings.json` | `~/.config/DicomStrictCompare/settings.json` |
| **Logs** | `%LOCALAPPDATA%\DicomStrictCompare\logs` | `~/.local/share/DicomStrictCompare/logs` |
| **The viewer's browser data** | `%LOCALAPPDATA%\DicomStrictCompare\viewer` | `~/.local/share/DicomStrictCompare/viewer` |

Nothing is written beside the program, so it runs from a read-only folder or a network share.

Every version of DSC uses the same settings file, wherever the program is. A version leaves alone any setting it doesn't know, and
uses the default for a value it can't read. A settings file that can't be read at all is kept as `settings.json.unreadable`
when the settings are next saved.

### When something goes wrong

DSC writes a log each time it's started, and keeps the last 20. *Settings, About, Open log folder* shows them. Each has the
build, the computer, every run's settings and steps, and the details of anything that failed, or that closed DSC. Send the
newest with a [problem report](https://github.com/crcrewso/DicomStrictCompare/issues). An export takes a copy of its own run's log.

- **File and folder names are left out,** since they often hold a patient's name or number. The *Log* tab on Doses vs doses
  has them, so look there for which file it was. Text quoted from a scan file that can't be read is left out too: the
  window's *Unpaired* list shows it.
- **A log that doesn't end with *Closed*** is from a DSC that crashed or was stopped.
- DSC sends nothing by itself.

### Which files are loaded

A light and a name show each file DSC reads by itself: `settings.json` at the top right of every tab, and the scans folders'
`dsc-header-fixes.json` beside the *Fix scan header…* buttons, as soon as the folder is chosen. Hover over it for the whole path.

| Light | Meaning |
|---|---|
| Green | Loaded, or just saved |
| Amber | Loaded, but something in it wasn't used |
| Red | Couldn't be read, or saved |
| Grey | There is no such file |

Pairs you chose to leave out are read from `dsc-ignored-pairs.json` in the same folder. It has no light; the status line counts
them (see {ref}`Leaving out a problematic pair <ignored-pairs>`).

## Limits

DSC compares doses point by point: two calculated doses, a dose and water-tank scans, or two sets of scans. Check these before
relying on a result:

- **Doses are absolute, and calculated head first supine.** Relative doses haven't been tested. The 3D viewer and the
  scans tabs refuse any other position.
- **It's made for commissioning phantoms.** Nothing in the method should stop it working on patient doses, but that isn't
  what it's tested on.
- **Only the overlap is compared.** Where two doses' grids differ, the strict test steps at the coarser spacing, and gamma uses
  the reference's own points ({ref}`more <which-points>`).
- **Scans need gantry and couch at 0,** and must already be dose, not depth ionization ({doc}`preparing-profiles`).

## A first comparison of doses

1. **Export the doses from the planning system,** one RT Dose per field, with the RT Plans they came from: one folder
   for the reference calculation, one for the calculation under test. {doc}`preparing-doses` has advice.
2. **Choose the folders:** *Reference* and *Evaluated*, on the *Doses vs doses* tab. *Browse*, or drop a folder on its box. Each *Browse* and save dialog opens where it was last used, or, the first time, where any was. Give each a short name of your own, its *Alias*;
   it names the sides in the results and the export.
3. **Choose how doses pair** (*Match doses by*): by plan label and beam name (the default), or with the patient too.
   *Beam parameters (preview)* ignores names and pairs beams that match:
   [Matching by beam parameters](#matching-by-beam-parameters).
4. **Check the criteria.** A criterion is one test and its limits: how far apart the doses may be, in % and in mm, and a
   *threshold*, the dose below which points are left out. The percentage is of one dose for the whole grid (*global*) or of
   the dose at each point (*local*). The window starts with three, each with a 10% threshold:
   - **Strict 0.1%/0 mm, global,** for photon beams. It's tight on purpose: the same plan calculated twice should agree almost
     exactly. Loosen it to compare different algorithms;
   - **Strict 3%/2 mm, local,** for electron beams;
   - **Gamma 3%/2 mm, global,** for both. A pair whose reference dose has no plan gets this row only, as its beam type
     isn't known.

   *Strict* is a dose difference or a distance, whichever passes. Its distance test looks only along the three axes, so
   it can fail a point that a full search would pass, never the reverse. **Global reference dose,** below the list, is
   what the threshold and a global percentage are of: the CAX maximum (for an arc, the isocentre dose), or the volume maximum where that can't be used.
   {doc}`comparison` explains each test.

   Choose a line to change it; *Add* and *Remove* change the list, and *↑* and *↓* move the chosen line. The next run uses the criteria in the list's order.
5. **Match** (optional): it pairs the doses without comparing them, in seconds, and says how many rows a run will
   give. What doesn't pair is listed on the *Unpaired* tab, with the reason: the reference doses with no evaluated partner, and
   with *Also evaluated doses with no reference* ticked, the evaluated set's too.
6. **Run.** Rows appear as pairs finish. *Cancel* stops a run within a second, and *Clear*
   empties the results, keeping the folders and criteria. A large run can take hours: DSC starts with its original,
   hand-written code, which is easy to check and slow. *Settings, Engine* has three faster ways to the same counts.
7. **Read the result.** *Key* is the plan and beam the pair was matched on. *Pass %* is the share of tested points that passed: 100 means the doses agree everywhere under
   that criterion. This tab gives no verdict; the limit is yours to set.
8. **Export results** makes a new folder inside the one you choose, named by the two aliases and the time of the run, so
   exports never mix. The result files are written before the plots, so a plot that fails costs only itself. In the folder are the rows, any unpaired doses, and plots of each pair in `plots/<plan>/`. It first
   asks which plots to draw: the depth dose, inplane and crossplane at the Graphs tab's depths or others, and the arcs'. *Plots*
   chooses which pairs are drawn: *All*, *Failing* (a point failed under any criterion), or *None*, which skips the question. See [Results](results.md#doses-vs-doses).

![Doses vs doses after a run: the criteria on the left, one row per pair and criterion, highlighted where the header checks flag something](images/doses.png)

Every heading has hover text, and so does each flag: it says which value is whose. **Coloured rows** are flagged by the header checks, which look for
differences between the two sides' files and plans (the *Checks* column): here, every pair's grids are 1.5 to 3 times apart in spacing. *Only flagged rows* lists just those. Each kind of flag has its colour, named and counted above the table; a row with several has a band of each:

| Colour | Flag |
|---|---|
| Amber | *Grid*: the two grids' spacing. On the scans tabs, *Header*: a scan disagrees with its header |
| Violet | *Beam*: energy, MU, field or another beam setting |
| Teal | *Dose type*: units, type or summation |
| Blue | *Outdated*: a scan was measured again, or is a copy ({ref}`Scans measured more than once <repeated-scans>`) |

 The row above the table also filters by **Plan** and **Criterion** (tick the ones to show), **Show** (all rows, rows with failed points, rows with
none, or pairs that couldn't be compared), and **Find** (words in the key, files, plans, criterion or failure), and
counts the rows listed, as every table does: "12 of 78 rows listed". *Columns…* lists the columns: tick
the ones to show, and drag a row by its ≡ (or use ↑ and ↓) to move it; *Default columns* puts them back. Dragging a
column's header moves it too. Both are kept with the settings, and the export always has every column. Scroll
right for the counts:

![The same results scrolled right: the Checks column, points evaluated, failed, the pass rate, and each side's monitor units](images/doses-counts.png)

The {doc}`results` page describes every column.

**Graphs** draws a pair's depth dose, or its profiles at the depths offered, the reference solid and the evaluated dashed over it, for photon and
electron beams alike. Depth is from the water surface, placed as on the scans tabs; the line under the plot says where
it came from. It opens at the same view as the scans figures: a depth dose from 1 cm above the surface to 2 cm past
5%, a profile symmetric to 2 cm past its 5% points, every edge on 5 mm.

For an arc, choose *Unwrapped cylinder* or *Planes* under *Curve*: {ref}`both doses and their difference <arc-plots>` about the isocentre.
In a small window the pictures scroll; drag the bar left of the tabs to give them more room.

![The Graphs tab: a pair's depth dose, both sides, against depth below the water surface](images/graphs.png)

```{note}
**The pictures use the repository's own test phantom,** in `DicomStrictCompare/resources/`, as the reference. The
evaluated is the same doses resampled to 3 mm with `DSC.Resample resample --mm 3`. The 3 mm points fall on the 1 mm
grid, so most pairs agree exactly. The plan calculated at 5 mm doesn't: interpolating it to 3 mm and back fails about half
its photon points at 0.1%/0 mm. The *Checks* column flags every pair's grid.
```

(matching-by-beam-parameters)=
## Matching by beam parameters

A preview: the matching is settled, and the work around it (its window, its settings, what the rows report) is still
being finished. Two doses pair when their beams match, whatever they are called. *Parameters…* opens the list:

- **Use** and **Must match** for each parameter, in a fixed order: image set, energy, applicator, wedge, blocks,
  gantry, collimator, couch, jaws, MLC leaves, isocentre, isocentre depth on the CAX, MU, dose grid spacing,
  algorithm, machine name, plan label and beam name. Each shows its **tolerance**: angles ±0.1°, jaws ±0.1 mm,
  leaves ±1 mm, isocentre ±1 mm, isocentre depth ±3 mm, MU ±1 MU; the others match exactly.
- **A dose that pairs with nothing** is tried again without the lowest ticked parameter not marked *Must match*, then
  the next up. By default that drops the machine's name, then MU, then the isocentre. Its row says what it left out.
- **Many to one:** each evaluated dose pairs with the closest reference dose. **Many to many:** every matching
  combination, each its own row; once an evaluated dose has matched, nothing more is dropped for it. In many to many,
  *MLC field may match a jaw field* pairs a reference field shaped by its jaws with an evaluated field whose MLC makes
  the same opening.
- **Isocentre depth on the CAX** is for doses planned on different image sets, whose isocentre coordinates differ: how
  far the isocentre is below where the central axis enters the dose. Untick *Image set* and *Isocentre* and tick it. It's
  good to about half a voxel, hence ±3 mm.
- **Plan label and beam name** can be used too, with *Ignore trailing numbers on evaluated*: Plan-01, Plan02 and Plan3
  match Plan.
- **Scale the evaluated dose by the MU ratio when MU differ** (off by default): a pair at 100 and 99 MU compares the
  evaluated dose × 100/99. The row's key and the `DoseScale` column say so.

Rows are named by their beams. Pairing by plan UID is only on the command line (`--match uid`).

## Where two doses disagree

Right-click a result row and choose **View difference**. The *3D viewer* tab, beside *Graphs*, opens that pair with the row's own
criterion, and shows where its points fail: linked slices and a 3D view, in the beam's frame.

![The 3D viewer inside Doses vs doses: gamma above 1 for two doses of the same field 6% apart in monitor units, as slices and in 3D](images/viewer.png)

Gamma uses the graphics card where it can, and the line under the view says what computed it. Going back to an earlier pair,
or changing the criterion, is quicker than the first look, as DSC keeps recent doses loaded. The maps are deleted when DSC closes.

- **Show:** gamma (or the strict test's failures), the signed % difference, or the dose alone.
- **View:** slices and 3D, either alone, or both.
- **Hide below** hides values smaller than it: at 1, every passing point.
- **Cut** removes everything on one side of a plane through the crosshair.
- **A click** reads out the position, dose, gamma and difference.
- **Open in browser** shows the same page in the system's browser. Each pair opens in its own tab, so several views
  can sit side by side. The address keeps the view's settings and 3D angle, so a view can be linked.
- **Print / PDF** prints this view, the failures, the % difference, or both (*PDF of*), each on its own page with the
  pair's details. Choose *Save as PDF* in the print dialog. The suggested file name has the plan, beam,
  aliases, criterion (3%/2 mm/10% as `3pct-2mm-10pct`), what is shown and the UTC time. Printing is most reliable in the browser (*Open in browser*).
  The pictures have twice the window's resolution, and at least 3000 pixels across, so they can be copied into other reports.

The maps are computed when the pair opens. Without a graphics card, a 1 mm grid with a gamma criterion can take several minutes.

## Water-tank scans

**Doses vs scans** compares PTW `.mcc` scans with the calculated doses of the same beams:

1. **Choose the folders:** *Doses*, with the plans the doses came from, and *Scans*. Sub-folders are included. *Skip folders*
   and *Plan label filter* leave some out.
2. **Check the criterion.** It starts as gamma 1%/1 mm, global, 10% threshold, with the measurement as the *Reference*.
   *Pass rate limit %* is the share of a pair's points that must pass for the pair to pass: 95% to start with.
3. **Run.** Each scan pairs with the dose of the same field, going by the scan's header and the plan, never by file
   names. It takes the finest grid of each algorithm, so AAA and Acuros give a row each.
4. **Choose a row** to see its curves, and its gamma point by point. Ctrl or Shift click several, for example one field's
   profiles at every depth, to draw them together.
5. **Look at *Unpaired*,** which says why each scan there has no dose, and at any row whose *Header* says "check": the
   scan disagrees with its own header, so it may have the wrong dose. *Fix scan header…* corrects it. For a scan that can't
   be used, right-click its pair and choose *Ignore this pair* (see {ref}`Leaving out a problematic pair <ignored-pairs>`).
6. **Export results** writes the rows, the unpaired scans, and the plots you choose, filed by energy, into a new folder
   inside the one you choose.

**Scans vs scans** compares two folders of scans: a baseline against a later measurement, or one detector against another.

1. **Choose the folders:** *Reference* and *Evaluated*. Swap them to compare the other way round.
2. **Check the criterion.** It's the same as on Doses vs scans, without *Reference* and *Scale by session PDD*.
3. **Run.** Each reference scan pairs with every evaluated scan of the same beam and curve. A curve measured more than once
   gives a row for each, marked *Ambiguous*.
4. **Choose a row** to see its curves, one pair at a time. *Constancy %* is the mean difference over the central 80% of the
   field, the number to watch from one measurement to the next.
5. **Look at *Unpaired*,** and at any *Header* that says "check". *Fix reference scan header…* and *Fix evaluated scan header…*
   each save to their own side's folder.
6. **Export results** works as on Doses vs scans.

{doc}`preparing-profiles` has advice on the scans themselves. {doc}`scan-comparison` says how scans pair, how a dose is read
along a scan, and how the curves are normalized.

### The figures

In both scans figures, the mouse wheel zooms along the position axis only, about the pointer, with each plot's height
following the data in view, out as far as the whole scan; a double click goes back to the opening view. Saved figures
use the same view:

- **A depth dose** opens from 1 cm above the surface to 2 cm past where it falls below 5% of its maximum, so a long
  electron scan's bremsstrahlung tail doesn't squeeze the curve.
- **A profile** opens symmetric about the axis, 2 cm past its outermost 5% point: an off-axis 2 × 2 cm field from 2 to
  4 cm opens at −6.5 to 6.5 cm.

Every edge is a multiple of 5 mm, rounded outwards, and either curve of the pair, whichever reaches further, sets
it. The whole scan the wheel zooms out to is rounded the same way.

### Filters, columns and layout

*Find* lists the rows that hold every word you type: "10FFF 6x6" gives the 10FFF folder's 6 × 6 scans.

Both scans tabs are laid out alike: the folders, with *Alias* and *Skip folders* on the right; the
criterion; the filters, which act on *Pairs* and rest while *Unpaired* shows; *Newest only*, which leaves out scans measured again since ({ref}`Scans measured more than once <repeated-scans>`); and *Run*, *Cancel*, *Clear* and
*Export results* at the bottom right, beside the status, as on Doses vs doses. In both tabs, **Detector** filters by the detector each scan was measured with (a chamber, diode or array, as its
header names it), and the tables show it as a column; in Scans vs scans a pair stays while both of its scans' detectors
are ticked. **Table** puts the table above, left of, right of or below the figure; above or below, the curves and the
points sit side by side, to see more of each row; both tabs follow the choice, and it is kept with the settings. *Columns…* chooses the columns, as
in Doses vs doses.

### More options

**Scale by session PDD** (Doses vs scans) compares a measuring session's curves on one scale, its PDD's reading at
dmax against the dose's 3 × 3 central-axis dose there, instead of normalizing each curve on its own. A profile whose
level is off at its depth then fails, where on its own it would be normalized right. A session is the scans of one
beam in one file with one detector; one without a PDD on the axis keeps the usual normalization, and its rows say why. With *Depth
shift* too, the PDD's shift applies to the session's profiles. The results' `session_factor` column gives the scale.

**Changing the criterion after a run** (Doses vs scans) rescores the rows at once, from the doses already read: each
pair keeps the few voxels it reads, so no dose file is opened again. That holds for every setting, *Scale by session
PDD* and *Depth shift* included, and the rows are the ones a new run would give. *Run* is needed again only for new
folders, a new plan filter, or new files.

**Profile metrics…**, beside *Export results* on both scans tabs, chooses which profile metrics the figures and exports show,
for both curves of a pair. Most come from FauxPID, a program that analyzes beam profiles ({doc}`references`). A change shows at once,
with no run, and is kept with the settings. The *Settings* tab has the same choice.

- **What there is:** two field widths, CAX offset, four flatness and three symmetry methods, and the wedge angle. Hover over
  each for its formula.
- **Ticked to start with:**
  - field width (FWHM, interpolated, so a sub-millimetre edge shift shows);
  - CAX offset;
  - flatness by variance (AAPM [TG-45](references.md)'s equation);
  - symmetry by CAX point difference;
  - for a wedged profile, its wedge angle at 10 cm deep ({ref}`how it's found <wedge-angle>`).
- **Constancy is the routine test** in [CPQR](references.md) and [TG-142](references.md): the *Constancy* column. Flatness and
  symmetry are shown for those who work to them. No report read defines symmetry.
- ***IEC region by half-field*** bands the two IEC metrics as FauxPID's code does, instead of as its documentation states.
- ***Measured metrics about the session's field centre*** takes a scan's metrics about its session's field centre instead of
  the nominal axis, so a tank set up off-centre doesn't read as asymmetry.
  - It's one shift per session (file and detector) and axis: the median of its profiles' FWHM midpoints.
  - A field off the others' centre still shows its own CAX offset.
  - A calculated dose stays on its nominal axis.
- ***Detector, in the figure's metrics box*** names each scan's detector there, depth doses too. The tables and exports always have it.
- ***Show the profile figures' legend*** hides or shows the legend of file names and colours on the Graphs and scans figures, on
  screen and in saved images. Each figure's right-click menu has the same switch.

![Scans vs scans: one row per pair of scans, and the chosen pair's curves above its gamma, point by point](images/scansets.png)

Here, the repository's scan file is compared with a copy of itself, so every point passes with gamma 0.

*Crossplane* and *inplane* are PTW's words ([TG-106](references.md) and [TRS-483](references.md) write cross-plane and in-plane): crossplane runs
left to right, inplane gun to target. Scans are compared as dose: DSC doesn't convert an electron
depth ionization scan to dose, so export converted curves.

A diagonal scan (40 × 40 fields, usually) is read from the dose along its diagonal. A scan whose header is wrong, a
diagonal scan saved as crossplane for example, can be corrected with *Fix scan header…*. The fix is kept in `dsc-header-fixes.json` beside the scans; the scan file isn't changed.

## Settings

The Settings tab holds what applies to this machine and this user, saved as it changes. Each control has hover text with more.
The scans tabs' *Table* place, each table's columns and the beam-parameter match are kept too.

**Start where I left off** opens DSC with each tab's folders, names and criteria, *Plan label filter* and *Skip folders*, its plot choices,
where each *Browse* and save dialog was last used, and the window's size, as they were at the last run or when the window was closed. On by default. What narrows a table (the filters
above it, *Show*, *Find*) isn't kept. Untick it on a login that
several people share: each start is then afresh, and what was kept is forgotten. A window opened with [options](#from-the-command-line)
always starts afresh, so a script gives the same rows for everyone.

**Speed and memory.** These change how fast a comparison runs, never its counts.

| Setting | What it does |
|---|---|
| **Engine** | How doses are compared: *Hand-written original (slow, for checking)*, *Processor, one thread per pair*, *Processor, several threads per pair*, or *Graphics card*. Every engine gives the original's counts; they differ in speed and in the hardware they use. |
| **Threads** | CPU threads, for every tab, the 3D viewer and saving plots. The recommended count is one per full-speed core, leaving out hyper-threads and low-power cores. |
| **Pairs at once** | Pairs compared at the same time; 0 chooses from free memory. |
| **Evaluated box only** | Reads each evaluated dose only where the comparison looks, saving memory and time. A gamma criterion reads it whole. |
| **Readers** and **Held** | Dose files read ahead while others are compared, and how many read pairs may wait. 0 readers has each comparison read its own pair. |
| **Graphics-card precision** | Float on the graphics card, much faster on many cards, may differ from the original on a few points in millions; unticked, double matches it exactly. |

**How it looks.**

| Setting | What it does |
|---|---|
| **Theme** | Light, dark, or the system's choice. |
| **Compact view** | Slightly smaller text and about half the white space, so more rows fit on a smaller monitor. On by default. The standard view needs a window of at least 1200 × 780, after the system's display scaling; a smaller one uses the compact view until it is larger again. |

**Profile metrics** are on this tab too, with what each default is and why: the same setting as *Profile metrics…* on
the scans tabs (see [Water-tank scans](#water-tank-scans)), so a tick in either place shows in both.

**Depth offsets (mm).** A fixed offset for each detector and beam: cylindrical (thimble) chamber and diode, photons
and electrons. It is added to every measured scan's depth as it is read; negative moves it toward the surface. For a
cylindrical chamber's effective point of measurement [TG-51](references.md) uses −0.6 *r* for photons and −0.5 *r* for electrons, *r* the
cavity radius: for a Semiflex 31010 (*r* = 2.75 mm), −1.65 and −1.38. Doses vs scans moves depth doses' points and reads
each profile's dose that much shallower or deeper (the table still lists its nominal depth); Scans vs scans moves depth
doses only. Plane-parallel chambers and arrays are left as they are. Leave 0 where the tank software already shifted
the scans, or it is applied twice. The limit is 10 mm either way. Each moved scan says so in its notes, and the settings line names the offsets. The
same as `--depth-offsets` on the command line.

**Pairing.** **Algorithm names** say which words in a plan label or beam name mark an algorithm, as
`Algorithm = token, token; …`. This changes which doses pair, so it can change counts: AAA pairs only with AAA, and a
dose with no algorithm only with others that have none. **Machine names** give a renamed machine its other names, as
`Machine = other name, other name; …` (`TrueBeamB = TrueBeamC; TrueBeamD = TrueBeamA`), so beams on either name count as on the
same machine when matching by beam parameters. Whole names, ignoring case; a name not listed is its own. It applies to
both folders. **Energy names** do the same for energies, written 6X, 6FFF or 9E: `15X = 16X` pairs a 16X beam with a
15X one.

**About** shows the version and build number (`DicomStrictCompare 2.0.0, build 1927dde`); hover for the whole
commit, and *Copy* copies all three for a report or a question. The same line is at the foot of every Help page, and
`--version` prints it.

**Reset all settings to default** puts every setting back at once, and each tab's names, criteria, *Plan label filter* and *Skip folders*. The folders stay. Where the settings file is kept is under
[Where it keeps things](#where-it-keeps-things).

## From the command line

The window takes options, so a run with the starting criteria can be repeated from a script:

```text
DicomStrictCompare --reference old --evaluated new --match label --run --export results
```

{doc}`command-line` lists every option.
