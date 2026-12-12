param([string]$SdkArchive)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$version = '1.0.4022.49'
$work = Join-Path $root 'dist/signpath'
if (Test-Path $work) { throw 'Use a fresh checkout or a clean dist/signpath directory.' }
New-Item -ItemType Directory -Path $work | Out-Null
$zip = Join-Path $work 'sdk.zip'
if ($SdkArchive) { Copy-Item -LiteralPath $SdkArchive -Destination $zip }
else {
    Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg" -OutFile $zip
}
if ((Get-FileHash $zip).Hash -ne 'EE9DE67E5BB9EF3A96C5689B2EFC8188E2DF160A0E79234C0404243782FDE5FB') {
    throw 'WebView2 package hash mismatch'
}
$sdk = Join-Path $work 'sdk'
Expand-Archive -LiteralPath $zip -DestinationPath $sdk
& "$root/build-exe.ps1" -SignPathBuild -WebViewSdkDirectory $sdk -OutputDirectory 'dist/signpath/build'
$build = Join-Path $work 'build'
$unsigned = New-Item -ItemType Directory -Path (Join-Path $work 'unsigned')
if (Test-Path "$build/Extensions") { throw 'Unexpected extensions' }
$main = Join-Path $build 'Twitch 追台工具.exe'
if ([Reflection.Assembly]::LoadFile($main).GetManifestResourceNames() -contains 'bundled.7tv.zip') { throw 'Unexpected bundled extension' }
$productVersion = (Get-Item $main).VersionInfo.ProductVersion
if ($productVersion -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version' }
foreach ($name in @('Twitch 追台工具.exe','TwitchUpdater.exe')) {
    $file = Get-Item -LiteralPath (Join-Path $build $name)
    $info = $file.VersionInfo
    if ($info.ProductName -cne 'Twitch 追台工具' -or $info.ProductVersion -ne $productVersion -or $info.FileVersion -ne "$productVersion.0") { throw "Invalid metadata for $name" }
    Copy-Item -LiteralPath $file.FullName -Destination $unsigned.FullName
}
if ($env:GITHUB_OUTPUT) { "version=$productVersion" | Add-Content $env:GITHUB_OUTPUT -Encoding utf8 }
Write-Output "Verified two unsigned application files for $productVersion"
