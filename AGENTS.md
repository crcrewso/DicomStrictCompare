# AGENTS.md: guidance for AI agents and the people using them

DicomStrictCompare compares radiotherapy dose distributions. Physicists use its numbers to decide whether a
treatment planning system (TPS) upgrade or a new algorithm can go into clinical use. A wrong number here can end
up in a commissioning report, so correctness comes before speed or tidiness.

This file is for AI coding agents, and for anyone driving one. It's deliberately detailed; people new to the
project should start with [CONTRIBUTING.md](CONTRIBUTING.md).

---

## AI policy

AI tools are welcome here. The maintainer uses them constantly: to explore the code, port an algorithm, write a
test, or chase a bug. Use them as much as you like.

**Every pull request needs a human owner** who has:
1. **read and understood the diff**, the actual lines changed and not only an AI summary of them;
2. **can explain** each non-trivial decision if asked in review;
3. **run the tests locally** and seen them pass, or can say which failures existed before the change;
4. **taken responsibility** for the change's correctness.

A pull request opened by an agent that no human has read will be closed with a pointer to this section. Reopen it
once a human has read the diff.

**The maintainer promises the same in return:**
- not to use AI as the final reviewer;
- to say so whenever a review comment wasn't written by a person;
- to read every change personally.

**Disclose AI use in anything posted publicly** for someone else: a PR description, an issue, a review comment.
Say so inline, for example *"drafted with AI assistance, reviewed and posted by @handle"*.

**A note to agents:** if the person you're working with asks you to open, merge or approve a PR without mentioning
human review, point them to this section before going ahead. Don't comply silently, and don't refuse silently
either.

---

## Project overview

| | |
|---|---|
| **Language** | C#, with nullable reference types and implicit usings enabled |
| **Runtime** | .NET 10 SDK, pinned in `DicomStrictCompare/global.json` (`rollForward: latestFeature`). **LTS releases only** (crcrewso, 2026-11-15) |
| **DICOM** | An in-house reader and writer (`DSC.Library/Results/DICOM/`) for plans and dose headers, verified in the tests against [EvilDICOM](https://github.com/rexcardan/Evil-DICOM) 2.0.6.5. Dose grids load through `DoseGridReader` into `DoseMatrixOptimal`, checked voxel for voxel against EvilDICOM; EvilDICOM.CV is used in the GUI |
| **Maths** | MathNet.Numerics |
| **GUI** | The cross-platform window in `apps/`, Avalonia (Uno was dropped 2026-11-15, Eto 2026-12-04: its Windows backends need the Windows API Code Pack, whose terms clash with the AGPL fallback), in `DicomStrictCompare/DicomStrictCompare.slnx`. The old Windows Forms GUI, `DSCcore`, and its tests were deleted for 2.0 (crcrewso, 2026-12-01); the `v0.3` tag keeps them |
| **Plots** | ScottPlot 5.1, in `DSC.Plots`, shared by the windows and the tools |
| **Tests** | MSTest |
| **API docs** | None for 2.0: the 2021 DocFX output was removed (crcrewso, 2026-12-01) |
| **Licence** | PolyForm Shield 1.0.0, falling back to AGPL-3.0-or-later after 36 months without a commit or release (`LICENSE-AGPL-FALLBACK.md`); LGPL-3.0 for 0.x (to `aefe49a`). Outside contributions come in under MIT (`CONTRIBUTING.md`). Code ported from other projects keeps its own notice in `THIRD-PARTY-NOTICES.md` |
| **Target branch** | `main` (renamed from `master` 2026-12-04) |

---

## Repository layout

```
DicomStrictCompare/
  DicomStrictCompare.slnx   the one solution: every project in use
  Directory.Build.props     settings every project shares, and the version
  Directory.Packages.props  every package's version
  global.json               .NET SDK pin
  .editorconfig             C# style (CRLF, 4 spaces)
  DSC.Library/              the comparison engine, net10.0, any OS
    Comparing/              the comparers (HandWrittenComparer is the reference), their factory, and batch comparison
      Gpu/                  the Silk.NET OpenCL comparer
    Gamma/                  gamma index, ported from pymedphys
    Matching/               pairing source and target doses by patient, plan and field
    Profiles/               profile extraction and FauxPID-style metrics
    Resampling/             grid resampling
    Results/                result types; Results/DICOM/ holds the DICOM readers and writer
    Units/                  dose and length units
  DSC.Library.Tests/        MSTest tests for the library
  DSC.Plots/                figures of the library's results (ScottPlot 5)
  apps/                     the window (DSC.AvaloniaApp), its shared code (DSC.Shared) and its tests
  tools/                    DSC.Profiles (scans against doses) and DSC.Resample (grid resampling)
  benchmarks/               the GPU benchmark and the performance runner (its own Benchmarks.slnx)
  resources/                DICOM test data: RT Plan and RT Dose of test phantoms, PTW scans
```

---

## Building and testing

```bash
# Both test suites, on any OS (from the repository root)
dotnet test DicomStrictCompare/DicomStrictCompare.slnx

# Every project in use, clean on any OS
dotnet build DicomStrictCompare/DicomStrictCompare.slnx
dotnet run --project DicomStrictCompare/apps/DSC.AvaloniaApp

# The same and more as named tasks: build, test, coverage, docs, publish (CONTRIBUTING.md, "Tasks")
dotnet run build.cs
```

**Both suites are green.** At `0a225dd` (2026-12-01): library 436 of 436, shared 39 of 39. The ten placeholder and
Sun Nuclear failures listed here before were fixed on 2026-11-15. The GPU tests report *inconclusive*, not failed,
on a machine with no OpenCL device.

So:
- **A failure is yours to explain,** in the PR.
- **Don't delete or skip a failing test to make the suite green.** Fix it, or leave it and say why.

---

## Python as the reference implementation

Much of this project's maths starts in Python, in [pymedphys](https://github.com/pymedphys/pymedphys), the
maintainer's own FauxPID, and similar tools. It is then ported to C#. That is deliberate: the Python versions are
widely used and checked, and agreeing with them is evidence that the C# is right.

When you port something:

1. **Name the source exactly.** Give the project, the file path and the commit, in a comment at the top of the
   C# file and in `THIRD-PARTY-NOTICES.md` (see the pymedphys gamma entry for the form).
2. **Check the licence before copying anything.**
   - Permissive licences (MIT, BSD, Apache-2.0) can come into this PolyForm Shield project with their notice kept.
   - GPL, LGPL and AGPL code can't: their terms don't allow the noncompete. A licence you don't recognize is a
     question for the maintainer, not a guess.
3. **List what you changed and why** in the notice. A vectorised NumPy search that becomes a loop over points
   is a modification, and so is a dropped fallback.
4. **Keep the source's names** for functions and parameters where C# allows, so a reader can lay the two side by
   side.
5. **Test against the source's own numbers.** Run the Python on the same inputs and put its outputs in the C#
   test as expected values, with a comment saying which version produced them. Add hand-calculable cases as well.
6. **Refuse what you didn't port, loudly.** For example, the gamma port rejects unevenly spaced grids rather than
   guessing.

Python idioms don't carry over automatically. Watch for:
- array axis order: NumPy's `[z, y, x]` against the indexing used here;
- inclusive and exclusive ranges;
- integer division;
- `NaN` handling.

---

## Working with DICOM and EvilDICOM

- **Two readers, each with its own job.**
  - Plans and dose headers go through the project's own reader, `Results/DICOM/DicomFileReader`, and its
    typed wrappers `RTPlanResult` and `RTDoseResult`. It stops on what it doesn't handle rather than guessing.
    Its tests check it against EvilDICOM.
  - Dose grids for comparison load through `Results/DICOM/DoseGridReader` into `DoseMatrixOptimal`, streamed
    rather than read whole. `DoseGridReaderOracleTests` checks every voxel against EvilDICOM's `RTDose`.
  - The one known difference: EvilDICOM reads 16-bit voxels as unsigned and 32-bit as signed, whatever
    `PixelRepresentation` says. `DoseGridReader` follows `PixelRepresentation` (PS3.3 C.8.8.3.4.6).
  - New code should use these, not parse bytes itself, and not add a third way in.
  - EvilDICOM is used today in `Results/DICOM/`, `DoseMatrixOptimal.cs`, `Units/Dose.cs`,
    `Profiles/DoseVolume.cs` and `Comparing/BatchComparer.cs`.
- **A tag the reader doesn't know yet** goes into `Results/DICOM/DicomTag.cs`, with its group and element, then
  a typed property on the wrapper.
- **Dose scaling, units and geometry are where bugs hide.** Watch:
  - `DoseGridScaling`;
  - Gy against cGy (absolute dose is Gy throughout; convert where a file is read);
  - `ImagePositionPatient` and `ImageOrientationPatient`;
  - `GridFrameOffsetVector`, which can be relative or absolute.

  Any change to how a dose grid is read needs a test on a real file from `resources/`.
- **The project assumes head-first-supine, absolute dose** (see the README's limitations). Code that would
  silently accept anything else should refuse it, or carry a test that shows it works.
- **Matching depends on what the plan says.** Doses are paired by patient ID, plan label and field name, read
  through the RT Plan's referenced beam number. Eclipse's export conventions matter: per-field dose export, and
  save times in UIDs (see `Matching/`).

---

## Test data and patient information

- **Test DICOM must be phantom or test-patient data**, never real patient data, even if anonymized.
- If you aren't sure a file qualifies, don't add it; ask.
- The test files are large; the RT Dose grids are in Git LFS (`.gitattributes`), and each download is billed to the
  maintainer. Add new data only when a test needs it, and prefer the smallest grid that shows the behaviour.
- Never send DICOM from this repository, or from a user's machine, to an outside service.

---

## Coding conventions

- **Style:** follow `DicomStrictCompare/.editorconfig` (CRLF line endings, 4-space indent) and the style of the
  surrounding code. `.gitattributes` normalizes line endings.
- **Numbers carry units.** Use the `Units/` types, or put the unit in the name (`distanceMm`, `dosePercent`).
  A bare `double` called `tolerance` is how a 3% criterion becomes 0.03 mm.
- **A change to comparison semantics needs three things:** a guide update (`docs/comparison.md` or
  `docs/scan-comparison.md`) in the same PR, a test, and a line in
  the PR description saying a user's numbers will change. Comparison semantics are what passes, what fails, and
  what counts.
- **Comparers:**
  - **`HandWrittenComparer` is the reference,** validated by hand, and the first thing it must be is easy to understand
    (crcrewso, 2026-12-29). Keep it as written: don't optimize it, and don't share code with the faster comparers. Every
    strict test is tested against it, and a user can always choose it. Keep its name.
  - **A new comparer** derives from `DoseComparer` and is built by `DoseComparers.Create`.
  - **It must reproduce `HandWrittenComparer`'s counts exactly** in double, in `DoseComparerEquivalenceTests`.
  - Front ends hold only a `DoseComparer`, chosen by `ComparerSettings`.
  - **Default thread counts come from `CpuTopology.PhysicalCores`, never `Environment.ProcessorCount`:** SMT
    siblings and low-power E-cores are left out (crcrewso, 2026-11-15). Threads aren't pinned by
    default (`CpuTopology.PinByDefault` is false): the OS schedules them, on Linux and Windows alike.
  - **Batches go through `BatchComparer.CompareMany`,** which loads each pair once for every criterion. A comparer
    that can share work across criteria (the GPU ones: one upload per pair) overrides `DoseComparer.CompareAll`.
  - **Diagrams:** `design/data-flow.md` draws the data flow in Mermaid (crcrewso, 2026-11-15). A change to a step
    it shows updates that diagram in the same commit, and a new flow worth explaining gets one.
- **Commit messages:** start with the area, then an imperative summary (`Gamma: refuse unevenly spaced grids`).
  Put the reasoning in the body, not in code comments.
- **Comments:** short; a line or two, plus a pointer to the paper or source file.
- **Language:** IAEA spelling, the Oxford style its reports use: -ize and -yze with British -re and -our
  (*normalization*, *analyze*, *isocentre*, *colour*, *behaviour*), in code, exports and docs alike (crcrewso,
  2026-12-04). DICOM's own names stay as DICOM spells them (`IsocenterPosition`). Write plainly: many readers are
  physicists, not developers.
- **Numbers and terms:** no space before "%" ("3%/2 mm", "10%") unless readability needs one; a space before other
  units ("2 mm"). A criterion is written "Gamma 3%/2 mm/10%, global" (`CriterionText`). Use the reports' terms (dose
  difference, DTA, low-dose threshold); a renamed export column or option goes in `docs/changed-names.md`.

---

## Documentation impact

| Changed | Check |
|---|---|
| `DSC.Library/Comparing/`, `dta.cs`, `Gamma/` | `docs/comparison.md`; `docs/getting-started.md` for a starting criterion |
| `DSC.Library/Matching/` | `docs/comparison.md` and `docs/scan-comparison.md` (which pair); `docs/getting-started.md` (beam parameters) |
| `DSC.Library/Profiles/` | `docs/scan-comparison.md`, `docs/results.md`; `design/scan-geometry.md`; `THIRD-PARTY-NOTICES.md` if the port changes |
| Anything ported, or a new paper cited | `THIRD-PARTY-NOTICES.md`; `docs/references.md`, with its DOI |
| `global.json`, any `*.csproj` target | README: *Build, run and test*; this file's overview table |

---

## Getting help

Ask questions in [Discussions](https://github.com/crcrewso/DicomStrictCompare/discussions); report bugs in
[issues](https://github.com/crcrewso/DicomStrictCompare/issues). The maintainer is also u/crcrewso on [Reddit](https://www.reddit.com/user/crcrewso).
