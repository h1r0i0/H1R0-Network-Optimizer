# Synthetic archives, no executables. Check both Windows and Linux PowerShell.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
$root = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
$fixtureTarget = Join-Path $root 'portable'
$sourceDir = Join-Path $root 'fixture/installer/publish'
$archive = Join-Path $root 'fixture.zip'
$files = @('H1R0.Network.exe','H1R0.Network.dll','H1R0.Network.runtimeconfig.json','H1R0.Network.deps.json')
$update = Join-Path $PSScriptRoot '../installer/Update.ps1'
function New-Package([string] $Case) {
    $hashes = @{}
    foreach ($name in $files) {
        $path = Join-Path $sourceDir $name
        [IO.File]::WriteAllText($path, "new-$name")
        $hashes[$name] = (Get-FileHash -LiteralPath $path).Hash
    }
    [IO.File]::WriteAllText((Join-Path $sourceDir 'checksums.json'), ($hashes | ConvertTo-Json))
    if ($Case -eq 'tamper') { [IO.File]::AppendAllText((Join-Path $sourceDir $files[1]), 'bad') }
    if ($Case -eq 'missing') { [IO.File]::Delete((Join-Path $sourceDir $files[0])) }
    [IO.File]::Delete($archive)
    [IO.Compression.ZipFile]::CreateFromDirectory((Join-Path $root 'fixture'), $archive)
    if ($Case -eq 'duplicate') {
        $z = [IO.Compression.ZipFile]::Open($archive,'Update')
        try { $null = $z.CreateEntry('installer/publish/H1R0.Network.EXE') }
        finally { $z.Dispose() }
    }
    return (Get-FileHash -LiteralPath $archive).Hash
}
function Assert-Payload([string] $Version) {
    foreach ($name in $files) {
        if ([IO.File]::ReadAllText((Join-Path $fixtureTarget $name)) -ne "$Version-$name") {
            throw "Wrong file after update $name"
        }
    }
    if ([IO.File]::ReadAllText((Join-Path $fixtureTarget 'Data/test.txt')) -ne 'preserve') { throw 'Lost user data' }
}
try {
    $null = [IO.Directory]::CreateDirectory($sourceDir)
    $null = [IO.Directory]::CreateDirectory((Join-Path $fixtureTarget 'Data'))
    [IO.File]::WriteAllText((Join-Path $fixtureTarget 'portable.flag'),'')
    [IO.File]::WriteAllText((Join-Path $fixtureTarget 'Data/test.txt'),'preserve')
    foreach ($name in $files) { [IO.File]::WriteAllText((Join-Path $fixtureTarget $name),"old-$name") }
    [IO.File]::WriteAllText((Join-Path $root 'fixture/installer/Install.ps1'),"throw 'Archive script executed'")
    function Start-Process {
        param($FilePath,$WorkingDirectory,$ArgumentList,[switch]$PassThru)
        if ($ArgumentList -ne '--verify-startup' -or $WorkingDirectory -ne $fixtureTarget) { throw 'Invalid startup request' }
        $fixtureProbe.starts++
        if ($fixtureProbe.corruptRollback) {
            $recovery = @(Get-ChildItem -LiteralPath $fixtureTarget -Force -Directory -Filter '.install-*')
            if ($recovery.Count -ne 1) { throw 'Missing rollback fixture' }
            [IO.File]::WriteAllText((Join-Path $recovery[0].FullName 'previous.bin'), 'corrupt')
        }
        $fake = [pscustomobject]@{ ExitCode = $fixtureProbe.code }
        $fake | Add-Member ScriptMethod WaitForExit { $true }
        $fake | Add-Member ScriptMethod Dispose { }
        return $fake
    }
    $fixtureProbe = @{starts=0}
    $fixtureProbe.code=19
    $cases = [ordered]@{ hash='Archive hash mismatch'; missing='Missing or ambiguous'; duplicate='Missing or ambiguous'; tamper='Invalid H1R0.Network.dll'; launch='Startup verification failed' }
    foreach ($case in $cases.Keys) {
        $digest = New-Package $case
        if ($case -eq 'hash') { $digest = '0'*64 }
        try {
            & $update -Archive $archive -ArchiveHash $digest -Destination $fixtureTarget
            throw "Accepted $case"
        } catch {
            if (!$_.Exception.Message.Contains($cases[$case])) { throw }
        }
        Assert-Payload old
    }
    if ($fixtureProbe.starts -ne 1) { throw 'Unexpected launch count' }
    $fixtureProbe.code=42
    & $update -Archive $archive -ArchiveHash $digest -Destination $fixtureTarget | Out-Null
    if ($fixtureProbe.starts -ne 2) { throw 'Missing startup check' }
    Assert-Payload new
    $fixtureProbe.code=19
    $fixtureProbe.corruptRollback=$true
    try {
        & $update -Archive $archive -ArchiveHash $digest -Destination $fixtureTarget -WarningAction SilentlyContinue
        throw 'Corrupt previous EXE was published'
    } catch {
        if ($_.Exception.Message -ne 'Invalid recovery executable') { throw }
    }
    if (Test-Path -LiteralPath (Join-Path $fixtureTarget $files[0])) { throw 'Bad executable is accessible' }
    $fixtureProbe.corruptRollback=$false
    $fixtureProbe.code=42
    $manifestDigest = (Get-FileHash -LiteralPath (Join-Path $sourceDir 'checksums.json')).Hash
    & (Join-Path $PSScriptRoot '../installer/Install.ps1') -Destination $fixtureTarget -Portable -Repair -CheckStartup -Source $sourceDir -ManifestHash $manifestDigest | Out-Null
    Assert-Payload new
    'PASS corrupted rollback EXE withheld, trusted repair successful'
    'PASS ZIP hash, missing and duplicate entries, tampered DLL, script isolation, rollback, retry and preserved data'
} finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
