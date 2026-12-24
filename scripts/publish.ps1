# Builds the Velopack release in dist\Releases (installer and update packages) from the published folder
# dist\YapOMatic. Needs the .NET 10 Desktop Runtime on the PC (the installer fetches it). Models and NVIDIA's CUDA DLLs are not included;
# the app downloads them on first run. The addon is included; the app installs it.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'app\src\YapOMatic\YapOMatic.csproj'
$version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
# The addon's version against the app's (docs/adr/0002, rule 6).
& (Join-Path $PSScriptRoot 'check-addon-version.ps1') -Root $root

$out = Join-Path $root "dist\YapOMatic"
if (Test-Path $out) { Remove-Item -Recurse -Force $out }
# Own build folder, so the dev build in bin\Release is left alone.
dotnet publish $project -c Release -r win-x64 --self-contained false -o $out --artifacts-path (Join-Path $root 'dist\build')
if ($LASTEXITCODE) { throw "publish failed" }

# Native libraries for other systems come along with the speech package; Windows x64 only here.
Get-ChildItem (Join-Path $out 'runtimes') -Directory | Where-Object { $_.Name -notin 'win-x64', 'cuda' } | Remove-Item -Recurse -Force
if (Test-Path (Join-Path $out 'runtimes\cuda')) {
    Get-ChildItem (Join-Path $out 'runtimes\cuda') -Directory | Where-Object Name -ne 'win-x64' | Remove-Item -Recurse -Force
}
# Debug symbols, import libraries and macOS' Metal shader: nothing on Windows uses them.
Get-ChildItem $out -Include *.pdb, *.lib, *.metal -Recurse | Remove-Item -Force
foreach ($dll in 'cudart64_13.dll', 'cublas64_13.dll', 'cublasLt64_13.dll') {
    if (Test-Path (Join-Path $out $dll)) { throw "$dll ended up in the package" }
}
Copy-Item (Join-Path $root 'README.md') $out
# The licence and the notices the bundled libraries ask for travel with the binaries, ONNX Runtime's own
# notices for what's inside it too (from its NuGet package, at the version Core uses).
Copy-Item (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD-PARTY-NOTICES.md') $out
$core = Join-Path $root 'app\src\YapOMatic.Core\YapOMatic.Core.csproj'
$onnxVersion = ([xml](Get-Content $core)).Project.ItemGroup.PackageReference | Where-Object Include -eq 'Microsoft.ML.OnnxRuntime' | ForEach-Object Version
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
$onnxNotices = Join-Path $packages "microsoft.ml.onnxruntime\$onnxVersion\ThirdPartyNotices.txt"
if (-not (Test-Path $onnxNotices)) { throw "ONNX Runtime's notices not found at $onnxNotices" }
Copy-Item $onnxNotices (Join-Path $out 'ThirdPartyNotices-OnnxRuntime.txt')

# The Velopack release in dist\Releases: YapOMatic-win-Setup.exe for new installs, and the packages and
# releases.win.json the installed app updates from. With the previous release downloaded first, the update
# is a delta (only what changed). vpk: dotnet tool install -g vpk --version <the Velopack package's version>
$vpk = Get-Command vpk -ErrorAction SilentlyContinue
if (-not $vpk) { throw "vpk not found, so there's no installer. The app itself is in $out." }
$releases = Join-Path $root 'dist\Releases'
if (Test-Path $releases) { Remove-Item -Recurse -Force $releases }
$repo = 'https://github.com/ghaus24/Yap-o-Matic'
$token = if ($env:GH_TOKEN) { @('--token', $env:GH_TOKEN) } else { @() }
& vpk download github --repoUrl $repo -o $releases @token
if ($LASTEXITCODE) { Write-Host "No earlier release downloaded (none yet, or offline): this one has no delta." }
# vpk won't pack a version that's already released. Building one again (a local build, or the workflow run
# by hand) needs no delta, so the download is dropped.
$feed = Join-Path $releases 'releases.win.json'
if (Test-Path $feed) {
    $latest = (Get-Content $feed -Raw | ConvertFrom-Json).Assets | ForEach-Object { [version]$_.Version } | Sort-Object | Select-Object -Last 1
    if ($latest -ge [version]$version) {
        Write-Host "$latest is already released, so this build of $version has no delta."
        Remove-Item -Recurse -Force $releases
    }
}
# The packId names the install folder, %LOCALAPPDATA%\YapOMatic: never change it, or installs stop updating.
# The .NET 10 Desktop Runtime isn't bundled; Setup installs it when missing (Microsoft's installer asks for admin).
& vpk pack --packId YapOMatic --packVersion $version --packTitle Yap-o-Matic --packAuthors Yap-o-Matic `
    --packDir $out --mainExe YapOMatic.exe --icon (Join-Path $root 'app\src\YapOMatic\Icons\YapOMatic.ico') `
    --runtime win-x64 --framework net10.0-x64-desktop --shortcuts StartMenuRoot --noPortable -o $releases
if ($LASTEXITCODE) { throw "vpk pack failed" }
$setup = Join-Path $releases 'YapOMatic-win-Setup.exe'
Write-Host "Built $setup ($([math]::Round((Get-Item $setup).Length / 1MB)) MB) and the update packages in $releases"
