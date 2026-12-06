Unicode true
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "nsDialogs.nsh"

!define APP "LiveMarkDownEditor RU"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Airatique.LiveMarkDownEditorRU"
!include "markdown-new-menu.nsh"
!include "markdown-default-editor.nsh"
Name "${APP} ${VERSION}"
OutFile "${SETUP_FILE}"
InstallDir "$LOCALAPPDATA\Programs\LiveMarkDownEditor RU"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"
ShowInstDetails nevershow
ShowUninstDetails nevershow
Icon "${APP_ICON}"
UninstallIcon "${APP_ICON}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=1049 "ProductName" "${APP}"
VIAddVersionKey /LANG=1049 "FileDescription" "Установщик редактора Markdown для Windows x64"
VIAddVersionKey /LANG=1049 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1049 "FileVersion" "${VERSION}.0"
VIAddVersionKey /LANG=1049 "LegalCopyright" "LiveMarkDownEditor — 317jamtay317 и участники. Русская редакция — Airatique."

Var ExplorerNewMarkdown
Var ExplorerNewMarkdownCheckbox
Var MarkdownDefaultSettingsRequested
Var MarkdownDefaultEditorCheckbox

!insertmacro MUI_PAGE_WELCOME
Page custom MarkdownIntegrationPage
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Russian"

Function MarkdownIntegrationPage
    nsDialogs::Create 1018
    Pop $0
    ${If} $0 == error
        Abort
    ${EndIf}
    !insertmacro MUI_HEADER_TEXT "Проводник и файлы .md" "Настройте меню «Создать» и выбор редактора по умолчанию."
    ${NSD_CreateCheckbox} 0 0 100% 24u "Добавить «Документ Markdown (.md)» в меню «Создать» Проводника"
    Pop $ExplorerNewMarkdownCheckbox
    ${If} $ExplorerNewMarkdown == 1
        ${NSD_Check} $ExplorerNewMarkdownCheckbox
    ${EndIf}
    ${NSD_OnClick} $ExplorerNewMarkdownCheckbox ExplorerNewMarkdownToggled
    ${NSD_CreateCheckbox} 0 32u 100% 32u "Выбрать LiveMarkDownEditor RU редактором по умолчанию для .md"
    Pop $MarkdownDefaultEditorCheckbox
    ${If} $MarkdownDefaultSettingsRequested == 1
        ${NSD_Check} $MarkdownDefaultEditorCheckbox
    ${EndIf}
    ${NSD_OnClick} $MarkdownDefaultEditorCheckbox MarkdownDefaultEditorToggled
    ${NSD_CreateLabel} 0 68u 100% 52u "Если этот пункт выбран, после завершения установки откроются «Параметры Windows». Выберите «.md», затем «LiveMarkDownEditor RU» и подтвердите выбор."
    Pop $0
    nsDialogs::Show
FunctionEnd

Function ExplorerNewMarkdownToggled
    Pop $0
    ${NSD_GetState} $0 $ExplorerNewMarkdown
FunctionEnd

Function MarkdownDefaultEditorToggled
    Pop $0
    ${NSD_GetState} $0 $MarkdownDefaultSettingsRequested
FunctionEnd

!macro CheckEditorClosed
    System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Local\LiveMarkDownEditor-RU") p.r0'
    ${If} $0 P<> 0
        System::Call 'kernel32::CloseHandle(p r0)'
        MessageBox MB_OK|MB_ICONEXCLAMATION "Закройте LiveMarkDownEditor RU и повторите операцию." /SD IDOK
        SetErrorLevel 2
        Abort
    ${EndIf}
!macroend

Function .onInit
    ${IfNot} ${RunningX64}
        MessageBox MB_OK|MB_ICONEXCLAMATION "Эта сборка предназначена для 64-разрядной Windows." /SD IDOK
        SetErrorLevel 2
        Abort
    ${EndIf}
    !insertmacro CheckEditorClosed
    StrCpy $MarkdownDefaultSettingsRequested 0
    ReadRegDWORD $ExplorerNewMarkdown HKCU "${UNINSTALL_KEY}" "ExplorerNewMarkdown"
    ${If} $ExplorerNewMarkdown != 1
        StrCpy $ExplorerNewMarkdown 0
    ${EndIf}
FunctionEnd

Function .onInstSuccess
    ${If} $MarkdownDefaultSettingsRequested == 1
    ${AndIfNot} ${Silent}
        Call OpenMarkdownDefaultSettings
    ${EndIf}
FunctionEnd

Function un.onInit
    !insertmacro CheckEditorClosed
FunctionEnd

Section
    SetShellVarContext current
    SetOutPath "$INSTDIR"
    File /r "${PAYLOAD}\*"
    WriteUninstaller "$INSTDIR\Uninstall.exe"
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "ExplorerNewMarkdown" $ExplorerNewMarkdown
    ${If} $ExplorerNewMarkdown == 1
        !insertmacro InstallMarkdownNew
    ${Else}
        !insertmacro RemoveMarkdownNew
    ${EndIf}
    !insertmacro RegisterMarkdownEditor
    !insertmacro NotifyMarkdownAssociations
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "${APP}"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\LiveMarkDownEditor-RU.exe"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "Airatique"
    WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
    WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
    CreateShortcut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\LiveMarkDownEditor-RU.exe"
SectionEnd

Section "Uninstall"
    SetShellVarContext current
    ReadRegStr $0 HKCU "${UNINSTALL_KEY}" "InstallLocation"
    ${If} $0 == $INSTDIR
        Delete "$SMPROGRAMS\${APP}.lnk"
        !insertmacro RemoveMarkdownNew
        !insertmacro UnregisterMarkdownEditor
        !insertmacro NotifyMarkdownAssociations
        DeleteRegKey HKCU "${UNINSTALL_KEY}"
    ${EndIf}
    !include "${UNINSTALL_LIST}"
    Delete "$INSTDIR\Uninstall.exe"
    RMDir "$INSTDIR"
SectionEnd
