param(
    [string]$OutputDir = (Join-Path $PSScriptRoot "dist"),
    [string]$ExeName = "TDL下载工具.exe"
)

$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "未找到 .NET Framework 4.x 编译器：$csc"
}

if (-not (Test-Path $OutputDir)) {
    New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
}

$src = Join-Path $PSScriptRoot "src\TdlGui.cs"
$out = Join-Path $OutputDir $ExeName

Write-Host "Compiling $src -> $out ..."
& $csc /nologo /target:winexe /utf8output /codepage:65001 /optimize+ /out:$out `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll $src

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Build succeeded: $out" -ForegroundColor Green
