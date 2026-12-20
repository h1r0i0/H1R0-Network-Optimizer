[CmdletBinding()]
param([string]$Setup = 'H1R0.Network.Setup.exe')
$ErrorActionPreference = 'Stop'
$log = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid())
try {
    $process = Start-Process -FilePath (Resolve-Path -LiteralPath $Setup).Path -ArgumentList '--smoke' -PassThru -RedirectStandardError $log
    if (!$process.WaitForExit(150000)) {
        $process.Kill()
        throw 'Setup smoke test timed out'
    }
    if ($process.ExitCode -ne 0) {
        Get-Content -LiteralPath $log
        throw "Setup smoke test failed ($($process.ExitCode)) $(Get-Content -Raw -LiteralPath $log)"
    }
    Write-Output 'GUI, Desktop Runtime check, portable install, startup, repair, preservation and profile reset passed.'
} finally {
    if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log }
}
