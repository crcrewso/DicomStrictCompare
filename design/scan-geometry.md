# Scan geometry: what the axes rest on

The evidence behind the user guide's *Where a scan lies in the dose* (moved from the README, 2026-12-24).

- **The frame:** the beam axis is the isocentre's x and z, and the beam runs along +y. The surface is placed from the
  source, at isocentre y minus SAD.
- **Inplane runs toward −z:** PTW's `GUN_TARGET`, as a tank is normally set up (crcrewso, 2026-12-01). EDW scans settle
  the sign: IN falls along +inplane in four sessions at three sites (TrueBeamB 2013, TrueBeamC 2022, TrueBeamD 2023,
  TrueBeamA 17 June 2026).
- **Crossplane runs toward +x.** Nothing in the data settles it; it assumes PTW's axes are right-handed. A half-field
  scan can't settle either, as it pairs by its header's offset, which follows the tank's axes.
- **Diagonals:** PTW writes `SCAN_DIAGONAL=FIRST_DIAGONAL` or `SCAN_ANGLE=45`, the curve type still saying crossplane or
  inplane. A crossplane label is read as the crossplane axis turned 45° toward +inplane, an inplane label as the inplane
  axis turned the same way. `SECOND_DIAGONAL` or −45° swaps them, and any other angle goes unpaired.
  - Which label is which diagonal is unconfirmed: a 40 × 40 field reads the same along either, to 0.01% on TrueBeamA.
  - The field-size, slope and mirror checks skip a diagonal. *Mirrored* on one axis turns it into the other one.
  - TrueBeamA's 40 × 40 diagonals (5 energies, 3 to 4 depths, both diagonals) pass 92.9 to 100% at 2%/2 mm gamma against
    the same fields calculated with AAA. Read as axis profiles, 10 MV passed 55 to 74%.
- **The header check, tried:** it flags every TrueBeamA 10 MV "low res wedges" scan (wedged, headers say open 10 × 10) and
  one 15 MV scan whose header says 8 × 8 but which is 6 × 6. Header fixes with each one's wedge and field clear every
  flag, and the scans then pass 90 to 100% at 1%/1 mm against the EDW doses, apart from the 45° and 60° ones at 5 cm (54 to
  68%). With the 60° directions swapped they pass 0 to 3%.
- **Gamma along a scan** needs evenly spaced points, so a measured evaluated curve goes on an even grid whose step lands
  on every measured point. Two identical scans then give gamma 0.
