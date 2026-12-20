# Build on Windows with the in-box .NET Framework compiler, independently of the client runtime.
[CmdletBinding()]
param([string]$Publish = 'publish', [string]$Output = 'H1R0.Network.Setup.exe')
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$automation = Get-ChildItem (Join-Path $env:windir 'Microsoft.NET/assembly/GAC_MSIL/System.Management.Automation') -Recurse -Filter System.Management.Automation.dll |
    Where-Object { $_.Directory.Name -eq 'v4.0_3.0.0.0__31bf3856ad364e35' } | Select-Object -First 1
if (!$automation) { throw 'Windows PowerShell 5.1 is required' }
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
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /langversion:5 "/out:$Output" `
      "/win32manifest:$PSScriptRoot/setup.manifest" "/reference:$($automation.FullName)" `
      /reference:System.Windows.Forms.dll /reference:System.Drawing.dll @assets "$PSScriptRoot/Setup.cs"
    if ($LASTEXITCODE) { throw 'Setup build failed' }
    Get-FileHash -LiteralPath $Output
} finally {
    Remove-Item -LiteralPath $work -Force -Recurse
}
