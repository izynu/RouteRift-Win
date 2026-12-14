; RouteFit installer (NSIS 3). Builds a real Windows PE installer with
; makensis on any host OS. Installs the app, the service, and the CLI, registers
; the service, and writes an uninstaller. Removes only RouteFit-owned files.
;
; Build:  makensis -DPUBLISH=publish -DVERSION=1.0.0 installer/routefit.nsi

!ifndef VERSION
  !define VERSION "1.0.0"
!endif
!ifndef PUBLISH
  !define PUBLISH "publish"
!endif
!ifndef OUTFILE
  !define OUTFILE "RouteFit-Setup-x64.exe"
!endif
; Path separator for File directives. NSIS on Windows resolves absolute paths
; with backslashes more reliably than forward slashes, so CI overrides this.
!ifndef SEP
  !define SEP "/"
!endif
; PUBLISH must be an absolute path (CI and build script pass one)

Unicode true
Name "RouteFit"
OutFile "${OUTFILE}"
InstallDir "$PROGRAMFILES64\RouteFit"
InstallDirRegKey HKLM "Software\RouteFit" "InstallDir"
RequestExecutionLevel admin
SetCompressor lzma

!include "MUI2.nsh"
!include "LogicLib.nsh"

!define MUI_ABORTWARNING
Var ProgramDataVar

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function .onInit
  ReadEnvStr $ProgramDataVar PROGRAMDATA
FunctionEnd

Section "WireGuard Runtime" SecWireGuard
  ; RouteFit drives the official, signed WireGuard for Windows tooling.
  ; If it is not installed, fetch and install it. The engine also looks for
  ; wireguard.exe in Program Files, so this is a one-time dependency.
  IfFileExists "$PROGRAMFILES64\WireGuard\wireguard.exe" wg_done
  IfFileExists "$PROGRAMFILES32\WireGuard\wireguard.exe" wg_done
    DetailPrint "Installing WireGuard for Windows (required runtime)..."
    InitPluginsDir
    StrCpy $0 "$PLUGINSDIR\wireguard-installer.exe"
    ; Use curl.exe (present on Windows 10 1803+) with a hard timeout so the
    ; installer can never hang on a slow network. curl is not an interactive
    ; shell download, and --max-time bounds it.
    nsExec::ExecToLog 'curl.exe -fsSL --max-time 60 -o "$0" https://download.wireguard.com/windows-client/wireguard-installer.exe'
    Pop $1
    IfFileExists "$0" wg_have
      Goto wg_failed
    wg_have:
      ; The official wireguard-installer.exe is an EXE that accepts /S silently.
      ExecWait '"$0" /S'
      DetailPrint "WireGuard install step completed"
      Goto wg_done
    wg_failed:
      ; Non-fatal: RouteFit still installs; the app locates WireGuard if present
      ; and otherwise guides the user to install it. Never block the install.
      DetailPrint "WireGuard runtime not auto-installed; user will be guided."
  wg_done:
SectionEnd

Section "RouteFit Application" SecApp
  SectionIn RO
  SetOutPath "$INSTDIR"
  File /r "${PUBLISH}${SEP}app${SEP}*"
  SetOutPath "$INSTDIR\service"
  File /r "${PUBLISH}${SEP}service${SEP}*"
  SetOutPath "$INSTDIR\cli"
  File /r "${PUBLISH}${SEP}cli${SEP}*"

  WriteRegStr HKLM "Software\RouteFit" "InstallDir" "$INSTDIR"
  WriteRegStr HKLM "Software\RouteFit" "Version" "${VERSION}"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\RouteFit" "DisplayName" "RouteFit"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\RouteFit" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\RouteFit" "UninstallString" '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\RouteFit" "Publisher" "izynu"

  CreateDirectory "$ProgramDataVar\RouteFit"
  CreateDirectory "$ProgramDataVar\RouteFit\logs"
  CreateDirectory "$ProgramDataVar\RouteFit\state"
  CreateDirectory "$ProgramDataVar\RouteFit\state\keys"

  nsExec::ExecToLog 'sc.exe create RouteFitService binPath= "$INSTDIR\service\RouteFit.Service.exe" start= auto DisplayName= "RouteFit Service"'
  nsExec::ExecToLog 'sc.exe description RouteFitService "Privileged VPN engine for RouteFit."'
  nsExec::ExecToLog 'sc.exe start RouteFitService'

  CreateDirectory "$SMPROGRAMS\RouteFit"
  CreateShortcut "$SMPROGRAMS\RouteFit\RouteFit.lnk" "$INSTDIR\RouteFit.exe"
  CreateShortcut "$SMPROGRAMS\RouteFit\Uninstall.lnk" "$INSTDIR\uninstall.exe"
  CreateShortcut "$DESKTOP\RouteFit.lnk" "$INSTDIR\RouteFit.exe"

  WriteUninstaller "$INSTDIR\uninstall.exe"
SectionEnd

Section "Uninstall"
  nsExec::ExecToLog 'sc.exe stop RouteFitService'
  nsExec::ExecToLog 'sc.exe delete RouteFitService'

  IfFileExists "$PROGRAMFILES64\WireGuard\wireguard.exe" 0 +2
    nsExec::ExecToLog '"$PROGRAMFILES64\WireGuard\wireguard.exe" /uninstalltunnelservice RouteFit'
  IfFileExists "$INSTDIR\wireguard\wireguard.exe" 0 +2
    nsExec::ExecToLog '"$INSTDIR\wireguard\wireguard.exe" /uninstalltunnelservice RouteFit'

  Delete "$SMPROGRAMS\RouteFit\RouteFit.lnk"
  Delete "$SMPROGRAMS\RouteFit\Uninstall.lnk"
  RMDir "$SMPROGRAMS\RouteFit"
  Delete "$DESKTOP\RouteFit.lnk"

  RMDir /r "$INSTDIR"

  DeleteRegKey HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\RouteFit"
  DeleteRegKey HKLM "Software\RouteFit"

  ; Keep saved data by default; the in-app Uninstall button removes it.
  MessageBox MB_YESNO "Also remove saved settings, logs and keys in $ProgramDataVar\RouteFit?" IDNO +2
  RMDir /r "$ProgramDataVar\RouteFit"
SectionEnd
