$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot)
$root = Join-Path $PWD 'out/portable'
$runtime = Join-Path $root 'runtime'
dotnet publish App -c Debug -p:PortableTest=true -o $runtime
if ($LASTEXITCODE) { throw 'Portable publish failed' }
Copy-Item 'portable/Start Tweaks.cmd','portable/Read me.txt' $root
Copy-Item -LiteralPath (Get-Command node.exe).Source -Destination $runtime
Copy-Item playtest.mjs $runtime
New-Item -ItemType Directory -Force "$runtime/server" | Out-Null
Copy-Item server/worker.mjs, server/schema.sql "$runtime/server"
$version = node --version
Invoke-WebRequest "https://raw.githubusercontent.com/nodejs/node/$version/LICENSE" -OutFile "$runtime/Node-LICENSE.txt"
if ((Get-Item "$runtime/Node-LICENSE.txt").Length -lt 1000) { throw 'Missing Node license' }
