# Field edges of FFF beams

crcrewso, 2026-12-30: *"build the FFF jaw edge check, for now just for dose v dose with clear notes in the code,
documentation, and project notes about this limit and the reasons there-in"*.

Built in `JawEdgeCheck` (DSC.Library/Checks). It runs in *Doses vs doses* only.

## Method

- **Flattened beams** keep the 50% point: where the dose is half the dose at the field centre.
- **FFF beams** use the steepest fall. The dose falls from the centre all the way out, so half the centre's dose is
  reached inside the field. The dose still falls fastest at the jaw's shadow.
- **Window: 6 mm,** or three voxels where they are larger than 2 mm. The dose is sampled every 2 mm (or voxel) out from the
  centre, the largest fall between neighbours is found, and a parabola through it and the falls either side gives the edge.
- **It must look like an edge:** the dose more than halves from 10 mm inside to 10 mm outside. Otherwise the grid ended
  first, or there's no edge, and the field is *not checked*.
- **Tolerance:** 2 mm, as for flattened beams.

## The limit: calculated doses, in Doses vs doses

Scans, profile metrics and regions don't use this edge. Reasons:

1. **Scans are noisy, and the detector has a size.** Both blur or move the steepest point, by an amount not yet measured.
2. **A scan has nothing to check against.** Its file has no jaw position, only a field size typed into the header.
3. **It would change results people already have.** Field width, penumbra and the regions take 50% of the central axis for
   every beam. For large FFF fields that is well inside the real edge, so those results need care today.
4. **Penumbra also needs a level.** 80% and 20% of the axis mean nothing at an FFF field's edge. The profile has to be
   rescaled first, and there is more than one way to do that. crcrewso is to choose.

One neighbour: `ScanHeaderCheck.SteepestEdges` finds an FFF or wedged scan's field size for the header check. It has
its own, looser tolerance, and is unchanged.

**Before extending it to scans:** compare each FFF scan with the flattened scan of the same field, for each detector.

## What was measured

**The check on real doses:** two photon commissioning sets calculated with AAA and one with Acuros, 6 and 10 FFF, 1 to
40 cm fields. All 138 doses that could be checked agree. Of their 552 edges the worst is 0.22 mm from the jaw with AAA, and
0.62 mm with Acuros. The other 203 are arcs or shaped by the MLC.
Another 92 checkable FFF doses from other plans, all over 5 cm, agree too, the worst 0.51 mm out.

**An older finding disagrees:** on another set, in November, the inflection point matched the jaws only above 15 cm
([withdrawn note](withdrawn/comparison-studies.md), F10). That set wasn't at hand to recheck. Fields of 1 to 5 cm agree here.

**Where 50% of the axis falls instead,** mean distance from the jaw in mm, AAA, 10 cm deep (minus is inside the field):

| Field | 6 FFF | 10 FFF |
|---|---|---|
| 5 to 15 cm | 0.0 | -0.4 |
| 16 to 30 cm | -1.0 | -8.0 |
| over 30 cm | -5.6 | -51 |

**Window width,** with random noise added to the same FFF profiles, mean / worst distance from the jaw in mm:

| Window | 1 mm grid, no noise | 1 mm grid, 3% noise | 2.5 mm grid, no noise |
|---|---|---|---|
| 3 mm | 0.01 / 0.1 | 0.21 / 1.3 | 0.11 / 0.6 |
| **6 mm** | 0.10 / 0.2 | 0.15 / 0.6 | 0.11 / 0.6 |
| 9 mm | 0.24 / 0.4 | 0.25 / 0.7 | 0.23 / 0.7 |
| 15 mm | 0.58 / 1.1 | 0.58 / 1.3 | 0.31 / 1.0 |

On a 2.5 mm grid the window can't be under 7.5 mm, so its first two rows are the same.

**Weak spot, 5 mm grids:** the window is 15 mm, and edges were up to 1.7 mm out with nothing wrong. A small real error can
then pass 2 mm.

**Not tried:** off-axis FFF fields, collimator 45 or 315, and noise of 5% or more (it can hide the edge altogether).
