$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$work = Join-Path $root 'dist/signpath'
$version = (Get-Item "$work/unsigned/Twitch 追台工具.exe").VersionInfo.ProductVersion
$names = @('Twitch 追台工具.exe','TwitchUpdater.exe')
$files = @(Get-ChildItem "$work/signed" -Force)
if ($files.Count -ne 2) { throw 'Expected exactly two returned files' }
foreach ($name in $names) {
    $item = Get-Item -LiteralPath "$work/signed/$name"
    $sig = Get-AuthenticodeSignature -LiteralPath $item.FullName
    if ($sig.Status -ne 'Valid' -or !$sig.TimeStamperCertificate -or
        $sig.SignerCertificate.GetNameInfo('SimpleName',$false) -ne 'SignPath Foundation') {
        throw "Missing or unexpected Authenticode signature or timestamp for $name"
    }
    if ($item.VersionInfo.ProductName -cne 'Twitch 追台工具' -or $item.VersionInfo.ProductVersion -ne $version -or
        $item.VersionInfo.FileVersion -ne "$version.0" -or $item.VersionInfo.OriginalFilename -ne $name) {
        throw "Signed metadata mismatch for $name"
    }
}
$out = New-Item -ItemType Directory -Path "$work/packages"
$base = @("$work/signed/Twitch 追台工具.exe","$work/signed/TwitchUpdater.exe",
    "$work/build/Microsoft.Web.WebView2.Core.dll","$work/build/Microsoft.Web.WebView2.WinForms.dll","$work/build/WebView2Loader.dll")
$docs = New-Item -ItemType Directory -Path "$work/docs"
$readme = Join-Path $docs 'README.md'
@('此版本不內建 7TV。可沿用先前安裝的擴充。', (Get-Content "$root/LICENSE" -Raw),
   (Get-Content "$work/sdk/LICENSE.txt" -Raw), (Get-Content "$work/sdk/NOTICE.txt" -Raw),
   (Get-Content "$root/PRIVACY.md" -Raw)) | Set-Content $readme -Encoding utf8
$base += @($readme,"$root/CHANGELOG.md")
$stem = "Twitch-Tracking-Tool-v$version"
Compress-Archive -LiteralPath $base -DestinationPath "$out/$stem.zip"
Compress-Archive -LiteralPath ($base + @("$root/LICENSE","$root/PRIVACY.md","$root/CODE_SIGNING.md")) -DestinationPath "$out/$stem-Windows-x64.zip"
Get-ChildItem $out -Filter '*.zip' | Sort-Object Name | ForEach-Object {
    (Get-FileHash $_.FullName).Hash.ToLowerInvariant() + '  ' + $_.Name
} | Set-Content "$out/SHA256.txt" -Encoding ascii
