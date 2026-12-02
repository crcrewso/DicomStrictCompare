<#
.SYNOPSIS
    Builds DicomStrictCompare's release files: single-file programs for Windows, AppImages for Linux.

.DESCRIPTION
    Release to-do PK5 and PK9 (crcrewso, 2026-12-01: "a single file exe/app image").
    - On Windows: DicomStrictCompare-<version>-win-x64.exe and DicomStrictCompare-Eto-<version>-win-x64.exe.
    - On Linux: DicomStrictCompare-<version>-x86_64.AppImage and the Eto one, when appimagetool is found
      (-AppImageTool, or on PATH); otherwise the AppDir folders, ready for it.
    Each program is self-contained and single-file, never trimmed (Directory.Build.props says why). A publish that leaves
    anything beside the program stops the script, since the release promises one file. SHA256SUMS.txt lists what was
    written. Nothing is uploaded, signed or tagged here.

.EXAMPLE
    pwsh packaging/Publish-Release.ps1 -VersionSuffix beta.1
#>
param(
    [string] $VersionSuffix = '',
    [string] $Output = (Join-Path $PSScriptRoot '..' 'artifacts'),
    [string] $AppImageTool = ''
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

$apps = @(
    @{ Project = 'apps/DSC.AvaloniaApp'; Name = 'DicomStrictCompare'; Framework = 'net10.0'; Window = '' },
    @{ Project = 'apps/DSC.EtoApp'; Name = 'DicomStrictCompare-Eto'; Framework = $(if ($onWindows) { 'net10.0-windows' } else { 'net10.0' }); Window = ' (Eto)' }
)
$written = @()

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

        if ($onWindows) {
            $target = Join-Path $Output "$($app.Name)-$version-win-x64.exe"
            Copy-Item (Join-Path $out $exe) $target -Force
            $written += $target
            continue
        }

        # Linux: an AppDir, then an AppImage. The host provides GTK 3 and WebKitGTK (the viewer) and, for the GPU engine,
        # its vendor's OpenCL package; the AppImage doesn't carry them.
        $appDir = Join-Path $Output "$($app.Name)-$version.AppDir"
        if (Test-Path $appDir) { Remove-Item $appDir -Recurse -Force }
        New-Item -ItemType Directory -Force -Path (Join-Path $appDir 'usr/bin') | Out-Null
        Copy-Item (Join-Path $out $exe) (Join-Path $appDir "usr/bin/$exe")
        & chmod +x (Join-Path $appDir "usr/bin/$exe")
        $iconName = $app.Name.ToLowerInvariant()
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
        ) | Set-Content -Path (Join-Path $appDir "$iconName.desktop") -Encoding utf8NoBOM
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
        $image = Join-Path $Output "$($app.Name)-$version-x86_64.AppImage"
        $env:ARCH = 'x86_64'
        & $tool $appDir $image
        if ($LASTEXITCODE -ne 0) { throw "appimagetool failed for $($app.Name)" }
        Remove-Item $appDir -Recurse -Force
        $written += $image
    }

    if ($written) {
        $sums = Join-Path $Output 'SHA256SUMS.txt'
        $written | ForEach-Object { "$((Get-FileHash $_ -Algorithm SHA256).Hash.ToLowerInvariant())  $(Split-Path $_ -Leaf)" } |
            Set-Content -Path $sums -Encoding utf8NoBOM   # this run's files only, so a second run doesn't list them twice
        Write-Host "written:"; $written | ForEach-Object { Write-Host "  $(Split-Path $_ -Leaf)  $([math]::Round((Get-Item $_).Length / 1MB)) MB" }
        Write-Host "checksums in $sums"
    }
}
finally {
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
