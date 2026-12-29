param([switch]$Large,[switch]$Gui,[switch]$Publish)
$ErrorActionPreference='Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
function Invoke-DotNetChecked {
    & dotnet @args
    if($LASTEXITCODE -ne 0){throw "dotnet exit $LASTEXITCODE"}
}
Push-Location $PSScriptRoot
try {
    Invoke-DotNetChecked --version
    Invoke-DotNetChecked restore PQHV.slnx --locked-mode '-p:NuGetAuditMode=all'
    Invoke-DotNetChecked build PQHV.slnx -c Release --no-restore '-m:1' '-p:UseSharedCompilation=false'
    Invoke-DotNetChecked run -c Release --project tests --no-build
    if($Gui){Invoke-DotNetChecked run -c Release --project tests --no-build '--' --gui}
    if($Large){Invoke-DotNetChecked run -c Release --project tests --no-build '--' --large}
    Invoke-DotNetChecked package list --project PQHV.slnx --vulnerable --include-transitive --no-restore
    if($Publish){
        $dest=Join-Path $PSScriptRoot ('publish-'+[guid]::NewGuid().ToString('N'))
        Invoke-DotNetChecked publish src/Vault.csproj --no-restore --no-build -c Release -r win-x64 --self-contained true -o $dest
        if(@(Get-ChildItem -LiteralPath $dest -Force).Count -ne 1){throw 'Unexpected publish files'}
        Get-FileHash -LiteralPath (Join-Path $dest 'PQC_Hardware_File_Vault_v1.0.1.exe')
        Write-Output "Existing EXE untouched. $dest"
    }
} finally {Pop-Location}

