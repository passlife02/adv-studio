# 构建本地 Live2D D3D11 渲染器（开发用，不进入 public 仓库）
# 需要：Visual Studio 2022 C++ 工具链、Live2D Cubism SDK for Native 5-r.x
# 用法：
#   powershell -File native\build-live2d.ps1
# 可用 -SdkSource 指定 SDK 解压目录。

param(
    [string]$SdkSource = "C:\Users\36213\Desktop\CubismSdkForNative-5-r.5",
    [string]$Target = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
if (-not $Target) { $Target = Join-Path $root "third_party\CubismSdkForNative" }

if (-not (Test-Path $Target)) {
    if (-not (Test-Path $SdkSource)) { throw "找不到 Cubism SDK：$SdkSource" }
    New-Item -ItemType Directory -Force (Split-Path $Target) | Out-Null
    Copy-Item $SdkSource $Target -Recurse -Force
    Write-Host "已复制 SDK 到 $Target"
}

# 只对未打过补丁的 SDK 运行补丁脚本；已打过补丁的目录直接重建。
$patchedMarker = Join-Path $Target "Samples\D3D11\Demo\proj.d3d11.cmake\src\LAppTextureManager.cpp"
$alreadyPatched = (Test-Path $patchedMarker) -and
    (Select-String -Path $patchedMarker -Pattern "CreateTextureFromPngWic" -Quiet)
if ($alreadyPatched) {
    Write-Host "SDK 源码已包含 WIC 补丁，跳过 live2d_patch.py"
} else {
    python native\live2d_patch.py
}

$cmake = "C:\visual studio 2022\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe"
if (-not (Test-Path $cmake)) { throw "找不到 VS 自带 CMake：$cmake" }
$src = Join-Path $Target "Samples\D3D11\Demo\proj.d3d11.cmake"
$build = Join-Path $Target "Samples\D3D11\Demo\build2"
$msbuild = "C:\visual studio 2022\MSBuild\Current\Bin\MSBuild.exe"

$env:TMP = Join-Path $root ".tmpbuild"
$env:TEMP = $env:TMP
New-Item -ItemType Directory -Force $env:TMP | Out-Null

& $cmake -S $src -B $build -G "Visual Studio 17 2022" -A x64
& $msbuild (Join-Path $build "Demo.vcxproj") /t:Build /p:Configuration=Release /p:Platform=x64 /p:TrackFileAccess=false /v:minimal

$exe = Join-Path $build "bin\Demo\Release\Demo.exe"
if (-not (Test-Path $exe)) { throw "构建失败，未生成 $exe" }
$size = (Get-Item $exe).Length
if ($size -lt 100000) { throw "Demo.exe 只有 $size 字节，链接不完整（检查 /include:WinMain）" }
Write-Host "完成：$exe ($size 字节)"
