# Child process only. Intentionally exits without running PowerShell cleanup.
param([string]$SourceDir, [string]$TargetDir, [string]$Hash)
$ErrorActionPreference = 'Stop'
function Copy-Item {
    param($LiteralPath,$Destination,[switch]$Force)
    Microsoft.PowerShell.Management\Copy-Item @PSBoundParameters
    if ($Destination -eq (Join-Path $TargetDir 'H1R0.Network.dll')) {
        [Environment]::Exit(17)
    }
}
& (Join-Path $PSScriptRoot '../installer/Install.ps1') -Source $SourceDir -Destination $TargetDir -ManifestHash $Hash -Portable
