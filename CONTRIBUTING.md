# Contributing to DicomStrictCompare

Thank you for looking! DicomStrictCompare is a free, source-available tool for comparing folders of radiotherapy dose
distributions, written for treatment planning system commissioning and upgrades. It started as one physicist's
tool, and it's now open to anyone who does this work and wants it done well.

Contributions of every size are welcome: from a typo fix, to a test dataset, to a new comparison method. Many
medical physicists have never contributed to an open-source project. If that's you, you're exactly who this guide
is written for. Please assume everyone is acting in good faith. Extend the patience you'd want yourself,
including to people writing in a second language, whose words may read more bluntly than they mean.

By submitting a contribution, you license it under the [MIT License](https://opensource.org/license/mit). DSC ships
it as part of the program under the project's own licence, the [PolyForm Shield License 1.0.0](LICENSE) with its
fallback to the AGPL-3.0 or later ([`LICENSE-AGPL-FALLBACK.md`](LICENSE-AGPL-FALLBACK.md)). Your contribution itself
stays MIT, and your copyright notice goes in the *Contributions* section of
[`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md), which ships with every release; add your line in the same pull
request.

If you use an AI coding tool, read the **AI policy** in [AGENTS.md](AGENTS.md#ai-policy). In short: AI-assisted
contributions are welcome when a person has read, understood and tested them.

## Ways to contribute

You don't need to write C# to help.

- **Report a bug.** If a comparison gives a number you don't believe, that is the most valuable report there is.
  Say:
  - what you compared;
  - the criteria;
  - what you expected, and why (a commercial tool's result, a hand calculation, a known physical property).

  If something failed, attach the newest log (*Settings, About, Open log folder*).
- **Validate it against something else.** Compare a result here with SNC Patient, PTW VeriSoft, pymedphys or
  another tool, and tell us whether they agree. Agreement and disagreement are both useful.
- **Share test data.** Phantom or test-patient RT Plan and RT Dose files from your TPS let us test against more
  than one vendor's exports. **Never real patient data, even anonymized.**
- **Port an algorithm.** Much of the maths here is ported from Python. See
  [AGENTS.md](AGENTS.md#python-as-the-reference-implementation) for how ports are done and credited.
- **Improve the documentation.** If the guide or the README left you guessing, the fix helps the next person.
- **Try the window.** It's in `DicomStrictCompare/apps/DSC.AvaloniaApp`. An opinion from someone who'll use it is
  worth having.

## Questions and ideas

Ask in [Discussions](https://github.com/crcrewso/DicomStrictCompare/discussions), or message u/crcrewso on [Reddit](https://www.reddit.com/user/crcrewso). Bugs go in issues, below.

## Reporting bugs

1. Check the [open issues](https://github.com/crcrewso/DicomStrictCompare/issues) first.
2. Open an issue with:
   - the DicomStrictCompare version or commit, and your operating system;
   - the TPS and version that produced the files, and how they were exported (per field or per plan);
   - the criteria you used (dose difference, DTA, threshold, global or local);
   - what happened, and what you expected;
   - the exported CSVs (results and unpaired) and the newest log, if there are any (*Settings, About, Open log folder*).
3. **Don't attach DICOM unless it is phantom data.** If a bug only shows on clinical data, say so, and we'll work
   out a way to reproduce it on a phantom.

## Suggesting features

Describe the problem you're trying to solve, not only the solution you have in mind. "I need to know which fields
fail in the penumbra" leads somewhere better than "add a penumbra checkbox".

## Contributing code

### Setting up

1. **Install the .NET SDK** named in `DicomStrictCompare/global.json` (10.0 today).
   - Visual Studio 2022 or later, Rider and VS Code all work.
2. **Fork and clone the repository**, with [git-lfs](https://git-lfs.com/) installed: the test RT Dose grids (about
   660 MB) are in Git LFS. Without it the tests read pointer files and fail.
3. **Run the library tests** from the repository root:
   ```bash
   dotnet test DicomStrictCompare/DSC.Library.Tests/DSC.Library.Tests.csproj
   ```
   **Every test passes today,** so any failure after
   your change is one to explain. `dotnet test DicomStrictCompare/DicomStrictCompare.slnx` runs both suites.
4. **Run a window** (any OS):
   ```bash
   dotnet run --project DicomStrictCompare/apps/DSC.AvaloniaApp
   ```

### Tasks

`build.cs`, at the repository root, runs the project's tasks. It needs only the .NET SDK. Run it from there, or give its
path from anywhere else:

```bash
dotnet build.cs                      # lists them
dotnet build.cs build test           # runs some, in order
dotnet build.cs run                  # builds DSC and opens it
dotnet build.cs publish -o ~/dsc     # makes the program and puts it in ~/dsc
```

`dotnet run build.cs -- build test` is the long form of the same.

| Task | What it does |
|---|---|
| `build` | Builds every project. With `-o <folder>`, DSC goes there too |
| `run` | Builds DSC and opens its window |
| `test` | Builds, then runs both test suites: several minutes |
| `coverage` | Runs the tests with coverage and writes the report: slow, see below |
| `docs` | Builds the user guide |
| `publish` | Builds the guide, then one self-contained program at the repository root: `DSC-v2-Beta.exe`, or `DSC-v2-Beta` on Linux. With `-o <folder>`, it goes there instead. `--version-suffix beta.1` sets the end of its version |

### Test coverage

Coverage is measured with coverlet and reported with ReportGenerator, a local tool pinned in
`DicomStrictCompare/dotnet-tools.json`. `dotnet build.cs coverage` does this, from `DicomStrictCompare/`:

```bash
dotnet tool restore
dotnet test DicomStrictCompare.slnx --settings coverage.runsettings --results-directory coverage/raw --filter "TestCategory!=WholeGrid"
dotnet reportgenerator -reports:"coverage/raw/*/coverage.cobertura.xml" -targetdir:coverage/report -reporttypes:"Html;TextSummary"
```

`coverage/report/index.html` shows each file line by line; `Summary.txt` has the totals. `coverage.runsettings` counts
the library, the shared window code and the plots, not the tests. The tests in category `WholeGrid` (every engine over
the whole reference grids: the equivalence tests, the throughput report and two every-comparer runs) are left out: with
coverage counting each line of their voxel loops they take over an hour, and the smaller tests reach the same code.

Even so the whole run is slow. **One area at a time** is quick: run that area's tests and count only its code. For the
profile metrics (seconds):

```bash
dotnet test DSC.Library.Tests --settings coverage.runsettings --results-directory coverage/profiles --filter "FullyQualifiedName~Profile|FullyQualifiedName~FauxPid|FullyQualifiedName~DepthDose" -- "DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Include=[DSC.Library]DSC.Library.Profiles.ProfileMetrics*,[DSC.Library]DSC.Library.Profiles.ProfileLine,[DSC.Library]DSC.Library.Profiles.DepthDoseMetrics"
dotnet reportgenerator -reports:"coverage/profiles/*/coverage.cobertura.xml" -targetdir:coverage/profiles-report -reporttypes:"Html;TextSummary"
```

The same pattern works for any area: a test filter, and an `Include` naming its classes (`[DSC.Library]DSC.Library.Gamma.*`).

**Several areas at once** go side by side, each in its own test run, merged at the end. Two rules:

- **Give each run its own copy of the test build.** Coverlet rewrites the DLLs it measures, so two runs from one `bin`
  folder spoil each other.
- **Run the copied DLL with `--test-adapter-path`** set to coverlet's collector in the NuGet cache
  (`~/.nuget/packages/coverlet.collector/<version>/build/net10.0`, or `%USERPROFILE%\.nuget\...` on Windows).
  Without it the tests pass and no coverage file is written.

For example, the profile metrics and the matching together, from `DicomStrictCompare/` after a build:

```bash
collector=~/.nuget/packages/coverlet.collector/10.1.1/build/net10.0
area() {  # name, test filter, Include
  cp -r DSC.Library.Tests/bin/Debug/net10.0 "coverage/bin-$1"
  dotnet test "coverage/bin-$1/DSC.Library.Tests.dll" --settings coverage.runsettings --test-adapter-path "$collector" \
    --results-directory "coverage/raw-$1" --filter "$2" -- "DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Include=$3"
}
mkdir -p coverage
area profiles "FullyQualifiedName~FauxPid|FullyQualifiedName~ProfileMetric" "[DSC.Library]DSC.Library.Profiles.*" &
area matching "FullyQualifiedName~DoseMatching|FullyQualifiedName~BeamMatchSettings" "[DSC.Library]DSC.Library.Matching.*" &
wait
dotnet reportgenerator -reports:"coverage/raw-*/*/coverage.cobertura.xml" -targetdir:coverage/report -reporttypes:"Html;TextSummary"
```

ReportGenerator merges the runs. On a many-core machine all the areas, and the `WholeGrid` tests too, can run at once.

The `coverage/` folder isn't committed. A new test
that covers what wasn't covered is welcome; a test of numbers should check them against an independent source (a
hand calculation, the Python a method was ported from), as `FauxPidProfileTests` does with FauxPID's.

### The user guide

The guide is in `docs/`: Sphinx with MyST Markdown, published on Read the Docs. Build it from the repository root:

```bash
dotnet build.cs docs
```

This uses [uv](https://docs.astral.sh/uv/) if it's installed, else a Python with `docs/requirements.txt` installed. If neither
works, it says why and carries on with any other tasks. Asked for by name, `docs` then ends with exit code 1.

Write formulas in LaTeX between `$` or `$$`. They become MathML, which browsers draw offline.

A build of the window after that carries the guide inside it, for *Help* and F1. Without it, *Help* opens a page saying how
to add it. The project page is `site/`; the *Pages* workflow publishes it when a push to `main` changes it.

### Release files

```bash
dotnet build.cs docs
pwsh DicomStrictCompare/packaging/Publish-Release.ps1 -VersionSuffix beta.1
```

This writes one exe on Windows, or an AppImage on Linux, with the licence files and `SHA256SUMS.txt` beside it, in
`DicomStrictCompare/artifacts/`. For a program to use yourself, `dotnet build.cs publish` is enough; to give one to
others, use these files, since the licences must go with it.

- **The name** is `DSC-v2-Beta`, set by `-ReleaseName`. The version is inside the program.
- **The AppImage** needs `appimagetool`; without it you get the AppDir folder. The runtime it carries is pinned: pass the
  file with `-AppImageRuntime`, and pin a new one at each release prep. The workflow checks the same file's SHA-256.
- **The *Release build* workflow** does the same on GitHub's machines, run by hand, and adds build provenance.

Neither publishes a release or creates a tag.

### Guidelines

Do your best with these, and don't worry if you miss one. Reviewers are here to help get your work in.

- **Test every change to the maths.** A small synthetic grid with an answer you can work out by hand is ideal;
  `ComparisonRulesTests.cs` shows the style. If you aren't sure how to test something, ask. That's a normal
  question, not a failure.
- **Say when results change.** If your change alters what passes or fails, update the guide (`docs/comparison.md` or
  `docs/scan-comparison.md`) and say so plainly in the PR.
- **Follow the existing style.** `.editorconfig` covers most of it. Write "3%/2 mm", no space before "%".
- **Keep PRs focused.** One idea per PR is easier to review and quicker to merge.
- **Write clear commit messages:** the area, a colon, then an imperative summary (`Matching: ignore Eclipse save
  time in plan UIDs`). Put the detail in the body.

### Opening a pull request

1. Push your branch to your fork.
2. Open the PR against `main`.
3. Say what the change does and why, how you tested it, and whether anyone's results will change.
4. Expect review comments. That's how a tool people rely on stays reliable, not a judgement of your work.

GitHub fills a new PR's description from `.github/pull_request_template.md`.

<!-- TODO(crcrewso): CI that runs both suites on Linux and Windows for every PR. The Release build workflow runs them
only when started by hand. -->

## Contributors

DicomStrictCompare is maintained by [@crcrewso](https://github.com/crcrewso). Everyone who
contributes code, data, validation or documentation will be listed here.

### AI tools

Much of 2.0 was written and tested with Claude Code (Anthropic's Opus and Fable models), on Linux and Windows, for
crcrewso, who reviewed every change before it was pushed. A commit's `Co-Authored-By` trailer names the model.

The project builds on others' work: [EvilDICOM](https://github.com/rexcardan/Evil-DICOM) by Rex Cardan, and the
gamma implementation of [pymedphys](https://github.com/pymedphys/pymedphys). See
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Code of conduct

Be kind, assume good faith, and treat people the way you'd want to be treated. If something goes wrong, contact
the maintainer.
