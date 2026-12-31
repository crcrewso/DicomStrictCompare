# Results

Every table a comparison shows, and every file *Export* writes. CSV files use a full stop for decimals whatever the
computer's language, so they read the same everywhere. Each results file names the build that wrote it, as
`2.0.0+<commit>`.

CSV files are UTF-8 with a byte-order mark at the start, so that Excel shows "°" and accented names correctly. A script
must skip the mark, or it becomes part of the first column's name. In Python, open the file with `encoding="utf-8-sig"`;
pandas skips the mark by itself.

## Doses vs doses

*Export* makes one folder per export, inside the folder you choose:

```text
AAA15-vs-AAA18-20261229-154700Z/
  AAA15-vs-AAA18-20261229-154700Z.csv            one row per pair and criterion
  AAA15-vs-AAA18-20261229-154700Z-unpaired.csv   only when doses go unpaired
  AAA15-vs-AAA18-20261229-154700Z-log.txt        what the run did, without file names
  plots/
    <plan>/
      <beam>.png                                 the depth dose
      <beam> crossplane.png                      when chosen
      <beam> inplane.png                         when chosen
      <beam> cylinder.png, <beam> planes.png     for an arc
```

The date and time are the run's start, in UTC. Exporting the same run again makes a second folder, ending in `-2`. When
the two plans' labels differ, the plan's folder names both. The table shows the CSV's rows; hover over a heading for its
meaning.

### The plots

*Export results* asks which curves to draw for each pair, any or all of:

- **Depth dose,** along the beam axis.
- **Inplane and crossplane at the Graphs tab's depths,** which that tab's depths box sets.
- **Inplane and crossplane at other depths,** in mm; *dmax* is the reference dose's own.
- **For arcs,** an unwrapped cylinder and planes through the isocentre ({ref}`below <arc-plots>`).

They look as on the Graphs tab, the reference solid and the evaluated dashed. Inplane and crossplane are one image each, with
every depth on it, and a line in the box for any depth outside a dose grid. Every box gives the pass rate of each criterion,
which is the whole dose's, not the curve's.

The depth dose's box also gives each side's depth of maximum, its R80 and R50 (the depths beyond the maximum where the dose falls to 80%
and 50% of it). The curves are sampled at the coarser grid's points, so dmax is only as fine as
that grid. Paired without MU, the evaluated dose is drawn scaled to the reference's MU, as it was compared.

A pair whose beam axis can't be placed (no plan, or a static beam with a gantry or couch angle other than 0) has no plot; the
status line says how many and why.

(arc-plots)=
### An arc's plots

An arc has no single axis for a depth dose, so it gets two images instead. Each shows the reference, the evaluated, and the
evaluated less the reference:

- **Unwrapped cylinder:** the dose on a cylinder about the patient's long axis, centred on the isocentre, cut at the posterior and laid
  flat. It has the size of the diode layer in a Sun Nuclear ArcCHECK, 104 mm in radius and 210 mm long. The angle across is the gantry angle at
  couch 0, head first supine: 0 is anterior, 90 the patient's left.
- **Planes:** the transverse, coronal and sagittal planes through the isocentre, and the two along the patient at 45° between the
  coronal and the sagittal. *45° oblique* runs toward the left anterior, *135° oblique* toward the left posterior.

On the *Graphs* tab a static beam can be drawn both ways too; its exported plots are the curves.

The difference is a percentage of the global reference dose, or of each point when every criterion is local. Its colours
reach full strength at the widest tolerance among the criteria. Grey is below the lowest threshold, or outside a dose grid.

```{note}
**The cylinder isn't an ArcCHECK measurement.** It is the calculated dose where it stands, in the patient or phantom of that plan, at every
millimetre rather than at the diodes. To compare with a measurement, calculate the plan on the ArcCHECK phantom.
**A failing point may be on neither image:** they show six surfaces out of the whole dose. The 3D viewer shows them all.
```

### The pair

`ReferenceAlias`, `EvaluatedAlias`
: The two sides' names (*Alias*).

`Key`
: What the two doses were paired on: the plan (by UID, label, or patient and label, as *Match doses by* says), the
  beam name and the algorithm. Paired by beam parameters, the two beams' names, and in brackets what was left out to
  pair them ("without MU, machine name") or "MLC field for jaws".

`ReferenceFile`, `EvaluatedFile`
: The two RT Dose files.

`ReferencePlan`, `EvaluatedPlan`
: Each dose's plan label.

`Candidates`
: Always 1 when paired by beam parameters, where every pairing is its own row. Otherwise, how many pairings the row
  was chosen from; *Ambiguous* in the table ("worst of N"). Above 1, several doses shared
  the key. Every pairing was compared, and the row is the worst: a pairing that failed to load or compare first, then
  the lowest pass rate, then the most failed points.

`ReferenceMU`, `EvaluatedMU`
: Each plan beam's monitor units. A difference suggests the doses weren't planned alike.

`DoseScale`
: What the evaluated dose was multiplied by before comparing: 1, or reference MU / evaluated MU when *Scale the
  evaluated dose by the MU ratio when MU differ* was ticked (beam parameters only) and the MU differ. The key says
  so too. *View difference* scales the same way, so the viewer's counts are the row's.

### The criterion

`DoseDifferencePercent`, `DtaMm`, `ThresholdPercent`
: The dose-difference criterion in % (*Dose difference %* in the window), the
  distance-to-agreement criterion in mm (0: dose difference only), and the low-dose threshold: points where the
  reference is below this % of the global reference dose aren't compared.

`Scope`
: `global`: the dose difference is a % of the global reference dose. `local`: of the reference dose at each point.

`Test`
: `strict`: the strict test, [TG-218](references.md)'s composite test: dose difference, or else the evaluated dose lies between the
  reference doses at the DTA distance along each axis (a fast stand-in for a DTA search). `gamma`: the gamma index,
  which TG-218 notes is slightly more forgiving than the composite test.

`AppliesTo`
: `Both`, `Photon` or `Electron`: the beams the criterion compares (*Photons and electrons*, *Photons*, *Electrons*
  on screen), by the reference plan's radiation type.

`GlobalReferenceDoseUsed`, `GlobalReferenceDose`
: The global reference dose the threshold and a global dose difference are percentages of, and why (*Global ref. dose* in
  the table). `CAX maximum`, `Isocentre (arc)`, `Volume maximum`, or `Volume maximum: no plan` and other reasons. `GlobalReferenceDose`
  is its value, in the dose files' units (usually Gy).

### Before any dose is compared

`EdgeCheck`
: Whether each dose's field agrees with its plan's jaws: at 10 cm depth, the 50% points, or the steepest fall of an FFF beam, within 2 mm of the jaws.
  `agree`; `reference:` or `evaluated:` with each jaw that disagrees; or `not checked` and why. Only static open photon
  fields at gantry and couch 0 are checked, not wedged or MLC-shaped ones. It's a warning; the pair is still
  compared. [TRS-430](references.md) gives 2 mm for the field width at 50% (RW50); [CPQR](references.md) has 1 mm tolerance and 2 mm action for jaw
  position (Linear Accelerators, ML14).

`Checks`
: What the two sides' headers and plans disagree on, flagged items first. It begins `identical, byte for byte` when
  the two grids are. Flagged (⚠ in the table, and coloured):
  - grid spacing 1.5 times apart or more on any axis;
  - dose units, type or summation;
  - any beam setting: MU, energy, jaws, MLC, angles, wedges, applicator, isocentre, SSD.

  Described only: the grid's extent and offset, smaller spacing changes, the machine's name, heterogeneity
  correction, and a plan that couldn't be checked. Plan-level findings are listed once per plan pair, on the *Plans*
  tab; the rows only name them.

`ChecksFlagged`
: `yes` when `Checks` holds a flagged item.

`Identical`
: `yes` when the two grids are identical byte for byte. No engine runs for such a pair: every voxel is counted as
  compared and passing.

`Grid`, `GridSpacingRatio`, `GridFlagged`
: How the two grids differ, in words; the largest ratio of their spacings on any axis; and `yes` at 1.5 or more. The
  strict test steps at the coarser spacing, gamma takes the reference's points.

### The counts

The reference's points are the ones tested. There is no pass or fail for a pair here, only its pass rate; the scans tabs
have *Pass rate limit %*.

`TotalVoxels`
: The points the test could have evaluated. Strict test: those of the region where the two grids overlap, at the coarser
  spacing. Gamma, and an identical pair: every voxel of the reference grid.

`Evaluated`
: Points evaluated: those where the reference is at or above the threshold. For an identical pair, every voxel, so leave out rows with
  `Identical` at `yes` before adding this column up. (Elsewhere,
  as in `EvaluatedFile`, *evaluated* is the side under test.)

`Failed`, `PassRatePercent`
: Evaluated points that failed, as a count; and the pass rate, the points that passed as a % of `Evaluated` (*Pass %*
  in the table).

`MaxGamma`
: The largest gamma found (gamma criteria only). The search stops at 1.1, so 1.1 means 1.1 or more. It also stops at a
  point once it passes, so a value of 1 or less is an upper bound. The 3D viewer's maps stop at 3 instead, and the scans tabs' gamma has no
  ceiling.

`ElapsedSeconds`
: Seconds the pair took. A pair is loaded once for all its criteria, so its rows share the time.

`Error`
: Why the pair couldn't be compared, when it couldn't (*Error* in the table).

`Plot`
: The pair's plots, relative to the CSV, separated by `; `. Empty when none was drawn.

`DscVersion`
: The build that wrote the row.

### Unpaired doses

`…-unpaired.csv` has three columns:

`Side`
: `reference` or `evaluated`: a dose with no partner on the other side. `ambiguous`: a key that several doses share.

`File`
: The dose file; empty for an ambiguous key.

`Reason`
: Why it didn't pair, or the ambiguous key.

## Doses vs scans

*Export* makes one folder per export, as on Doses vs doses, named by the two aliases (*Calculated* and *Measured* unless
changed) and when they were compared (UTC):

```text
AAA18-vs-Measured-20261229-154700Z/
  AAA18-vs-Measured-20261229-154700Z-results.csv
  AAA18-vs-Measured-20261229-154700Z-unpaired.csv
  AAA18-vs-Measured-20261229-154700Z-settings.txt
  AAA18-vs-Measured-20261229-154700Z-log.txt
  plots/
    <energy>/
      <row> <scan> - <dose>.png
```

*Save plots of listed pairs* makes a folder too, ending in `-plots`, with the images filed by energy.

DSC.Profiles writes the same files, less the log, straight into the output folder it is given, named from a stem (`profiles` by default):

- `<stem>-results.csv`: one row per scan and dose;
- `<stem>-unpaired.csv`: scans no dose paired with, and files and folders that couldn't be read;
- `<stem>-settings.txt`: what was run, by which build, and the counts;
- `<stem>-curves.csv`, with DSC.Profiles' `--curves`: every compared curve, point by point;
- `<stem>-plots/`: the plots chosen (the tab's are in `plots/<energy>/`).

A pair passes when at least *Pass rate limit %* of its evaluated points pass: 95% by default in the window, and every
point in DSC.Profiles. A pair with no evaluated points fails. TG-218 calls such a limit a tolerance limit; its 95% is
for gamma at 3%/2 mm/10%, global, in IMRT QA, a much looser test than these defaults.

### `<stem>-results.csv`

Lengths are in mm. "Measured" is the scan, "calculated" the dose.

`row`
: The pair's number: the same in the table, and in its plot's file name.

`doses_alias`, `scans_alias`
: What each side is called: *Alias* on the tab, `--doses-alias` and `--scans-alias` in DSC.Profiles.

`scan_file`, `scan_folder`, `scan_number`
: The scan file relative to the scans folder, its folder, and the scan's number within the file.

`curve`, `depth_mm`, `offaxis_crossplane_mm`, `offaxis_inplane_mm`
: The kind of scan (depth dose, crossplane, inplane or diagonal profile), a profile's depth, and its off-axis position.

`pdd_direction`
: A depth dose's scan direction, from the file's header: `depth up` (the usual way) or `surface down`, worth a look
  since the detector passing through the surface can ripple it. Blank for profiles, or a file that doesn't say. The
  tables show it as *Scan direction*.

`beam`, `detector`
: The beam the scan's header describes, and the detector (the tables' *Detector*: the header's detector name, else its
  kind).

`dose_file`, `plan_label`, `beam_name`, `algorithm`
: The RT Dose compared, its plan and beam, and the dose algorithm.

`grid_mm`
: The dose grid's spacing in x, y and z, as `1 x 1 x 1`.

`surface`
: Where the water surface was taken to be in the dose, and how.

`pairing_notes`
: Anything about the pairing a reader should know.

`header_fix`
: The correction made to this scan's header, from `dsc-header-fixes.json`, and the reason given for it. Empty when the
  header was used as it is.

`header_check`
: Empty when the scan agrees with its header. Otherwise what disagrees: the field measured between the penumbrae is
  more than 15% off the header's, or an open photon field slopes more than 3% from side to side, or a wedged scan
  slopes the opposite way to its dose (*looks mirrored*: a header fix can mirror it). Pairing trusts the header, so such
  a scan may be paired with the wrong dose.

`repeat`
: `outdated` or `copy` when a newer or identical scan is in the folder, and which ({ref}`Scans measured more than once <repeated-scans>`). Empty for the newest.

`header_field_mm`, `scan_field_mm`, `scan_asymmetry_percent`
: The header's field size, the field measured on the scan, and the scan's left-right asymmetry (the difference of the
  two halves' mean doses).

`normalization`
: How both curves were normalized: `Maximum`, `CentralAxis` (the value at position 0), or with *Scale by session PDD*
  `SessionDepthDose` (the session's depth dose at dmax, below).

`session_dmax_mm`, `session_factor`
: With `SessionDepthDose`: the session PDD's dmax, and the calculated dose there per unit of the scan's reading (Gy per
  reading unit; the same for every curve of the session). Blank when the curve was normalized on its own; the notes
  then say why (no PDD in the session, or several).

`points`, `outside_grid`, `evaluated`, `passed`
: The scan's points; those outside the dose grid, left out; those evaluated (at or above the threshold); and those that
  passed.

`pass_rate_percent`
: `passed` as a % of `evaluated`.

`mean_gamma`, `max_gamma`
: Gamma test only.

`depth_shift_mm`
: With a depth-shift search: how far the measured depth dose sits deeper than the calculated one (negative:
  shallower). With *Scale by session PDD* too, a profile carries its session PDD's shift.

`constancy_percent`
: Profiles only: the mean of |calculated − measured| / measured, in %, over the central 80% of the reference field.
  The formula is [TG-142](references.md)'s beam profile constancy, but a calculation against a measurement isn't a constancy: read it
  as the mean difference over the central 80%.

`metrics_centre_measured_mm`
: Only with *Measured metrics about the session's field centre* (`--metrics-about session`): the session centre the
  measured metrics were taken about, in mm; blank when the session had none. The Scans vs scans export gives each
  side's.

Profile metrics, `<stem>_measured` and `<stem>_calculated` (`_mm` added for sizes and offsets, `_deg` for the wedge angle)
: Profiles only: the metrics ticked in *Profile metrics…* (`--metrics` on the command line), in this order. **Bold**
  ones are the default set; the settings file says which were written. Flatness by variance is AAPM [TG-45](references.md)'s
  equation (1); TG-45, TG-142 and [TG-198](references.md) give no formula for symmetry and test its change from baseline. The two
  IEC metrics are as FauxPID gives them; they weren't checked against [the standard](references.md#standards-not-consulted).
  They are ratios: 100 is perfect, larger is worse. Sizes are projected to the nominal plane (100 cm from the
  source), and the 50% level is of the central-axis (CAX) dose, which for FFF and wedged fields isn't half the maximum.
  In a large FFF field that level is reached inside the real edge, so its width and penumbra are misplaced; the
  [edge check](comparison.md) of calculated doses finds FFF edges another way.

A curve that ends before its field edge has no width or centre, so these are blank on both sides: both field widths, CAX offset, flatness by ratio and
by CAX variance, and symmetry by point ratio and by area. The others cover their share of the part compared. `region_notes` says which curve ended.

| Metric | Column stem | Meaning |
|---|---|---|
| Field width, to the sample (FauxPID) | `field_width_to_sample` | Between the outermost samples above 50%, plus one sample spacing |
| **Field width (FWHM)** | `field_width` | Between the 50% points, interpolated between samples |
| **CAX offset** | `cax_offset` | The field centre's offset from the central axis; it moves in half-sample steps |
| **Flatness by variance** | `flatness_variance` | (max − min) / (max + min) × 100 over 80% of the field |
| Flatness by ratio (IEC) | `flatness_iec` | max / min × 100 over FauxPID's IEC region: the field less 2 cm up to 10 cm, 80% of it up to 30 cm, less 6 cm above; the same length comes off each edge |
| Flatness by CAX variance | `flatness_cax_variance` | (max − min) / CAX over the whole field. It reaches the 50% edges, so the penumbra sets most of it: about 0.5 even for a flat field |
| Flatness by CAX ratio | `flatness_cax_ratio` | max / CAX over 90% of the field |
| **Symmetry by CAX point difference** | `symmetry_point` | The largest (left − right) / CAX × 100 over mirrored points within 80% of the field; negative: the higher-position side is higher |
| Symmetry by point ratio (IEC) | `symmetry_iec` | Higher / lower × 100 for the mirrored pair with the largest difference, about the beam centre over FauxPID's IEC region |
| Symmetry by area | `symmetry_area` | (right − left) / (right + left) × 200 of the two halves' areas within 80% of the field, one value per sample (FauxPID's sum, so wrong on unevenly stepped scans) |
| Symmetry by area, integrated | `symmetry_area_integrated` | The same, each half integrated over position between the interpolated 50% edges, so the spacing doesn't matter |
| **Wedge angle at 10 cm deep** | `wedge_angle` | A wedged photon profile's angle as if scanned at 10 cm deep; blank for an open field ({ref}`how it's found <wedge-angle>`) |

`dmax_*`, `pdd_10cm_*`, `pdd_20cm_*`, `r50_*`
: Depth doses: the depth of maximum; the percentage depth dose at 10 and 20 cm (PDD(10 cm), PDD(20 cm), of the
  maximum); and the depth beyond the maximum where the dose falls to 50%. A "depth dose" on screen is the reports'
  percentage depth dose (PDD); `Pdd` in the exports is the same curve, and [TG-53](references.md) calls it FDD. R50 is the reports'
  electron beam quality index; on a photon curve R50 and R80 are given for convenience and aren't report quantities.

`region_preset`, `region_verdict`
: A preview ({ref}`By region <by-region>`). The report the regions are judged by (`MPPG 5.b`), and the pair's verdict by
  region: `fail` when any judged region fails, `pass` when at least one was judged and none failed, else `not judged`.
  The pass rate above is not changed by it. Every region column is blank for a pair the regions leave alone (an electron
  beam, a curve with no field to find), and `region_notes` says why.

`high_dose_max_percent`, `high_dose_mean_percent`, `high_dose_verdict`
: In the high-dose region: the largest difference, calculated less measured when the measurement is the reference, as a %
  of the local reference dose, with its sign; the mean of the signed differences; and `pass` or `fail` against 2%.

`penumbra_max_mm`, `penumbra_verdict`
: The largest distance, in mm, from a reference point in the penumbra to where the other curve has the same dose, on the
  same side of the field; positive toward higher positions. `pass` or `fail` against 2 mm.

`edge_shift_low_side_mm`, `edge_shift_high_side_mm`
: The evaluated curve's 50% point less the reference's, at the field edge on the low-position side and on the
  high-position side. Blank when either scan ends before that edge.

`tail_max_percent_of_max`, `tail_verdict`
: In the low-dose tail: the largest difference as a % of the reference curve's maximum, and `pass` or `fail` against 3%.

`shoulder_max_percent`, `buildup_max_mm`
: Reported and not judged: the largest difference in the shoulder, as a % of the local reference dose, and the largest
  distance in a depth dose's build-up.

`region_notes`
: What the regions need a reader to know: which curve ends before the field edge or inside the penumbra, a field off the axis, a field too small for a
  high-dose region, a penumbra dose the other curve never reaches, points at the end of the calculated dose.

`notes`
: Metrics that couldn't be taken, and fallbacks. For a wedged profile, how its angle was found, beside the header's.

`error`
: Why the pair couldn't be compared, when it couldn't.

`plot`
: The pair's plot, when one was drawn.

### `<stem>-unpaired.csv`

`scan_file`, `scan_number`, `curve`, `depth_mm`, `beam`
: The scan, as in the results.

`reason`
: Why no dose paired with it; or `unreadable:` or `unreadable dose:` and why, for a file, or a folder you may not open, that couldn't be read;
  or `header fix not used:` and why, for a header fix that named no scan. Doses are listed too: `dose not used:` for a coarser grid
  of the same algorithm, and `skipped dose:` for an electron field with a custom cutout ({doc}`scan-comparison`). A pair you ignored
  says `ignored;` and whether it had passed or failed ({ref}`Leaving out a problematic pair <ignored-pairs>`). One left out by
  *Newest only* says `left out:` and which scan is newer.

`header_check`
: As in the results.

### `<stem>-curves.csv`

`row`
: The results row.

`position_mm`, `measured_percent`, `calculated_percent`
: Each measured point, and the calculation at the same position, both in percent of the normalization value (the row's
  `normalization`). These are relative doses, whatever unit the scan's file states.

`point_value`
: The point's gamma, or for the strict test 0 for a pass and 1 for a failure. Empty where the point wasn't evaluated.

(wedge-angle)=
### The wedge angle

The angle a wedged photon profile would have at 10 cm deep, whatever depth it was scanned at, for each side of a pair:

- **Slope:** a straight line fitted to ln(dose) across the central half of the field, in the plane it was scanned in.
- **Depth dose:** how fast the dose falls with depth at 10 cm. The angle is the arctangent of the slope over this fall.
- **Dynamic wedges** (EDW) at 6, 10 and 15 MV, 10 × 10 to 20 × 20 cm, SSD 100 cm, scanned 1.5 to 30 cm deep: the fall and
  the correction from the scan's depth to 10 cm come from Monte Carlo simulated wedges. The 6 and 15 MV wedges use
  published segmented treatment tables ([6 MV](https://doi.org/10.1088/0031-9155/44/2/016),
  [15 MV](https://doi.org/10.1120/jacmp.v7i3.2186)); the 10 MV one is fitted to measurements, because none is published.
- **Anything else** (a larger field, another SSD or energy) uses the same session's depth dose of that wedge or of its
  open field; failing that, at 6, 10 and 15 MV, a nominal one. Neither is corrected for the scan's depth, and `notes` says so.
- **Blank** for open fields, electrons, fields under 10 × 10 cm, off-axis profiles and fields, and profiles across the wedge.

A dynamic wedge reads below its name at 10 × 10 cm (about 26° for a 30° wedge, 56° for a 60°) and within about 1° of it
at 20 × 20. A scan's header doesn't say whether a wedge is dynamic or a hard one, so a hard wedge along the inplane
direction is read as a dynamic one.

## Scans vs scans

*Export* makes one folder per export, `<reference>-vs-<evaluated>-<time>Z`, named by the two aliases and when they were compared (UTC). It holds
`<folder's name>-results.csv`, `<folder's name>-unpaired.csv`, `<folder's name>-log.txt`, and the chosen plots in `plots/<energy>/`. Headings use the
aliases; below, the names they start with, Reference and Evaluated.

`Row`
: The pair's number, as in the table and its plot's file name.

`Reference folder`, `Reference scan`, `Evaluated folder`, `Evaluated scan`
: Each set's folder, and the scan file and its number.

`Candidates`
: How many of the evaluated set's scans share this scan's beam, wedge included, and curve (*Ambiguous* in the table). Above 1, each is its own row:
  check which is meant.

`Energy`, `Field`, `Curve`, `Depth mm`
: The beam and curve.

`Reference scanned`, `Evaluated scanned`
: Each depth dose's scan direction, as `pdd_direction` above. The row's details say when the two differ.

`Reference detector`, `Evaluated detector`
: Each scan's detector, as `detector` above.

`Criterion`
: The criterion as the window writes it: the test, dose difference, DTA and low-dose threshold, global or local,
  the reference set's alias when it was changed, and the pass rate limit. For example `Gamma 1%/1 mm/10%, global, Commissioning reference, pass rate limit 95%`.

`Evaluated`, `Passed`, `Pass rate %`, `Mean gamma`, `Max gamma`
: As for doses vs scans.

`Constancy %`
: TG-142's beam profile constancy (Table II, 1% monthly): the mean of |other − reference| / reference, in %, over the
  central 80% of the reference field. DSC averages every reference point in the region where TG-142 uses a few chosen
  points. Both curves are normalized to the central axis, so the values are off-axis ratios; a profile normalized to
  its maximum (an off-axis field) isn't TG-142's quantity. The reference is the reference folder's scan.

`Depth shift mm`
: With *Depth shift*: how far the evaluated depth dose sits from the reference's.

`Normalization`
: How both curves were normalized.

For each metric, three columns: the reference's, the evaluated's, and evaluated − reference:

| Metric | Meaning |
|---|---|
| The ticked profile metrics | As in the Doses vs scans table above, named as in *Profile metrics…* ("field width mm", "flatness IEC %") |
| dmax mm | The depth of maximum |
| PDD(10 cm) %, PDD(20 cm) % | The percentage depth dose at 10 and 20 cm, of the maximum |
| R50 mm, R80 mm | The depth beyond the maximum where the dose falls to 50% and 80% |

`Regions by`, `Region verdict`, `High dose max % of local`, `High dose mean % of local`, `High dose verdict`, `Penumbra max mm`, `Penumbra verdict`, `Edge shift low side mm`, `Edge shift high side mm`, `Tail max % of maximum`, `Tail verdict`, `Shoulder max % of local`, `Build-up max mm`, `Region notes`
: A preview: the pair by region, the reference set's points judged. As `region_preset` to `region_notes` in the Doses vs
  scans table above. MPPG 5.b's tolerances are for a calculation against a measurement; between two measurements they are
  only a yardstick.

`Reference header fix`, `Evaluated header fix`
: The correction made to each scan's header, as `header_fix` above, with what the file says; empty when there was none.

`Reference header check`, `Evaluated header check`
: `agrees`, or what disagrees, as in `header_check` above.

`Reference repeat`, `Evaluated repeat`
: As `repeat` above.

`Error`, `Notes`, `Plot`, `DSC version`
: As above.

`…-unpaired.csv` has one column, `Line`: each scan nothing paired with, and the first thing that differs from
the nearest beam the other set measured; then header fixes that named no scan. Ignored pairs come first, then those *Newest only* left out.
