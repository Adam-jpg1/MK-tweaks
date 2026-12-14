$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$results = @(node server/test.mjs)
if ($LASTEXITCODE -ne 0) { $results; throw 'Worker tests failed' }
$results | Where-Object { $_ -notlike 'VECTOR *' }
$json = ($results | Where-Object { $_ -like 'VECTOR *' }).Substring(7)
$vector = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($json))
dotnet run --project Tests -c Release -- $vector
if ($LASTEXITCODE -ne 0) { throw 'Core tests failed' }
$dest = Join-Path $PSScriptRoot "out/$([guid]::NewGuid())"
dotnet publish App -c Release -r win-x64 --self-contained true -o $dest
if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
$exe = Join-Path $dest 'MKFortniteOptimizer.exe'
if (!(Test-Path $exe) -or @(Get-ChildItem $dest).Count -ne 1) { throw 'Expected one EXE' }
Copy-Item $exe out/MKFortniteOptimizer.exe -Force
Remove-Item $exe
Remove-Item $dest
Get-FileHash out/MKFortniteOptimizer.exe
