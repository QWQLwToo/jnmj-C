# 锦囊妙计 C# + WinUI 3 + WebView2 主程序快捷启动脚本
param(
    [string[]]$Arguments
)

$ErrorActionPreference = "Stop"
$distExe = Join-Path $PSScriptRoot "dist-win-x64\Jinnangdai.exe"

if (-not (Test-Path $distExe)) {
    Write-Host "[锦囊妙计] 未找到发布目录主程序，正在自动调用编译与加密打包流水线..." -ForegroundColor Yellow
    & (Join-Path $PSScriptRoot "build-csharp.ps1")
    if (-not (Test-Path $distExe)) {
        throw "构建已结束，但未找到主程序：$distExe。请检查上方构建错误。"
    }
}

Write-Host "[锦囊妙计] 启动依赖检查器: $distExe" -ForegroundColor Cyan
Start-Process -FilePath $distExe -ArgumentList $Arguments
