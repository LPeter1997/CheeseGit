<#
Builds a throwaway "cheese shop" repository with a bit of everything (staged and unstaged changes,
branches that merge cleanly or conflict, a diverged remote, tags, stashes) for trying the app by hand.
What it holds: FixtureGenerator.PlaygroundGuide, also printed here and saved as PLAYGROUND.txt.
The Windows counterpart of playground.sh.

  .\playground.ps1 [-Dir <dir>] [-Open]     default dir: $env:TEMP\cheesegit-playground

An existing playground in -Dir is replaced; any other existing folder is refused. -Open then runs the
app (a Debug build) on it, which adds it as a tab to your settings.
#>
param(
    [string]$Dir = (Join-Path ([IO.Path]::GetTempPath()) 'cheesegit-playground'),
    [switch]$Open
)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (Test-Path $Dir) {
    if (-not (Test-Path (Join-Path $Dir 'PLAYGROUND.txt'))) { throw "$Dir exists and is not a playground; pick another folder" }
    Remove-Item -Recurse -Force $Dir
}
$repo = dotnet run --project CheeseGit.Cli -v q -- fixture Playground $Dir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$repo
if ($Open) { dotnet run --project CheeseGit.App -- $repo }
