# DSC's gamma against pymedphys'

Runs pymedphys 0.41.0 and DSC on seven pairs of the test doses in `resources/` (`pairs.tsv`), with the same options: a 10% threshold and
global percentages of the volume maximum, interpolation fraction 10, maximum gamma 1.1. For each pair and criterion it compares how many
points were tested and how many passed.

You need the test doses (Git LFS), the .NET SDK, and [uv](https://docs.astral.sh/uv/) for the Python side. From the repository root:

```bash
# 70 cases on 3 mm copies of the doses: a few minutes
dotnet run --project DicomStrictCompare/tools/DSC.Resample -- resample DicomStrictCompare/resources /tmp/dsc-3mm --mm 3
DicomStrictCompare/benchmarks/gamma-pymedphys/run.sh /tmp/dsc-3mm 3mm 0.1g,0.5g,1g,2g,3g,5g,10g,1l,3l,10l

# 21 cases on the doses as exported, mostly 1 mm
DicomStrictCompare/benchmarks/gamma-pymedphys/run.sh DicomStrictCompare/resources 1mm 2g,3g,3l
```

`3g` is 3%/3 mm global, `3l` local. On the 1 mm grids, pymedphys is slow where many points fail: the third and fourth pairs, and any
pair at 0.1%/0.1 mm.

**Results on 2026-12-25:** the counts were identical in all 70 cases on the 3 mm copies, and in the 15 cases run on the exported doses (five
pairs; the third and fourth were left out).
