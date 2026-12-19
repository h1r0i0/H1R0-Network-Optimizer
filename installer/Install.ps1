# Run from Windows PowerShell with a trusted local build.
[CmdletBinding()]
param(
    [string] $Destination,
    [switch] $Portable,
    [switch] $Shortcut,
    [Parameter(Mandatory)][ValidatePattern("^[0-9a-fA-F]{64}$")][string] $ManifestHash,
    [string] $Source = (Join-Path $PSScriptRoot "publish")
)
$ErrorActionPreference = 'Stop'
if (-not $Destination) {
    Add-Type -AssemblyName System.Windows.Forms
    $dialog = New-Object System.Windows.Forms.FolderBrowserDialog
    $dialog.Description = "Choose a drive and parent folder for H1R0.Network"
    if ($dialog.ShowDialog() -ne 'OK') { return }
    $Destination = Join-Path $dialog.SelectedPath 'H1R0.Network'
}
$Destination = [IO.Path]::GetFullPath($Destination)
if ($Destination.StartsWith('\\')) { throw 'Choose a local folder' }
$marker = Join-Path $Destination 'portable.flag'
$exe = Join-Path $Destination 'H1R0.Network.exe'
$files = @('H1R0.Network.exe','H1R0.Network.dll','H1R0.Network.runtimeconfig.json','H1R0.Network.deps.json')
foreach ($name in $files) {
    if (!(Test-Path -LiteralPath (Join-Path $Source $name) -PathType Leaf)) { throw "Missing $name in publish directory" }
}
if (Test-Path -LiteralPath $Destination) {
    if ((Get-Item -LiteralPath $Destination -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw 'Linked installation directory'
    }
    if (Get-ChildItem -LiteralPath $Destination -Filter '.install-*' -Force) {
        throw 'Unfinished installation. Inspect recovery files before retrying.'
    }
    if ((Get-ChildItem -LiteralPath $Destination -Force) -and !(Test-Path -LiteralPath $exe -PathType Leaf)) {
        throw 'Choose an empty folder or an existing H1R0.Network installation'
    }
    if ((Test-Path -LiteralPath $exe) -and ((Test-Path -LiteralPath $marker) -ne $Portable.IsPresent)) {
        throw 'Use the same portable mode as the installed copy'
    }
}
if (Get-Process -Name 'H1R0.Network' -ErrorAction SilentlyContinue) { throw 'Close H1R0.Network first' }
[IO.Directory]::CreateDirectory($Destination) | Out-Null
$root = if ($Portable) { $Destination } else { Join-Path $env:LOCALAPPDATA 'H1R0.Network' }
$work = Join-Path $Destination ('.install-' + [guid]::NewGuid())
[IO.Directory]::CreateDirectory($work) | Out-Null
$changed = @()
$markerCreated = $false
$clean = $true
try {
    $manifest = Join-Path $work 'checksums.json'
    Copy-Item -LiteralPath (Join-Path $Source 'checksums.json') -Destination $manifest
    if ((Get-FileHash -LiteralPath $manifest).Hash -ne $ManifestHash) { throw 'Manifest mismatch' }
    $hashes = Get-Content -Raw -LiteralPath $manifest | ConvertFrom-Json
    foreach ($name in $files) {
        $staged = Join-Path $work $name
        Copy-Item -LiteralPath (Join-Path $Source $name) -Destination $staged
        if ((Get-FileHash -LiteralPath $staged).Hash -ne $hashes.$name) { throw "Invalid $name" }
        $target = Join-Path $Destination $name
        if (Test-Path -LiteralPath $target) {
            if (!(Test-Path -LiteralPath $target -PathType Leaf)) { throw "Invalid target $name" }
            if ((Get-Item -LiteralPath $target -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked target' }
            Copy-Item -LiteralPath $target -Destination "$staged.old"
        }
    }
    if ($Portable -and !(Test-Path -LiteralPath $marker)) {
        New-Item -ItemType File -Path $marker | Out-Null
        $markerCreated = $true
    }
    foreach ($name in $files) {
        $target = Join-Path $Destination $name
        $changed += $name
        Copy-Item -LiteralPath (Join-Path $work $name) -Destination $target -Force
        if ((Get-FileHash -LiteralPath $target).Hash -ne $hashes.$name) { throw 'Copy failed' }
    }
} catch {
    $clean = $false
    foreach ($name in $changed) {
        $old = Join-Path $work "$name.old"
        $target = Join-Path $Destination $name
        if (Test-Path -LiteralPath $old) { Copy-Item -LiteralPath $old -Destination $target -Force }
        elseif (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target }
    }
    if ($markerCreated) { Remove-Item -LiteralPath $marker }
    $clean = $true
    throw
} finally {
    if ($clean) { Remove-Item -LiteralPath $work -Recurse -Force }
    else { Write-Warning "Recovery files retained in $work" }
}
foreach ($sub in 'Data','Cache') {
    [IO.Directory]::CreateDirectory((Join-Path $root $sub)) | Out-Null
}
if ($Shortcut) {
    $link = Join-Path ([Environment]::GetFolderPath('Programs')) 'H1R0.Network.lnk'
    if (!(Test-Path -LiteralPath $link)) {
        $item = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
        $item.TargetPath = $exe
        $item.Save()
    }
}
Write-Output "Installed $exe"
