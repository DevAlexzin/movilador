Unicode true
!include MUI2.nsh
Name "Alex Mobile"
OutFile "AlexMobile-Setup.exe"
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\DevAlexzin\AlexMobile"
SetCompressor /SOLID lzma
BrandingText "DevAlexzin · Alex Mobile 1.5.20"
InstallColors FFFFFF 191A21
InstProgressFlags smooth colored
ShowInstDetails show
!define MUI_ICON "AlexMobile.ico"
!define MUI_UNICON "AlexMobile.ico"
!define MUI_BGCOLOR "191A21"
!define MUI_TEXTCOLOR "FFFFFF"
!define MUI_FINISHPAGE_RUN "$INSTDIR\AlexMobile.exe"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Spanish"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\DevAlexzin.AlexMobile"

Section
 SetOutPath "$INSTDIR"
 File "AlexMobile.exe"
 File "native\LGPL-2.1.txt"
 File "native\GPL-3.0.txt"
 File "native\AVISOS.txt"
 WriteUninstaller "$INSTDIR\Desinstalar.exe"
 CreateShortcut "$DESKTOP\Alex Mobile.lnk" "$INSTDIR\AlexMobile.exe"
 CreateShortcut "$SMPROGRAMS\Alex Mobile.lnk" "$INSTDIR\AlexMobile.exe"
 WriteRegStr HKCU "${KEY}" "DisplayName" "Alex Mobile"
 WriteRegStr HKCU "${KEY}" "DisplayVersion" "1.5.20"
 WriteRegStr HKCU "${KEY}" "Publisher" "DevAlexzin"
 WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\AlexMobile.exe"
 WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Desinstalar.exe"'
SectionEnd

Section "Uninstall"
 Delete "$DESKTOP\Alex Mobile.lnk"
 Delete "$SMPROGRAMS\Alex Mobile.lnk"
 Delete "$INSTDIR\AlexMobile.exe"
 Delete "$INSTDIR\GPL-3.0.txt"
 Delete "$INSTDIR\LGPL-2.1.txt"
 Delete "$INSTDIR\AVISOS.txt"
 Delete "$LOCALAPPDATA\DevAlexzin\AlexMobile\usb-1.5.6\AlexUSB.exe"
 Delete "$LOCALAPPDATA\DevAlexzin\AlexMobile\usb-1.5.6\AlexMedia.dll"
 RMDir "$LOCALAPPDATA\DevAlexzin\AlexMobile\usb-1.5.6"
 Delete "$INSTDIR\Desinstalar.exe"
 RMDir "$INSTDIR"
 DeleteRegKey HKCU "${KEY}"
SectionEnd
