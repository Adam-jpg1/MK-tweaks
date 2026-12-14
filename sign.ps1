# Run on the publisher's Windows PC after publishing. Never export the private key.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Exe,
    [Parameter(Mandatory)][ValidatePattern('^[A-Fa-f0-9]{40}$')][string]$Thumbprint,
    [Parameter(Mandatory)][uri]$TimestampUrl
)
$ErrorActionPreference = 'Stop'
$file = Get-Item -LiteralPath $Exe
if ($file.Name -notin @('MK-Tweaks-Playtest.exe','MKFortniteOptimizer.exe')) { throw 'Select a published MK executable.' }
if ($TimestampUrl.Scheme -notin @('http','https')) { throw 'Supply the timestamp service URL from your certificate provider.' }
$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Where-Object Thumbprint -eq $Thumbprint
if (!$cert -or !$cert.HasPrivateKey -or !$cert.Verify()) { throw 'A valid trusted code-signing certificate with a private key is required.' }
$tool = (Get-Command signtool.exe -ErrorAction Stop).Source
& $tool sign /sha1 $Thumbprint /fd SHA256 /tr $TimestampUrl.AbsoluteUri /td SHA256 $file.FullName
if ($LASTEXITCODE) { throw 'Signing failed. Do not distribute.' }
& $tool verify /pa /all /v $file.FullName
if ($LASTEXITCODE) { throw 'Verification failed. Do not distribute.' }
$signature = Get-AuthenticodeSignature -LiteralPath $file.FullName
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $Thumbprint -or !$signature.TimeStamperCertificate) {
    throw 'Publisher or timestamp verification failed. Do not distribute.'
}
Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256
