"""Sample profiles and FauxPID's numbers for DSC's profile-metric tests (TS2, crcrewso 2026-12-04).

Each case is a field drawn with pylinac's image generator, as FauxPID's own tests and `FauxPID/images/create_image.py`
draw them, on an AS1200 panel (0.336 mm pixels, 1280 x 1280) at SID 1000. The central row (crossplane) and column
(inplane) are taken as profiles, rounded to 8 significant figures, and FauxPID's metric classes from
`FauxPID/algorithms/metrics.py` are run on exactly those values, with the CAX at the profile's middle.

The files are a snapshot: the tests read them and never run pylinac, so a later pylinac (whose rounding has changed
between releases) can't move a result. Only the image generator is pylinac's; the expected numbers are FauxPID's code
on the stored values. To regenerate, pin the versions that made them, with FauxPID checked out beside DSC:
    uv run --no-project --with pylinac==3.50.0 --with numpy==2.5.5 --with matplotlib --with pydicom \
        python generate.py ~/Source/FauxPID
It rewrites <case>-<axis>.csv (position_mm,value) and expected.json together, so they always agree; a diff shows
what changed. Seeded, so the same versions give the same files.
"""
import json
import math
import sys
from pathlib import Path

import numpy as np

sys.path.insert(0, sys.argv[1] if len(sys.argv) > 1 else str(Path.home() / "Source" / "FauxPID"))
import pylinac  # noqa: E402
import pylinac.core.image_generator.layers as L  # noqa: E402
from pylinac.core.image_generator import AS1200Image  # noqa: E402
import FauxPID.algorithms.metrics as M  # noqa: E402

HERE = Path(__file__).parent
PIXEL = AS1200Image.pixel_size

# name: (layers, a note). Spans field size (IEC bands under 100, 100-300 and over), centring, shape and noise.
CASES = {
    "perfect-100": ([L.PerfectFieldLayer(field_size_mm=(100, 100))], "FauxPID's own test field"),
    "filtered-30": ([L.FilteredFieldLayer(field_size_mm=(30, 30)), L.GaussianFilterLayer(sigma_mm=2)], "small field"),
    "filtered-50": ([L.FilteredFieldLayer(field_size_mm=(50, 50)), L.GaussianFilterLayer(sigma_mm=2)], ""),
    "filtered-100": ([L.FilteredFieldLayer(field_size_mm=(100, 100)), L.GaussianFilterLayer(sigma_mm=2)], ""),
    "filtered-200x100": ([L.FilteredFieldLayer(field_size_mm=(200, 100)), L.GaussianFilterLayer(sigma_mm=2)], "rectangular"),
    "filtered-250": ([L.FilteredFieldLayer(field_size_mm=(250, 250)), L.GaussianFilterLayer(sigma_mm=2)], "IEC band 100-300"),
    "filtered-100-offset": ([L.FilteredFieldLayer(field_size_mm=(100, 100), cax_offset_mm=(5, -7)), L.GaussianFilterLayer(sigma_mm=2)],
                            "beam centre off the CAX"),
    "filtered-100-slope": ([L.FilteredFieldLayer(field_size_mm=(100, 100)), L.GaussianFilterLayer(sigma_mm=2), L.SlopeLayer(slope_x=0.002, slope_y=-0.001)],
                           "tilted: asymmetric"),
    "fff-100": ([L.FilterFreeFieldLayer(field_size_mm=(100, 100)), L.GaussianFilterLayer(sigma_mm=2)], "flattening-filter free"),
    "fff-200": ([L.FilterFreeFieldLayer(field_size_mm=(200, 200)), L.GaussianFilterLayer(sigma_mm=2)], "flattening-filter free"),
    # Noise added here from a seeded generator, not pylinac's RandomNoiseLayer, whose own generator a seed can't reach.
    "filtered-100-noise": ([L.FilteredFieldLayer(field_size_mm=(100, 100)), L.GaussianFilterLayer(sigma_mm=2)],
                           "noisy (Gaussian, sigma 0.002, seeded)"),
}

METRICS = {
    "field_size": M.FieldsizeCalculationByFWHM,
    "cax_offset": M.CAXOffsetFromBeamCenter,
    "flatness_variance": M.FlatnessCalculationByVariance,
    "flatness_iec": M.FlatnessCalculationByRatio,
    "flatness_cax_variance": M.FlatnessCalculationByCaxVariance,
    "flatness_cax_ratio": M.FlatnessCalculationByCaxRatio,
    "symmetry_point": M.SymmetryCalculationByCAXPointDifference,
    "symmetry_iec": M.SymmetryCalculationByPointRatio,
    "symmetry_area": M.SymmetryCalculationByArea,
}


class Line:
    """What FauxPID's metrics read from a pylinac profile: its values, pixels per mm and CAX index."""

    def __init__(self, values):
        self.values = values
        self.dpmm = 1 / PIXEL
        self.cax_index = (len(values) - 1) / 2


def run(values):
    out = {}
    for key, cls in METRICS.items():
        metric = cls()
        metric.profile = Line(values)
        try:
            out[key] = float(metric.calculate())
        except ValueError as e:
            out[key] = f"error: {e}"
    return out


def main():
    rng = np.random.default_rng(20261204)
    expected = {"pylinac": pylinac.__version__, "numpy": np.__version__, "pixel_mm": PIXEL, "cases": {}}
    for name, (layers, note) in CASES.items():
        sim = AS1200Image(sid=1000)
        for layer in layers:
            sim.add_layer(layer)
        image = sim.image
        if name.endswith("-noise"):
            # As RandomNoiseLayer does: sigma as a fraction of the integer range, clipped back into it.
            top = np.iinfo(image.dtype).max
            image = np.clip(image + rng.normal(0.0, 0.002 * top, image.shape), 0, top).astype(image.dtype)
        rows, cols = image.shape
        profiles = {"crossplane": image[rows // 2, :], "inplane": image[:, cols // 2]}
        case = {"note": note}
        for axis, raw in profiles.items():
            values = np.array([float(f"{v:.8g}") for v in raw])
            positions = (np.arange(len(values)) - (len(values) - 1) / 2) * PIXEL
            with open(HERE / f"{name}-{axis}.csv", "w", newline="\n") as f:
                f.write("position_mm,value\n")
                for p, v in zip(positions, values):
                    f.write(f"{p:.4f},{v:.8g}\n")
            case[axis] = run(values)
        expected["cases"][name] = case
    (HERE / "expected.json").write_text(json.dumps(expected, indent=1) + "\n")


if __name__ == "__main__":
    main()
