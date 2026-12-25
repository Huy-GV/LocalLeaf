# Builds a single Windows executable using only the local NuGet feed and installed TeX tools.
$ErrorActionPreference = 'Stop'
$staging = Join-Path $PSScriptRoot '.scratch\portable'
$target = Join-Path $PSScriptRoot 'dist'
$project = Join-Path $PSScriptRoot 'app\LocalLeaf.csproj'
$previousCache = $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $PSScriptRoot '.scratch\extracted'

try {
    dotnet publish $project -c Release -o $staging -m:1 -p:UseSharedCompilation=false -p:PortableRelease=true -p:RestoreLockedMode=true
    if ($LASTEXITCODE -ne 0) {
        throw 'LocalLeaf publish failed.'
    }

    $exe = Join-Path $staging 'LocalLeaf.exe'
    if (!(Test-Path -LiteralPath $exe) -or @(Get-ChildItem -LiteralPath $staging -Force).Count -ne 1) {
        throw 'Expected a single LocalLeaf.exe in the staging directory.'
    }

    $errors = Join-Path $PSScriptRoot '.scratch\package-check.log'
    $options = @{
        FilePath = $exe
        ArgumentList = '--verify'
        WorkingDirectory = $staging
        WindowStyle = 'Hidden'
        RedirectStandardError = $errors
        Wait = $true
        PassThru = $true
    }
    $process = Start-Process @options
    if ($process.ExitCode -ne 0) {
        throw "Packaged app failed its offline render check ($($process.ExitCode)). $(Get-Content $errors -Raw)"
    }

    [IO.Directory]::CreateDirectory($target) | Out-Null
    $destination = Join-Path $target 'LocalLeaf.exe'
    Copy-Item -LiteralPath $exe -Destination $destination
    if ((Get-FileHash -LiteralPath $destination).Hash -ne (Get-FileHash -LiteralPath $exe).Hash) {
        throw 'The published executable differs from the verified build.'
    }

    Write-Output "Verified $destination"
}
finally {
    $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $previousCache
}
