<#
  Copies the source of the custom models from PackagesLocalDirectory, the
  Visual Studio solution and the integration docs into this repo.
  Build output (bin, XppMetadata, compiled Resources, build logs) is skipped.
  Run it, then review `git status` and commit.
#>
param(
    [string]$PackagesDir = 'C:\AOSService\PackagesLocalDirectory',
    [string]$SolutionDir = 'C:\Users\localadmin\source\repos\ETIS_Customizations',
    [string]$DocsDir     = 'C:\Etisal Work'
)
$ErrorActionPreference = 'Stop'
$repo   = Split-Path $PSScriptRoot -Parent
$models = @('ETIS_Customizations', 'ETIS_CustomizationsTest')

function Invoke-Mirror($src, $dst, [string[]]$extra) {
    $args = @($src, $dst, '/MIR', '/NFL', '/NDL', '/NJH', '/NJS', '/NP') + $extra
    & robocopy @args | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy failed ($LASTEXITCODE): $src" }
}

foreach ($m in $models) {
    Invoke-Mirror "$PackagesDir\$m\$m"        "$repo\Metadata\$m\$m"        @()
    Invoke-Mirror "$PackagesDir\$m\Descriptor" "$repo\Metadata\$m\Descriptor" @()
}
Invoke-Mirror $SolutionDir "$repo\Projects\ETIS_Customizations" @('/XD', 'bin', 'obj', '.vs')

Invoke-Mirror "$DocsDir\Vendor-Magento" "$repo\Docs\Vendor-Magento" @()
Invoke-Mirror "$DocsDir\Postman"        "$repo\Docs\Postman"        @()
Invoke-Mirror "$DocsDir\SalesOrderAPI"  "$repo\Docs\SalesOrderAPI"  @('/XD', 'backup_*', '/XF', '*.csv', '*.txt')
Copy-Item "$DocsDir\CustomerFindOrCreateAPI.md" "$repo\Docs\CustomerFindOrCreateAPI.md" -Force
$global:LASTEXITCODE = 0
Write-Host "Synced into $repo. Review with: git -C `"$repo`" status"
