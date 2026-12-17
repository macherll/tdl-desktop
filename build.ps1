param(
    [string]$OutputDir = (Join-Path $PSScriptRoot "dist"),
    [string]$ExeName = "TDL-Desktop.exe"
)

$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "未找到 .NET Framework 4.x 编译器：$csc"
}

if (-not (Test-Path $OutputDir)) {
    New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
}

$srcFiles = Get-ChildItem -Path (Join-Path $PSScriptRoot "src") -Filter "*.cs" | Sort-Object Name | ForEach-Object { $_.FullName }
if (-not $srcFiles -or $srcFiles.Count -eq 0) {
    throw "未在 src 目录中找到 C# 源文件"
}

$out = Join-Path $OutputDir $ExeName

Write-Host "Compiling $($srcFiles.Count) source files -> $out ..."
& $csc /nologo /target:winexe /utf8output /codepage:65001 /optimize+ /out:$out `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll `
    $srcFiles

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Build succeeded: $out" -ForegroundColor Green
