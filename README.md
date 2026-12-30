# DicomStrictCompare

DicomStrictCompare (DSC) compares RT Dose files and water-tank scans in batches, for treatment planning system (TPS)
commissioning and upgrades. You calculate the same plans two ways, for example with an old and a new algorithm version,
or measure the same beams twice. DSC answers, field by field, "how different are these?" without opening every pair by
hand.

It was written for that one job. Suggestions for others are welcome.

**The user guide** is at <https://dicomstrictcompare.readthedocs.io/>, and inside the program (*Help*, or F1).

![Doses vs doses after a run: one row per pair and criterion](docs/images/doses.png)

## What it does

- **Doses vs doses:** pairs two folders of RT Doses by plan and field, and tests each pair at every criterion you set.
  Each row gives a pass rate: 100% means the doses agree everywhere under that criterion. Its **3D viewer** shows where
  two doses disagree.
- **Doses vs scans:** PTW water-tank scans (`.mcc`) against the calculated doses of the same beams.
- **Scans vs scans:** two folders of water-tank scans against each other.

The tests are **gamma,** a port of pymedphys', and the **strict test:** a dose difference, or else a quick distance to
agreement. Every table exports as CSV, and each row names the build that wrote it.

How it decides is in the guide: [how doses are compared](docs/comparison.md),
[how scans are compared](docs/scan-comparison.md), and [every column](docs/results.md).

## Assumptions and limitations

- Doses are **absolute,** and calculated **head first supine.** Relative doses haven't been tested.
- It assumes a commissioning phantom. Nothing in the method should stop it working on patient doses, but that isn't its
  tested purpose.
- Two doses are compared only where their grids overlap: the strict test at the coarser spacing, gamma at the reference's points.
- Scans need gantry and couch at 0, and must already be dose, not depth ionization.

## Getting it

2.0 will be one portable file for Windows and one for Linux; nothing is installed. Until it's on the
[releases](https://github.com/crcrewso/DicomStrictCompare/releases) page, build it from the source, below.

- **The 3D viewer** needs a web view with WebGL2: WebView2 on Windows, which Windows 10 and 11 have, or WebKitGTK on
  Linux.
- **The graphics-card engine** needs an OpenCL driver. On Windows it comes with the graphics driver. On Linux, install the
  vendor's package, for example `intel-opencl-icd`.
- macOS isn't built or tested.

## Build, run and test

You need the [.NET 10 SDK](https://dotnet.microsoft.com/) and [git-lfs](https://git-lfs.com/). The test doses, about
660 MB, are in Git LFS: install it before cloning, or run `git lfs pull` after. From the repository root:

```bash
# The window
dotnet run --project DicomStrictCompare/apps/DSC.AvaloniaApp

# Both test suites
dotnet test DicomStrictCompare/DicomStrictCompare.slnx
```

The window also takes [command-line options](docs/command-line.md). [CONTRIBUTING.md](CONTRIBUTING.md) covers the docs,
test coverage and the release files.

The same as named tasks, from the repository root:

```bash
dotnet build.cs                      # lists the tasks
dotnet build.cs run                  # builds DSC and opens it
dotnet build.cs test                 # both test suites, several minutes
dotnet build.cs publish              # one program that runs without .NET installed, at the repository root
dotnet build.cs publish -o <folder>  # the same, in a folder of your choice
```

## Repository layout

```
build.cs                   the project's tasks: dotnet build.cs
DicomStrictCompare/
  DicomStrictCompare.slnx  the one solution
  DSC.Library/             comparison maths: dose matrix, DTA criteria, comparison results, profile tools
  DSC.Library.Tests/       MSTest tests for the library
  DSC.Plots/               figures of the library's results (ScottPlot 5), shared by the window and the tools
  apps/                    the window (DSC.AvaloniaApp), its view models and runners (DSC.Shared, including
                           Viewer/ with the bundled NiiVue), and their tests
  tools/                   command-line tools: DSC.Profiles (water-tank scans against doses), DSC.Resample (resampling)
  benchmarks/              the GPU benchmark and its runner, with its own Benchmarks.slnx
  resources/               the test data: RT Plan and RT Dose of test phantoms, and PTW scans
docs/                      the user guide (Sphinx with MyST Markdown)
design/                    design notes, and the data-flow diagrams (data-flow.md)
site/                      the project page
```

## Status

Maintained. **2.0**, a portable single-file release for Windows and Linux, is in preparation on `releases/2.0`.
A Python reimplementation, [crcrewso/Py142](https://github.com/crcrewso/Py142), is retired; DicomStrictCompare is the
maintained tool. Questions go in [Discussions](https://github.com/crcrewso/DicomStrictCompare/discussions), bugs in
[issues](https://github.com/crcrewso/DicomStrictCompare/issues); the maintainer is also u/crcrewso on [Reddit](https://www.reddit.com/user/crcrewso).

## Licence

DicomStrictCompare is distributed under the [PolyForm Shield License 1.0.0](LICENSE). Anyone may use, change and
share it, for any purpose, paid clinical work such as commissioning included, except to offer a product that competes
with it: selling it, or a reskin of it, is not allowed. If the project goes 36 months with no new commit or release,
every version is also licensed under the GNU Affero General Public License, version 3 or later; see
[`LICENSE-AGPL-FALLBACK.md`](LICENSE-AGPL-FALLBACK.md). PolyForm Shield is source-available, not an OSI open-source
licence. 0.x, up to commit `aefe49a` (the `releases/0.x` branch), remains under the GNU Lesser General Public License
v3.0. Outside contributions are MIT-licensed by their authors (see [`CONTRIBUTING.md`](CONTRIBUTING.md)).

It uses [EvilDICOM](https://github.com/rexcardan/Evil-DICOM), which has its own
licence. The difference viewer bundles NiiVue 0.69.0 (BSD 2-Clause;
`apps/DSC.Shared/Viewer/assets/NIIVUE-LICENSE.txt`).
