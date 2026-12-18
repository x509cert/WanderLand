param([switch]$Run)

$ErrorActionPreference = 'Stop'
if ($args.Count -and !$Run) { throw 'Use -Run before game arguments.' }

$output = Join-Path $PSScriptRoot 'bin\Wanderland-win-x64'
$exe = Join-Path $output 'Wanderland.exe'

dotnet publish "$PSScriptRoot\Wanderland.csproj" -c Release -r win-x64 --self-contained true -o $output `
    -p:Optimize=true -p:PublishReadyToRun=true `
    -p:TieredCompilation=true -p:TieredPGO=true -p:TieredCompilationQuickJitForLoops=true
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

if ($Run) {
    & $exe @args
    exit $LASTEXITCODE
}
