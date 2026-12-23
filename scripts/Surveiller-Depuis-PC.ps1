# Vérifie le site depuis ce PC et prévient par ntfy s'il ne répond plus. Complète Monitor-Ovh.sh, qui s'arrête avec le serveur.
# Lancé toutes les 5 minutes par la tâche Bagage-Surveillance-PC (Installer-Taches-PC.ps1).
# Une alerte après deux échecs de suite, puis un message de rétablissement. Sans Internet sur le PC, rien n'est conclu.
# L'adresse ntfy est secrète : elle est lue dans work et n'est ni affichée ni écrite dans le journal.
param(
    [string]$Site='https://vps-4143f12d.vps.ovh.ca/',
    [string]$Reference='http://www.msftconnecttest.com/connecttest.txt',   # page que Windows utilise déjà pour tester Internet
    [string]$Dossier=(Join-Path (Split-Path $PSScriptRoot -Parent) 'work\surveillance-pc'),
    [string]$Abonnement=(Join-Path (Split-Path $PSScriptRoot -Parent) 'work\vps-2026-12\ntfy-abonnement.txt')
)
$ErrorActionPreference='Stop';$ProgressPreference='SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
New-Item -ItemType Directory -Force $Dossier | Out-Null
$journal=Join-Path $Dossier 'journal.txt';$fichierEtat=Join-Path $Dossier 'etat.json'

function Write-Journal([string]$Texte){
    Write-Output $Texte
    $lignes=@(if(Test-Path $journal){Get-Content $journal -Encoding UTF8 -Tail 399})+"$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $Texte"
    Set-Content $journal $lignes -Encoding UTF8
}
function Test-Page([string]$Url,[string]$Contenu){
    try{$r=Invoke-WebRequest $Url -UseBasicParsing -TimeoutSec 15 -Headers @{'Cache-Control'='no-cache'};return ($r.StatusCode -eq 200 -and "$($r.Content)" -like "*$Contenu*")}catch{return $false}
}
function Send-Alerte([string]$Texte){
    try{
        $sujet=(Get-Content $Abonnement -TotalCount 1).Trim()
        Invoke-WebRequest $sujet -Method Post -UseBasicParsing -TimeoutSec 15 -ContentType 'text/plain; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($Texte)) | Out-Null
        return $true
    }catch{return $false}   # le détail de l'erreur contiendrait l'adresse secrète
}
$etat=@{echecs=0;alerte=$false;dernier=''}
if(Test-Path $fichierEtat){try{$lu=Get-Content $fichierEtat -Raw | ConvertFrom-Json;$etat=@{echecs=[int]$lu.echecs;alerte=[bool]$lu.alerte;dernier=[string]$lu.dernier}}catch{}}
$maintenant=Get-Date

if(Test-Page $Site ''){
    if($etat.alerte){
        if(Send-Alerte 'Bagage, vu du PC : le site répond de nouveau.'){$etat.alerte=$false;Write-Journal 'OK - Site de nouveau joignable, rétablissement signalé'}
        else{Write-Journal "ECHEC - Rétablissement non envoyé, nouvel essai au prochain passage"}
    }elseif($etat.echecs){Write-Journal 'OK - Site de nouveau joignable, aucune alerte envoyée'}
    else{Write-Output 'OK - Site joignable'}
    $etat.echecs=0
}elseif(!(Test-Page $Reference 'Microsoft Connect Test')){
    Write-Journal 'Internet absent sur le PC : aucune conclusion'
}else{
    # Un échec ancien (PC éteint entre-temps) ne compte pas comme « de suite ».
    if($etat.dernier -and ($maintenant-[datetime]$etat.dernier).TotalMinutes -gt 15 -and !$etat.alerte){$etat.echecs=0}
    $etat.echecs++;$etat.dernier=$maintenant.ToString('s')
    if($etat.alerte){Write-Output 'ECHEC - Site toujours injoignable, alerte déjà envoyée'}
    elseif($etat.echecs -lt 2){Write-Journal 'ECHEC - Site injoignable, premier échec : pas encore d''alerte'}
    elseif(Send-Alerte 'Bagage, vu du PC : le site ne répond plus (deux échecs de suite).'){$etat.alerte=$true;Write-Journal 'ECHEC - Site injoignable, deuxième échec : alerte envoyée'}
    else{Write-Journal 'ECHEC - Site injoignable, alerte non envoyée, nouvel essai au prochain passage'}
}
$etat | ConvertTo-Json -Compress | Set-Content $fichierEtat -Encoding ASCII
exit 0
