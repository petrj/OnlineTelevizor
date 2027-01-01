[CmdletBinding()]
param (
    [switch]$AndroidTV,
    [string]$AndroidTVVersion
)

$ErrorActionPreference = 'Stop'

$scriptRoot = $PSScriptRoot
$framework = 'net10.0-android'
$projectPath = Join-Path $scriptRoot 'OnlineTelevizor\OnlineTelevizor.MAUI\OnlineTelevizor.MAUI.csproj'
$projectDirectory = Split-Path -Path $projectPath -Parent

if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf))
{
    throw "MAUI project was not found: $projectPath"
}

$moduleLoaderPath = Join-Path $scriptRoot 'MAUI-Deploy-LoadBuildModule.ps1'
if (-not (Test-Path -LiteralPath $moduleLoaderPath -PathType Leaf))
{
    throw "Build module loader was not found: $moduleLoaderPath"
}

& $moduleLoaderPath

if ($AndroidTV -and [string]::IsNullOrWhiteSpace($AndroidTVVersion))
{
    throw 'AndroidTVVersion is required for an Android TV build. Example: -AndroidTV -AndroidTVVersion 2027002'
}

$buildProperties = @()
if ($AndroidTV)
{
    $buildProperties = @('-p:AndroidTV=true', "-p:AndroidTVVersion=$AndroidTVVersion", '-p:AndroidManifest=Platforms/Android/AndroidTVManifest.xml')
    Write-Host "Selected Android TV build ($AndroidTVVersion)."
}
else
{
    Write-Host 'Selected standard Android build.'
}

$propertiesOutput = & dotnet msbuild $projectPath "-p:TargetFramework=$framework" '-p:Configuration=Release' @buildProperties '-getProperty:ApplicationId,ApplicationVersion'
if ($LASTEXITCODE -ne 0)
{
    throw "Could not read application properties from $projectPath."
}

$projectProperties = ($propertiesOutput -join [Environment]::NewLine) | ConvertFrom-Json
$applicationId = $projectProperties.Properties.ApplicationId
$applicationVersion = $projectProperties.Properties.ApplicationVersion
if ([string]::IsNullOrWhiteSpace($applicationId) -or [string]::IsNullOrWhiteSpace($applicationVersion))
{
    throw "ApplicationId or ApplicationVersion is missing from $projectPath."
}

$passw = Get-SecureStringFromUserInput -Message 'Enter password to Android store:' -EnvironmentVariable $env:PJsAndroidStore
$buildStopwatch = [System.Diagnostics.Stopwatch]::StartNew()

$javaHome = $env:JAVA_HOME
if ([string]::IsNullOrWhiteSpace($javaHome) -or -not (Test-Path -LiteralPath $javaHome -PathType Container))
{
    throw 'JAVA_HOME must point to an installed JDK for Android publishing.'
}

$javaPath = Join-Path $javaHome 'bin\java.exe'
if (-not (Test-Path -LiteralPath $javaPath -PathType Leaf))
{
    throw "java.exe was not found under JAVA_HOME: $javaHome"
}

$androidSdkRoots = @($env:ANDROID_SDK_ROOT, $env:ANDROID_HOME)
$programFilesX86 = [Environment]::GetEnvironmentVariable('ProgramFiles(x86)')
if (-not [string]::IsNullOrWhiteSpace($programFilesX86))
{
    $androidSdkRoots += Join-Path $programFilesX86 'Android\android-sdk'
}
$androidSdkDirectory = $androidSdkRoots |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and (Test-Path -LiteralPath $_ -PathType Container) } |
    Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($androidSdkDirectory))
{
    throw 'Android SDK was not found. Set ANDROID_SDK_ROOT or ANDROID_HOME to its location.'
}

Write-Host "Publishing $applicationId ($framework, Release)..."
& dotnet publish $projectPath --configuration Release --framework $framework '-p:AndroidPackageFormats=aab' "-p:AndroidSdkDirectory=$androidSdkDirectory" "-p:JavaSdkDirectory=$javaHome" @buildProperties
if ($LASTEXITCODE -ne 0)
{
    throw "Android Release publishing failed for $projectPath."
}

$releaseOutputDirectory = Join-Path $projectDirectory "bin\Release\$framework"
$aabPath = Join-Path $releaseOutputDirectory "$applicationId.aab"
if (-not (Test-Path -LiteralPath $aabPath -PathType Leaf))
{
    throw "The Android App Bundle was not created at the expected path: $aabPath"
}

$aABPackage = Get-Item -LiteralPath $aabPath
$aABPackageForSymbols = $aABPackage
$signedAPKPackage = $null
$artifactBaseName = "$applicationId.$applicationVersion"
$artifactSuffix = if ($AndroidTV) { '.AndroidTV' } else { '' }

if (-not [string]::IsNullOrEmpty($passw))
{
    $keystorePath = Join-Path $HOME 'PJsAndroidKeyStore\PJsAndroidKeyStore.keystore'
    if (-not (Test-Path -LiteralPath $keystorePath -PathType Leaf))
    {
        throw "Android signing keystore was not found: $keystorePath"
    }

    $jarSignerPath = Join-Path $javaHome 'bin\jarsigner.exe'
    if (-not (Test-Path -LiteralPath $jarSignerPath -PathType Leaf))
    {
        throw "jarsigner.exe was not found under JAVA_HOME: $javaHome"
    }

    $bundleToolCandidates = @()
    $platformToolsPath = Join-Path $androidSdkDirectory 'platform-tools'
    if (Test-Path -LiteralPath $platformToolsPath -PathType Container)
    {
        $bundleToolCandidates += Get-ChildItem -LiteralPath $platformToolsPath -Filter 'bundletool*.jar' -File
    }

    $androidPackRoot = Join-Path $env:ProgramFiles 'dotnet\packs\Microsoft.Android.Sdk.Windows'
    if (Test-Path -LiteralPath $androidPackRoot -PathType Container)
    {
        foreach ($androidPack in (Get-ChildItem -LiteralPath $androidPackRoot -Directory | Sort-Object { [version]$_.Name } -Descending))
        {
            $bundleToolPath = Join-Path $androidPack.FullName 'tools\bundletool.jar'
            if (Test-Path -LiteralPath $bundleToolPath -PathType Leaf)
            {
                $bundleToolCandidates += Get-Item -LiteralPath $bundleToolPath
            }
        }
    }

    $bundleTool = $bundleToolCandidates | Select-Object -First 1
    if ($null -eq $bundleTool)
    {
        throw 'bundletool was not found in the Android SDK or installed .NET Android workload.'
    }

    $signedAABPackage = $aABPackage |
        Protect-BySignature `
            -Keystore $keystorePath `
            -JarSigner $jarSignerPath `
            -Alias 'PJsAndroidKeyStore' `
            -Password $passw

    $signedAPKPackage = $signedAABPackage |
        ConvertTo-APK `
            -Keystore $keystorePath `
            -Alias 'PJsAndroidKeyStore' `
            -Password $passw `
            -BundleTool $bundleTool.FullName `
            -Java $javaPath

    $aABPackageForSymbols = $signedAABPackage
    $signedAABPackage | Copy-Item -Destination (Join-Path $scriptRoot "$artifactBaseName-Signed$artifactSuffix.aab") -Force -Verbose
    $signedAPKPackage | Copy-Item -Destination (Join-Path $scriptRoot "$artifactBaseName-Signed$artifactSuffix.apk") -Force -Verbose
}
else
{
    $unsignedAABPath = Join-Path $scriptRoot "$artifactBaseName$artifactSuffix.aab"
    Copy-Item -LiteralPath $aABPackage.FullName -Destination $unsignedAABPath -Force -Verbose
    $aABPackageForSymbols = Get-Item -LiteralPath $unsignedAABPath
}

$mappingFile = Join-Path $releaseOutputDirectory 'mapping.txt'
if (-not (Test-Path -LiteralPath $mappingFile -PathType Leaf))
{
    throw "R8 mapping file was not generated: $mappingFile"
}

$rootMappingFile = Join-Path $scriptRoot "$artifactBaseName$artifactSuffix.mapping.txt"
Copy-Item -LiteralPath $mappingFile -Destination $rootMappingFile -Force -Verbose

$nativeDebugSymbols = Join-Path $scriptRoot "$artifactBaseName$artifactSuffix.symbols.zip"
New-GooglePlayNativeDebugSymbols -AppBundle $aABPackageForSymbols -OutputPath $nativeDebugSymbols

$buildStopwatch.Stop()
$elapsed = $buildStopwatch.Elapsed
$buildDuration = '{0:D2}:{1:D2}' -f [int][Math]::Floor($elapsed.TotalMinutes), $elapsed.Seconds
Write-Host "Build duration: $buildDuration" -ForegroundColor Green

Add-Type -AssemblyName System.IO.Compression.FileSystem
$packagesToCheck = @($aABPackageForSymbols)
if ($null -ne $signedAPKPackage)
{
    $packagesToCheck += $signedAPKPackage
}

$alignmentResults = @(
    foreach ($package in $packagesToCheck)
    {
        Get-AndroidBundleNativeLibraryAlignment -PackagePath $package.FullName
    }
)
$playRequiredAlignmentResults = @(
    $alignmentResults | Where-Object { $_.Library -match '(^|/)lib/(arm64-v8a|x86_64)/[^/]+\.so$' }
)
$misalignedLibraries = @($playRequiredAlignmentResults | Where-Object { -not $_.Aligned })
if ($playRequiredAlignmentResults.Count -eq 0)
{
    Write-Warning '16 KB ELF alignment check could not validate native libraries for arm64-v8a or x86_64.'
}
elseif ($misalignedLibraries.Count -gt 0)
{
    Write-Warning "16 KB ELF alignment check found $($misalignedLibraries.Count) misaligned arm64-v8a or x86_64 native library entries:"
    foreach ($library in $misalignedLibraries)
    {
        Write-Warning "  $($library.Package) :: $($library.Library) - $($library.Issue)"
    }
    throw 'Android release stopped because one or more 64-bit native libraries are not 16 KB ELF-aligned.'
}
else
{
    Write-Host "16 KB ELF alignment check passed for all $($playRequiredAlignmentResults.Count) arm64-v8a and x86_64 native library entries." -ForegroundColor Green
}
