# Third-party notices

DicomStrictCompare is licensed under the PolyForm Shield License 1.0.0, falling back to the GNU Affero General Public
License v3.0 or later (see `LICENSE` and `LICENSE-AGPL-FALLBACK.md`).
The following parts were derived from other projects and keep their own notices.

## Contributions (MIT)

Outside contributions are licensed by their authors under the MIT License (see `CONTRIBUTING.md`) and ship as part of
DicomStrictCompare under its licence. Each contributor's notice:

<!-- One line per contributor: Copyright <years> <name> (<GitHub profile or email>) -->
_None yet._

The MIT License, as it applies to each contribution listed above:

> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
> documentation files (the "Software"), to deal in the Software without restriction, including without limitation the
> rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to
> permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of
> the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE
> WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR
> COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR
> OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## pymedphys (Apache License 2.0)

`DicomStrictCompare/DSC.Library/Gamma/ShellCoordinates.cs`, `RegularGridInterpolator.cs` and
`GammaShell.cs` are C# ports of the gamma index implementation in
[pymedphys](https://github.com/pymedphys/pymedphys), taken from commit `ac82365` (2026-11-09):

- `lib/pymedphys/_gamma/implementation/shell.py` — Copyright (C) 2022-2026 Matthew Jennings,
  Copyright (C) 2015-2018 Simon Biggs
- `lib/pymedphys/_gamma/utilities/core.py` — Copyright (C) 2026 Matthew Jennings,
  Copyright (C) 2015 Simon Biggs
- `lib/pymedphys/_utilities/createshells.py` — Copyright (C) 2015-2018 Simon Biggs
- `lib/pymedphys/_interp/interp.py` — Copyright (C) 2024-2026 Matthew Jennings

The algorithm follows Wendling et al., *A fast algorithm for gamma evaluation in 3D*, Med. Phys. 34
(2007), <http://dx.doi.org/10.1118/1.2721657>.

Licensed under the Apache License, Version 2.0 (the "License"); you may not use those files except
in compliance with the License. You may obtain a copy of the License at
<http://www.apache.org/licenses/LICENSE-2.0>. Unless required by applicable law or agreed to in
writing, software distributed under the License is distributed on an "AS IS" BASIS, WITHOUT
WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied. See the License for the specific
language governing permissions and limitations under the License.

The ports are modifications: the vectorised NumPy search over all reference points at once became a
per-point loop over the same shells, run in parallel; one dose and distance criterion per call
instead of several; the RAM-budget chunking and the SciPy fallback for unevenly spaced grids were
not carried over (uneven evaluation axes are refused instead).

## FauxPID

`DicomStrictCompare/DSC.Library/Profiles/ProfileMetrics.cs` is a C# port of FauxPID's profile metrics
(`FauxPID/algorithms/metrics.py` and `docs/ALGORITHMS.md`, commit `1014da2` of 2026-08-28), by its author, crcrewso
([crcrewso/FauxPID](https://github.com/crcrewso/FauxPID)). Its formulas come from the Sun Nuclear IC Profiler help and
IEC 60976, as FauxPID's documentation states.
<!-- TODO(crcrewso): FauxPID's repository states no licence. Say here that the port is contributed under this project's
licence, or name FauxPID's licence. -->

**Test profiles.** `DicomStrictCompare/resources/fauxpid-profiles/` holds field profiles drawn with pylinac's image
generator (pylinac 3.50.0, MIT, [jrkerns/pylinac](https://github.com/jrkerns/pylinac)), as FauxPID's tests draw them,
and FauxPID's metric values for them, made by `generate.py` there from FauxPID commit `1014da2`. No pylinac code is in
the repository; the profiles are its output.

## NiiVue (BSD 2-Clause)

The difference viewer bundles NiiVue 0.69.0, built into the program
(`DicomStrictCompare/apps/DSC.Shared/Viewer/assets/niivue.umd.js`). Its licence, from `NIIVUE-LICENSE.txt` beside it:

```
NiiVue 0.69.0 (dist/niivue.umd.js from the npm package @niivue/niivue, sha512 checked against the registry).
https://github.com/niivue/niivue
It bundles gl-matrix, fflate, nifti-reader-js, zarrita, @lukeed/uuid and array-equal (MIT) and @ungap/structured-clone (ISC).

BSD 2-Clause License

Copyright (c) 2021, Niivue
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

## Packages in the release files

The single-file programs carry the .NET runtime (MIT; its own notices come with it) and these NuGet packages, read
from each package's declared licence on 2026-12-01 at `releases/2.0`, versions brought up to date on 2026-12-04:

| Licence | Packages |
|---|---|
| Apache-2.0 | Microsoft.Extensions.Configuration 3.1.2, Microsoft.Extensions.Configuration.Abstractions 3.1.2, Microsoft.Extensions.Configuration.Binder 3.1.2, Microsoft.Extensions.DependencyInjection 3.1.2, Microsoft.Extensions.DependencyInjection.Abstractions 3.1.2, Microsoft.Extensions.Logging 3.1.2, Microsoft.Extensions.Logging.Abstractions 3.1.2, Microsoft.Extensions.Options 3.1.2, Microsoft.Extensions.Primitives 3.1.2 |
| BSD-3-Clause (ANGLE) | Avalonia.Angle.Windows.Natives 2.1.27548.20260419 |
| BSD-3-Clause (Eto) | Eto.Forms 2.13.0, Eto.Platform.Gtk 2.13.0 |
| LGPL-2.0 (GtkSharp) | AtkSharp 3.24.24.95, CairoSharp 3.24.24.95, GdkSharp 3.24.24.95, GioSharp 3.24.24.95, GLibSharp 3.24.24.95, GtkSharp 3.24.24.95, PangoSharp 3.24.24.95 |
| MIT | Avalonia 12.2.1, Avalonia.BuildServices 12.0.0, Avalonia.Controls.DataGrid 12.1.2, Avalonia.Controls.WebView 12.1.2, Avalonia.Desktop 12.2.1, Avalonia.Fonts.Inter 12.2.1, Avalonia.FreeDesktop 12.2.1, Avalonia.FreeDesktop.AtSpi 12.2.1, Avalonia.HarfBuzz 12.2.1, Avalonia.Native 12.2.1, Avalonia.Remote.Protocol 12.2.1, Avalonia.Skia 12.2.1, Avalonia.Themes.Fluent 12.2.1, Avalonia.Win32 12.2.1, Avalonia.X11 12.2.1, CommunityToolkit.Mvvm 8.4.2, HarfBuzzSharp 8.3.1.3, HarfBuzzSharp 8.3.1.3, HarfBuzzSharp.NativeAssets.Linux 8.3.1.3, HarfBuzzSharp.NativeAssets.Linux 8.3.1.3, HarfBuzzSharp.NativeAssets.macOS 8.3.1.3, HarfBuzzSharp.NativeAssets.macOS 8.3.1.3, HarfBuzzSharp.NativeAssets.WebAssembly 8.3.1.3, HarfBuzzSharp.NativeAssets.Win32 8.3.1.3, HarfBuzzSharp.NativeAssets.Win32 8.3.1.3, MathNet.Numerics 5.0.0, MicroCom.Runtime 0.11.7, Microsoft.DotNet.PlatformAbstractions 3.1.6, Microsoft.Extensions.DependencyModel 9.0.9, ScottPlot 5.1.59, ScottPlot.Avalonia 5.1.59, ScottPlot.Eto 5.1.59, Silk.NET.Core 2.23.0, Silk.NET.OpenCL 2.23.0, SkiaSharp 3.119.4, SkiaSharp 3.119.4, SkiaSharp.HarfBuzz 3.119.0, SkiaSharp.NativeAssets.Linux 3.119.4, SkiaSharp.NativeAssets.Linux.NoDependencies 3.119.0, SkiaSharp.NativeAssets.macOS 3.119.4, SkiaSharp.NativeAssets.macOS 3.119.4, SkiaSharp.NativeAssets.WebAssembly 3.119.4, SkiaSharp.NativeAssets.Win32 3.119.4, SkiaSharp.NativeAssets.Win32 3.119.4, Tmds.DBus.Protocol 0.94.1 |
| MIT (X11) | EvilDICOM 2.0.6.5 |

- **The Inter font,** in Avalonia.Fonts.Inter, is under the SIL Open Font License 1.1.
- **GtkSharp** (LGPL-2.0, the GNU Library General Public License v2) is in the Eto program for Linux only. Its source
  is at [GtkSharp/GtkSharp](https://github.com/GtkSharp/GtkSharp), and this project's source is public, so the
  program can be rebuilt against a changed GtkSharp.
- **Windows-only packages** are listed with their licences in `THIRD-PARTY-LICENSES.txt`, which the release script
  writes on Windows (2026-12-01: Eto.Platform.Wpf BSD-3, Avalonia.Win32 and the Win32 native assets MIT,
  ANGLE's notice).
- **Microsoft-WindowsAPICodePack-Core and -Shell 1.1.4,** which Eto.Platform.Wpf brings into the Windows Eto program
  only, are under Microsoft's own licence terms for the Windows API Code Pack, not an open-source licence. The release
  carries the text (`packaging/licenses/WindowsAPICodePack-LICENSE.txt`).
  <!-- TODO(crcrewso): its terms ask distributors to bind end users to terms as protective as Microsoft's, to indemnify
  Microsoft, and not to make its source subject to a copyleft licence. Decide whether the Windows Eto program can ship
  under them; PK3 (one window at the RC) may settle it. -->
