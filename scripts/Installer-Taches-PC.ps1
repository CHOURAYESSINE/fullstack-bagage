# Installe, ou retire avec -Supprimer, les deux tâches planifiées de ce PC. Aucun droit administrateur.
#   Bagage-Copie-Sauvegardes : chaque jour à 09:00, rattrapée si le PC était éteint.
#   Bagage-Surveillance-PC   : toutes les 5 minutes.
# Les tâches tournent quand la session Windows est ouverte. Les copies et journaux de work ne sont jamais supprimés.
# Avant de reprendre l'autre site du serveur, qui arrête bagages, lancer -Supprimer pour éviter une fausse alerte.
param([switch]$Supprimer)
$ErrorActionPreference='Stop'
$taches=[ordered]@{
    'Bagage-Copie-Sauvegardes'=@{script='Copier-Sauvegardes.ps1';limite=10;texte='Projet bagages : copie de la dernière sauvegarde chiffrée du serveur.'}
    'Bagage-Surveillance-PC'=@{script='Surveiller-Depuis-PC.ps1';limite=3;texte='Projet bagages : alerte ntfy si le site ne répond plus.'}
}
foreach($nom in $taches.Keys){
    $t=$taches[$nom]
    if($Supprimer){
        if(Get-ScheduledTask -TaskName $nom -TaskPath '\' -ErrorAction SilentlyContinue){Unregister-ScheduledTask -TaskName $nom -TaskPath '\' -Confirm:$false;"Retirée : $nom"}else{"Absente : $nom"}
        continue
    }
    # conhost --headless : aucune fenêtre n'apparaît, même un instant.
    $action=New-ScheduledTaskAction -Execute "$env:SystemRoot\System32\conhost.exe" -Argument "--headless powershell.exe -NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$PSScriptRoot\$($t.script)`"" -WorkingDirectory (Split-Path $PSScriptRoot -Parent)
    if($nom -eq 'Bagage-Surveillance-PC'){$declencheur=New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval (New-TimeSpan -Minutes 5)}
    else{$declencheur=New-ScheduledTaskTrigger -Daily -At '09:00'}
    $reglages=New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Minutes $t.limite)
    $compte=New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Limited
    Register-ScheduledTask -TaskName $nom -TaskPath '\' -Action $action -Trigger $declencheur -Settings $reglages -Principal $compte -Description $t.texte -Force | Out-Null
    "Installée : $nom"
}
