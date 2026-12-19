#define AppName "InputOne"
#define AppVersion "0.1.1"
#define AppPublisher "InputOne"
#define AppExeName "InputOne.exe"

[Setup]
AppId={{37D11D13-89E1-47C5-A2B1-5694523519D4}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\InputOne
DefaultGroupName=InputOne
UninstallDisplayIcon={app}\{#AppExeName}
ArchitecturesInstallIn64BitMode=x64os
ArchitecturesAllowed=x64os
PrivilegesRequired=admin
WizardStyle=modern
WizardSizePercent=110
SetupIconFile=..\Assets\InputOne.ico
OutputDir=output
OutputBaseFilename=InputOne-Setup
Compression=lzma2/normal
SolidCompression=yes
DisableProgramGroupPage=yes
CloseApplications=yes
RestartApplications=no
Uninstallable=yes
ChangesAssociations=no
ShowLanguageDialog=no

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "vigembus"; Description: "Instalar ViGEmBus (cria o controle Xbox virtual)"; GroupDescription: "Componentes para emulação do DualShock 4:"; Flags: checkedonce
Name: "hidhide"; Description: "Instalar HidHide (evita entradas duplicadas)"; GroupDescription: "Componentes para emulação do DualShock 4:"; Flags: checkedonce
Name: "startup"; Description: "Detectar o DualShock 4 e iniciar o InputOne com o Windows"; GroupDescription: "Opções:"; Flags: checkedonce

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
Source: "drivers\ViGEmBus_1.21.442_x64_x86_arm64.exe"; Flags: dontcopy
Source: "drivers\HidHide_1.5.230_x64.exe"; Flags: dontcopy

[Icons]
Name: "{autoprograms}\InputOne"; Filename: "{app}\{#AppExeName}"
Name: "{autostartup}\InputOne"; Filename: "{app}\{#AppExeName}"; Parameters: "--watch-device"; Tasks: startup

[Run]
Filename: "{tmp}\ViGEmBus_1.21.442_x64_x86_arm64.exe"; Description: "Instalar ViGEmBus"; StatusMsg: "Abrindo o instalador oficial do ViGEmBus..."; Flags: waituntilterminated; Check: WizardIsTaskSelected('vigembus')
Filename: "{tmp}\HidHide_1.5.230_x64.exe"; Description: "Instalar HidHide"; StatusMsg: "Abrindo o instalador oficial do HidHide..."; Flags: waituntilterminated; Check: WizardIsTaskSelected('hidhide')
Filename: "{app}\{#AppExeName}"; Parameters: "--watch-device"; Description: "Iniciar a detecção automática do DualShock 4"; Flags: postinstall nowait skipifsilent runasoriginaluser

[UninstallRun]
Filename: "{app}\{#AppExeName}"; Parameters: "--shutdown"; Flags: runhidden waituntilterminated; RunOnceId: "InputOneShutdown"
Filename: "{app}\{#AppExeName}"; Parameters: "--cleanup-hidhide"; Flags: runhidden waituntilterminated; RunOnceId: "InputOneHidHideCleanup"

[Code]
var
  DriverInfoPage: TOutputMsgMemoWizardPage;

procedure InitializeWizard;
begin
  DriverInfoPage := CreateOutputMsgMemoPage(wpSelectTasks,
    'Como o InputOne prepara o controle',
    'O assistente mostra e instala os componentes selecionados.',
    'A emulação do DualShock 4 usa dois drivers oficiais assinados pela Nefarius:',
    '1. ViGEmBus cria um controle Xbox 360 virtual para jogos compatíveis com XInput.' + #13#10 +
    '2. HidHide esconde o DualShock 4 físico do jogo para impedir comandos duplicados.' + #13#10 + #13#10 +
    'O Windows pedirá autorização de administrador para instalar drivers. Ao abrir o InputOne e conectar o DualShock 4, ele acrescenta apenas a configuração necessária. Se o HidHide informar que está desativado, ative “Enable device hiding” no Configuration Client e reabra o app.' + #13#10 + #13#10 +
    'Se já usa esses drivers, desmarque a instalação correspondente. Sem eles, o diagnóstico funciona, mas a emulação não fica disponível.' + #13#10 + #13#10 +
    'ViGEmBus é um projeto encerrado pelo mantenedor. O InputOne inclui o último pacote oficial usado e não altera seu conteúdo.');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
  begin
    if WizardIsTaskSelected('vigembus') then
      ExtractTemporaryFile('ViGEmBus_1.21.442_x64_x86_arm64.exe');
    if WizardIsTaskSelected('hidhide') then
      ExtractTemporaryFile('HidHide_1.5.230_x64.exe');
  end;
end;
