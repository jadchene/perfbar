[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
$toolsDirectory = Join-Path $projectRoot '.tools'
$packagesDirectory = Join-Path $projectRoot '.packages'
$nuget = Join-Path $toolsDirectory 'nuget.exe'
$project = Join-Path $projectRoot 'src\PerfBar\PerfBar.csproj'
$frameworkDirectory = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$msbuild = Join-Path $frameworkDirectory 'MSBuild.exe'
$outputDirectory = Join-Path $projectRoot "src\PerfBar\bin\$Configuration"

if (-not (Test-Path -LiteralPath $msbuild)) {
    throw '未找到 Windows .NET Framework 4.8 x64 编译器。'
}

New-Item -ItemType Directory -Force -Path $toolsDirectory, $packagesDirectory | Out-Null

if (-not (Test-Path -LiteralPath $nuget)) {
    Write-Host '下载 NuGet 6.14.0...'
    Invoke-WebRequest `
        -Uri 'https://dist.nuget.org/win-x86-commandline/v6.14.0/nuget.exe' `
        -OutFile $nuget
}

if (-not (Test-Path -LiteralPath (Join-Path $packagesDirectory 'LibreHardwareMonitorLib.0.9.6'))) {
    Write-Host '还原 LibreHardwareMonitorLib 0.9.6 及固定依赖...'
    & $nuget install LibreHardwareMonitorLib `
        -Version 0.9.6 `
        -Framework net472 `
        -OutputDirectory $packagesDirectory `
        -Source 'https://api.nuget.org/v3/index.json' `
        -DependencyVersion Lowest `
        -DirectDownload `
        -NoHttpCache `
        -NonInteractive
    if ($LASTEXITCODE -ne 0) {
        throw "NuGet 还原失败，退出码：$LASTEXITCODE"
    }
}

Write-Host "构建 PerfBar ($Configuration|x64)..."
if (Test-Path -LiteralPath $outputDirectory) {
    Remove-Item -LiteralPath $outputDirectory -Recurse -Force
}
& $msbuild $project `
    /t:Rebuild `
    /v:minimal `
    /nologo `
    "/p:Configuration=$Configuration" `
    /p:Platform=x64 `
    "/p:FrameworkPathOverride=$frameworkDirectory"
if ($LASTEXITCODE -ne 0) {
    throw "构建失败，退出码：$LASTEXITCODE"
}

$runtimeFiles = @(
    '.packages\LibreHardwareMonitorLib.0.9.6\runtimes\win-x64\lib\net472\LibreHardwareMonitorLib.dll',
    '.packages\DiskInfoToolkit.1.1.2\lib\net472\DiskInfoToolkit.dll',
    '.packages\RAMSPDToolkit-NDD.1.4.2\lib\net472\RAMSPDToolkit-NDD.dll',
    '.packages\BlackSharp.Core.1.0.7\lib\net472\BlackSharp.Core.dll',
    '.packages\HidSharp.2.6.4\lib\net35\HidSharp.dll',
    '.packages\System.Buffers.4.6.1\lib\net462\System.Buffers.dll',
    '.packages\System.CodeDom.10.0.2\lib\net462\System.CodeDom.dll',
    '.packages\System.Memory.4.6.3\lib\net462\System.Memory.dll',
    '.packages\System.Numerics.Vectors.4.6.1\lib\net462\System.Numerics.Vectors.dll',
    '.packages\System.Runtime.CompilerServices.Unsafe.6.1.2\lib\net462\System.Runtime.CompilerServices.Unsafe.dll',
    '.packages\System.Security.AccessControl.6.0.0\runtimes\win\lib\net461\System.Security.AccessControl.dll',
    '.packages\System.Security.Principal.Windows.5.0.0\runtimes\win\lib\net461\System.Security.Principal.Windows.dll',
    '.packages\System.Threading.AccessControl.10.0.3\lib\net462\System.Threading.AccessControl.dll'
)

foreach ($relativeFile in $runtimeFiles) {
    $source = Join-Path $projectRoot $relativeFile
    if (-not (Test-Path -LiteralPath $source)) {
        throw "运行依赖不存在：$relativeFile"
    }

    Copy-Item -LiteralPath $source -Destination $outputDirectory -Force
}

Write-Host "构建完成：$outputDirectory"
