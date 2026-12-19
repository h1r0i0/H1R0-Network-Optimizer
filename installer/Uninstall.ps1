[CmdletBinding(SupportsShouldProcess,ConfirmImpact='High')]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath($Destination)
$exe = Join-Path $root 'H1R0.Network.exe'
if ($root.StartsWith('\\') -or !(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Invalid installation' }
if (Get-Process -Name 'H1R0.Network' -ErrorAction SilentlyContinue) { throw 'Close client first' }
if ($PSCmdlet.ShouldProcess($root,'Remove H1R0.Network files, retaining Data and Cache')) {
    $link = Join-Path ([Environment]::GetFolderPath('Programs')) 'H1R0.Network.lnk'
    if (Test-Path -LiteralPath $link) {
        $item = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
        if ($item.TargetPath -eq $exe) { Remove-Item -LiteralPath $link }
    }
    foreach ($name in 'H1R0.Network.exe','H1R0.Network.dll','H1R0.Network.runtimeconfig.json','H1R0.Network.deps.json','portable.flag') {
        $target = Join-Path $root $name
        if (Test-Path -LiteralPath $target -PathType Leaf) { Remove-Item -LiteralPath $target }
    }
}
