# Preparing your profiles

DSC compares scans with a calculated **dose**. A raw scan is a detector's reading at the detector's position, which isn't the
same thing. The best input is a **processed file**: the raw scans of one set turned into dose curves as the reports describe,
and saved together as a new `.mcc` file.

DSC reads PTW `.mcc` files and never changes them. It uses a file as it finds it, and adds a note where something looks odd.

## From raw scans to dose curves

Work on a copy, in your tank's software, and **keep the raw file** ([TG-106](references.md) §VI.B.2).

**Every scan**

1. **Check it before you process it.** Good data needs little processing. TG-106 (§VI) suggests scanning again when a
   scan needs more than 0.5 mm of recentring, more than 0.5% of open-field asymmetry removed, or heavy smoothing.
2. **Smooth lightly, or not at all:** one or two passes (§VI.B.2). Smoothing rounds off penumbrae and the peak of a wedged profile.
3. **Centre and mirror open fields only.** Centring tools don't work on wedged fields, and an open field's asymmetry can't be
   taken out of a wedged one (§VI).

**Photon depth doses**

1. **Cylindrical chamber: shift the whole curve 0.6 *r* toward the surface,** *r* being the cavity's radius
   ([TRS-398](references.md) §6.7.1). A plane-parallel chamber's point is the inner face of its window, with the window's
   thickness scaled to water.
2. **Then use the ionization as dose** at and beyond the depth of maximum dose (§6.7.1). In the build-up it isn't reliable:
   TRS-398 asks for a well-guarded plane-parallel or an extrapolation chamber there.

**Electron depth doses**

1. **Cylindrical chamber: shift 0.5 *r* toward the surface** ([TG-70](references.md) §III.C.1).
2. **Convert ionization to dose:** multiply each reading by the water-to-air stopping-power ratio at its depth, which changes
   quickly with depth in electron beams (TRS-398 §7.7.1; TG-70 eqs. 7 and 8, which also give the fluence correction). Most tank
   software can do it; check its result at a few depths (TG-106 §V.A.1).
3. **Diode scans need no conversion,** if the diode is made for electrons and agrees with an ion chamber's depth dose
   (TG-70 §III.D.3).

**Profiles**

1. **Use a small detector.** A large one blurs the penumbra. Correcting for that afterwards (deconvolution) is a last choice
   (TG-106 §II.E.4).
2. **Normalize to the central axis if you like;** DSC does it anyway. To use *Scale by session PDD*, keep the measured levels
   instead.

**Shift depths once.** If the file is already shifted, leave the depth offsets in *Settings* at 0. If you'd rather not process
the depths, leave them raw and set the offsets there. DSC can't convert electron ionization to dose for you.

## Build the file as one set

A file is treated as one consistent set, whether it's a day's scans or a processed set from several days.

- **Process every curve in it the same way,** and note what you did. TG-106 (§VII.C) asks for the normalization to be described
  in the commissioning report.
- **For *Scale by session PDD*, include one depth dose of each field,** measured with the same detector as its
  profiles. With none, or with two, the profiles are normalized each on its own.
- **When you combine days, check the levels.** The detector's gain, the reference signal or the processing may differ. A
  profile's central-axis value should match the depth dose at its depth. DSC notes when the two are from different days, but
  can't tell which is right. Don't rescale one only to make them agree: a level that's off may be what you're looking for.
- **Don't mix tank setups** if you want metrics about the session's field centre: it takes one centre for the whole file.

## A reading in Gy isn't an absolute dose

Software will save a scan in Gy whether or not the detector was calibrated and the setup was right for it. DSC can't check that,
so it compares scans as relative curves only, whatever unit the file states.

## Check the headers

Scans pair by their headers, never by file names, so a wrong header gives the wrong dose or none:

- **Energy, FFF, field size and SSD,** as delivered.
- **Wedge angle,** and IN or OUT in the comment if the header has no place for it.
- **Depth, and inplane or crossplane.** Check that the tank's axes weren't swapped or reversed.
- **The detector.** It's shown with each result and used to group scans.

*Header* says "check" for some of these mistakes, not all. *Fix scan header…* corrects one without touching the file
({doc}`scan-comparison`).

## When you scan

- **Use a reference detector** (TG-106 §III.A.1).
- **Scan depth doses from the bottom up,** which disturbs the water less (§IV.A.1).
- **Step 1 mm or less in the penumbra** and 2 mm or less elsewhere (§IV.A.4), and 1 mm for electron depth doses (§V.A.1).
- **Go well past the field's edges,** and past 20 cm deep for photons if you want PDD(20 cm).
- **Visit each position once.** A scan that repeats one may be listed as unreadable.
