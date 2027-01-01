$scriptPath = $PSScriptRoot
cd $PSScriptRoot

foreach ($folder in `
    @(
        ".vs",
        "packages",
        "M3UTVAPI\bin",
        "M3UTVAPI\obj",
        "SledovaniTVApi\bin",
        "SledovaniTVApi\obj",
        "KUKITVAPI\bin",
        "KUKITVAPI\obj",
        "TVAPI\bin",
        "TVAPI\obj",
        "O2TVAPI\bin",
        "O2TVAPI\obj",
        "OnlineTelevizor\OnlineTelevizor.MAUI\bin",
        "OnlineTelevizor\OnlineTelevizor.MAUI\obj",
        "TestConsole\bin",
        "TestConsole\obj",
        "SledovaniTV.DownloadEvent\bin",
        "SledovaniTV.DownloadEvent\obj",
        "SledovaniTV.DownloadEvent\.vs"
     ))
{
    $fullPath = [System.IO.Path]::Combine($scriptPath, $folder)
    Write-Host "Removing $fullPath ..."    
    if (Test-Path -Path $fullPath)
    {
        Remove-Item -Path $fullPath -Recurse -Force -Verbose
    }
}
