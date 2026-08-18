; Script de Inno Setup para Descomprimir Inteligente
#define MyAppName "Descomprimir Inteligente"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Descompriir"
#define MyAppExeName "DescomprimirUI.exe"

[Setup]
; Identificador único de la app (generado de forma aleatoria para evitar colisiones)
AppId={{C6D70A88-F84D-4E99-9233-CD560F1EF22D}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
; Configurar directorio de salida y nombre del instalador
OutputDir=.
OutputBaseFilename=DescomprimirUI_Setup
SetupIconFile=
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; Copiar el ejecutable publicado
Source: "DescomprimirUI\bin\Release\net10.0-windows\win-x64\publish\DescomprimirUI.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Tasks: desktopicon; Filename: "{app}\{#MyAppExeName}"

[Run]
Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent; Filename: "{app}\{#MyAppExeName}"
