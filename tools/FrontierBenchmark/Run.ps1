$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$baseline = '9f79d1c5d75114c0a4174577d16c06f1f7e119ac'
$generated = New-Item -ItemType Directory -Force -Path "$PSScriptRoot/obj/capture"

# Put both versions of the capture code in one process against the same EF model.
# The working tree and the Git index stay untouched.
foreach ($file in @(
    'MovieAPI.Core/Changes/ChangeFrontier.cs',
    'MovieAPI.Data/ChangeTracking/ChangeFrontierBuilder.cs',
    'MovieAPI.Data/ChangeTracking/TrackedChanges.cs',
    'MovieAPI.Data/ChangeTracking/ChangeTrackerExtensions.cs'
)) {
    $previous = git -C $root show "${baseline}:$file"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read $file at $baseline. Check out the full history." }
    $versions = @{ Before = $previous -join "`n"; After = Get-Content -Raw -LiteralPath "$root/$file" }
    foreach ($version in $versions.Keys) {
        $source = $versions[$version].Replace('MovieAPI.Core.Changes', "$version.Changes").Replace('MovieAPI.Data.ChangeTracking', "$version.Tracking")
        $output = Join-Path $generated.FullName "$version.$([IO.Path]::GetFileName($file))"
        Set-Content -LiteralPath $output -Value $source -Encoding UTF8
    }
}
dotnet run --project "$PSScriptRoot/FrontierBenchmark.csproj" --configuration Release -- "$PSScriptRoot/bin/results.csv"
if ($LASTEXITCODE -ne 0) { throw 'Frontier benchmark failed.' }
