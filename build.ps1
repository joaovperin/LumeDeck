param([switch]$Test)
$ErrorActionPreference="Stop"
Push-Location $PSScriptRoot
try {
  $fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
  $wpf="$fx\WPF"
  if (!(Test-Path "$wpf\PresentationCore.dll")) {throw "Instale o .NET Framework 4.8 com WPF."}
  New-Item -ItemType Directory -Path bin -Force | Out-Null
  $exe=if($Test){"bin\LumeDeck.Tests.exe"}else{"bin\LumeDeck.exe"}
  $sources=@(Get-ChildItem .\src\*.cs -File | ForEach-Object FullName)
  $flags=@("/target:winexe")
  if($Test) { $sources+=@(Get-ChildItem .\tests\*.cs -File | ForEach-Object FullName); $flags=@("/target:exe","/define:TEST") }
  & "$fx\csc.exe" /nologo /utf8output /platform:x64 /optimize+ /out:$exe /win32icon:assets\Logo.ico /win32manifest:src\app.manifest /resource:src\Main.xaml,Main.xaml /resource:assets\Logo.png,Logo.png /r:System.dll /r:System.Core.dll /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll /r:System.Web.Extensions.dll /r:System.Management.dll /r:"$wpf\PresentationCore.dll" /r:"$wpf\PresentationFramework.dll" /r:"$wpf\WindowsBase.dll" @flags @sources
  if($LASTEXITCODE -ne 0){throw "Erro de compilação."}
  if($Test) { & ".\$exe" --smoke; if($LASTEXITCODE -ne 0){Get-Content bin\smoke-error.txt;throw "Testes falharam."} }
  Write-Output "OK: $exe"
} finally {Pop-Location}
