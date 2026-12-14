@echo off
rem Build Poe2GearAdvisor.exe with the C# compiler that ships with Windows (.NET Framework 4)
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:Poe2GearAdvisor.exe /resource:..\data\stats.tsv,stats.tsv /resource:..\data\items.tsv,items.tsv /resource:..\data\assassin.json,assassin.json /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Xml.dll Model.cs Items.cs Advisor.cs Trade.cs Updater.cs Settings.cs MainForm.cs Program.cs
pause
