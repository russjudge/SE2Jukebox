<# Rebuilds everything in ..\Content\Jukebox from ..\Starline-Jukebox.glb: textures, models, the animations, the icon and
   the definitions (about a minute). Previews and other leftovers go to %TEMP%\se2-jukebox. Needs Blender 5 and the .NET 9 SDK.
   .\build.ps1 -Blender "C:\...\blender.exe"   if Blender is somewhere else
   The music is made by convert_music.ps1, not here. #>
param([string]$Blender = "$env:ProgramFiles\Blender Foundation\Blender 5.2\blender.exe")
$ErrorActionPreference = 'Stop'; Set-Location $PSScriptRoot
$game = ([xml](Get-Content ..\Game2Dir.local.props)).Project.PropertyGroup.Game2Dir
$work = Join-Path $env:TEMP 'se2-jukebox'; $content = [IO.Path]::GetFullPath("$PSScriptRoot\..\Content\Jukebox")
New-Item -ItemType Directory -Force $work, "$content\Models", "$content\Icons" | Out-Null
$python = (Get-ChildItem (Split-Path $Blender) -Filter python.exe -Recurse | Select-Object -First 1).FullName
& $Blender -b --factory-startup --python-exit-code 1 --python build_jukebox.py -- $work $content | Select-String '^(BLOCK|LIFE|DISPLAY|KEYS)|Error|the display|expected'; if ($LASTEXITCODE) { throw 'build_jukebox.py failed' }
dotnet build ModelBuilder -v q -nologo; if ($LASTEXITCODE) { throw 'ModelBuilder does not compile' }
$tool = "$env:TEMP\se2-jukebox-modelbuilder\bin\net9.0\ModelBuilder.dll"
dotnet $tool $game block "$work\fbx" "$content\Models"; if ($LASTEXITCODE) { throw 'the block model failed' }
foreach ($s in @('On', '21'), @('Off', '22')) {
    dotnet $tool $game life "$work\JukeboxLife.mesh" "$content\Models\JukeboxLife_$($s[0]).vrm" "7b3e91d4-5c2a-4f18-9a6d-3e84c1f700$($s[1])"; if ($LASTEXITCODE) { throw 'the mechanism model failed' } }
& $python make_icon.py "$work\icon.raw" "$content\Icons\Jukebox250_Icon.png"; if ($LASTEXITCODE) { throw 'the icon failed' }
& $python make_definitions.py $content; if ($LASTEXITCODE) { throw 'the definitions failed' }
