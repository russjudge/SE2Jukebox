<# Converts ..\SE1 and ..\WorkingAsIntended.mp3 into ..\Music (Ogg Vorbis + tracks.json). Several minutes the first time.
   .\convert_music.ps1 -Blender "C:\...\blender.exe"   if Blender is somewhere else #>
param([string]$Blender = "$env:ProgramFiles\Blender Foundation\Blender 5.2\blender.exe")
$ErrorActionPreference = 'Stop'
& $Blender -b --factory-startup --python-exit-code 1 --python "$PSScriptRoot\convert_music.py" | Select-String '^MUSIC|Error'
if ($LASTEXITCODE) { throw 'convert_music.py failed' }
