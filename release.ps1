$ErrorActionPreference='Stop'
$repo='joaovperin/LumeDeck'
$sha=$env:GITHUB_SHA
if($env:GITHUB_REPOSITORY -ne $repo -or $sha -ne (git rev-parse HEAD) -or $env:GITHUB_REF -ne 'refs/heads/main'){throw 'Unexpected release context'}
function Invoke-GitHubCli {
    $result=& gh @args
    if($LASTEXITCODE -ne 0){throw "GitHub CLI failure ($LASTEXITCODE)"}
    return $result
}
$all=@(Invoke-GitHubCli api --paginate "repos/$repo/releases?per_page=100" --jq '.[] | @base64' | ForEach-Object {
    [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($_)) | ConvertFrom-Json
})
$pattern='^v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$'
$stable=@($all|Where-Object {$_.tag_name -match $pattern -and !$_.draft -and !$_.prerelease}|Sort-Object {[version]$_.tag_name.Substring(1)} -Descending)
$same=$all | Where-Object {$_.target_commitish -eq $sha -and $_.tag_name -match $pattern} | Select-Object -First 1
if($same -and !$same.draft) {
    if((git rev-list -n 1 $same.tag_name) -ne $sha){throw 'Tag mismatch'}
    Write-Output "Already published $($same.tag_name)"
    return
}
$version=(Get-Content VERSION -Raw -Encoding UTF8).Trim()
if("v$version" -notmatch $pattern){throw 'Invalid version'}
if($stable.Count) {
    $last=$stable[0]
    git merge-base --is-ancestor $last.tag_name $sha
    if($LASTEXITCODE -ne 0){throw 'Refusing to publish an older or unrelated commit'}
    $prior=[version]$last.tag_name.Substring(1)
    if([version]$version -le $prior){$version="$($prior.Major).$($prior.Minor).$($prior.Build+1)"}
}
if($same -and $same.tag_name -ne "v$version"){throw 'A different draft exists for this commit'}
$tag="v$version"
if(!$same -and ($all.tag_name -contains $tag -or (git tag --list $tag))){throw 'Version already has a tag or release'}
$asset='LumeDeck-windows-x64.exe'
$path=Join-Path $PWD "bin\$asset"
function Assert-Executable([string]$file) {
    $metadata=[Reflection.AssemblyName]::GetAssemblyName($file)
    if($metadata.Version.ToString(3) -ne $version -or $metadata.Name -ne 'LumeDeck' -or $metadata.ProcessorArchitecture -ne 'Amd64'){throw 'Unexpected assembly'}
    if((Get-Item $file).VersionInfo.ProductVersion -ne $version){throw 'Wrong product version'}
}
if(!$same) {
    Invoke-GitHubCli release create $tag --draft --target $sha --title "LumeDeck $version" --notes-file RELEASE.md
}
$draft=Invoke-GitHubCli release view $tag --json 'databaseId,isDraft,targetCommitish,assets' | ConvertFrom-Json
if(!$draft.isDraft -or $draft.targetCommitish -ne $sha){throw 'Unexpected draft'}
if(!$draft.assets.Count) {
    & .\build.ps1 -Release -Version $version
    Copy-Item bin\LumeDeck.exe $path
    Assert-Executable $path
    Invoke-GitHubCli release upload $tag $path
}
$release=Invoke-GitHubCli api "repos/$repo/releases/$($draft.databaseId)" | ConvertFrom-Json
$a=$release.assets[0]
if(!$release.draft -or $release.assets.Count -ne 1 -or $a.name -ne $asset -or $a.state -ne 'uploaded' -or $a.size -gt 16777216 -or $a.size -lt 16384){throw 'Invalid draft assets'}
$verified=Join-Path $PWD 'bin\verified'
Invoke-GitHubCli release download $tag --pattern $asset --dir $verified
$exe=Join-Path $verified $asset
Assert-Executable $exe
$hash=(Get-FileHash $exe -Algorithm SHA256).Hash
if($a.digest -ne "sha256:$hash" -or $a.size -ne (Get-Item $exe).Length){throw 'Downloaded file does not match digest'}
if((Test-Path $path) -and (Get-FileHash $path).Hash -ne $hash){throw 'Local artifact differs from download'}
if($stable.Count) {
    # Run the verified draft as its own .NET process, without the publishing token.
    & .\tests\CheckRelease.ps1 -Executable $exe -ExpectedTag $last.tag_name
}
Invoke-GitHubCli release edit $tag --draft=false --latest
$ref=Invoke-GitHubCli api "repos/$repo/git/ref/tags/$tag" | ConvertFrom-Json
if($ref.object.sha -ne $sha){throw 'Tag does not match event'}
Write-Output "$tag $sha $hash"
