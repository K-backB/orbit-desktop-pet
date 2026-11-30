$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $framework 'csc.exe'))) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$compiler = Join-Path $framework 'csc.exe'
$buildDir = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Path $buildDir -Force | Out-Null
$refs = @('System.dll','System.Core.dll','System.Xml.dll','System.Xaml.dll','System.Drawing.dll','System.Windows.Forms.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$refs += @('PresentationCore.dll','PresentationFramework.dll','WindowsBase.dll','UIAutomationClient.dll','UIAutomationTypes.dll') | ForEach-Object { '/reference:' + (Join-Path $framework ('WPF\' + $_)) }
$artGenerator = Join-Path $buildDir 'GenerateArtwork.exe'
$artwork = Join-Path $buildDir 'assets'
& $compiler /nologo /target:exe /optimize+ ('/out:' + $artGenerator) ('/reference:' + (Join-Path $framework 'System.Drawing.dll')) (Join-Path $PSScriptRoot 'GenerateArtwork.cs')
if ($LASTEXITCODE -ne 0) { throw 'Artwork generator compilation failed.' }
& $artGenerator $artwork
if ($LASTEXITCODE -ne 0) { throw 'Artwork generation failed.' }
$sources = @('App.cs','FocusSession.cs','IconLocator.cs','AutoStart.cs','PetDialogue.cs','PetFileDrop.cs','PetRecycle.cs','PetKick.cs','PetFileActions.cs','DesktopDeletionWatcher.cs','PetDeletionReplay.cs','PetWardrobe.cs') | ForEach-Object { Join-Path $PSScriptRoot ($_) }
& $compiler /nologo /target:winexe /optimize+ /platform:anycpu ('/out:' + (Join-Path $buildDir 'OrbitDesktop.exe')) ('/win32icon:' + (Join-Path $artwork 'pet.ico')) ('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest')) @refs @sources
if ($LASTEXITCODE -ne 0) { throw 'Desktop app compilation failed.' }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'OrbitDesktop.exe.config') -Destination $buildDir -Force
& $compiler /nologo /target:exe ('/out:' + (Join-Path $buildDir 'FocusSessionTests.exe')) (Join-Path $PSScriptRoot 'FocusSession.cs') (Join-Path $PSScriptRoot 'FocusSessionTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Clock tests compilation failed.' }
& (Join-Path $buildDir 'FocusSessionTests.exe')
if ($LASTEXITCODE -ne 0) { throw 'Clock tests failed.' }
Write-Output ('Built: ' + (Join-Path $buildDir 'OrbitDesktop.exe'))
