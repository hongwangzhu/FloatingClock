param(
    [string]$OutFile = (Join-Path $PSScriptRoot "FloatingClock.exe")
)

$ErrorActionPreference = "Stop"

$cscPath = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $cscPath)) {
    Write-Error "C# compiler not found at $cscPath"
    exit 1
}

$wpfDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
$netDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"

$sourceFiles = @(
    (Join-Path $PSScriptRoot "FloatingClock.cs"),
    (Join-Path $PSScriptRoot "HeadphoneAudioEngine.cs"),
    (Join-Path $PSScriptRoot "NapAlarmDialogs.cs"),
    (Join-Path $PSScriptRoot "DeadlineModel.cs"),
    (Join-Path $PSScriptRoot "DeadlineDialogs.cs"),
    (Join-Path $PSScriptRoot "CalendarModel.cs"),
    (Join-Path $PSScriptRoot "CalendarDialog.cs")
)

& $cscPath `
    /nologo `
    /target:winexe `
    /optimize+ `
    /codepage:65001 `
    /out:"$OutFile" `
    /reference:"$wpfDir\PresentationFramework.dll" `
    /reference:"$wpfDir\PresentationCore.dll" `
    /reference:"$wpfDir\WindowsBase.dll" `
    /reference:"$netDir\System.Xaml.dll" `
    $sourceFiles

if ($LASTEXITCODE -ne 0) {
    Write-Error "Compilation failed with exit code $LASTEXITCODE"
    exit $LASTEXITCODE
}

Write-Host "Successfully built: $OutFile"
