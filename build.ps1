# Builds TinyFPS with the C# compiler that ships with Windows (no SDK or Visual Studio needed).
#   .\build.ps1            build into .\dist
#   .\build.ps1 -Release   also make .\release\TinyFPS-<version>.zip
#   .\build.ps1 -Images    also redraw the README images in .\assets
param([switch] $Release, [switch] $Images)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$src = Join-Path $root 'src'
$out = Join-Path $root 'dist'
$vendor = Join-Path $root 'vendor'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refs = '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll'

$version = [regex]::Match((Get-Content (Join-Path $src 'AssemblyInfo.cs') -Raw), 'AssemblyInformationalVersion\("([^"]+)"\)').Groups[1].Value
Write-Host "TinyFPS $version"

# PresentMon by Intel (MIT licence): downloaded from its official GitHub release and checked against a known fingerprint.
$pmVersion = '2.6.1'
$pmSha256 = '809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A'
$pm = Join-Path $vendor 'PresentMon.exe'
if (-not (Test-Path $pm) -or (Get-FileHash $pm -Algorithm SHA256).Hash -ne $pmSha256) {
    New-Item -ItemType Directory -Force $vendor | Out-Null
    $url = "https://github.com/GameTechDev/PresentMon/releases/download/v$pmVersion/PresentMon-$pmVersion-x64.exe"
    Write-Host "Downloading PresentMon $pmVersion"
    $tmp = "$pm.download"
    Invoke-WebRequest -Uri $url -OutFile $tmp -UseBasicParsing
    $hash = (Get-FileHash $tmp -Algorithm SHA256).Hash
    if ($hash -ne $pmSha256) { Remove-Item $tmp; throw "PresentMon download has an unexpected fingerprint ($hash)" }
    Move-Item $tmp $pm -Force
}

New-Item -ItemType Directory -Force $out | Out-Null
$icon = Join-Path $env:TEMP 'tinyfps-app.ico'
& (Join-Path $root 'tools\make-icon.ps1') -OutFile $icon

$sources = Get-ChildItem $src -Filter *.cs | ForEach-Object { $_.FullName }
& $csc /nologo /target:winexe /platform:x64 /optimize+ /warn:4 "/out:$out\TinyFPS.exe" `
    "/win32manifest:$src\app.manifest" "/win32icon:$icon" "/resource:$icon,TinyFPS.app.ico" @refs $sources
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Remove-Item $icon

Copy-Item $pm, (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD-PARTY-NOTICES.md') $out -Force
Write-Host "Built $out\TinyFPS.exe"

if ($Images) {
    $assets = Join-Path $root 'assets'
    New-Item -ItemType Directory -Force $assets | Out-Null
    & (Join-Path $root 'tools\make-icon.ps1') -OutFile (Join-Path $env:TEMP 'tinyfps-icon.ico') -PngFile (Join-Path $assets 'icon.png')
    $preview = Join-Path $env:TEMP 'tinyfps-preview.exe'
    & $csc /nologo /target:exe /platform:x64 "/out:$preview" @refs (Join-Path $root 'tools\Preview.cs') `
        (Join-Path $src 'OverlayWindow.cs') (Join-Path $src 'Native.cs') (Join-Path $src 'Config.cs')
    if ($LASTEXITCODE -ne 0) { throw "Preview build failed" }
    & $preview $assets
    Remove-Item $preview
    Write-Host "Images written to $assets"
}

if ($Release) {
    $stage = Join-Path $env:TEMP "TinyFPS-$version"
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory $stage | Out-Null
    Copy-Item (Join-Path $out '*') $stage
    Copy-Item (Join-Path $root 'install.ps1'), (Join-Path $root 'uninstall.ps1'), (Join-Path $root 'Install.cmd'), (Join-Path $root 'Uninstall.cmd') $stage
    $releaseDir = Join-Path $root 'release'
    New-Item -ItemType Directory -Force $releaseDir | Out-Null
    $zip = Join-Path $releaseDir "TinyFPS-$version.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
    Remove-Item $stage -Recurse -Force
    Write-Host "Release: $zip"
    Write-Host ("SHA256: " + (Get-FileHash $zip -Algorithm SHA256).Hash)
}
