# DicomStrictCompare

DicomStrictCompare compares RT Dose files and water-tank scans in batches, for treatment planning system
commissioning and upgrades. You calculate the same plans two ways, or measure the same beams twice. It answers, field
by field, how different they are.

It has three comparisons, each a tab of its window:

- **Doses vs doses:** two folders of RT Doses, paired by plan and field, at every criterion you set. Its **3D viewer**
  shows where two doses disagree.
- **Doses vs scans:** PTW water-tank scans against the calculated doses of the same beams.
- **Scans vs scans:** two folders of water-tank scans against each other.

Each release is one file you run where it is: an `.exe` for Windows, an AppImage for Linux. Nothing is installed.

```{toctree}
:maxdepth: 2
:caption: Using it

getting-started
preparing-doses
preparing-profiles
comparison
scan-comparison
```

```{toctree}
:maxdepth: 2
:caption: Reference

results
command-line
release-notes
changed-names
references
```
