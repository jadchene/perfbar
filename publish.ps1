[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$assemblyInfo = Join-Path $projectRoot 'src\PerfBar\Properties\AssemblyInfo.cs'
$versionMatch = Select-String -Path $assemblyInfo -Pattern 'AssemblyInformationalVersion\("([^"]+)"\)'
if (-not $versionMatch) {
    throw '无法从 AssemblyInfo.cs 读取版本号。'
}
$version = $versionMatch.Matches[0].Groups[1].Value

& (Join-Path $projectRoot 'build.ps1') -Configuration Release
if ($LASTEXITCODE -ne 0) {
    throw "Release 构建失败，退出码：$LASTEXITCODE"
}

$buildOutput = Join-Path $projectRoot 'src\PerfBar\bin\Release'
$artifactsDirectory = Join-Path $projectRoot 'artifacts'
$packageDirectory = Join-Path $artifactsDirectory 'PerfBar'
$zipFile = Join-Path $artifactsDirectory "PerfBar-v$version-win-x64.zip"

New-Item -ItemType Directory -Force -Path $artifactsDirectory | Out-Null
if (Test-Path -LiteralPath $packageDirectory) {
    Remove-Item -LiteralPath $packageDirectory -Recurse -Force
}
if (Test-Path -LiteralPath $zipFile) {
    Remove-Item -LiteralPath $zipFile -Force
}

$dataDirectory = Join-Path $packageDirectory 'data'
$logsDirectory = Join-Path $dataDirectory 'logs'
$licensesDirectory = Join-Path $packageDirectory 'LICENSES'
New-Item -ItemType Directory -Force -Path $packageDirectory, $dataDirectory, $logsDirectory, $licensesDirectory | Out-Null

Copy-Item -LiteralPath (Join-Path $buildOutput 'PerfBar.exe') -Destination $packageDirectory
Copy-Item -LiteralPath (Join-Path $buildOutput 'PerfBar.exe.config') -Destination $packageDirectory
Get-ChildItem -LiteralPath $buildOutput -Filter '*.dll' -File | Copy-Item -Destination $packageDirectory
Copy-Item -LiteralPath (Join-Path $projectRoot 'distribution\data\settings.json') -Destination (Join-Path $dataDirectory 'settings.json')
Copy-Item -LiteralPath (Join-Path $projectRoot 'distribution\data\settings.json') -Destination (Join-Path $dataDirectory 'settings.json.bak')
Copy-Item -LiteralPath (Join-Path $projectRoot 'README.zh-CN.md') -Destination (Join-Path $packageDirectory 'README.txt')
Copy-Item -LiteralPath (Join-Path $projectRoot 'LICENSE') -Destination (Join-Path $packageDirectory 'LICENSE.txt')
Get-ChildItem -LiteralPath (Join-Path $projectRoot 'licenses') -File | Copy-Item -Destination $licensesDirectory

Compress-Archive -LiteralPath $packageDirectory -DestinationPath $zipFile -CompressionLevel Optimal
$hash = (Get-FileHash -LiteralPath $zipFile -Algorithm SHA256).Hash
Write-Host "发布包：$zipFile"
Write-Host "SHA-256：$hash"
