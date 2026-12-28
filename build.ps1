# Builds "Xanyap Setup.exe" with the C# compiler that ships with Windows. Nothing to install.
$ErrorActionPreference = 'Stop'
$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$meta = "$env:WINDIR\System32\WinMetadata"
$src = Join-Path $PSScriptRoot 'src'
$app = "$PSScriptRoot\build\Xanyap.exe"
$setup = "$PSScriptRoot\Xanyap Setup.exe"
New-Item -ItemType Directory -Force "$PSScriptRoot\build" | Out-Null

$refs = @(
    "$net\System.Runtime.dll",
    "$net\System.Runtime.InteropServices.WindowsRuntime.dll", "$net\System.Threading.Tasks.dll",
    "$meta\Windows.Foundation.winmd", "$meta\Windows.Media.winmd", "$meta\Windows.Storage.winmd",
    'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'Microsoft.CSharp.dll'
) | ForEach-Object { "/r:$_" }
$common = @('/nologo', '/target:winexe', '/optimize+', '/platform:x64', "/win32icon:$src\app.ico", "/win32manifest:$src\app.manifest") + $refs

& "$net\csc.exe" $common "/out:$app" "$src\Recorder.cs" "$src\Ui.cs" "$src\Logo.cs" "$src\Install.cs" "$src\About.cs" "$src\Toast.cs" "$src\Discord.cs" "$src\Loudness.cs" "$src\Menu.cs" "$src\Settings.cs" "$src\Popup.cs"
if ($LASTEXITCODE -ne 0) { throw 'App build failed' }

# The app travels inside the installer, so there is only one file to share.
& "$net\csc.exe" $common "/out:$setup" "/resource:$app,Xanyap.exe" "$src\Ui.cs" "$src\Logo.cs" "$src\Install.cs" "$src\About.cs" "$src\Setup.cs"
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed' }
Copy-Item $setup "$PSScriptRoot\public\Xanyap-Setup.exe" -Force # the website download
Write-Host "Built $setup"
