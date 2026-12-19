[CmdletBinding(SupportsShouldProcess,ConfirmImpact='High')]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
# Serialize package operations within the current session, including recovery.
$gate = [Threading.Mutex]::new($false, 'H1R0.Network.Package')
$acquired = $false
try {
    try { $acquired = $gate.WaitOne(0) }
    catch [Threading.AbandonedMutexException] { $acquired = $true }
    if (!$acquired) { throw 'Another package operation is active' }
    $root = [IO.Path]::GetFullPath($Destination)
    $exe = Join-Path $root 'H1R0.Network.exe'
    if ($root.StartsWith('\\') -or !(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Invalid installation' }
    if ((Get-Item -LiteralPath $root -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked installation directory' }
    if (Get-ChildItem -LiteralPath $root -Filter '.install-*' -Force) { throw 'Repair incomplete installation first' }
    if (Get-Process -Name 'H1R0.Network' -ErrorAction SilentlyContinue) { throw 'Close client first' }
    if ($PSCmdlet.ShouldProcess($root,'Remove H1R0.Network files, retaining Data and Cache')) {
        $programs = [Environment]::GetFolderPath('Programs')
        $link = if ($programs) { Join-Path $programs 'H1R0.Network.lnk' }
        if ($link -and (Test-Path -LiteralPath $link)) {
            $item = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
            if ($item.TargetPath -eq $exe) { Remove-Item -LiteralPath $link }
        }
        foreach ($name in 'H1R0.Network.exe','H1R0.Network.dll','H1R0.Network.runtimeconfig.json','H1R0.Network.deps.json','portable.flag') {
            $target = Join-Path $root $name
            if (Test-Path -LiteralPath $target -PathType Leaf) { Remove-Item -LiteralPath $target }
        }
    }
} finally {
    if ($acquired) { $gate.ReleaseMutex() }
    $gate.Dispose()
}
