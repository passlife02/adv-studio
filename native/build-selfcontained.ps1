# 生成真正的 self-contained 单文件 exe（需要网络 / NuGet）
# 当前机器离线，NuGet 无法拉取 runtime pack，所以发布目录里提供的是
# ADVStudio-Portable（自带 .NET 运行时，免安装，但不是单文件）。
#
# 有网络时运行：
#   powershell -ExecutionPolicy Bypass -File native\build-selfcontained.ps1

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$env:DOTNET_CLI_HOME = Join-Path $root ".dotnet"
$env:NUGET_PACKAGES = Join-Path $root ".nuget"

Write-Host "发布 ADVStudio（self-contained single-file）..."
dotnet publish native\AdvStudio\AdvStudio.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o native\dist\AdvStudio-SingleFile

Write-Host "发布 ADVPlayer（self-contained single-file）..."
dotnet publish native\AdvPlayer\AdvPlayer.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o native\dist\AdvPlayer-SingleFile

Write-Host "完成：native\dist\AdvStudio-SingleFile\ADVStudio.exe"
Write-Host "把 ADVPlayer-SingleFile\ADVPlayer.exe 复制到导出目录即可替换框架依赖版。"
