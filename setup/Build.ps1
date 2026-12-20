# Build on Windows with the in-box .NET Framework compiler, independently of the client runtime.
[CmdletBinding()]
param([string]$Publish = 'publish', [string]$Output = 'H1R0.Network.Setup.exe')
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$ps51 = Join-Path $env:windir 'System32/WindowsPowerShell/v1.0/powershell.exe'
$library = & $ps51 -NoProfile -NonInteractive -Command '[System.Management.Automation.PowerShell].Assembly.Location'
if ($LASTEXITCODE -or !$library) { throw 'Windows PowerShell 5.1 is required' }
$automation = Get-Item -LiteralPath $library
if (Test-Path -LiteralPath $Output) { throw 'Use a new output file' }
$work = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid())
New-Item $work -ItemType Directory | Out-Null
try {
    $assets = @()
    $hashes = [ordered]@{}
    foreach ($ext in 'exe','dll','deps.json','runtimeconfig.json') {
        $name = "H1R0.Network.$ext"
        $file = Join-Path $work $name
        Copy-Item -LiteralPath (Join-Path $Publish $name) -Destination $file
        $hashes[$name] = (Get-FileHash -LiteralPath $file).Hash
        $assets += "/resource:$file,$name"
    }
    $manifest = Join-Path $work 'checksums.json'
    $hashes | ConvertTo-Json | Set-Content -LiteralPath $manifest -Encoding ascii
    $assets += "/resource:$manifest,checksums.json"
    foreach ($name in 'Install.ps1','Uninstall.ps1') {
        $file = (Resolve-Path -LiteralPath "$PSScriptRoot/../installer/$name").Path
        $assets += "/resource:$file,$name"
    }
    $source = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'Setup.cs')).Path
    $appManifest = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'setup.manifest')).Path
    $result = & $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /langversion:5 "/out:$Output" `
      "/win32manifest:$appManifest" "/reference:$($automation.FullName)" `
      /reference:System.Windows.Forms.dll /reference:System.Drawing.dll @assets $source
    if ($LASTEXITCODE) { throw ("Setup compiler: "+($result -join " ")) }
    Get-FileHash -LiteralPath $Output
} finally {
    Remove-Item -LiteralPath $work -Force -Recurse
}
