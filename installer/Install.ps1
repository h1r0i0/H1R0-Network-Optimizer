# Run from Windows PowerShell with a trusted local build.
[CmdletBinding()]
param(
    [string] $Destination,
    [switch] $Portable,
    [switch] $Shortcut,
    [switch] $Repair,
    [switch] $CheckStartup,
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
# Serialize package operations within the current session, including recovery.
$gate = [Threading.Mutex]::new($false, 'H1R0.Network.Package')
$acquired = $false
try {
    try { $acquired = $gate.WaitOne(0) }
    catch [Threading.AbandonedMutexException] { $acquired = $true }
    if (!$acquired) { throw 'Another package operation is active' }
    $pending = @()
    if (Test-Path -LiteralPath $Destination) {
        if ((Get-Item -LiteralPath $Destination -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Linked installation directory'
        }
        $entries = @(Get-ChildItem -LiteralPath $Destination -Force)
        $pending = @($entries | Where-Object { $_.Name -like '.install-*' })
        if ($pending.Count -and !$Repair) { throw 'Unfinished installation. Use a trusted package with -Repair.' }
        foreach ($item in $pending) {
            if (!$item.PSIsContainer -or $item.Name -notmatch '^\.install-[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$' -or
                ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                !(Test-Path -LiteralPath (Join-Path $item.FullName 'checksums.json') -PathType Leaf)) {
                throw 'Unexpected recovery directory'
            }
        }
        $installed = Test-Path -LiteralPath $exe -PathType Leaf
        foreach ($entry in $entries) {
            $retained = ($Portable -and $entry.Name -in @('Data','Cache')) -or
                ($entry.Name -match '^\.recovered-[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$')
            if ($retained -and (!$entry.PSIsContainer -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
                throw 'Invalid retained directory'
            }
            if (!$installed -and !$pending.Count -and !$retained) {
                throw 'Choose an empty folder or an existing H1R0.Network installation'
            }
        }
        if (($installed -or $pending.Count) -and ((Test-Path -LiteralPath $marker) -ne $Portable.IsPresent)) {
            throw 'Use the same portable mode as the installed copy'
        }
    }
    if ($Repair -and !$pending.Count) { throw 'No interrupted installation found' }
    if (Get-Process -Name 'H1R0.Network' -ErrorAction SilentlyContinue) { throw 'Close H1R0.Network first' }
    [IO.Directory]::CreateDirectory($Destination) | Out-Null
    $root = if ($Portable) { $Destination } else { Join-Path $env:LOCALAPPDATA 'H1R0.Network' }
    $work = Join-Path $Destination ('.install-' + [guid]::NewGuid())
    [IO.Directory]::CreateDirectory($work) | Out-Null
    $changed = @()
    $oldExe = Join-Path $work 'previous.bin'
    $stagedExe = Join-Path $work 'H1R0.Network.exe'
    $published = $false
    $priorHashes = @{}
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
                $priorHashes[$name] = (Get-FileHash -LiteralPath $target).Hash
                if ($target -ne $exe) {
                    Copy-Item -LiteralPath $target -Destination "$staged.old"
                    if ((Get-FileHash -LiteralPath "$staged.old").Hash -ne $priorHashes[$name]) {
                        throw 'Previous file backup mismatch'
                    }
                }
            }
        }
        if ($Portable -and !(Test-Path -LiteralPath $marker)) {
            New-Item -ItemType File -Path $marker | Out-Null
            $markerCreated = $true
        }
        # No public entry point while shared files are being replaced.
        if (Test-Path -LiteralPath $exe) { [IO.File]::Move($exe, $oldExe) }
        foreach ($name in $files[1..3]) {
            $target = Join-Path $Destination $name
            $changed += $name
            Copy-Item -LiteralPath (Join-Path $work $name) -Destination $target -Force
            if ((Get-FileHash -LiteralPath $target).Hash -ne $hashes.$name) { throw 'Copy failed' }
        }
        if ((Get-FileHash -LiteralPath $stagedExe).Hash -ne $hashes.'H1R0.Network.exe') {
            throw 'Staged executable changed'
        }
        [IO.File]::Move($stagedExe, $exe)
        $published = $true
        if ($CheckStartup) {
            $check = Start-Process -FilePath $exe -WorkingDirectory $Destination -ArgumentList '--verify-startup' -PassThru
            try {
                if (!$check.WaitForExit(20000)) {
                    $check.Kill()
                    $check.WaitForExit()
                    throw 'Startup check timed out'
                }
                if ($check.ExitCode -ne 42) { throw 'Startup verification failed' }
            } finally { $check.Dispose() }
        }
    } catch {
        $clean = $false
        if ($published) { [IO.File]::Move($exe, $stagedExe) }
        foreach ($name in $changed) {
            $old = Join-Path $work "$name.old"
            $target = Join-Path $Destination $name
            if ($priorHashes.ContainsKey($name)) {
                if ((Get-FileHash -LiteralPath $old).Hash -ne $priorHashes[$name]) { throw 'Invalid recovery file' }
                Copy-Item -LiteralPath $old -Destination $target -Force
                if ((Get-FileHash -LiteralPath $target).Hash -ne $priorHashes[$name]) { throw 'Rollback copy failed' }
            }
            elseif (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target }
        }
        if (Test-Path -LiteralPath $oldExe) {
            if (((Get-Item -LiteralPath $oldExe -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-FileHash -LiteralPath $oldExe).Hash -ne $priorHashes['H1R0.Network.exe']) {
                throw 'Invalid recovery executable'
            }
            [IO.File]::Move($oldExe, $exe)
        }
        if ($markerCreated) { Remove-Item -LiteralPath $marker }
        $clean = $true
        throw
    } finally {
        if ($clean) { Remove-Item -LiteralPath $work -Recurse -Force }
        else { Write-Warning "Recovery files retained in $work" }
    }
    if ($published) {
        foreach ($item in $pending) {
            # Keep interrupted work outside the active transaction set. Never execute it.
            [IO.Directory]::Move($item.FullName, (Join-Path $Destination ('.recovered-' + [guid]::NewGuid())))
        }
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
} finally {
    if ($acquired) { $gate.ReleaseMutex() }
    $gate.Dispose()
}
