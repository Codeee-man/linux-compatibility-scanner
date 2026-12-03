<#
  Optional Authenticode signing for release builds (used by .github/workflows/build-exe.yml).

  Reads the certificate from the environment (never from arguments, so it does not appear in logs):
    WINDOWS_PFX_BASE64    base64-encoded .pfx (whitespace and line breaks are ignored)
    WINDOWS_PFX_PASSWORD  .pfx password

  - Neither variable set  -> prints a notice and exits 0 (the build continues unsigned).
  - Only one variable set -> fails (misconfigured secrets must never silently produce unsigned releases).
  - Both set              -> signs every given file with the newest Windows SDK signtool.exe (SHA-256 + RFC 3161
                             timestamp), verifies each signature, and fails loudly on any error.
  The temporary .pfx is written to RUNNER_TEMP (or %TEMP%) and always deleted.

  Usage: pwsh installer/sign.ps1 -Path <file> [<file> ...]
  Also used as the Inno Setup "lccsign" SignTool (signs the setup engine, uninstaller and Setup .exe).
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string[]] $Path,

    [string] $TimestampUrl = 'http://timestamp.digicert.com'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$pfxBase64 = $env:WINDOWS_PFX_BASE64
$pfxPassword = $env:WINDOWS_PFX_PASSWORD
$hasCertificate = -not [string]::IsNullOrWhiteSpace($pfxBase64)
$hasPassword = -not [string]::IsNullOrEmpty($pfxPassword)

if (-not $hasCertificate -and -not $hasPassword) {
    Write-Host 'Code signing: WINDOWS_PFX_BASE64 / WINDOWS_PFX_PASSWORD are not configured - continuing unsigned.'
    exit 0
}
if (-not $hasCertificate -or -not $hasPassword) {
    throw 'Code signing is misconfigured: set BOTH WINDOWS_PFX_BASE64 and WINDOWS_PFX_PASSWORD, or neither.'
}

foreach ($file in $Path) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "Code signing: file not found: $file" }
}

# Newest Windows SDK x64 signtool.exe.
$kitsRoot = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
$signtool = Get-ChildItem -Path $kitsRoot -Filter signtool.exe -Recurse -ErrorAction SilentlyContinue |
    Where-Object { $_.Directory.Name -eq 'x64' -and $_.Directory.Parent.Name -match '^\d+(\.\d+)+$' } |
    Sort-Object { [version]$_.Directory.Parent.Name } -Descending |
    Select-Object -First 1
if (-not $signtool) { throw "Code signing: signtool.exe was not found under $kitsRoot." }
Write-Host "Code signing: using $($signtool.FullName)"

$tempRoot = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { [System.IO.Path]::GetTempPath() }
$pfxPath = Join-Path $tempRoot ("codesign-{0}.pfx" -f [guid]::NewGuid().ToString('N'))
try {
    $clean = ($pfxBase64 -replace '\s', '')
    try {
        $bytes = [Convert]::FromBase64String($clean)
    } catch {
        throw 'Code signing: WINDOWS_PFX_BASE64 is not valid base64.'
    }
    [System.IO.File]::WriteAllBytes($pfxPath, $bytes)

    foreach ($file in $Path) {
        Write-Host "Code signing: signing $(Split-Path -Leaf $file)"
        & $signtool.FullName sign /fd SHA256 /f $pfxPath /p $pfxPassword /tr $TimestampUrl /td SHA256 /d 'Linux Compat Checker' $file
        if ($LASTEXITCODE -ne 0) { throw "Code signing failed for $(Split-Path -Leaf $file) (signtool exit code $LASTEXITCODE)." }

        & $signtool.FullName verify /pa $file
        if ($LASTEXITCODE -ne 0) { throw "Signature verification failed for $(Split-Path -Leaf $file) (signtool exit code $LASTEXITCODE)." }
    }
} finally {
    if (Test-Path -LiteralPath $pfxPath) { Remove-Item -LiteralPath $pfxPath -Force }
}
