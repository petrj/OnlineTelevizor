[CmdletBinding()]
param (
    [string]$DotNetPath
)

$ErrorActionPreference = 'Stop'

$minimumModuleVersion = [version]'1.0.9'

if ([string]::IsNullOrWhiteSpace($DotNetPath))
{
    $dotnetCommand = Get-Command dotnet -ErrorAction Stop
    $DotNetPath = $dotnetCommand.Source
}
if (-not (Test-Path -LiteralPath $DotNetPath -PathType Leaf))
{
    throw "The .NET CLI was not found: $DotNetPath"
}

function Get-CachedModuleVersion
{
    param (
        [Parameter(Mandatory)]
        [string]$PackageCachePath,

        [Parameter(Mandatory)]
        [version]$MinimumVersion
    )

    if (-not (Test-Path -LiteralPath $PackageCachePath -PathType Container))
    {
        return $null
    }

    $compatibleVersions = @(
        Get-ChildItem -LiteralPath $PackageCachePath -Directory |
            Where-Object {
                $parsedVersion = $null
                [version]::TryParse($_.Name, [ref]$parsedVersion) -and
                    $parsedVersion -ge $MinimumVersion
            } |
            Sort-Object { [version]$_.Name } -Descending
    )

    if ($compatibleVersions.Count -gt 0)
    {
        return $compatibleVersions[0]
    }

    return $null
}

$globalPackagesOutput = & $DotNetPath nuget locals global-packages --list
if ($LASTEXITCODE -ne 0)
{
    throw 'Could not locate the NuGet global packages folder using dotnet.'
}

$globalPackagesMatch = [regex]::Match(($globalPackagesOutput -join ' '), 'global-packages:\s*(.+)$')
if (-not $globalPackagesMatch.Success)
{
    throw "Could not parse the NuGet global packages location: $($globalPackagesOutput -join ' ')"
}

$globalPackagesPath = $globalPackagesMatch.Groups[1].Value.Trim()
$modulePackageCachePath = Join-Path $globalPackagesPath 'powershell.modules'
$moduleVersion = Get-CachedModuleVersion -PackageCachePath $modulePackageCachePath -MinimumVersion $minimumModuleVersion

if ($null -eq $moduleVersion)
{
    Write-Host "Powershell.Modules $minimumModuleVersion or later is not cached. Restoring it to the NuGet cache (not to the MAUI project)..."

    $bootstrapDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ("PowershellModulesBootstrap-" + [guid]::NewGuid().ToString('N'))
    $bootstrapProjectPath = Join-Path $bootstrapDirectory 'PowershellModulesBootstrap.csproj'
    $bootstrapProject = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Powershell.Modules" Version="[$($minimumModuleVersion.ToString()),)" />
  </ItemGroup>
</Project>
"@

    New-Item -ItemType Directory -Path $bootstrapDirectory -Force | Out-Null
    try
    {
        Set-Content -LiteralPath $bootstrapProjectPath -Value $bootstrapProject -Encoding UTF8
        & $DotNetPath restore $bootstrapProjectPath --verbosity minimal
        if ($LASTEXITCODE -ne 0)
        {
            throw 'Could not restore Powershell.Modules. Confirm that the GitHub NuGet feed and its credentials are configured in NuGet.'
        }
    }
    finally
    {
        if (Test-Path -LiteralPath $bootstrapDirectory -PathType Container)
        {
            Remove-Item -LiteralPath $bootstrapDirectory -Recurse -Force
        }
    }

    $moduleVersion = Get-CachedModuleVersion -PackageCachePath $modulePackageCachePath -MinimumVersion $minimumModuleVersion
}

if ($null -eq $moduleVersion)
{
    throw "Powershell.Modules $minimumModuleVersion or later is still unavailable in the NuGet cache."
}

$moduleManifestPath = Join-Path $moduleVersion.FullName 'Powershell.Modules\BuildModule\BuildModule.psd1'
if (-not (Test-Path -LiteralPath $moduleManifestPath -PathType Leaf))
{
    throw "BuildModule manifest was not found in Powershell.Modules $($moduleVersion.Name): $moduleManifestPath"
}

if (Get-Module -Name BuildModule)
{
    Remove-Module -Name BuildModule -Force
}

Import-Module -Name $moduleManifestPath -Global -Force
Write-Host "Loaded BuildModule $($moduleVersion.Name)."

$requiredCommands = @(
    'Get-SecureStringFromUserInput',
    'Protect-BySignature',
    'ConvertTo-APK',
    'New-GooglePlayNativeDebugSymbols',
    'Get-AndroidBundleNativeLibraryAlignment'
)
foreach ($commandName in $requiredCommands)
{
    if (-not (Get-Command -Name $commandName -ErrorAction SilentlyContinue))
    {
        throw "BuildModule $($moduleVersion.Name) does not provide the required command '$commandName'."
    }
}
