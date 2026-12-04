<#
.SYNOPSIS
    Builds DicomStrictCompare's release files: single-file programs for Windows, AppImages for Linux.

.DESCRIPTION
    Release to-do PK5 and PK9 (crcrewso, 2026-12-01: "a single file exe/app image").
    - On Windows: DSC-v2-Beta.exe (Avalonia) and DSC-v2-Beta-Alt.exe (Eto), named by -ReleaseName (crcrewso,
      2026-12-02); the version is inside each program.
    - On Linux: DSC-v2-Beta.AppImage and DSC-v2-Beta-Alt.AppImage, when appimagetool is found (-AppImageTool, or on
      PATH); otherwise the AppDir folders, ready for it. The AppImage runtime, which goes inside each AppImage, is a
      pinned file (-AppImageRuntime; crcrewso, 2026-12-04: "pin it, but it gets re-pinned with new dependencies/each
      release prep"); without one, appimagetool downloads the newest, and the script says so.
    The user guide (docs/) is built first with uv, or Python's Sphinx, and the programs carry it (RD13).
    Each program is self-contained and single-file, never trimmed (Directory.Build.props says why). A publish that leaves
    anything beside the program stops the script, since the release promises one file. SHA256SUMS.txt lists what was
    written. Nothing is uploaded, signed or tagged here.
    Beside the programs go LICENSE.txt (PolyForm Shield), LICENSE-AGPL-FALLBACK.md and LICENSE-AGPL-3.0.txt (its
    fallback), THIRD-PARTY-NOTICES.md and THIRD-PARTY-LICENSES.txt, every package's licence as the program carries it
    (PK14); each AppImage carries its own in usr/share/doc.

.EXAMPLE
    pwsh packaging/Publish-Release.ps1 -VersionSuffix beta.1
#>
param(
    [string] $VersionSuffix = '',
    [string] $ReleaseName = 'DSC-v2-Beta',
    [string] $Output = (Join-Path $PSScriptRoot '..' 'artifacts'),
    [string] $AppImageTool = '',
    [string] $AppImageRuntime = ''
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$onWindows = $IsWindows
$rid = if ($onWindows) { 'win-x64' } else { 'linux-x64' }

[xml] $props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = ($props.Project.PropertyGroup | ForEach-Object { $_.VersionPrefix } | Where-Object { $_ } | Select-Object -First 1)
if ($VersionSuffix) { $version = "$version-$VersionSuffix" }

New-Item -ItemType Directory -Force -Path $Output | Out-Null
$Output = Resolve-Path $Output
$work = Join-Path ([IO.Path]::GetTempPath()) ("dsc-release-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
Write-Host "DicomStrictCompare $version for $rid, into $Output"

# ---- RD13: the user guide, built first so the programs carry it (DSC.Shared embeds docs/_build/html) ----
$docs = Join-Path $root '..' 'docs'
$guide = Join-Path $docs '_build' 'html'
$uv = (Get-Command uv -ErrorAction SilentlyContinue)?.Source
$python = (Get-Command python3, python -ErrorAction SilentlyContinue | Select-Object -First 1)?.Source
$sphinx = $false
if (-not $uv -and $python) { & $python -c "import sphinx, myst_parser" 2>$null; $sphinx = $LASTEXITCODE -eq 0 }
if ($uv) {
    & $uv run -q --with-requirements (Join-Path $docs 'requirements.txt') sphinx-build -q -W $docs $guide
    if ($LASTEXITCODE -ne 0) { throw "the user guide didn't build" }
} elseif ($sphinx) {
    & $python -m sphinx -q -W $docs $guide
    if ($LASTEXITCODE -ne 0) { throw "the user guide didn't build" }
} else {
    Write-Warning "neither uv nor Sphinx found: the programs are built without the user guide (Help shows how to add it)"
}

# ---- PK14: the licence texts travel with the programs ----
$licences = Join-Path $PSScriptRoot 'licenses'
$nuget = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else {
    ((& dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', '').Trim() }

# Every package a published program carries, from its restore: id and version.
function Get-Packages([string] $project, [string] $framework) {
    $json = (& dotnet list (Join-Path $root $project) package --include-transitive --framework $framework --format json) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "dotnet list package failed for $project" }
    foreach ($p in ($json | ConvertFrom-Json).projects) {
        foreach ($f in $p.frameworks) {
            foreach ($x in @($f.topLevelPackages) + @($f.transitivePackages)) {
                if ($x) { [pscustomobject]@{ Id = $x.id; Version = $x.resolvedVersion } }
            }
        }
    }
}

# One package's entry: its licence and copyright from its nuspec, and the licence's text, or the name of a standard text.
function Get-LicenceEntry($package) {
    $dir = Join-Path $nuget $package.Id.ToLowerInvariant() $package.Version
    $nuspec = Get-ChildItem $dir -Filter '*.nuspec' -ErrorAction SilentlyContinue | Select-Object -First 1
    $lines = @("== $($package.Id) $($package.Version) ==")
    $standard = $null
    if (-not $nuspec) { return @{ Lines = $lines + 'Licence: not found in the NuGet cache'; Standard = $null } }
    $m = ([xml] (Get-Content $nuspec.FullName -Raw)).package.metadata
    if ($m.copyright) { $lines += "Copyright: $($m.copyright)" } elseif ($m.authors) { $lines += "Authors: $($m.authors)" }
    if ($m.projectUrl) { $lines += "Project: $($m.projectUrl)" }
    if ($m.license -and $m.license.type -eq 'expression') {
        $standard = $m.license.'#text'
        $lines += "Licence: $standard (the text is under Licence texts, below)"
    }
    elseif ($m.license -and $m.license.type -eq 'file') {
        $lines += "Licence: as the package states it:"; $lines += ''
        $lines += (Get-Content (Join-Path $dir $m.license.'#text') -Raw).TrimEnd()
    }
    elseif ($package.Id -match '^(Atk|Cairo|Gdk|Gio|GLib|Gtk|Pango)Sharp$') {
        $standard = 'LGPL-2.0'
        $lines += 'Licence: LGPL-2.0, as GtkSharp states it (github.com/GtkSharp/GtkSharp); the text is under Licence texts, below'
    }
    elseif ($package.Id -like 'Microsoft-WindowsAPICodePack-*') {
        # Under Eto.Platform.Wpf, in the Windows Eto program only. Its nuspec only links the licence, a custom Microsoft one
        # (RL19 at 1800df5); the text is kept here from github.com/contre/Windows-API-Code-Pack-1.1/LICENSE.
        $lines += 'Licence: Microsoft Software License Terms for the Windows API Code Pack, from github.com/contre/Windows-API-Code-Pack-1.1:'
        $lines += ''
        $lines += (Get-Content (Join-Path $licences 'WindowsAPICodePack-LICENSE.txt') -Raw).TrimEnd()
    }
    elseif ($package.Id -eq 'EvilDICOM') {
        $lines += 'Licence: X11 (MIT), from github.com/rexcardan/Evil-DICOM/blob/master/X11.LICENSE:'; $lines += ''
        $lines += (Get-Content (Join-Path $licences 'EvilDICOM-X11.txt') -Raw).TrimEnd()
    }
    else {
        Write-Warning "$($package.Id): no licence in its nuspec"
        $lines += "Licence: not stated in the package$(if ($m.licenseUrl) { "; see $($m.licenseUrl)" })"
    }
    if ($package.Id -eq 'Avalonia.Fonts.Inter') {
        $lines += 'The Inter font itself: SIL Open Font License 1.1, Copyright (c) 2016 The Inter Project Authors (github.com/rsms/inter); the text is under Licence texts, below'
    }
    return @{ Lines = $lines; Standard = $standard; Font = ($package.Id -eq 'Avalonia.Fonts.Inter') }
}

# THIRD-PARTY-LICENSES.txt for a set of packages: an entry each, NiiVue (bundled, not a package), then each standard text once.
function Write-Licences($packages, [string] $folder) {
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    $text = @("DicomStrictCompare ${version}: the licences of what the programs carry",
              'Written by packaging/Publish-Release.ps1. THIRD-PARTY-NOTICES.md says what is ported or bundled, and why.', '')
    $standards = [System.Collections.Generic.SortedSet[string]]::new()
    foreach ($p in ($packages | Sort-Object Id, Version -Unique)) {
        $e = Get-LicenceEntry $p
        $text += $e.Lines; $text += ''
        if ($e.Standard) { [void] $standards.Add($e.Standard) }
        if ($e.Font) { [void] $standards.Add('OFL-1.1') }
    }
    $text += '== NiiVue 0.69.0 (bundled in the difference viewer, not a package) =='
    $text += (Get-Content (Join-Path $root 'apps/DSC.Shared/Viewer/assets/NIIVUE-LICENSE.txt') -Raw).TrimEnd(); $text += ''
    $text += '==== Licence texts ===='
    foreach ($s in $standards) {
        $file = Join-Path $licences "$s.txt"
        if (-not (Test-Path $file)) { Write-Warning "no text for licence $s in $licences"; continue }
        $text += ''; $text += "---- $s ----"; $text += ''; $text += (Get-Content $file -Raw).TrimEnd()
    }
    $text | Set-Content -Path (Join-Path $folder 'THIRD-PARTY-LICENSES.txt') -Encoding utf8NoBOM
    Copy-Item (Join-Path $root '..' 'LICENSE') (Join-Path $folder 'LICENSE.txt') -Force
    Copy-Item (Join-Path $root '..' 'LICENSE-AGPL-FALLBACK.md') (Join-Path $folder 'LICENSE-AGPL-FALLBACK.md') -Force
    Copy-Item (Join-Path $root '..' 'LICENSE-AGPL-3.0.txt') (Join-Path $folder 'LICENSE-AGPL-3.0.txt') -Force
    Copy-Item (Join-Path $root '..' 'THIRD-PARTY-NOTICES.md') (Join-Path $folder 'THIRD-PARTY-NOTICES.md') -Force
}

$apps = @(
    @{ Project = 'apps/DSC.AvaloniaApp'; Name = 'DicomStrictCompare'; File = $ReleaseName; Framework = 'net10.0'; Window = '' },
    @{ Project = 'apps/DSC.EtoApp'; Name = 'DicomStrictCompare-Eto'; File = "$ReleaseName-Alt"; Framework = $(if ($onWindows) { 'net10.0-windows' } else { 'net10.0' }); Window = ' (Eto)' }
)
$written = @()
$allPackages = @()

try {
    foreach ($app in $apps) {
        $out = Join-Path $work $app.Name
        Write-Host "publishing $($app.Name) ($($app.Framework))"
        $publish = @('publish', (Join-Path $root $app.Project), '-c', 'Release', '-f', $app.Framework, '-r', $rid,
            '--self-contained', '-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-o', $out)
        if ($VersionSuffix) { $publish += "-p:VersionSuffix=$VersionSuffix" }
        & dotnet @publish
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $($app.Name)" }

        $exe = if ($onWindows) { "$($app.Name).exe" } else { $app.Name }
        $extra = Get-ChildItem $out -Recurse -File | Where-Object { $_.Name -ne $exe }
        if ($extra) { throw "$($app.Name): the publish left files beside the program: $($extra.Name -join ', ')" }
        $packages = @(Get-Packages $app.Project $app.Framework)
        $allPackages += $packages

        if ($onWindows) {
            $target = Join-Path $Output "$($app.File).exe"
            Copy-Item (Join-Path $out $exe) $target -Force
            $written += $target
            continue
        }

        # Linux: an AppDir, then an AppImage. The host provides GTK 3 and WebKitGTK (the viewer) and, for the GPU engine,
        # its vendor's OpenCL package; the AppImage doesn't carry them.
        $appDir = Join-Path $Output "$($app.File).AppDir"
        if (Test-Path $appDir) { Remove-Item $appDir -Recurse -Force }
        New-Item -ItemType Directory -Force -Path (Join-Path $appDir 'usr/bin') | Out-Null
        Copy-Item (Join-Path $out $exe) (Join-Path $appDir "usr/bin/$exe")
        & chmod +x (Join-Path $appDir "usr/bin/$exe")
        $iconName = $app.Name.ToLowerInvariant()
        # A reverse-domain ID names the desktop entry and the AppStream component alike, as AppStream asks.
        $appId = 'io.github.crcrewso.' + ($app.Name -replace '-', '.')
        Write-Licences $packages (Join-Path $appDir "usr/share/doc/$iconName")
        Copy-Item (Join-Path $root 'apps/Assets/dsc.png') (Join-Path $appDir "$iconName.png")
        @(
            '[Desktop Entry]',
            'Type=Application',
            "Name=DicomStrictCompare$($app.Window)",
            'Comment=Compare RT dose distributions and water-tank scans',
            "Exec=$exe",
            "Icon=$iconName",
            'Categories=Science;MedicalSoftware;',
            'Terminal=false'
        ) | Set-Content -Path (Join-Path $appDir "$appId.desktop") -Encoding utf8NoBOM
        # Also where desktops and AppStream look for it.
        New-Item -ItemType Directory -Force -Path (Join-Path $appDir 'usr/share/applications') | Out-Null
        Copy-Item (Join-Path $appDir "$appId.desktop") (Join-Path $appDir "usr/share/applications/$appId.desktop")
        # AppStream metadata, which software centres and appimagetool read (crcrewso, 2026-12-04). project_license is the
        # repository's LICENSE: change both together.
        $metainfo = Join-Path $appDir 'usr/share/metainfo'
        New-Item -ItemType Directory -Force -Path $metainfo | Out-Null
        @(
            '<?xml version="1.0" encoding="UTF-8"?>',
            '<component type="desktop-application">',
            "  <id>$appId</id>",
            '  <metadata_license>CC0-1.0</metadata_license>',
            '  <project_license>LicenseRef-proprietary=https://polyformproject.org/licenses/shield/1.0.0</project_license>',
            "  <name>DicomStrictCompare$($app.Window)</name>",
            '  <summary>Compare RT dose distributions and water-tank scans</summary>',
            '  <description>',
            '    <p>For radiotherapy physicists commissioning or upgrading a treatment planning system. DicomStrictCompare',
            '    compares calculated dose distributions (DICOM RT Dose) point by point, by a strict dose-difference and',
            '    distance test or by gamma, and compares water-tank scans (PTW mcc) with the doses or with each other.</p>',
            '    <p>Every comparison is listed with its criterion, its global reference dose and checks of the files'' headers,',
            '    and exported as CSV. A 3D viewer shows where doses differ.</p>',
            '  </description>',
            "  <launchable type=`"desktop-id`">$appId.desktop</launchable>",
            '  <url type="homepage">https://github.com/crcrewso/DicomStrictCompare</url>',
            '  <url type="bugtracker">https://github.com/crcrewso/DicomStrictCompare/issues</url>',
            '  <url type="help">https://github.com/crcrewso/DicomStrictCompare#readme</url>',
            '  <developer id="io.github.crcrewso"><name>crcrewso</name></developer>',
            '  <content_rating type="oars-1.1"/>',
            '  <releases>',
            "    <release version=`"$version`" date=`"$((Get-Date).ToString('yyyy-MM-dd'))`"/>",
            '  </releases>',
            '</component>'
        ) | Set-Content -Path (Join-Path $metainfo "$appId.appdata.xml") -Encoding utf8NoBOM
        @(
            '#!/bin/sh',
            '# Starts the program inside the AppImage with any arguments it was given.',
            'HERE="$(dirname "$(readlink -f "$0")")"',
            "exec `"`$HERE/usr/bin/$exe`" `"`$@`""
        ) | Set-Content -Path (Join-Path $appDir 'AppRun') -Encoding utf8NoBOM
        & chmod +x (Join-Path $appDir 'AppRun')

        $tool = if ($AppImageTool) { $AppImageTool } else { (Get-Command appimagetool -ErrorAction SilentlyContinue)?.Source }
        if (-not $tool) {
            Write-Warning "appimagetool not found: $appDir is ready for it, no AppImage made"
            continue
        }
        if ($AppImageRuntime) {
            if (-not (Test-Path $AppImageRuntime)) { throw "AppImage runtime not found: $AppImageRuntime" }
            $env:APPIMAGETOOL_RUNTIME_FILE = (Resolve-Path $AppImageRuntime).Path
        }
        elseif (-not $env:APPIMAGETOOL_RUNTIME_FILE) {
            Write-Warning "no pinned AppImage runtime (-AppImageRuntime): appimagetool downloads the newest"
        }
        $image = Join-Path $Output "$($app.File).AppImage"
        $env:ARCH = 'x86_64'
        & $tool $appDir $image
        if ($LASTEXITCODE -ne 0) { throw "appimagetool failed for $($app.Name)" }
        Remove-Item $appDir -Recurse -Force
        $written += $image
    }

    if ($written) {
        Write-Licences $allPackages $Output
        $texts = @('LICENSE.txt', 'LICENSE-AGPL-FALLBACK.md', 'LICENSE-AGPL-3.0.txt', 'THIRD-PARTY-NOTICES.md', 'THIRD-PARTY-LICENSES.txt') | ForEach-Object { Join-Path $Output $_ }
        $sums = Join-Path $Output 'SHA256SUMS.txt'
        @($written) + $texts | ForEach-Object { "$((Get-FileHash $_ -Algorithm SHA256).Hash.ToLowerInvariant())  $(Split-Path $_ -Leaf)" } |
            Set-Content -Path $sums -Encoding utf8NoBOM   # this run's files only, so a second run doesn't list them twice
        Write-Host "written:"; $written | ForEach-Object { Write-Host "  $(Split-Path $_ -Leaf)  $([math]::Round((Get-Item $_).Length / 1MB)) MB" }
        Write-Host "checksums in $sums"
    }
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
