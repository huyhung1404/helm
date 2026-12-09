@echo off
rem Helm Gallery: one shared Avalonia page at a time over fake data, with hot reload (save an .axaml, the page updates).
rem gallery.cmd Flow  opens on the Flow pages only (any group name: Wallet, Vault...).
if "%~1"=="" (
  dotnet run --project "%~dp0..\src\Helm.Gallery" -c Debug
) else (
  dotnet run --project "%~dp0..\src\Helm.Gallery" -c Debug -- --group "%~1"
)
