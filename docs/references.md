# References

The papers and reports this guide cites, then two standards that were not consulted.

## Methods

- **Distance to agreement:** J. Van Dyk, R. B. Barnett, J. E. Cygler and P. C. Shragge, *Commissioning and quality
  assurance of treatment planning computers*, Int. J. Radiat. Oncol. Biol. Phys. **26**(2), 261–273 (1993).
  <https://doi.org/10.1016/0360-3016(93)90206-B>
- **The composite test:** W. B. Harms, D. A. Low, J. W. Wong and J. A. Purdy, *A software tool for the quantitative
  evaluation of 3D dose calculation algorithms*, Med. Phys. **25**(10), 1830–1836 (1998).
  <https://doi.org/10.1118/1.598363>
- **Gamma:** D. A. Low, W. B. Harms, S. Mutic and J. A. Purdy, *A technique for the quantitative evaluation of dose
  distributions*, Med. Phys. **25**(5), 656–661 (1998). <https://doi.org/10.1118/1.598248>
- **The gamma search:** M. Wendling et al., *A fast algorithm for gamma evaluation in 3D*, Med. Phys. **34**(5),
  1647–1654 (2007). <https://doi.org/10.1118/1.2721657>
- **pymedphys,** whose gamma DSC ports: S. Biggs et al., *PyMedPhys: A community effort to develop an open, Python-based
  standard library for medical physics applications*, J. Open Source Softw. **7**, 4555 (2022).
  <https://doi.org/10.21105/joss.04555>
- **FauxPID,** whose profile metrics (flatness, symmetry, field size and CAX offset) DSC ports:
  <https://github.com/medphys-canada/FauxPID>. It has no DOI. Its documentation names Sun Nuclear's IC Profiler help as the
  source of most of the formulas, which DSC took from FauxPID.
- **6 MV dynamic wedge tables:** Papatheodorou et al., *The 'equivalent wedge' implementation of the Varian Enhanced
  Dynamic Wedge (EDW) into a treatment planning system*, Phys. Med. Biol. **44**(2), 509–524 (1999).
  <https://doi.org/10.1088/0031-9155/44/2/016>
- **15 MV dynamic wedge tables:** Brezovich et al., *Use of a multileaf collimator to increase the field width achievable
  with a dynamic wedge*, J. Appl. Clin. Med. Phys. **7**(3), 35–42 (2006). <https://doi.org/10.1120/jacmp.v7i3.2186>

## Reports

- **TG-45:** R. Nath et al., *AAPM code of practice for radiotherapy accelerators*, Med. Phys. **21**(7), 1093–1121 (1994).
  <https://doi.org/10.1118/1.597398>
- **TG-51:** P. R. Almond et al., *AAPM's TG-51 protocol for clinical reference dosimetry of high-energy photon and
  electron beams*, Med. Phys. **26**(9), 1847–1870 (1999). <https://doi.org/10.1118/1.598691>
- **TG-53:** B. Fraass et al., *Quality assurance for clinical radiotherapy treatment planning*, Med. Phys. **25**(10),
  1773–1829 (1998). <https://doi.org/10.1118/1.598373>
- **TG-70:** B. J. Gerbi et al., *Recommendations for clinical electron beam dosimetry: Supplement to the recommendations of
  Task Group 25*, Med. Phys. **36**(7), 3239–3279 (2009). <https://doi.org/10.1118/1.3125820>
- **TG-106:** I. J. Das et al., *Accelerator beam data commissioning equipment and procedures*, Med. Phys. **35**(9),
  4186–4215 (2008). <https://doi.org/10.1118/1.2969070>
- **TG-142:** E. E. Klein et al., *Quality assurance of medical accelerators*, Med. Phys. **36**(9), 4197–4212 (2009).
  <https://doi.org/10.1118/1.3190392>
- **TG-198:** J. Hanley et al., *An implementation guide for TG 142 quality assurance of medical accelerators*, Med.
  Phys. **48**(10) (2021). <https://doi.org/10.1002/mp.14992>
- **TG-218:** M. Miften et al., *Tolerance limits and methodologies for IMRT measurement-based verification QA*, Med.
  Phys. **45**(4) (2018). <https://doi.org/10.1002/mp.12810>
- **MPPG 5.a:** J. B. Smilowitz et al., *Commissioning and QA of treatment planning dose calculations: megavoltage photon
  and electron beams*, J. Appl. Clin. Med. Phys. **16**(5), 14–34 (2015). <https://doi.org/10.1120/jacmp.v16i5.5768>
- **MPPG 5.b,** its update: M. W. Geurts et al., J. Appl. Clin. Med. Phys. **23**(9), e13641 (2022).
  <https://doi.org/10.1002/acm2.13641>
- **CPQR, Linear Accelerators:** C. Kirkby et al., *COMP report: CPQR technical quality control guidelines for medical
  linear accelerators and multileaf collimators*, J. Appl. Clin. Med. Phys. **19**(2), 22–28.
  <https://doi.org/10.1002/acm2.12236>
- **TRS-398:** IAEA, *Absorbed Dose Determination in External Beam Radiotherapy*, Technical Reports Series No. 398
  (Rev. 1), Vienna (2024). <https://doi.org/10.61092/iaea.ve7q-y94k>
- **TRS-430:** IAEA, *Commissioning and Quality Assurance of Computerized Planning Systems for Radiation Treatment of
  Cancer*, Technical Reports Series No. 430, Vienna (2004). ISBN 92-0-105304-5; no DOI found.
- **TRS-483:** IAEA, *Dosimetry of Small Static Fields Used in External Beam Radiotherapy*, Technical Reports Series
  No. 483, Vienna (2017). ISBN 978-92-0-105916-1; no DOI found.

## Standards not consulted

Listed because others' work that DSC uses refers to them. **DSC wasn't built from these standards or checked against
them.**

- **IEC 60976,** on medical electron accelerators' performance. FauxPID's documentation names it as the source of the two
  metrics DSC labels *IEC*. DSC took them from FauxPID.
- **IEC 61217,** on radiotherapy coordinates and movements. DSC's axes are described in its own words in
  {doc}`comparison` and {doc}`scan-comparison`.
