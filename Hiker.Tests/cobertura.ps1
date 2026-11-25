# Pruebas con cobertura (constitucion General 8.6). Uso, desde cualquier carpeta:
#   pwsh Hiker.Tests/cobertura.ps1
# Compila y pasa el banco con coverlet (net10.0: logica, pantallas, Shell, App y arranque), resume
# con ReportGenerator (dotnet tool local del proyecto) y da las dos cifras: cobertura de lo
# instrumentado y cobertura de toda la app, que cuenta solo codigo ejecutable (General 8.6,
# 2026-11-25) con el script comun Mobile/Shared/cobertura-app.py; lo que el banco no compila
# (Platforms\Android, bloques #if ANDROID) entra estimado y como no cubierto.
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$bench = $PSScriptRoot
$results = Join-Path $bench 'TestResults'
if (Test-Path $results) { Remove-Item $results -Recurse -Force }

dotnet build $bench -m:1 -nodeReuse:false -p:UseSharedCompilation=false -v:q -nologo | Out-Host
if ($LASTEXITCODE) { exit $LASTEXITCODE }

$watch = [Diagnostics.Stopwatch]::StartNew()
dotnet test $bench --no-build -s (Join-Path $bench coverage.runsettings) --collect:"XPlat Code Coverage" --results-directory $results -nologo | Out-Host
$code = $LASTEXITCODE
$watch.Stop()
"Tiempo del banco de pruebas (dotnet test --no-build): {0:N1} s" -f $watch.Elapsed.TotalSeconds

$xml = (Get-ChildItem $results -Recurse -Filter coverage.cobertura.xml | Select-Object -First 1).FullName
$out = Join-Path $results 'report'
Push-Location $repo
try {
    dotnet tool restore | Out-Null
    dotnet reportgenerator "-reports:$xml" "-targetdir:$out" -reporttypes:TextSummary | Out-Null
} finally { Pop-Location }
Get-Content "$out/Summary.txt" | Select-Object -First 12

python (Join-Path $repo '..\..\Shared\cobertura-app.py') --app $repo --report $xml --defines ''
exit $code
