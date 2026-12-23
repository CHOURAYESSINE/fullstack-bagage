# Copie sur ce PC la dernière sauvegarde chiffrée du serveur. Rien n'est déchiffré ici : voir Open-Backup.sh.
# Lancé chaque jour par la tâche Bagage-Copie-Sauvegardes (Installer-Taches-PC.ps1).
# Code de sortie 0 si la dernière sauvegarde est présente et vérifiée, 1 sinon.
param(
    [string]$Hote='ubuntu@vps-4143f12d.vps.ovh.ca',
    [string]$Cle="$env:USERPROFILE\.ssh\pfa_ovh_ed25519",
    [string]$Dossier=(Join-Path (Split-Path $PSScriptRoot -Parent) 'work\sauvegardes-pc'),
    [int]$Garder=14
)
$ErrorActionPreference='Stop'
$ssh='C:\Program Files\Git\usr\bin\ssh.exe'
$distant='/opt/fullstack-bagage/work/phase-05/backups'
$modele='^bagage-\d{8}T\d{6}Z\.dump\.cms$'
New-Item -ItemType Directory -Force $Dossier | Out-Null
$journal=Join-Path $Dossier 'journal.txt'
$liste=Join-Path $Dossier 'copies.txt'   # noms copiés par ce script : les seuls qu'il peut supprimer

function Write-Journal([string]$Texte){
    Write-Output $Texte
    $lignes=@(if(Test-Path $journal){Get-Content $journal -Encoding UTF8 -Tail 399})+"$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') $Texte"
    Set-Content $journal $lignes -Encoding UTF8
}
function Invoke-Serveur([string]$Commande){
    $ErrorActionPreference='Continue'   # le texte d'erreur de ssh ne doit pas interrompre le script
    $sortie=& $ssh -o BatchMode=yes -o StrictHostKeyChecking=yes -o IdentitiesOnly=yes -o ConnectTimeout=20 -i $Cle $Hote $Commande 2>$null
    if($LASTEXITCODE -ne 0){throw "serveur injoignable ou commande refusée (code $LASTEXITCODE)"}
    return $sortie
}
$partiel=$null
try{
    # Le nom commence par la date UTC : l'ordre alphabétique est l'ordre des sauvegardes.
    $nom=@(Invoke-Serveur "sudo ls -1 $distant") | Where-Object {$_ -cmatch $modele} | Sort-Object | Select-Object -Last 1
    if(!$nom){throw 'aucune sauvegarde chiffrée sur le serveur'}
    $attendue=(("$(Invoke-Serveur "sudo cat $distant/$nom.sha256")").Trim() -split '\s+')[0]
    if($attendue -notmatch '^[0-9a-f]{64}$'){throw 'empreinte du serveur illisible'}
    $copie=Join-Path $Dossier $nom
    if((Test-Path $copie) -and (Get-FileHash $copie -Algorithm SHA256).Hash -eq $attendue){
        Write-Journal "OK - Déjà copiée, empreinte vérifiée : $nom"
    }else{
        # Base64 : PowerShell 5.1 abîme les données binaires reçues d'un programme.
        $octets=[Convert]::FromBase64String((@(Invoke-Serveur "sudo base64 -w0 $distant/$nom") -join ''))
        $partiel="$copie.partiel"
        [IO.File]::WriteAllBytes($partiel,$octets)
        if((Get-FileHash $partiel -Algorithm SHA256).Hash -ne $attendue){throw "empreinte différente pour $nom, copie refusée"}
        Move-Item $partiel $copie -Force
        [IO.File]::WriteAllText("$copie.sha256","$attendue  $nom`n")
        if(@(if(Test-Path $liste){Get-Content $liste}) -notcontains $nom){Add-Content $liste $nom -Encoding ASCII}
        Write-Journal "OK - Copiée, empreinte vérifiée : $nom ($($octets.Length) octets)"
    }
    # Rotation limitée aux copies notées dans la liste.
    $connues=@(if(Test-Path $liste){Get-Content $liste}) | Where-Object {$_ -cmatch $modele} | Sort-Object -Unique -Descending
    foreach($ancienne in @($connues | Select-Object -Skip $Garder)){
        Remove-Item (Join-Path $Dossier $ancienne),(Join-Path $Dossier "$ancienne.sha256") -ErrorAction SilentlyContinue
        Write-Journal "Ancienne copie supprimée : $ancienne"
    }
    Set-Content $liste @($connues | Select-Object -First $Garder | Sort-Object) -Encoding ASCII
    exit 0
}catch{
    if($partiel -and (Test-Path $partiel)){Remove-Item $partiel}
    Write-Journal "ECHEC - $($_.Exception.Message)"
    exit 1
}
