# Lance les tests automatiques sur une base PostgreSQL Docker jetable. La base du projet n'est pas utilisée.
param([string]$DockerContext='desktop-linux',[int]$Port=55441)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$password=[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(16))
$id=docker --context $DockerContext run -d --rm -p "127.0.0.1:${Port}:5432" -e "POSTGRES_PASSWORD=$password" postgres:16
if($LASTEXITCODE -ne 0){throw 'Base de test indisponible.'}
try {
  $ready=$false
  foreach($i in 1..30){docker --context $DockerContext exec $id pg_isready -h 127.0.0.1 -U postgres | Out-Null;if($LASTEXITCODE -eq 0){$ready=$true;break};Start-Sleep 1}
  if(!$ready){throw 'La base de test ne démarre pas.'}
  $env:BAGAGE_TEST_DB="Host=127.0.0.1;Port=$Port;Username=postgres;Password=$password"
  dotnet test FullstackBagage.sln
  if($LASTEXITCODE -ne 0){throw 'Des tests ont échoué.'}
} finally {
  $env:BAGAGE_TEST_DB=$null
  docker --context $DockerContext stop $id | Out-Null
}
