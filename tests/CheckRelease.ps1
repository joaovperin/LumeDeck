param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][ValidatePattern('^v\d+\.\d+\.\d+$')][string]$ExpectedTag
)
$ErrorActionPreference='Stop'
$file=Get-Item -LiteralPath $Executable
if(Test-Path -LiteralPath ($file.FullName+'.config')){throw 'Test the standalone executable without a sidecar config.'}
$info=New-Object System.Diagnostics.ProcessStartInfo
$info.FileName=$file.FullName
$info.WorkingDirectory=$file.DirectoryName
$info.Arguments="--verify-update-check $ExpectedTag"
$info.UseShellExecute=$false
$info.CreateNoWindow=$true
$info.WindowStyle='Hidden'
$info.EnvironmentVariables.Remove('GH_TOKEN')
$info.EnvironmentVariables.Remove('GITHUB_TOKEN')
for($attempt=1;$attempt -le 2;$attempt++){
    $process=[Diagnostics.Process]::Start($info)
    try {
        if(!$process.WaitForExit(45000)){throw 'Update check timed out.'}
        $code=$process.ExitCode
    } finally {$process.Dispose()}
    if($code -eq 0){Write-Output "OK: standalone HTTPS update check for $ExpectedTag";return}
    if($code -eq 14 -and $attempt -eq 1){Start-Sleep -Seconds 3;continue}
    throw "Update check failed, exit code $code (11 framework, 12 tag, 13 asset, 14 request/JSON)."
}
