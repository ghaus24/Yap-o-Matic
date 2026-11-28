# Builds the installer dist\Yap-o-Matic-<version>.exe from the published folder dist\YapOMatic.
# Needs the .NET 10 Desktop Runtime on the PC (the installer fetches it). Models and NVIDIA's CUDA DLLs are not included;
# the app downloads them on first run. The addon is included; the app installs it.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'app\src\YapOMatic\YapOMatic.csproj'
$version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$tocVersion = (Select-String -Path (Join-Path $root 'addon\YapOMatic\YapOMatic.toc') -Pattern '^## Version:\s*(.+)$').Matches[0].Groups[1].Value.Trim()
if ($version -ne $tocVersion) { throw "App version $version and addon version $tocVersion differ; bump both." }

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

# The installer (installer\YapOMatic.iss), with Inno Setup 6: winget install --id JRSoftware.InnoSetup -e
$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 not found, so there's no installer. The app itself is in $out." }
& $iscc /Q "/DMyVersion=$version" (Join-Path $root 'installer\YapOMatic.iss')
if ($LASTEXITCODE) { throw "installer build failed" }
$setup = Join-Path $root "dist\Yap-o-Matic-$version.exe"
Write-Host "Built $setup ($([math]::Round((Get-Item $setup).Length / 1MB)) MB)"
