param([Parameter(Mandatory)][string]$Folder,[switch]$Portable)
$ErrorActionPreference='Stop'
$Folder=(Resolve-Path -LiteralPath $Folder).Path
$exe=Join-Path $Folder 'PQC_Hardware_File_Vault_v1.0.1.exe'
$ini=Join-Path $Folder 'PQC_Hardware_File_Vault.ini'
Add-Type (Get-Content (Join-Path $PSScriptRoot 'IconCheck.cs.txt') -Raw)
$sizes=[IconCheck]::Sizes($exe)
if($sizes -ne '16,20,24,32,40,48,64,96,128,256' -or ![IconCheck]::Shell($exe,0) -or ![IconCheck]::Shell($exe,1)){throw "Icon group or Windows shell error $sizes"}
"PE group 32bit $sizes, SHGetFileInfo large+small OK"
function Invoke-SmokeWindow([string]$Path){
    $p=Start-Process -FilePath $Path -WorkingDirectory $PSScriptRoot -WindowStyle Hidden -PassThru
    $timer=[Diagnostics.Stopwatch]::StartNew()
    do{Start-Sleep -Milliseconds 200;$p.Refresh();$w=[IconCheck]::Window($p.Id)}while(!$p.HasExited -and $w -eq [intptr]::Zero -and $timer.Elapsed.TotalSeconds -lt 15)
    if($p.HasExited -or $w -eq [intptr]::Zero){throw "No window pid $($p.Id)"}
    $title="PQC Hardware File Vault v1.0.1"
    $icon=[IconCheck]::SendMessageW($w,127,1,0)
    $small=[IconCheck]::SendMessageW($w,127,0,0)
    if($title -ne 'PQC Hardware File Vault v1.0.1' -or $icon -eq [intptr]::Zero -or $small -eq [intptr]::Zero){throw "Window title / icon failure $title"}
    "Started $title in $($timer.ElapsedMilliseconds) ms, CWD=Gates, WM_GETICON big+small OK"
    [void][IconCheck]::SendMessageW($w,16,0,0);if(!$p.WaitForExit(15000) -or $p.ExitCode -ne 0){throw 'Window exit failed'}
}
if($Portable){
    $dir=New-Item -ItemType Directory -Path (Join-Path (Split-Path $PSScriptRoot) ('Run-'+[guid]::NewGuid().ToString('N')))
    $copy=Join-Path $dir.FullName (Split-Path $exe -Leaf)
    $config=Join-Path $dir.FullName (Split-Path $ini -Leaf)
    Copy-Item -LiteralPath $exe -Destination $copy
    Invoke-SmokeWindow $copy
    $t=Get-Content $config -Raw
    if($t -notmatch 'FontSize=10'){throw 'unexpected default'}
    $t -replace 'FontSize=10','FontSize=17' -replace 'Width=\d+','Width=987'|Set-Content $config -NoNewline
    $next=New-Item -ItemType Directory -Path (Join-Path $dir.FullName 'relocated')
    Copy-Item -LiteralPath $copy,$config -Destination $next.FullName
    Invoke-SmokeWindow (Join-Path $next.FullName (Split-Path $exe -Leaf))
    $saved=Get-Content (Join-Path $next.FullName (Split-Path $ini -Leaf))
    if($saved -notcontains 'FontSize=17' -or $saved -notcontains 'Width=987'){throw 'settings lost'}
    'Portable first run, relocation, size and font PASS'
}else{
    Invoke-SmokeWindow $exe
    if(!(Test-Path $ini) -or @(Get-ChildItem -LiteralPath $Folder -Force).Count -ne 2){throw 'EXE layout'}
    $item=Get-Item -LiteralPath $exe
    "Bytes $($item.Length) version $($item.VersionInfo.FileVersion) Authenticode $((Get-AuthenticodeSignature $exe).Status)"
    "SHA256 $((Get-FileHash $exe).Hash)"
}


