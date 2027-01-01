[CmdletBinding()]
param (
    [switch]$AndroidTV,
    [string]$AndroidTVVersion
)

$ErrorActionPreference = 'Stop'

$scriptRoot = $PSScriptRoot
$framework = 'net10.0-android'
$projectPath = Join-Path $scriptRoot 'OnlineTelevizor/OnlineTelevizor.MAUI/OnlineTelevizor.MAUI.csproj'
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
$javaPath = $null
if (-not [string]::IsNullOrWhiteSpace($javaHome) -and (Test-Path -LiteralPath $javaHome -PathType Container))
{
    $candidateJava = Join-Path $javaHome 'bin/java'
    if (Test-Path -LiteralPath $candidateJava -PathType Leaf)
    {
        $javaPath = $candidateJava
    }
}
if ([string]::IsNullOrWhiteSpace($javaPath))
{
    $javaCmd = Get-Command java -ErrorAction SilentlyContinue
    if ($null -ne $javaCmd)
    {
        $javaPath = $javaCmd.Source
        if ([string]::IsNullOrWhiteSpace($javaHome))
        {
            $javaHome = Split-Path -Path (Split-Path -Path $javaPath -Parent) -Parent
        }
    }
}
if ([string]::IsNullOrWhiteSpace($javaPath) -or -not (Test-Path -LiteralPath $javaPath -PathType Leaf))
{
    throw 'java was not found. Set JAVA_HOME or ensure java is on PATH.'
}
$resolvedJavaLink = [System.IO.FileInfo]::new($javaPath).ResolveLinkTarget($true)
if ($null -ne $resolvedJavaLink)
{
    $javaPath = $resolvedJavaLink.FullName
    $javaHome = Split-Path -Path (Split-Path -Path $javaPath -Parent) -Parent
}

$androidSdkRoots = @(
    $env:ANDROID_SDK_ROOT,
    $env:ANDROID_HOME,
    (Join-Path $HOME 'Android/Sdk'),
    '/usr/lib/android-sdk'
)
$androidSdkDirectory = $androidSdkRoots |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and (Test-Path -LiteralPath $_ -PathType Container) } |
    Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($androidSdkDirectory))
{
    throw 'Android SDK was not found. Set ANDROID_SDK_ROOT or ANDROID_HOME to its location.'
}

Write-Host "Publishing $applicationId ($framework, Release)..."
$publishArgs = @(
    'publish', $projectPath,
    '--configuration', 'Release',
    '--framework', $framework,
    '-p:AndroidPackageFormats=aab',
    "-p:AndroidSdkDirectory=$androidSdkDirectory"
)
$publishArgs += $buildProperties
if (-not [string]::IsNullOrWhiteSpace($javaHome))
{
    $publishArgs += "-p:JavaSdkDirectory=$javaHome"
}

& dotnet @publishArgs
if ($LASTEXITCODE -ne 0)
{
    throw "Android Release publishing failed for $projectPath."
}

$releaseOutputDirectory = Join-Path $projectDirectory "bin/Release/$framework"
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
    $keystorePath = Join-Path $HOME 'PJsAndroidKeyStore/PJsAndroidKeyStore.keystore'
    if (-not (Test-Path -LiteralPath $keystorePath -PathType Leaf))
    {
        throw "Android signing keystore was not found: $keystorePath"
    }

    $jarSignerPath = $null
    if (-not [string]::IsNullOrWhiteSpace($javaHome))
    {
        $candidateJarSigner = Join-Path $javaHome 'bin/jarsigner'
        if (Test-Path -LiteralPath $candidateJarSigner -PathType Leaf)
        {
            $jarSignerPath = $candidateJarSigner
        }
    }
    if ([string]::IsNullOrWhiteSpace($jarSignerPath))
    {
        $jarSignerCmd = Get-Command jarsigner -ErrorAction SilentlyContinue
        if ($null -ne $jarSignerCmd)
        {
            $jarSignerPath = $jarSignerCmd.Source
        }
    }
    if ([string]::IsNullOrWhiteSpace($jarSignerPath) -or -not (Test-Path -LiteralPath $jarSignerPath -PathType Leaf))
    {
        throw 'jarsigner was not found. Set JAVA_HOME to a JDK or ensure jarsigner is on PATH.'
    }

    $bundleToolCandidates = @()
    $platformToolsPath = Join-Path $androidSdkDirectory 'platform-tools'
    if (Test-Path -LiteralPath $platformToolsPath -PathType Container)
    {
        $bundleToolCandidates += Get-ChildItem -LiteralPath $platformToolsPath -Filter 'bundletool*.jar' -File
    }

    $dotnetRoot = Split-Path -Path (Get-Command dotnet -ErrorAction Stop).Source -Parent
    $androidPackRoots = @(
        (Join-Path $dotnetRoot 'packs/Microsoft.Android.Sdk.Linux'),
        (Join-Path $HOME '.dotnet/packs/Microsoft.Android.Sdk.Linux'),
        '/usr/share/dotnet/packs/Microsoft.Android.Sdk.Linux'
    ) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and (Test-Path -LiteralPath $_ -PathType Container) }

    foreach ($androidPackRoot in $androidPackRoots)
    {
        foreach ($androidPack in (Get-ChildItem -LiteralPath $androidPackRoot -Directory | Sort-Object { [version]$_.Name } -Descending))
        {
            $bundleToolPath = Join-Path $androidPack.FullName 'tools/bundletool.jar'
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

    $aapt2Candidates = @()
    $buildToolsPath = Join-Path $androidSdkDirectory 'build-tools'
    if (Test-Path -LiteralPath $buildToolsPath -PathType Container)
    {
        foreach ($btDir in (Get-ChildItem -LiteralPath $buildToolsPath -Directory | Sort-Object Name -Descending))
        {
            $candidateAapt2 = Join-Path $btDir.FullName 'aapt2'
            if (Test-Path -LiteralPath $candidateAapt2 -PathType Leaf)
            {
                $aapt2Candidates += Get-Item -LiteralPath $candidateAapt2
            }
        }
    }
    foreach ($androidPackRoot in $androidPackRoots)
    {
        foreach ($androidPack in (Get-ChildItem -LiteralPath $androidPackRoot -Directory | Sort-Object { [version]$_.Name } -Descending))
        {
            $candidateAapt2 = Join-Path $androidPack.FullName 'tools/Linux/aapt2'
            if (Test-Path -LiteralPath $candidateAapt2 -PathType Leaf)
            {
                $aapt2Candidates += Get-Item -LiteralPath $candidateAapt2
            }
        }
    }
    $aapt2Tool = $aapt2Candidates | Select-Object -First 1
    if ($null -eq $aapt2Tool)
    {
        throw 'aapt2 was not found in Android SDK build-tools or installed .NET Android workload.'
    }

    $signedAABPackage = $aABPackage |
        Protect-BySignature `
            -Keystore $keystorePath `
            -JarSigner $jarSignerPath `
            -Alias 'PJsAndroidKeyStore' `
            -Password $passw

    $aabFullName = $signedAABPackage.FullName
    $aabDir = $signedAABPackage.Directory.FullName
    $apksPath = "$aabFullName.apks"
    $apksZipPath = "$apksPath.zip"
    if (Test-Path -LiteralPath $apksPath) { Remove-Item -LiteralPath $apksPath -Force }
    if (Test-Path -LiteralPath $apksZipPath) { Remove-Item -LiteralPath $apksZipPath -Force }

    Write-Host "Creating universal APK from $($signedAABPackage.Name)"
    & $javaPath -jar $bundleTool.FullName build-apks "--bundle=$aabFullName" "--output=$apksPath" '--mode=universal' "--aapt2=$($aapt2Tool.FullName)" "--ks=$keystorePath" '--ks-key-alias=PJsAndroidKeyStore' "--ks-pass=pass:$passw"
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $apksPath -PathType Leaf))
    {
        throw "bundletool failed to create universal APK from $aabFullName."
    }

    Rename-Item -LiteralPath $apksPath -NewName (Split-Path -Path $apksZipPath -Leaf) -Force
    Expand-Archive -LiteralPath $apksZipPath -DestinationPath $aabDir -Force
    Get-ChildItem -LiteralPath $aabDir -Filter '*.pb' -File | Remove-Item -Force
    Remove-Item -LiteralPath $apksZipPath -Force

    $signedAPKPath = Join-Path $aabDir ([System.IO.Path]::GetFileNameWithoutExtension($aabFullName) + '.apk')
    if (Test-Path -LiteralPath $signedAPKPath) { Remove-Item -LiteralPath $signedAPKPath -Force }
    Rename-Item -LiteralPath (Join-Path $aabDir 'universal.apk') -NewName (Split-Path -Path $signedAPKPath -Leaf) -Force
    $signedAPKPackage = Get-Item -LiteralPath $signedAPKPath
    $signedAPKPackage.LastWriteTime = Get-Date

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
