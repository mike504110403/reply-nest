@echo off
setlocal
cd /d "%~dp0"
set "compiler=%windir%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist yaml.tmp curl.exe -fLsS https://api.nuget.org/v3-flatcontainer/yamldotnet/16.3.0/yamldotnet.16.3.0.nupkg -o yaml.tmp
powershell.exe -NoProfile -Command "if ((Get-FileHash -LiteralPath yaml.tmp).Hash -ne 'E068BCC1243C46C8BFDFE2F27A026BFFF03CDE7C67D9F37C2CDD70BD24A9DFD4') { exit 1 }" || exit /b 1
tar.exe -xf yaml.tmp --strip-components 2 lib/net47/YamlDotNet.dll || exit /b 1
set "flags=/nologo /codepage:65001 /optimize+ /r:System.Web.Extensions.dll"
set "imports=/r:Microsoft.VisualBasic.dll /r:YamlDotNet.dll"
"%compiler%" %flags% %imports% /out:Tests.exe Tests.cs BulkTests.cs Library.cs Import.cs Trigger.cs || exit /b 1
.\Tests.exe || exit /b 1
"%compiler%" %flags% MakeIcon.cs || exit /b 1
.\MakeIcon.exe || exit /b 1
"%compiler%" %flags% /out:Bench.exe Bench.cs Library.cs || exit /b 1
"%compiler%" %flags% %imports% /platform:x64 /win32icon:ReplyNest.ico /resource:Paused.ico /resource:YamlDotNet.dll /resource:THIRD-PARTY.txt /target:winexe /out:ReplyNest.Editor.exe Desk.cs Events.cs Layout.cs Library.cs Import.cs Bulk.cs Tray.cs Menu.cs Ordering.cs Trigger.cs TriggerDialog.cs || exit /b 1
cargo test --locked || exit /b 1
cargo build --release --locked || exit /b 1
copy /y target\release\ReplyNest.exe ReplyNest.exe >nul || exit /b 1
"%compiler%" %flags% /target:winexe /win32icon:ReplyNest.ico /out:ReplyNest-Setup.exe /resource:ReplyNest.exe /resource:ReplyNest.Editor.exe Setup.cs || exit /b 1
"%compiler%" %flags% /main:SetupTests /out:SetupTests.exe /resource:ReplyNest.exe /resource:ReplyNest.Editor.exe Setup.cs SetupTests.cs || exit /b 1
.\SetupTests.exe || exit /b 1
"%compiler%" %flags% /out:PickerTest.exe PickerTest.cs Library.cs || exit /b 1
"%compiler%" %flags% %imports% /platform:x64 /win32icon:ReplyNest.ico /resource:Paused.ico /main:UiTest /out:UiTest.exe UiTest.cs Desk.cs Events.cs Layout.cs Library.cs Import.cs Bulk.cs Tray.cs Menu.cs Ordering.cs Trigger.cs TriggerDialog.cs || exit /b 1
