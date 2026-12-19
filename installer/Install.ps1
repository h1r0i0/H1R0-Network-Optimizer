# Run from Windows PowerShell with a trusted local build.
[CmdletBinding()]
param(
    [string] $Destination,
    [switch] $Portable,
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
foreach ($sub in 'Data','Cache') {
    [IO.Directory]::CreateDirectory((Join-Path $root $sub)) | Out-Null
}
if ($Portable) { [IO.File]::WriteAllText($marker,'portable') }
foreach ($name in $files) {
    Copy-Item -LiteralPath (Join-Path $Source $name) -Destination $Destination -Force
}
Write-Output "Installed $exe"
