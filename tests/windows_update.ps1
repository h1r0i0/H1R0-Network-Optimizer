# Integration run only in the disposable hosted Windows environment.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination, [Parameter(Mandatory)][string]$Publish)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or $env:GITHUB_ACTIONS -ne 'true') { throw 'Requires hosted Windows CI' }
$work = Join-Path $env:RUNNER_TEMP ('h1r0-probe-' + [guid]::NewGuid())
$source = Join-Path $work 'desktop'
$failed = Join-Path $work 'rejected'
$badZip = Join-Path $work 'rejected.zip'
$goodZip = Join-Path $work 'healthy.zip'
$exe = Join-Path $Destination 'H1R0.Network.exe'
$updater = Join-Path $PSScriptRoot '../installer/Update.ps1'
$payload = @('H1R0.Network.exe','H1R0.Network.dll','H1R0.Network.runtimeconfig.json','H1R0.Network.deps.json')
$hashes = @{}
foreach ($name in $payload) {
    $hashes[$name] = (Get-FileHash -LiteralPath (Join-Path $Destination $name)).Hash
}
function Assert-Healthy {
    foreach ($name in $payload) {
        if ((Get-FileHash -LiteralPath (Join-Path $Destination $name)).Hash -ne $hashes[$name]) { throw "Rollback mismatch $name" }
    }
    if ((Get-Content -LiteralPath (Join-Path $Destination 'Data/test.txt')) -ne 'fixture') { throw 'Portable data lost' }
    if (!(Test-Path -LiteralPath (Join-Path $Destination 'portable.flag'))) { throw 'Lost portable mode' }
    if (Get-ChildItem -LiteralPath $Destination -Force -Filter '.install-*') { throw 'Incomplete transaction' }
    $app = Start-Process -FilePath $exe -WorkingDirectory $Destination -ArgumentList '--verify-startup' -PassThru
    try {
        if (!$app.WaitForExit(20000)) { $app.Kill(); throw 'Restored client hung' }
        if ($app.ExitCode -ne 42) { throw 'Restored client failed to render' }
    } finally { $app.Dispose() }
}
try {
    $null = [IO.Directory]::CreateDirectory($source)
    Get-ChildItem -LiteralPath 'desktop' -File | Copy-Item -Destination $source
    $window = Join-Path $source 'MainWindow.xaml.cs'
    $original = [IO.File]::ReadAllText($window)
    $needle = 'ContentRendered += (_, _) => Application.Current.Shutdown(42);'
    if (!$original.Contains($needle)) { throw 'First-render hook missing' }
    $fixture = 'ContentRendered += (_, _) => { System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory,"probe.txt"),"rendered"); Application.Current.Shutdown(17); };'
    [IO.File]::WriteAllText($window, $original.Replace($needle, $fixture))
    dotnet publish $source -c Release -r win-x64 --self-contained false -o $failed
    if ($LASTEXITCODE) { throw 'Rejected test client build failed' }
    if ((Get-FileHash -LiteralPath (Join-Path $failed 'H1R0.Network.dll')).Hash -eq $hashes['H1R0.Network.dll']) {
        throw 'Test update did not change the assembly'
    }
    python scripts/package.py $failed $badZip
    if ($LASTEXITCODE) { throw 'Test ZIP creation failed' }
    try {
        & $updater -Archive $badZip -ArchiveHash (Get-FileHash -LiteralPath $badZip).Hash -Destination $Destination
        throw 'Accepted failed first render'
    } catch {
        if ($_.Exception.Message -ne 'Startup verification failed') { throw }
    }
    $proof = Join-Path $Destination 'probe.txt'
    if ([IO.File]::ReadAllText($proof) -ne 'rendered') { throw 'Rejected EXE did not reach ContentRendered' }
    [IO.File]::Delete($proof)
    Assert-Healthy
    'PASS rejected EXE rendered, returned 17, rollback verified all four hashes, previous EXE rendered, Data preserved'
    python scripts/package.py $Publish $goodZip
    if ($LASTEXITCODE) { throw 'Healthy ZIP creation failed' }
    & $updater -Archive $goodZip -ArchiveHash (Get-FileHash -LiteralPath $goodZip).Hash -Destination $Destination
    Assert-Healthy
    'PASS verified ZIP update retried and production client rendered'
} finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}
