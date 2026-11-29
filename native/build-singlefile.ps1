# 生成单文件自解压 ADVStudio-Setup.exe（不需要联网）
# 依赖：Windows 自带的 .NET Framework csc + PowerShell
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$portable = Join-Path $root "native\dist\ADVStudio-Portable"
if (-not (Test-Path $portable)) { throw "先构建 ADVStudio-Portable" }

Write-Host "打包 payload..."
Compress-Archive -Path "$portable\*" -DestinationPath "$root\ADVStudio-Portable.zip" -CompressionLevel Optimal -Force

$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
Write-Host "编译单文件启动器..."
& $csc /nologo /target:winexe /out:ADVStudio-Setup.exe `
  /resource:ADVStudio-Portable.zip,payload.zip `
  /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Core.dll `
  native\launcher\PortableLauncher.cs

Write-Host "完成：$root\ADVStudio-Setup.exe"
