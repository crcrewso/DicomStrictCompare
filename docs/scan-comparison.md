# How scans are compared

What the two scans tabs do with a folder of PTW `.mcc` scans. DSC.Profiles does the same from the command line.

## Which scans pair

Pairing goes by what each scan's header says, never by file names. A scan that pairs with nothing is listed on
*Unpaired*, with the reason.

**With a dose** (Doses vs scans), the plan beam must be the same field:

- modality, energy and FFF;
- field size and centre along the tank's two axes, within 0.5 mm, from the jaws turned by the collimator, or from the
  applicator for electrons. An electron dose with a custom cutout is skipped, and *Unpaired* names it;
- wedge angle, and IN or OUT. When the header gives an angle but no direction, it's taken from the scan's comment
  ("Y1 IN"), else from an inplane profile's slope, and the row's notes say which;
- SSD, where the plan states one.

Of the doses that match, a scan pairs with the **finest grid of each algorithm**, so AAA and AXB give two rows. The
others are listed under *Unpaired* as not used.

**With another scan** (Scans vs scans), a reference scan pairs with every evaluated scan that has the same beam and curve:

- the beam: modality, energy, FFF, field, SSD, gantry, collimator and wedge angle;
- the curve: depth dose or profile, depth, off-axis position and angle, and IN or OUT for a profile along a wedge.

A curve that the evaluated set measured more than once gives a row for each, marked *Ambiguous*.

## When a header is wrong

Pairing trusts the header, so each axis profile is checked against it. *Header* says "check" when:

- the field measured between the steepest points of the penumbrae is more than 15% off the header's;
- the header says open, but a photon field slopes more than 3% from side to side. Fields under 3 cm or off the axis
  aren't checked for this;
- a wedged scan slopes the opposite way to its dose (*looks mirrored*).

A flag changes nothing else: the scan is still paired and compared as its header says.

***Fix scan header…*** corrects energy, FFF, field size and centre, SSD, depth, wedge, a profile's direction, or a mirrored
axis, for one scan or every scan in its file. For a half field whose header gives the full size, correct both: 30 cm with
one half blocked is 150 mm, centre 75 or -75 mm. The rows are recalculated at once. *Apply* does the same and leaves the form open. Fixes are kept
in `dsc-header-fixes.json` in the scans folder. The scan files are never changed.

A run reads that file by itself, from the folder you chose and not from its sub-folders, and says so:

- *Header* says "fixed" for each scan it corrected. The hover text gives the new values and what the file says.
- *Show*, *Header fixed* lists those rows.
- The status line counts the scans corrected, and any fix that named no scan. *Unpaired* lists those fixes, with why.

(ignored-pairs)=

## Leaving out a problematic pair

When a scan is problematic, right-click its pair and choose **Ignore this pair**, on either scans tab. The pair leaves the
table, the counts, the results file and the plots. The pairs below it move up a number.

- The status line counts the ignored pairs. *Unpaired* and `…-unpaired.csv` list each one, and whether it had passed or failed.
- To bring one back, choose *Show*, *Ignored*, then right-click it and choose **Stop ignoring this pair**.
- Later runs leave it out too, DSC.Profiles' included. The choice is kept in `dsc-ignored-pairs.json` in the scans folder,
  or the reference folder on Scans vs scans. The scan files aren't changed.
- A scan measured again, or a dose calculated again, is a new pair and is listed.

(repeated-scans)=

## Scans measured more than once

A folder often holds the same scan several times: measured again, or copied. The newest one, by the date and time measured in
its header, is the current one. The others are flagged in the *Repeat* column:

- **outdated:** the same scan was measured again later. The hover text names the newer one, and says when it is shorter,
  as a yearly check of a commissioning scan often is.
- **copy:** another file holds the same readings, measured at the same time.

"The same scan" is the same linac, detector (serial number too), beam, field and centre, wedge, curve, depth and direction. Two
versions of one measurement, such as raw and processed, have one time and different readings, and neither is flagged.

- Outdated scans stay in the table. *Show*, *Outdated* lists them.
- Tick **Newest only** to leave them out of the table, the counts, the results file and the plots; *Unpaired* lists each one. DSC.Profiles has
  `--newest-only`.
- Ignoring the newest scan's pair brings the one before it back.

**A merged file can use one scan number several times.** Each of those scans then gets a letter: 1a, 1b, 1c. A header fix saved
earlier for "scan 1" of such a file isn't used, as it doesn't say which scan it's for; *Unpaired* says so. Fix the right one again.

## Where a scan lies in the dose

- **Only head first supine, at gantry and couch 0.**
- **Depth** is from the water surface: the plan's surface entry point, else its SSD, else the scan's SSD. The dose's own
  surface is always checked against it.
- **Crossplane** runs toward the patient's left, and **inplane** from the gantry toward the feet, as a tank is normally
  set up. If yours was turned round, mark the scans *Mirrored* in the header fix.
- **Diagonal scans** are read from the dose along their own line, 45° between the axes. Which of the two diagonals a file
  means is assumed, not confirmed. An open square field reads the same along either.

## How the curves are compared

- **Normalization:** a depth dose to its maximum. A profile to its central axis, or to its maximum when either side's
  central axis is under 80% of its maximum (an off-axis field).
- **Test:** gamma, or the strict test along the scan ({doc}`comparison`). The reference is the measurement, unless you
  choose the calculation; in Scans vs scans, the reference folder's scan. The reference's points are the ones tested.
- **Percentages:** the threshold and a global dose difference are percentages of the reference curve's highest value, after
  normalization. That is what *Global reference dose* means on the scans tabs; the central-axis and volume maxima of
  {doc}`comparison` are for dose grids only. A profile normalized to its central axis goes above 100% where it rises
  off the axis (horns, a wedge), so there 1% is a little more than 1% of the central-axis dose.
- **Verdict:** a pair passes when at least *Pass rate limit %* of its points pass: 95% to start with. DSC.Profiles asks
  for every point.
- **A scan's values are readings, never an absolute dose.** Scans are often saved in Gy without being absolute, so DSC
  compares only relative curves, and gives a raw reading in arbitrary units (a.u.) whatever unit the file states.
- **Scans are compared as relative dose.** DSC doesn't convert depth ionization to dose, so export electron depth scans
  already converted. R50 is then the R50 of dose, not R50,ion ([TRS-398](references.md) §7.3.2).

### Depth shift

*Depth shift* looks for the shift that best lines up two depth doses, for detectors with different effective points of
measurement. It's off by default. It takes the smallest mean squared difference from 5 to 50 mm deep, where the
measurement is at least 85% of its maximum.

(session-pdd)=
### Scaling by the session's PDD

Normally each curve is normalized on its own, so a profile whose level is wrong at its depth still looks right. *Scale by
session PDD* (Doses vs scans, off by default) puts a session's curves on one scale instead: the scans are divided by the
session PDD's reading at dmax, and the doses by their 3 × 3 central-axis dose at that depth.

A session is the same file, detector and beam. One with no PDD on the axis, or with several, keeps the usual
normalization, and its rows say so. With *Depth shift* too, the PDD's shift applies to its profiles.

A file can also be a processed set, put together from scans of different days. Its curves are still scaled by its PDD, and a
row whose PDD is from another day says so. If such a profile's level looks off, check that the two readings share one scale:
detector gain, reference and processing can differ between days. Or untick *Scale by session PDD*, so each curve is normalized
on its own.

(by-region)=
## By region (preview)

A preview. Its boundaries were set on about 2,000 measured photon scans against calculated doses, and may still change.

- **In the table:** *Regions* says "pass", "fail" with each failing region and its worst value ("fail: penumbra +2.60 mm"),
  or "not judged". "pass, one edge not judged" means a curve ends before the field edge on one side, so only the other was checked.
- **In the figure:** each penumbra is a shaded band, the low-dose tail a fainter one, and a dotted line marks each end of
  the central part; on a depth dose, a dotted line marks the depth of maximum. The box lists each region's worst value, and
  any edge that wasn't judged. The line under the figure adds the notes: what was left out, and why.
- **In the export:** a column for each number ({doc}`results`). **It adds to the pass rate above and changes none of
it.**

A commissioning report doesn't judge a whole curve by one number. It sorts the points into regions and gives each its own
kind of limit: a percentage inside the field, a distance at its edge. DSC sorts the **reference** curve's points, and
judges each region against [MPPG 5.b](references.md)'s Table 6:

| Region | Where | Judged by | MPPG 5.b |
|---|---|---|---|
| **High dose** | the central 80% of the width between the reference's 50% points, and at least 5 mm inside them; on a depth dose, from the depth of maximum on | the difference as a % of the local reference dose | 2%; 5% is shown as the hard limit |
| **Shoulder** | between the central part and the penumbra | the same | reported, not judged |
| **Penumbra** | from 80% of the central-axis value, at most 5 mm inside the 50% edge, to 8 mm past it | the distance, along the scan, to where the other curve has the same dose | 2 mm |
| **Low-dose tail** | from 8 mm to 5 cm beyond the 50% edge | the difference as a % of the reference's maximum | 3% |
| **Beyond the tail** | farther out | the same | reported, not judged |
| **Build-up** | a depth dose from the surface to the depth of maximum | the distance, as the penumbra | reported, not judged: MPPG gives it no tolerance |

- **The boundaries are DSC's, not MPPG's.** MPPG names the three regions and their tolerances without saying where one
  ends and the next begins. The central 80%, the 80% point and the 5 mm inside the edge are [TG-53](references.md)'s. The
  8 mm, the 5 mm that a high-dose region keeps from the edge, and the end of a depth dose are DSC's own.
- **The 2% and 5%:** MPPG's 2% is for a field with one parameter changed from reference conditions, and its 5% for several
  (off axis under a wedge, say). DSC judges against 2% and counts the points over 5%.
- **The detector is in the penumbra's number.** A scanning chamber widens a measured penumbra by an amount comparable with
  the 2 mm tolerance. Read a penumbra result with the *Detector* column beside it.
- **Why 8 mm.** Nearer the edge the dose still falls by about 5% of the maximum per mm, so a shift of 0.6 mm, well inside
  the penumbra's 2 mm, would fail the tail's 3%. A distance suits that slope. Farther out, where the curve is nearly level,
  a small dose difference is a long distance, and a percentage suits it better.
- **Small fields.** Below about 5 cm, 80% of the width comes nearer the edge than 5 mm, so the high-dose region is
  narrower. A field of about 1 cm has none, and the notes say so.
- **The end of a depth dose.** The last 5 mm of the calculated dose isn't judged, because the dose drops off where the
  phantom ends.
- **A field with no flat part** (FFF, wedged) is sorted by the same rule. "High dose" is MPPG's name for the region, not a
  claim that it is flat.
- **Left on the pass rate alone:** electron beams, for which MPPG gives one 3%/3 mm line and no regions.
- The two edges are also compared directly: how far the evaluated curve's 50% point is from the reference's, each side.

## What else each row gives

- **Constancy:** the mean difference over the central 80% of the reference field.
- **Profile metrics** and **depth-dose metrics** for both curves: {doc}`results` defines each one.
- **The pair by region,** in the exports ({ref}`above <by-region>`).
