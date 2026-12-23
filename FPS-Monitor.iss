
#define MyAppName "FPS Monitor"
#define MyAppVersion "1.0"
#define MyAppPublisher "FPS Monitor"
#define MyAppExeName "FpsMonitor.exe"

; Путь к опубликованной программе.
; Проверь, что именно здесь находится FpsMonitor.exe.
#define SourceDir "C:\Users\artem\source\repos\FpsMonitor\FpsMonitor\bin\Release\stable new version"

[Setup]
AppId={{A82D2F51-7C93-4D0A-9E31-6A4D7B5C1201}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}

DefaultDirName={autopf}\FPS Monitor
DefaultGroupName=FPS Monitor

; Страницы мастера установки
DisableWelcomePage=no
DisableDirPage=no
DisableProgramGroupPage=no

; Лицензионное соглашение
LicenseFile=LICENSE.txt

; Фирменное оформление
SetupIconFile=Branding\FPS-Monitor.ico
WizardImageFile=Branding\WizardImage.bmp
WizardSmallImageFile=Branding\WizardSmallImage.bmp
WizardStyle=modern

; Файл установщика
OutputDir=Output
OutputBaseFilename=FPS-Monitor-Setup

; Сжатие
Compression=lzma
SolidCompression=yes

; Права администратора
PrivilegesRequired=admin
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64

; Удаление программы
UninstallDisplayName=FPS Monitor
UninstallDisplayIcon={app}\FpsMonitor.exe

; Дополнительные настройки
SetupLogging=yes
CloseApplications=yes

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"; LicenseFile: "C:\Users\artem\source\repos\FpsMonitor\FpsMonitor\LICENSE.txt"

[Tasks]
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; GroupDescription: "Дополнительные задачи:"; Flags: unchecked

Name: "startmenuicon"; Description: "Создать ярлык в меню Пуск"; GroupDescription: "Дополнительные задачи:"; Flags: checkedonce

[Files]
; Все файлы опубликованной программы
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

; Фирменная иконка
Source: "Branding\FPS-Monitor.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
; Ярлык в меню Пуск
Name: "{group}\FPS Monitor"; Filename: "{app}\FpsMonitor.exe"; WorkingDir: "{app}"; IconFilename: "{app}\FPS-Monitor-InnoSetup.ico"; Tasks: startmenuicon

; Ярлык на рабочем столе
Name: "{autodesktop}\FPS Monitor"; Filename: "{app}\FpsMonitor.exe"; WorkingDir: "{app}"; IconFilename: "{app}\FPS-Monitor-InnoSetup.ico"; Tasks: desktopicon

[Run]
; Запуск программы после установки
Filename: "{app}\FpsMonitor.exe"; Description: "Запустить FPS Monitor"; Flags: postinstall nowait skipifsilent

