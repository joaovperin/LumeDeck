param([switch]$Test,[switch]$Release,[string]$Version)
$ErrorActionPreference="Stop"
Push-Location $PSScriptRoot
try {
  $fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
  $wpf="$fx\WPF"
  if (!(Test-Path "$wpf\PresentationCore.dll")) {throw "Instale o .NET Framework 4.8 com WPF."}
  New-Item -ItemType Directory -Path bin -Force | Out-Null
  if (!$Version) { $Version=(Get-Content VERSION -Raw -Encoding UTF8).Trim() }
  if ($Version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') {throw 'Versão inválida'}
  @"
using System.Reflection;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: AssemblyVersion("$Version.0")]
[assembly: AssemblyFileVersion("$Version.0")]
[assembly: AssemblyInformationalVersion("$Version")]
[assembly: AssemblyProduct("LumeDeck")]
"@ | Set-Content bin\Version.cs -Encoding utf8
  (Get-Content src\app.manifest -Raw -Encoding utf8).Replace('version="1.0.0.0"',('version="'+$Version+'.0"')) | Set-Content bin\app.manifest -Encoding utf8
  $exe=if($Test){"bin\LumeDeck.Tests.exe"}else{"bin\LumeDeck.exe"}
  $sources=@(Get-ChildItem .\src\*.cs -File | ForEach-Object FullName)
  $flags=@("/target:winexe")
  if($Release){ $flags+="/define:RELEASE" }
  if($Test) { $sources+=@(Get-ChildItem .\tests\*.cs -File | ForEach-Object FullName); $flags=@("/target:exe","/define:TEST") }
  & "$fx\csc.exe" /nologo /utf8output /platform:x64 /optimize+ /out:$exe /win32icon:assets\Logo.ico /win32manifest:bin\app.manifest /resource:src\Main.xaml,Main.xaml /resource:assets\Logo.png,Logo.png /r:System.dll /r:System.Core.dll /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:Microsoft.CSharp.dll /r:System.Web.Extensions.dll /r:System.Management.dll /r:"$wpf\PresentationCore.dll" /r:"$wpf\PresentationFramework.dll" /r:"$wpf\WindowsBase.dll" @flags bin\Version.cs @sources
  if($LASTEXITCODE -ne 0){throw "Erro de compilação."}
  if($Test) { & ".\$exe" --smoke; if($LASTEXITCODE -ne 0){Get-Content bin\smoke-error.txt;throw "Testes falharam."} }
  Write-Output "OK: $exe"
} finally {Pop-Location}
