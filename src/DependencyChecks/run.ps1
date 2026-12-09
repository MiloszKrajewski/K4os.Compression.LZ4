# Builds and runs the dependency checks on every target framework this machine can run.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
dotnet build -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { exit 1 }

$runtimes = (dotnet --list-runtimes) -join "`n"
$failed = 0
foreach ($dir in Get-ChildItem bin/Release -Directory) {
    $tfm = $dir.Name
    $exe = Join-Path $dir.FullName 'DependencyChecks.exe'
    if ($tfm -like 'net4*') {
        if ($IsLinux -or $IsMacOS) { Write-Host "SKIP $tfm (needs Windows)"; continue }
        & $exe
    } else {
        $major = if ($tfm -match '^net(\d+)\.') { $Matches[1] } elseif ($tfm -match '^netcoreapp(\d+)\.') { $Matches[1] }
        if ($runtimes -notmatch "Microsoft\.NETCore\.App $major\.") { Write-Host "SKIP $tfm (runtime not installed)"; continue }
        dotnet (Join-Path $dir.FullName 'DependencyChecks.dll')
    }
    if ($LASTEXITCODE -ne 0) { $failed++ }
}
exit $failed
