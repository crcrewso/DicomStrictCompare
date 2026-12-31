# Arc plots

crcrewso, 2026-12-30: *"arc plots are something we should support, look up the specs of an SNC ArcCheck, and create a 2d plot
based on unwrapping the dose layer"*, and *"also the 3 cardinal planes, with 2 more at the 45's"*.

`DoseSection` (DSC.Library/Maps) places the points and reads the dose; `SectionFigure` (DSC.Shared/Graphs) draws them, for the
Graphs tab and the Doses vs doses export alike.

## The cylinder

- **104 mm radius, 210 mm long,** about the patient's long axis through the isocentre: the ArcCHECK's diode layer.
- **Where the numbers are from:** a published evaluation (PMC5718675) gives a 26.6 cm phantom, a 15.1 cm cavity, and the diodes 10.4 cm from the
  centre. Sun Nuclear's data sheet gives 1,386 diodes at 1 cm spacing, 2.9 cm deep, 21.0 cm long. The two agree: 13.3 - 2.9 = 10.4 cm.
- **The data sheet's 21.0 cm array diameter** makes the radius 10.5 cm. The gap is probably the diode's own thickness, one figure being to its surface and the
  other to its active volume (crcrewso, 2026-12-30). Neither source says. It hardly shows in a picture; settle it before comparing with a measurement (FX70).
- **The angle** is the gantry's at couch 0, head first supine: 0 anterior, 90 the patient's left, cut at the posterior.
- **Every millimetre, not the diodes' helix.** The helix matters when there is a measurement to compare (FX70).

## Choices

- **Patient coordinates throughout,** so any gantry, collimator or couch angle works. A non-coplanar arc's cylinder stays about the patient's
  long axis, as a phantom lying on the couch would.
- **The difference is against the run's own reference dose,** tolerance and threshold, so colour and results agree. It's interpolated at each
  point; the strict test isn't rerun, and no pass or fail is drawn.
- **On screen the pictures scroll below a readable size,** and a new window size shows each whole section again.
- **It isn't a measurement.** The dose is where the plan calculated it, in a patient or phantom.
- **Failing points may be on neither picture.** They are six surfaces out of the whole dose.
