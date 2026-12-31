# Release notes

## 2.0.0

*In preparation, on the `releases/2.0` branch.* 2.0 follows 0.3 (June 2024). It replaces the Windows Forms program
with a new window, adds water-tank scans and a 3D difference viewer, and ships as one portable file for Windows and one for
Linux.

### What changes for results you already have

Rerun a comparison made with 0.3 and some numbers will differ. These are the reasons:

- **The comparison rules were corrected.** Each rule is now checked against known answers on small synthetic grids.
- **Doses that share a key are compared.** 0.3 left them out. Now every pairing of such a key is compared, and each
  criterion keeps the worst. A folder with duplicates gives more rows, and stricter ones; the `Candidates` column says
  how many pairings a row was chosen from.
- **The dose's algorithm is part of the key,** read from the plan label and beam name, so AAA pairs only with AAA.
- **Byte-identical pairs aren't run through an engine.** Every voxel counts as compared and passing, and the `Checks`
  column begins `identical, byte for byte`.
- **Gamma leaves out a point the search can't reach,** as pymedphys does, instead of failing it.
- **Grids less than 0.1% of a voxel apart count as aligned.** Eclipse can write the same grid's start 0.0000001 mm apart in two
  versions, which stopped the strict test on some engines. A point within rounding of a limit could now go the other way.
- **An unstated patient position is taken as head first supine,** and the frame's note says so. Other positions are
  refused.
- **The scans tabs pass a pair at *Pass rate limit %* of its points,** 95% by default. DSC.Profiles still asks for every
  point.
- **Diagonal scans are read along the diagonal.** A PTW file marks one with `SCAN_DIAGONAL` or a 45° `SCAN_ANGLE`;
  earlier 2.0 builds read it as an axis profile, so it failed. See {doc}`scan-comparison`.
- **Absolute dose is in Gy everywhere.** `session_factor` was in cGy, and a scan file in Gy was taken as cGy. No pass rate
  changes, as both curves are normalized before they're compared.
- **A session is one scan file,** not a folder and day as earlier guides said. The grouping itself hasn't changed. A row scaled by
  a PDD from another day now says so.
- **IEC and area symmetry pair the right points.** When the field's centre fell on a sample, earlier 2.0 builds could
  compare each point with one a sample too far along. IEC flatness of off-centre fields from 10 to 30 cm now leaves out
  the same length at each edge.
- **The window starts with three criteria:** 0.1%/0 mm global for photon beams only, 3%/2 mm local for electron beams
  only, and 3%/2 mm global gamma for both, each with a 10% threshold, and the *global reference dose* set to
  the CAX maximum.

### New

- **A new window,** built with Avalonia, on Windows and Linux. (Earlier 2.0 builds also had an Eto window; it was dropped
  on 2026-12-04, as its Windows backends need the Windows API Code Pack, whose terms clash with the AGPL fallback.)
- **Gamma as a criterion,** a port of pymedphys' gamma index, beside the strict test.
- **The criteria list can be reordered** with *↑* and *↓*; the next run uses the criteria in the list's order.
- **Applies to:** a criterion can compare photon beams only, electron beams only, or both. When every criterion
  applies to one, the other's doses aren't paired at all, and the summary counts them.
- **Global reference dose:** the threshold and a global dose difference can be a percentage of the central-axis (CAX) maximum, not only the volume
  maximum. Every row says which was used and why.
- **Header checks before any dose is compared:** grids, dose units and every beam setting. Flagged rows are
  coloured, and plan-level findings are listed once on the *Plans* tab.
- **A field-edge check** of each dose against its plan's jaws, FFF beams included. Calculated doses only: scans' FFF edges aren't checked.
- **One unreadable scan no longer stops a folder.** A file that isn't a scan, a scan whose positions repeat, or one that a
  check can't use, is listed as unreadable or as a failed pair, and the rest of the folder is read and compared. Nor does
  a sub-folder you may not open: it's named on Doses vs doses' *Log* tab, and among the unpaired scans on the scans tabs.
- **Drop a folder on a location box** to fill it in, on every tab; a file gives the folder it's in. The 3D viewer's boxes take a dose file.
- **An empty or random `.dcm` file is listed as not read,** instead of being passed over in silence.
- **A reference dose paired with several evaluated ones is read once,** not once for each.
- **A compact view,** on by default: slightly smaller text and less white space, so more rows fit on a smaller monitor.
  Untick *Compact view* on the Settings tab for the standard one.
  The standard view needs a window of at least 1200 × 780; a smaller one uses the compact view until it is larger again.
- **Small windows:** a scan figure keeps room for its points, and its lower title gives the result alone. The 3D viewer puts its
  views side by side, with the comparison's details in its title's hover text.
- **The window opens wholly on the screen,** even when it was left larger or on another one.
- **A network folder that has gone** no longer freezes the window, on the 3D viewer's *Browse* either. *Cancel* stops a run that is waiting for one.
- **The mouse wheel no longer changes a list box** that was just used; the page scrolls instead.
- **The profile figures' legend can be hidden** (Settings tab, or a figure's right-click menu), on screen and in saved
  images.
- **Apply in the Fix scan header form:** saves and recalculates without closing it.
- **The formulas for the strict test and gamma,** and a diagram of each, are in the guide, under {doc}`comparison`.
- **A header fix can also set** a scan's SSD, a profile's depth, and how far the field's centre is from the axis.
- **Header fixes read from the scans folder are marked:** "fixed" in the *Header* column, with what changed in its hover
  text, a *Header fixed* choice under *Show*, and a count in the status line. A fix that names no scan is listed under *Unpaired*.
- **A light and a name for each file read by itself:** the settings file, on every tab, and each scans folder's header fixes, as soon
  as the folder is chosen. Green, amber, red or grey: loaded, partly used, unreadable, or none.
- **DSC starts where you left off:** each tab's folders, names, criteria, *Plan label filter* and *Skip folders*, and the window's size. *Start where I left off* on
  the Settings tab turns it off; a window opened with command-line options always starts afresh.
- **Settings are kept between versions.** One value a version didn't know reset them all, and saving dropped the settings of a
  later version. `--gpu-float` and `--beam-match` no longer change the saved settings, and two open windows no longer
  undo each other's changes.
- **Remove a header fix from the right-click menu** of a scan's row, in both scans tabs.
- **Scans measured more than once are flagged** on the scans tabs: outdated ones and copies, by the time measured. *Newest only* (`--newest-only`)
  leaves them out. See {ref}`Scans measured more than once <repeated-scans>`.
- **Each kind of flag has its own colour,** named and counted above the table. A row with several has a band of each.
- **A scan number used several times in a merged file** gets a letter: 1a, 1b. A header fix saved for "scan 1" of such a file used to change all of them; it is
  now listed under *Unpaired*, to be made again for the right scan.
- **The detector can be named in a figure's metrics box** (*Profile metrics…*). The box also shrinks to fit a small plot; its first lines used to be cut off.
- **Exports write the result files before the plots,** so a plot that fails, or a stop midway, no longer costs the results.
- **Every *Browse* and save dialog opens where it was last used,** else where any was, also after a restart.
- **Ignore this pair,** on the same menu, leaves a problematic scan's comparison out of the table, the counts and the exports.
  *Show*, *Ignored* brings it back. See {ref}`Leaving out a problematic pair <ignored-pairs>`.
- **The build number** (the commit's first 7 characters) shows in the Settings tab's *About*, at the foot of every Help
  page, and from `--version` on the window and both tools.
- **A settings file saved before a setting existed keeps that setting's default.** It had come up zero or off: the
  figures' legend hidden, *Readers* and *Held* 0.
- **Fixed depth offsets by detector and beam** (Settings tab, `--depth-offsets`): cylindrical chamber and diode, photons
  and electrons, negative toward the surface, for the effective point of measurement.
- **The scans tabs' table can go above, left of, right of or below the figure** (was beside or above; *Beside* is now
  *Left*, and a saved setting moves with it).
- **A fix for every scan in a file changes only what was changed in the form;** each scan keeps its own header for
  the rest. Before, the one scan's values went to every scan in the file. The form highlights, subtly, each value changed since it
  opened.
- **Match:** pairs the doses and counts a run's rows without comparing, in seconds.
- **Matching by beam parameters (preview):** pairs doses by what their beams deliver, whatever they are called.
  *Parameters…* chooses the parameters, their tolerances and which must match, and many to one or many to many.
  It can also scale the evaluated dose by the MU ratio when MU differ (off by default; the `DoseScale` column).
  *Settings, Machine names* gives a renamed machine its other names.
- **Scale by session PDD** (Doses vs scans, `--session-pdd`): a session's scans share one scale from its PDD at dmax,
  so a profile whose level is off at its depth fails instead of being normalized away.
- **Columns…** on every results table: tick the columns to show and drag them into order.
- **Rows appear as pairs finish,** and a run can be cancelled within a second.
- **Doses vs scans:** PTW water-tank scans against calculated doses, with profile and depth-dose metrics, plots,
  header checks, and header fixes saved beside the scans. Also on the command line, as DSC.Profiles.
- **Rescoring without the doses** (Doses vs scans): a criterion changed after a run, *Scale by session PDD* included,
  rescores the rows at once from the few voxels each pair kept; no dose file is opened again.
- **Scans vs scans:** two folders of scans against each other. *Builds before 2026-12-23 could pair different wedges when
  the header gave the wedge only as text ("10 in"): run those comparisons again.*
- **Graphs** draws electron pairs as well as photon ones, opening at the scans figures' view, so a long electron depth
  dose isn't squeezed into its first few centimetres.
- **Depth-dose plots with the Doses vs doses export,** as 0.3 saved, now with each side's metrics and every criterion's pass
  rate (*Plots*, `--export-plots`).
- **Aliases on Doses vs scans,** as on the other tabs: Calculated and Measured unless changed. Scans vs scans' two sets are
  now *Reference* and *Evaluated*, not A and B.
- **A PDF printed from the 3D viewer is named for its pair:** the plan, beam, aliases, criterion, what is shown and the time.
- **The pictures in that PDF are sharper,** at twice the window's resolution or more, for use in other reports. They look as they do in the window: the slices used to let the white
  page through, so no dose looked grey.
- **Inplane and crossplane plots with the Doses vs doses export:** *Export results* asks which curves to draw, and at which depths.
- **Arcs have plots:** the dose on an unwrapped cylinder the size of an ArcCHECK's diode layer, and on five planes through the isocentre, each with
  the difference. In the Doses vs doses export and on the Graphs tab. See {ref}`An arc's plots <arc-plots>`.
- **Each export makes a folder of its own,** on every tab, named by the two sides and the time, with the plots filed by plan
  or, for scans, by energy.
- **The *Threads* setting holds everywhere.** The scans tabs, the 3D viewer and saving plots used more threads than chosen.
- **Plots save faster,** several at once on every tab: 1,356 scan plots take about 6 seconds on a 12-core laptop, where Scans vs scans drew them one at a time. *Cancel* stops an export on
  the scans tabs too, keeping the result files and the plots already drawn.
- **The difference viewer:** gamma or failures and the signed difference, in 3D, in the beam's frame. Its gamma runs on the
  graphics card where there is one, with the same counts; its map files are deleted when DSC closes.
- **A log file** for each time DSC is started, for reporting a problem: settings, steps, and the details of anything that
  failed, with file and folder names left out. *Settings, About, Open log folder* shows them.
- **Engines:** the hand-written original, the processor with one or several threads per pair, and the graphics card. Each
  gives the original's counts, except the graphics card in float, which may differ on a few points in millions.
- **Gamma** criteria that share a distance are searched together, and run on the graphics card with that engine. When
  the card can't be used, the processor does it, with the same counts, and the line under the results says why.
- **Settings** saved in the user's own folder: theme, engine, threads and reading, with *Reset all settings to
  default*.
- **Hover text** on every control and column.
- **This guide inside the program:** *Help (F1)* on every tab, or F1, opens it in the browser at the part for the tab
  you're on. It's served from your own computer, so it works offline.
- **Every export names the build** that wrote it.
- **CSV files open correctly in Excel,** with "°" and accented names. A script may have to skip the byte-order mark they
  now start with; see {doc}`results`.
- **A scan that ends inside its field** no longer gets a field width or CAX offset, which took the scan's end for the edge, and doesn't count toward its
  session's centre. The notes say which curve ended. Earlier results taken
  with *Measured metrics about the session's field centre* may change.
- **Profile metrics** for scans and dose lines: FauxPID's nine, the interpolated field width, and *Symmetry by area,
  integrated*, which unlike FauxPID's sum doesn't depend on the sample spacing. They can be taken about each measuring
  session's field centre instead of the nominal axis, so tank alignment isn't read as the machine's.
- **Results by region (preview),** on the two scans tabs: each pair's high-dose region, penumbra and low-dose tail
  judged apart, against MPPG 5.b's 2%, 2 mm and 3% of maximum, beside the pass rate and without changing it. A *Regions*
  column in both scans tables, the regions shaded on the figures, and columns in the exports. See
  {ref}`By region <by-region>`.
- **Wedge angle** of a wedged photon profile, as if scanned at 10 cm deep, whatever depth it was scanned at. Dynamic
  wedges at 6, 10 and 15 MV, 10 × 10 to 20 × 20 cm, are corrected from simulated wedges.

### Licence

2.0 is licensed under the **PolyForm Shield License 1.0.0**: free to use, change and share for any purpose, paid
clinical work included, but not to sell or offer as a competing product. If the project goes 36 months with no new
commit or release, every version is also licensed under the AGPL-3.0 or later (`LICENSE-AGPL-FALLBACK.md`). 0.3 and the
rest of 0.x, up to commit `aefe49a`, stay under the LGPL-3.0.

### Removed

- **The Windows Forms program, `DSCcore`.** The `v0.3` tag keeps it.
- **The 2021 API documentation.**
- **The ILGPU engine.** OpenCL covers the graphics card. A saved setting that chose ILGPU now chooses OpenCL.
- **macOS** isn't built or tested for 2.0.

### Release files

- **Windows:** `DSC-v2-Beta.exe`.
- **Linux:** `DSC-v2-Beta.AppImage`.
- **Licences:** `LICENSE.txt`, `LICENSE-AGPL-FALLBACK.md`, `LICENSE-AGPL-3.0.txt`, `THIRD-PARTY-NOTICES.md` and
  `THIRD-PARTY-LICENSES.txt`.
- **`SHA256SUMS.txt`** beside them, and build provenance from GitHub.

Each is one file that runs where it is, without installing. Settings and the viewer's browser data go in the user's
own folders.
