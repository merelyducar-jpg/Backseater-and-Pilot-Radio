# Builds the mod and puts it into the folder "build". Reads the game's folder for references and never writes to it.
# Loader is BepInEx's core folder.
param(
    [string]$GamePath = 'C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$Loader = "$GamePath\BepInEx\core"
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath "$Loader\BepInEx.dll")) { throw "BepInEx isn't in $Loader. Install it in the game's folder, or give its core folder as -Loader." }
dotnet build "$PSScriptRoot\src\Mod\Mod.csproj" -c Release --nologo -v q "-p:GamePath=$GamePath"
if ($LASTEXITCODE -ne 0) { throw 'It failed to build.' }
$to = "$PSScriptRoot\build\Backseater"
New-Item -ItemType Directory -Force $to | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot\src\Mod\bin\Release\netstandard2.1\Backseater.dll", "$PSScriptRoot\LICENSE", "$PSScriptRoot\CREDITS.md", "$PSScriptRoot\NOTICE.txt" -Destination $to -Force
"Built $to\Backseater.dll, SHA-256 $((Get-FileHash -LiteralPath "$to\Backseater.dll" -Algorithm SHA256).Hash.ToLower())"
