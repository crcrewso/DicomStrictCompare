# Preparing your doses

How to calculate and export RT Doses so that they pair, and so that a difference means what you think it does. DSC never
changes a dose file.

## Export

- **One RT Dose per field,** not a plan sum. A sum hides which field differs, and has no single beam to compare a scan with.
- **The RT Plans too,** in the same folder or below it. Without its plan a dose has no beam: criteria for photons or
  electrons only don't apply to it, and it can't be compared with a scan.
- **Absolute dose, in Gy.** Relative doses haven't been tested, and the scans tabs refuse them.
- **One folder per set:** the reference calculation in one, the calculation under test in another.

## So that doses pair

- **Keep plan labels and beam names the same in both sets.** That is what pairs them by default. If they can't be the same,
  [match by beam parameters](#matching-by-beam-parameters) instead.
- **Put the algorithm in the plan label or beam name,** for example "AAA" or "AXB". Eclipse's exports don't record it. The words
  DSC looks for are under *Settings, Algorithm names*.
- **Leave out old copies.** When several doses share a plan label and beam name, every pairing is compared and the worst is
  shown, so one stale export can fail a field.

## So that the numbers are comparable

- **The same MU on both sides.** Doses are compared as they are, and different MU are flagged, not corrected.
- **The same grid spacing and extent,** if you can. A pair is compared only where the two overlap, and the strict test steps
  at the coarser spacing.
- **The same phantom and setup:** size, SSD, isocentre and any density override.

*Match* pairs the doses in seconds without comparing them. Use it to check a set before a long run.

## For comparing with scans

- **Head first supine, gantry and couch at 0.** Others are refused.
- **A water phantom larger than the scans.** Scan points outside the dose grid are left out and counted.
- **The scans' SSD and field sizes.** Fields must agree within 0.5 mm.
- **A fine grid.** The dose is interpolated between grid points, so a coarse grid rounds off the penumbra and the build-up. When
  several doses match a scan, each algorithm's finest grid is used.
- **Electron fields without a custom cutout.** One with a cutout is skipped, and *Unpaired* names it.
