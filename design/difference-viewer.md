# The difference viewer (prototype, 2026-11-18)

crcrewso, 2026-11-18: NIfTI and NiiVue, *"since [they] are common components for other medical projects"*. This builds
step 1 of SS8 in the withdrawn study-store note (`withdrawn/study-store.md`), and much of step 2, with NiiVue in place of ScottPlot heatmaps. It is the *3D viewer* tab,
*View difference* on a result row, and `--viewer REFERENCE EVALUATED`.

Written before the renames of December 2026: source is now the reference, target the evaluated, cutoff the threshold, and the
page's *Threshold* is *Hide below*.

## The frame: the axis relative to the beam

crcrewso: *"The axis relative to the beam matters, the rest does not. So for static gantry x = Coll 0 x jaws, y = coll 0
y jaws, z = beam axis. Center of rotation is iso for dynamic gantry, center of phantom for static gantry."*

- `BeamFrame` (DSC.Library/Maps): x along the collimator-0 X jaws, y along the Y jaws
  (toward the gantry), z along the beam axis, **positive toward the source**, so depth runs down the screen. The
  collimator angle is ignored on purpose.
- **Origin:** the plan's isocentre for an arc, with the axes at gantry 0; the phantom's centre for a static gantry, at
  the beam's gantry angle. The phantom's centre is the middle of the box of voxels with any dose: Eclipse leaves dose
  outside the body at zero. With no plan, head first supine at gantry 0 is assumed and the note says so.
- **Refused, not guessed:** anything but head first supine, and couch angles other than 0, as `ScanGeometry` does.

## The files

- `DifferenceMap` computes, on the source (reference) grid:
  - the gamma index, run to its cap of 3 without stopping once a point passes, so each value is the point's gamma;
  - the signed difference, target minus source, as a percent of the source maximum.

  NaN marks points not evaluated: those below the cutoff, and those outside the target grid.
- `NiftiWriter` writes each as a single-file NIfTI-1 (float32). The voxel order is the grid's, and the sform and qform
  map voxels into the beam frame in mm, not into RAS. So NiiVue's "axial" view is across the beam, and its coronal
  view is the X jaws against depth.
- `DifferenceViewer` (Shared/Viewer) writes `dose.nii`, `gamma.nii`, `percent.nii` and `info.json` to a temporary
  folder, one per pair and criterion inside the session's own (`MapFolders`).
- `ViewerServer` serves them, the page and NiiVue on 127.0.0.1, at a random port and path. Nothing leaves the machine.

## Speed, and what is kept (2026-12-24)

crcrewso: *"maybe it should check for gpu, if gpu then load both initial volumes as float, and calculate, if not gpu then
fall back to cpu"*, and *"if the user asks to explore a different set, the old set(s) should remain loaded to some maximum"*.

- **`OpenClGamma`** (DSC.Library/Gamma) is `GammaShell`'s search in OpenCL, in float: the same shells and steps, over the
  points still searching. Positions are a whole cell and a remainder, so a large grid costs no precision.
  - A gamma within max(0.0001, 0.000004 / the dose criterion as a fraction) of 1 is computed again by `GammaShell` in
    double, so passes and failures are the comparison's. The band is an estimate of float's rounding, checked by the tests and the
    pairs below, not proved.
  - Work goes to the card in pieces of about 40 ms, so the screen keeps drawing and Windows' 2 s limit isn't reached.
  - It returns null for what it doesn't do (a single plane, no maximum gamma, a random subset, a dose that isn't finite), and
    `GammaShell` runs.
- **`ViewerMemory`** (Shared/Viewer) keeps doses, on the card and in memory, and remembers finished maps. Each has a 1 GB limit;
  the one used longest ago goes first. A dose is known by path, size, date and scale, so a changed file is read again.
- **The search stops early** (2026-12-29), here and in a comparison: interpolated doses lie between their cells' corners and
  change no faster than those corners' steepest difference, so a point no farther shell can help is finished, and a group of
  neighbouring samples too far from the dose is skipped after its first. Neither changes a result.
- **Starting the card** took 0.3 to 0.9 s, and 14 s in Windows Sandbox. After 2 s, maps go to the CPU until it's ready. Closing DSC
  while the card is still starting leaves the process running, without a window, until the driver returns: 9 s in Sandbox.
- **`MapFolders`**: one folder per session with a lock file beside it. The maps are deleted when DSC closes; a session that
  crashed is cleaned up by the next one's first map, and one still running is never touched.
- **Measured** on a Radeon RX 9070 XT and a CPU at 14 threads: P1Ref against P1 Acuros, X-100, 200 × 201 × 201 against
  201 × 202 × 204 points, 2,862,112 analyzed, cap 3.

  | Criterion | CPU | Card, doses sent | Card, doses kept | Failing, both | Largest gamma difference |
  |---|---|---|---|---|---|
  | 3%/2 mm | 6.7 s | 0.30 s | 0.19 s | 3,583 | 0.0000064 |
  | 1%/1 mm | 82.6 s | 1.03 s | 0.57 s | 500,661 | 0.0000201 |

## The page

- **NiiVue 0.69.0** (BSD-2), vendored as `Viewer/assets/niivue.umd.js`, with its licence and sha512 check noted in
  `NIIVUE-LICENSE.txt`. It works offline, and needs WebGL2.
- **Threshold** (crcrewso): values whose size is below it are transparent. At 1, gamma under 1 is hidden, and so is
  every difference between −1% and +1%. Positive differences are drawn warm and negative ones cool, gamma yellow to
  red, all opaque from the threshold up (NiiVue's own warm and winter stop at half opacity, which left 3D mostly grey).
- **Views:** slices and 3D, 3D alone, or slices alone. In 3D, "Dose only" draws the phantom as a lit surface, with
  low dose half-clear so a ray looks past the under-dosed edge voxel. "Cut" (crcrewso: "it should follow the viewer crosshair in that axis and completely remove one side") removes everything on one
  side of a plane through the crosshair, across x, y or z, dose and overlay alike (`isClipAllVolumes`), and moves as the
  crosshair moves.
- **Clicking** reads out x, y and z in the frame, the distance off axis, the dose, gamma and the difference.
- **Settings from the address**, for links and captures: `?show=percent&threshold=1&top=10&view=render&cut=x&side=low&at=20,0,0&azimuth=120&elevation=25` (`at` places the crosshair, in mm in the frame).

## Checks (2026-11-18)

- **Orientation, static:** E15V15 Prod `AllMFields 15x`, gantry 0. "Dose only" in 3D shows the 10 × 10 field as a
  bright square on the phantom's top face. The slices along the beam put the source at the top.
- **Orientation, arc:** TrueBeamA `CalcJT 06 MV`, field JT C, a clockwise arc from gantry 181. It shows a bright band
  around the phantom's curved surface. Surface dose is 18–33% of the maximum over frame y −86 to +2 mm, against
  1–5% outside that band.
- **A poorly matching pair:** E15V15 Prod vs TrueBeamA (PRD-After), `AllMFields 15x`.
  - Gamma 3%/2 mm (10% cutoff) passes 30.6%; the 2026-11-18 SS-Q6 run's 3%/2 mm DTA gave 28.5%.
  - On the central axis the difference runs from −17% at the surface, through 0 near dmax, to +11% at 15 cm. The
    target penetrates further: a depth-dose difference, not a scale factor.
  - That run's Energy column reads 6 MV for this "15x" field; the plan itself isn't checked.
- **Hosts:**
  - Avalonia's `NativeWebView` (Avalonia.Controls.WebView 12.1.2, MIT) runs it, also on WebKitGTK. GTK must use its X11
    backend to embed, so the app sets `GDK_BACKEND=x11` on Linux at start; Avalonia itself runs on X11.
  - Headless Chrome runs it with SwiftShader.
  - The Claude desktop app's browser pane has no WebGL2.

## Not done

- The graphics card gamma has run on an AMD card on Windows and an Intel one on Linux. NVIDIA is untested.
- The point context of SS4 (depth from the surface, distance from the 50% edge) is not shown: those wait on the surface
  and field-edge conventions being unified.
