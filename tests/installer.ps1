# Synthetic files only. No shortcuts, executables or system install.
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
$sourceDir = Join-Path $root 'input'
$targetDir = Join-Path $root 'portable'
$install = Join-Path $PSScriptRoot '../installer/Install.ps1'
$files = @('H1R0.Network.exe','H1R0.Network.dll','H1R0.Network.runtimeconfig.json','H1R0.Network.deps.json')
$manifest = Join-Path $sourceDir 'checksums.json'
function New-Fixture([string]$Version) {
    $items = @{}
    foreach ($name in $files) {
        $path = Join-Path $sourceDir $name
        [IO.File]::WriteAllText($path, "$Version-$name")
        $items[$name] = (Get-FileHash -LiteralPath $path).Hash
    }
    [IO.File]::WriteAllText($manifest, ($items | ConvertTo-Json))
    return (Get-FileHash -LiteralPath $manifest).Hash
}
function Assert-Denied([scriptblock]$Operation, [string]$Message) {
    try { & $Operation } catch {
        if ($_.Exception.Message -like "*$Message*") { return }
        throw
    }
    throw "Accepted invalid case $Message"
}
function Assert-Version([string]$Version) {
    foreach ($name in $files) {
        if ([IO.File]::ReadAllText((Join-Path $targetDir $name)) -ne "$Version-$name") {
            throw "Unexpected payload $name"
        }
    }
}
try {
    [IO.Directory]::CreateDirectory($sourceDir) | Out-Null
    $argsMap = @{ Destination = $targetDir; Portable = $true; Source = $sourceDir }
    $first = New-Fixture 'v1'
    Assert-Denied { & $install @argsMap -ManifestHash ('0'*64) } 'Manifest mismatch'
    & $install @argsMap -ManifestHash $first | Out-Null
    Assert-Version 'v1'
    $prefs = Join-Path $targetDir 'Data/appearance.txt'
    [IO.File]::WriteAllText($prefs, '211')
    $second = New-Fixture 'v2'
    [IO.File]::AppendAllText((Join-Path $sourceDir $files[1]), 'bad')
    Assert-Denied { & $install @argsMap -ManifestHash $second } 'Invalid H1R0.Network.dll'
    Assert-Version 'v1'
    $second = New-Fixture 'v2'
    # Force a write failure after staging and verify the previous installation.
    function Copy-Item {
        param($LiteralPath,$Destination,[switch]$Force)
        if ($Destination -eq (Join-Path $targetDir 'H1R0.Network.dll') -and
            $LiteralPath.EndsWith('.dll')) { throw 'Synthetic write failure' }
        Microsoft.PowerShell.Management\Copy-Item @PSBoundParameters
    }
    Assert-Denied { & $install @argsMap -ManifestHash $second } 'Synthetic write failure'
    Remove-Item Function:Copy-Item
    Assert-Version 'v1'
    & $install @argsMap -ManifestHash $second | Out-Null
    Assert-Version 'v2'
    if ([IO.File]::ReadAllText($prefs) -ne '211') { throw 'Preferences lost' }
    function Start-Process {
        param($FilePath,$WorkingDirectory,$ArgumentList,[switch]$PassThru)
        if ($ArgumentList -ne '--verify-startup') { throw 'Unexpected argument' }
        $fake = [pscustomobject]@{ ExitCode = 1 }
        $fake | Add-Member ScriptMethod WaitForExit { $true }
        $fake | Add-Member ScriptMethod Dispose { }
        return $fake
    }
    $third = New-Fixture 'v3'
    Assert-Denied { & $install @argsMap -ManifestHash $third -CheckStartup } 'Startup verification failed'
    Remove-Item Function:Start-Process
    Assert-Version 'v2'
    'PASS simulated first-render failure restores previous package'
    $shell = (Get-Process -Id $PID).Path
    & $shell -NoProfile -File (Join-Path $PSScriptRoot 'interrupted_install.ps1') $sourceDir $targetDir $third
    if ($LASTEXITCODE -ne 17) { throw 'Interrupted test did not reach DLL replacement' }
    if (Test-Path -LiteralPath (Join-Path $targetDir $files[0])) { throw 'Mixed installation still launchable' }
    Assert-Denied { & $install @argsMap -ManifestHash $third } 'Unfinished installation'
    Assert-Denied { & $install @argsMap -Repair -ManifestHash ('0'*64) } 'Manifest mismatch'
    if (Test-Path -LiteralPath (Join-Path $targetDir $files[0])) { throw 'Untrusted repair accepted' }
    & $install @argsMap -Repair -ManifestHash $third | Out-Null
    Assert-Version 'v3'
    if ([IO.File]::ReadAllText($prefs) -ne '211') { throw 'Preferences lost in repair' }
    'PASS client cannot launch after interruption, untrusted repair rejected, trusted repair keeps data'
    & (Join-Path $PSScriptRoot '../installer/Uninstall.ps1') -Destination $targetDir -Confirm:$false
    foreach ($name in $files) {
        if (Test-Path -LiteralPath (Join-Path $targetDir $name)) { throw 'Application file left behind' }
    }
    & $install @argsMap -ManifestHash $third | Out-Null
    Assert-Version 'v3'
    if ([IO.File]::ReadAllText($prefs) -ne '211') { throw 'Preferences lost in reinstall' }
    'PASS portable uninstall and reinstall with retained preferences'
    'PASS invalid manifest, retry, tampered DLL, mid-copy rollback, update and preferences'
} finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
