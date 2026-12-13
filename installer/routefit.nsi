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
SetCompressor /SOLID lzma

!include "MUI2.nsh"
!include "x64.nsh"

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
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "RouteFit requires 64-bit Windows 10 or 11."
    Abort
  ${EndIf}
FunctionEnd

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
