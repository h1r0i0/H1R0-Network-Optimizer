# Run this script from a previously trusted toolset, never from an unchecked ZIP.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Archive,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-fA-F]{64}$')][string] $ArchiveHash,
    [Parameter(Mandatory)][string] $Destination
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
$Destination = [IO.Path]::GetFullPath($Destination)
$payload = @('H1R0.Network.exe','H1R0.Network.dll','H1R0.Network.runtimeconfig.json','H1R0.Network.deps.json')
foreach ($name in $payload) {
    if (!(Test-Path -LiteralPath (Join-Path $Destination $name) -PathType Leaf)) {
        throw 'Update requires a complete installation. Use Install or Repair.'
    }
}
$portable = Test-Path -LiteralPath (Join-Path $Destination 'portable.flag') -PathType Leaf
$stage = Join-Path ([IO.Path]::GetTempPath()) ('h1r0-update-' + [guid]::NewGuid())
$stream = [IO.File]::Open([IO.Path]::GetFullPath($Archive), 'Open', 'Read', 'Read')
try {
    if ($stream.Length -gt 64MB) { throw 'Archive too large' }
    if ((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -ne $ArchiveHash) {
        throw 'Archive hash mismatch'
    }
    # Parse the same open file that was hashed. Only fixed local filenames are written.
    $stream.Position = 0
    $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Read, $true)
    try {
        if ($zip.Entries.Count -gt 64) { throw 'Too many entries' }
        [IO.Directory]::CreateDirectory($stage) | Out-Null
        foreach ($name in ($payload + 'checksums.json')) {
            $path = 'installer/publish/' + $name
            $entries = @($zip.Entries | Where-Object { $_.FullName -eq $path })
            if ($entries.Count -ne 1 -or $entries[0].FullName -cne $path) {
                throw "Missing or ambiguous payload $name"
            }
            $entry = $entries[0]
            $limit = if ($name -eq 'checksums.json') { 16KB } else { 16MB }
            if ($entry.Length -lt 1 -or $entry.Length -gt $limit) { throw "Invalid size for $name" }
            $inputStream = $entry.Open()
            try {
                $outputStream = [IO.File]::Open((Join-Path $stage $name), 'CreateNew', 'Write', 'None')
                try {
                    $buffer = [byte[]]::new(65536)
                    while (($read = $inputStream.Read($buffer,0,$buffer.Length)) -gt 0) {
                        if ($outputStream.Length + $read -gt $entry.Length) { throw 'Oversized payload' }
                        $outputStream.Write($buffer,0,$read)
                    }
                    if ($outputStream.Length -ne $entry.Length) { throw 'Incomplete payload' }
                } finally { $outputStream.Dispose() }
            } finally { $inputStream.Dispose() }
        }
    } finally { $zip.Dispose() }
    $digest = (Get-FileHash -LiteralPath (Join-Path $stage 'checksums.json') -Algorithm SHA256).Hash
    & (Join-Path $PSScriptRoot 'Install.ps1') -Source $stage -Destination $Destination -Portable:$portable -ManifestHash $digest -CheckStartup
} finally {
    $stream.Dispose()
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
