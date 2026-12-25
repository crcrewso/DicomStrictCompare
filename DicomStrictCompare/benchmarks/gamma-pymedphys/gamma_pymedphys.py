"""pymedphys' gamma on DicomStrictCompare's own test doses, to compare with DSC's (gamma_dsc.cs).

From a clone of DicomStrictCompare with its LFS files:
    uv run --no-project --python 3.12 --with pymedphys==0.41.0 --with pydicom --with scipy --with numba \
        python gamma_pymedphys.py <doses folder> pairs.tsv pymedphys.tsv 0.1g,0.5g,1g,2g,3g,5g,10g,1l,3l,10l [pair number]
A criterion is 3g for 3%/3 mm global, 3l for local. README.md has the whole recipe.
"""
import sys, time, logging
import numpy as np, pydicom, pymedphys
logging.disable(logging.CRITICAL)
CRITERIA = [(float(c[:-1]), c[-1] == "l") for c in sys.argv[4].split(",")]

def read(path):
    axes, dose = pymedphys.dicom.zyx_and_dose_from_dataset(pydicom.dcmread(path))
    assert all(np.all(np.diff(a) > 0) for a in axes)
    return axes, np.asarray(dose, float)

folder, pairs, out = sys.argv[1:4]
rows = [l.rstrip("\n").split("\t") for l in open(pairs)][1:]
if len(sys.argv) > 5: rows = [rows[int(sys.argv[5]) - 1]]
with open(out, "w") as f:
    for name, ref, ev in rows:
        (ar, dr), (ae, de) = read(f"{folder}/{ref}"), read(f"{folder}/{ev}")
        for d, local in CRITERIA:
            t = time.monotonic()
            g = pymedphys.gamma(ar, dr, ae, de, d, d, lower_percent_dose_cutoff=10, interp_fraction=10, max_gamma=1.1,
                                local_gamma=local, skip_once_passed=True)
            ok = ~np.isnan(g)
            print(name, f"{d:g}", "local" if local else "global", int(ok.sum()), int((g[ok] <= 1).sum()), sep="\t", file=f, flush=True)
            print(f"{name} {d}%/{d} mm {'local' if local else 'global'}: {time.monotonic() - t:.0f} s", flush=True)
