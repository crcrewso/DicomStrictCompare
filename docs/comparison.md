# How doses are compared

What *Doses vs doses* does between choosing two folders and showing a pass rate. {doc}`results` describes each column.

## Which doses pair

Doses pair when they share a key, chosen with *Match doses by*: the plan label and beam name, the same with the
patient, or the beam's own parameters. Doses that pair with nothing are listed on *Unpaired*, never skipped silently.

- **The algorithm is part of the key,** so AAA pairs only with AAA. Eclipse's exports don't record it, so it's read from
  the plan label and beam name, by the words in *Settings, Algorithm names*. When they have none, the folder's
  *Algorithm* box is used. A dose with no algorithm, or whose names give two, pairs only with others that have none.
- **When several doses share a key,** every reference and evaluated pairing of it is compared, and each criterion keeps
  the worst: a pairing that couldn't be compared first, then the lowest pass rate, then the most failed points. The row
  names the two files and says *worst of N* under *Ambiguous*.
- **When every criterion applies to one beam type,** photons or electrons, the other's doses are left out before pairing.
  The summary counts them.
- **Doses are never normalized to each other.** The one scaling offered is by the plans' MU ratio, off by default
  ([Matching by beam parameters](#matching-by-beam-parameters)).

(global-reference-dose)=
## The global reference dose

The threshold, and a global dose difference, are percentages of one dose: the global reference dose. It only sets what
100% is; nothing is rescaled.

- **CAX maximum** (the default): the highest dose on the reference's central axis (CAX) or, for an arc, the dose at the
  isocentre. Either is the mean of 3 × 3 voxels. It's used when all of these hold; otherwise the volume maximum is, and the row says why:
  - the reference dose has a plan, with an isocentre;
  - a static beam is at gantry and couch 0;
  - the jaws hold the axis between them, each pair's two edges within 10 mm of the same distance from it;
  - the axis (for an arc, the isocentre) is inside the grid.
- **Volume maximum:** the reference grid's highest voxel.

Every row names the one it used, under *Global ref. dose*.

(which-points)=
## Which points are tested

The two doses are compared point by point where their grids overlap:

- **The strict test** starts at the corner of the overlap and steps by the coarser spacing on each axis. When the two grids
  are aligned, those are the coarser grid's voxels. Where a point doesn't fall on a voxel, the dose there is read
  between voxels (trilinear interpolation).
- **Gamma** takes the reference grid's own points.
- **Grids less than 0.1% of a voxel apart count as aligned,** on each axis: 0.0025 mm for a 2.5 mm grid, 0.1% of the finer
  spacing when they differ. A shift that small is rounding in a file, not a difference in dose, so the evaluated grid is
  taken to lie on the reference's voxels, and the row doesn't mention it. A larger shift is compared as it is.

A point counts when the **reference** dose there is at least *Threshold %* of the global
reference dose. The evaluated dose has no say in this, so one that falls far below the reference fails instead of being left out.

The threshold follows the gamma convention ([TG-218](references.md) recommends 10%). [TRS-430](references.md), [TG-53](references.md) and [MPPG 5.a](references.md) give the low-dose
region its own looser criterion instead, so a DSC pass rate can't be read against their tables.

## The strict test

TG-218's composite test, with a quick stand-in for the distance search. A point passes when either holds:

1. **Dose difference:** the two doses differ by no more than *Dose difference %* of the global reference dose
   (*global*), or of the reference dose at that point (*local*). For example, a reference dose of 12.1 Gy against an evaluated 15.0 Gy, with a 100 Gy
   global reference dose and 3%, passes globally (2.9 Gy against 3 Gy) and fails locally (2.9 Gy against 0.36 Gy).
2. **Distance:** with *DTA mm* above 0, the evaluated dose lies between the lowest and highest of the reference doses
   that distance away along ±x, ±y and ±z.

![Left: a point and the six places, DTA mm away along each axis, where the reference dose is read. Right: along one axis, an evaluated dose passes within the dose difference or between the lowest and highest of those reference doses, and fails outside both](images/strict-test.svg)

In symbols, $D_r$ and $D_e$ are the reference and evaluated doses at a point $\mathbf{r}$, $D_g$ is the global reference
dose, $p$ is *Dose difference %* and $\Delta d$ is *DTA mm*. The dose difference allowed at that point is

$$
\Delta D(\mathbf{r}) = \frac{p}{100} \times \begin{cases} D_g & \text{global} \\ D_r(\mathbf{r}) & \text{local} \end{cases}
$$

and the point passes on dose difference when

$$
\left| D_e(\mathbf{r}) - D_r(\mathbf{r}) \right| \le \Delta D(\mathbf{r})
$$

or on distance when

$$
\min_{\mathbf{u}} D_r(\mathbf{r} + \Delta d\,\mathbf{u}) \;\le\; D_e(\mathbf{r}) \;\le\; \max_{\mathbf{u}} D_r(\mathbf{r} + \Delta d\,\mathbf{u})
$$

where $\mathbf{u}$ is each of the six directions, ±x, ±y and ±z, that stays inside both grids. If none
does, the point fails on distance.

That stands in for the distance to agreement itself, the distance to the nearest place where the reference has the
evaluated dose, which a full search would find:

$$
\mathrm{DTA}(\mathbf{r}) = \min \left\{ \left| \mathbf{s} - \mathbf{r} \right| \;:\; D_r(\mathbf{s}) = D_e(\mathbf{r}) \right\} \le \Delta d
$$

**The stand-in is never more lenient than a full search.** If the evaluated dose lies between two of those reference
doses, the reference takes that dose somewhere on the way between them, within the distance. It can fail a point that a
full search would pass, for example where the matching dose lies only off the axes.

## Gamma

A criterion with *Gamma* ticked uses the gamma index instead, with the same dose difference, distance and threshold.
It combines the two into one number for each point:

$$
\gamma(\mathbf{r}) = \min_{\mathbf{s}} \sqrt{ \frac{\left| \mathbf{s} - \mathbf{r} \right|^2}{\Delta d^2} + \frac{\left( D_e(\mathbf{s}) - D_r(\mathbf{r}) \right)^2}{\Delta D(\mathbf{r})^2} }
$$

The symbols are the strict test's, and $\mathbf{s}$ is any place in the evaluated dose, read between its voxels in steps of
at most a tenth of *DTA mm*. **A point passes when $\gamma \le 1$.** On the scans tabs both tests search along the scan only.

![Gamma, along one direction. The reference point is at the centre of a circle whose radius is DTA mm sideways and the allowed dose difference upwards. Where the evaluated dose comes inside the circle the point passes; where it stays outside, it fails](images/gamma.svg)

Drawn with *DTA mm* and $\Delta D$ the same length, $\gamma$ is the shortest distance from the reference point to the
evaluated dose, and the circle is $\gamma = 1$.

It's a port of pymedphys' gamma. On 7 pairs of the test doses at 10 criteria (0.1%/0.1 mm to 10%/10 mm, global and local), it
gave pymedphys 0.41.0's counts exactly in all 70 cases. The scripts to repeat this are in
[`benchmarks/gamma-pymedphys`](https://github.com/crcrewso/DicomStrictCompare/tree/main/DicomStrictCompare/benchmarks/gamma-pymedphys).

- Gamma is slightly more forgiving than the composite test (TG-218 §2.E), so the two pass rates aren't
  interchangeable.
- A reference point outside the evaluated grid is tested if the search, which goes 1.1 × *DTA mm*, reaches the grid.
  Farther out it's left out, not failed, as in pymedphys.

## The pass rate

The points that passed, as a percentage of the points tested. **100% means the doses agree everywhere under that
criterion.** Doses vs doses gives the rate alone, with no verdict: what is good enough is yours to decide. The scans tabs
do give one, against *Pass rate limit %*.

**Byte-identical pairs skip the test.** When two grids have the same geometry (to 0.1% of a voxel, as above) and every dose the same bits, every
voxel counts as compared and passing, and *Checks* begins "identical, byte for byte".

## Checks made before any dose is compared

- **Header checks:** the two sides' files and plans are compared, and *Checks* says what differs. Rows are coloured
  (⚠) for what changes the numbers' meaning: grid spacing 1.5 times apart or more, dose units, type or summation, or any
  beam setting. The full list is under {doc}`results`. Eclipse's heterogeneity tag records an HU override
  but not a material one, so it neither shows nor rules out a difference.
- **Edge check:** for static, open photon fields, each dose's edges at 10 cm deep against its own plan's jaws; over 2 mm is
  reported. Wedged, MLC-shaped and electron fields aren't checked.
  - **Flattened beams:** the edge is the 50% point, half the dose at the field centre.
  - **FFF beams:** the edge is where the dose falls fastest, read over 6 mm, or three voxels where they are larger than 2 mm. An FFF
    beam's dose falls all the way out from the centre, so in a large field its 50% point is well inside the real edge.
  - **The FFF edge is for calculated doses only,** here in *Doses vs doses*. It isn't used for scans, whose noise and detector size
    move the steepest point, and which have no jaw position to check against. Field width, penumbra and the
    [regions](scan-comparison.md) still use 50% of the central axis for every beam, so read them with care for large FFF fields.

## Engines

**Every strict test traces back to one comparison, written and validated by hand.** It came first, and it's kept to be easy
to understand before anything else: it visits each point in turn and applies the rules above in order, with nothing
done for speed. You can read it in one file,
[`HandWrittenComparer.cs`](https://github.com/crcrewso/DicomStrictCompare/blob/main/DicomStrictCompare/DSC.Library/Comparing/HandWrittenComparer.cs).

- **The faster engines are held to it.** Each must give its counts exactly, on 9 pairs of real doses at 4 criteria and on
  200 random cases. They skip points that can't reach the threshold. The scans tabs' strict test is held to it too, along
  a line.
- **You can always go back to it.** It's the *Hand-written original* engine under *Settings*, and the one a new
  installation starts with. To check any result, run the same doses with it.
- **A strict test never changes engine on its own.** If the graphics card can't be used, the run stops and says so.
- **Gamma traces back to pymedphys** instead, as above. The plain search ported from it is kept as well, and the faster ones
  are held to that.

**Float on the graphics card is the exception,** and is off by default. Many consumer cards run double precision far
slower than float; in float, a point within rounding of a limit may go the other way, a few in millions.

**Gamma uses the graphics card** when the graphics-card engine is chosen, whatever the precision setting: it runs in
float, and a point near 1, or one that turns on the evaluated grid's very edge, is computed again in double, so the
counts are the CPU's. Gamma criteria that share a distance are searched together, on either, so a second or third one
costs little.

*Threads* defaults to one per full-speed physical core. *Pairs at once*, at 0, is as many as fit in half the free memory.

## In the 3D viewer

- **The counts are the row's.** The viewer takes the row's own criterion and global reference dose. Its gamma runs in
  float on a graphics card, with points near 1 computed again in double, or on the CPU when there's no card. A
  byte-identical pair is the exception: the row counts every voxel, the viewer only those above the threshold.
- **The frame is the beam's:** x along the collimator-0 X jaws, y along the Y jaws toward the gantry, z along the beam
  toward the source. The origin is the isocentre for an arc, and the phantom's centre for a static gantry.
- **Only head first supine at couch 0.** A plan that doesn't state its position is taken as head first supine, and the
  frame's note says so. Any other position is refused.
- **The strict test's failures** are drawn at each voxel's nearest comparison point.
- **Nothing leaves your computer:** the page is served to this machine alone.

## Where the methods come from

- **Distance to agreement:** [Van Dyk et al. 1993](https://doi.org/10.1016/0360-3016(93)90206-B).
- **The composite test:** [Harms et al. 1998](https://doi.org/10.1118/1.598363).
- **Gamma:** [Low et al. 1998](https://doi.org/10.1118/1.598248), as implemented in
  [pymedphys](https://doi.org/10.21105/joss.04555).

{doc}`references` lists these in full, with every report the guide cites.
