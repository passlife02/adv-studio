param(
    [Parameter(Mandatory = $true)][string]$Project,
    [Parameter(Mandatory = $true)][string]$Name,
    [Parameter(Mandatory = $true)][string]$Clip,
    [Parameter(Mandatory = $true)][string]$Source
)
# 把 agent-sprite-forge / Spine 导出的 PNG 序列导入为 ADV 帧动画。
# 用法：
#   powershell -File native\import-frames.ps1 -Project demo -Name rin -Clip idle -Source .\forge-out\idle
# 剧本：
#   @show 凛 anim=idle fps=12

$root = Split-Path -Parent $PSScriptRoot
$projectDir = Join-Path $root "projects\$Project"
if (-not (Test-Path $projectDir)) { throw "项目不存在：$projectDir" }
if (-not (Test-Path $Source)) { throw "源目录不存在：$Source" }
$dest = Join-Path $projectDir "assets\chara\$Name\$Clip"
New-Item -ItemType Directory -Force $dest | Out-Null
$frames = Get-ChildItem $Source -Filter *.png | Sort-Object Name
if ($frames.Count -eq 0) { throw "源目录没有 PNG" }
$i = 0
foreach ($frame in $frames) {
    $target = Join-Path $dest ("frame_{0:D3}.png" -f $i)
    Copy-Item $frame.FullName $target -Force
    $i++
}
Write-Host "已导入 $i 帧到 $dest"
Write-Host "剧本里写：@show $Name anim=$Clip fps=12"
