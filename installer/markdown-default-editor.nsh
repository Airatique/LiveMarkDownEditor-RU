; The editable document has a separate ProgID from the description-only
; ShellNew type. Registering an open verb must not make it the default.
!define MD_EDITOR_ID "Airatique.LiveMarkDownEditorRU.Document"
!define MD_EDITOR_CLASS "${MD_CLASSES}\${MD_EDITOR_ID}"
!define MD_EDITOR_EXE "LiveMarkDownEditor-RU.exe"
!define MD_EDITOR_APP "${MD_CLASSES}\Applications\${MD_EDITOR_EXE}"
!define MD_APP_KEY "Software\Airatique\LiveMarkDownEditorRU"
!define MD_CAPABILITIES "${MD_APP_KEY}\Capabilities"
!define MD_REGISTERED_APPS "Software\RegisteredApplications"
!searchreplace MD_SETTINGS_APP "${APP}" " " "%20"

; Install and uninstall use the same list. $0 is the quoted command and
; $1 is its icon. Removal compares each current value before deleting it.
!macro MarkdownEditorStrings operation
    !insertmacro ${operation} "${MD_EDITOR_CLASS}" "" "Документ Markdown"
    !insertmacro ${operation} "${MD_EDITOR_CLASS}" "FriendlyTypeName" "@$INSTDIR\Uninstall.exe,-32001"
    !insertmacro ${operation} "${MD_EDITOR_CLASS}\DefaultIcon" "" "$1"
    !insertmacro ${operation} "${MD_EDITOR_CLASS}\Application" "ApplicationName" "${APP}"
    !insertmacro ${operation} "${MD_EDITOR_CLASS}\shell\open\command" "" "$0"
    !insertmacro ${operation} "${MD_EDITOR_APP}" "FriendlyAppName" "${APP}"
    !insertmacro ${operation} "${MD_EDITOR_APP}\shell\open\command" "" "$0"
    !insertmacro ${operation} "${MD_CAPABILITIES}" "ApplicationName" "${APP}"
    !insertmacro ${operation} "${MD_CAPABILITIES}" "ApplicationDescription" "Визуальный редактор документов Markdown"
    !insertmacro ${operation} "${MD_CAPABILITIES}" "ApplicationIcon" "$1"
    !insertmacro ${operation} "${MD_CAPABILITIES}\FileAssociations" ".md" "${MD_EDITOR_ID}"
    !insertmacro ${operation} "${MD_REGISTERED_APPS}" "${APP}" "${MD_CAPABILITIES}"
!macroend

!macro WriteMarkdownEditorString key name value
    WriteRegStr HKCU64 "${key}" "${name}" "${value}"
!macroend

!macro MarkdownEditorPaths
    StrCpy $0 '"$INSTDIR\${MD_EDITOR_EXE}" "%1"'
    StrCpy $1 '"$INSTDIR\${MD_EDITOR_EXE}",0'
!macroend

!macro RegisterMarkdownEditor
    Push $0
    Push $1
    !insertmacro MarkdownEditorPaths
    !insertmacro MarkdownEditorStrings WriteMarkdownEditorString
    WriteRegNone HKCU64 "${MD_EDITOR_CLASS}" "AllowSilentDefaultTakeOver"
    WriteRegNone HKCU64 "${MD_EDITOR_APP}\SupportedTypes" ".md"
    WriteRegNone HKCU64 "${MD_EXTENSION}\OpenWithProgids" "${MD_EDITOR_ID}"
    Pop $1
    Pop $0
!macroend

!macro UnregisterMarkdownEditor
    Push $0
    Push $1
    Push $2
    !insertmacro MarkdownEditorPaths
    !insertmacro MarkdownEditorStrings RemoveMatchingMarkdownValue
    DeleteRegValue HKCU64 "${MD_EXTENSION}\OpenWithProgids" "${MD_EDITOR_ID}"
    DeleteRegKey /ifempty HKCU64 "${MD_EXTENSION}\OpenWithProgids"
    DeleteRegKey /ifempty HKCU64 "${MD_EXTENSION}"
    DeleteRegValue HKCU64 "${MD_EDITOR_APP}\SupportedTypes" ".md"
    DeleteRegKey /ifempty HKCU64 "${MD_EDITOR_APP}\SupportedTypes"
    DeleteRegValue HKCU64 "${MD_EDITOR_CLASS}" "AllowSilentDefaultTakeOver"
    DeleteRegKey /ifempty HKCU64 "${MD_EDITOR_CLASS}\Application"
    DeleteRegKey /ifempty HKCU64 "${MD_EDITOR_CLASS}\DefaultIcon"
    !insertmacro RemoveEmptyMarkdownCommand "${MD_EDITOR_CLASS}"
    !insertmacro RemoveEmptyMarkdownCommand "${MD_EDITOR_APP}"
    DeleteRegKey /ifempty HKCU64 "${MD_CAPABILITIES}\FileAssociations"
    DeleteRegKey /ifempty HKCU64 "${MD_CAPABILITIES}"
    DeleteRegKey /ifempty HKCU64 "${MD_APP_KEY}"
    DeleteRegKey /ifempty HKCU64 "Software\Airatique"
    Pop $2
    Pop $1
    Pop $0
!macroend

!macro RemoveEmptyMarkdownCommand key
    DeleteRegKey /ifempty HKCU64 "${key}\shell\open\command"
    DeleteRegKey /ifempty HKCU64 "${key}\shell\open"
    DeleteRegKey /ifempty HKCU64 "${key}\shell"
    DeleteRegKey /ifempty HKCU64 "${key}"
!macroend

Function OpenMarkdownDefaultSettings
    ; Windows 11 added per-app deep links in the April 2023 updates.
    ReadRegStr $0 HKLM64 "Software\Microsoft\Windows NT\CurrentVersion" "CurrentBuildNumber"
    ReadRegDWORD $1 HKLM64 "Software\Microsoft\Windows NT\CurrentVersion" "UBR"
    ${If} $0 == 22000
        IntCmpU $1 1817 appPage generalPage appPage
    ${ElseIf} $0 == 22621
        IntCmpU $1 1555 appPage generalPage appPage
    ${ElseIf} $0 < 22621
        Goto generalPage
    ${EndIf}
    appPage:
        ClearErrors
        ExecShell "open" "ms-settings:defaultapps?registeredAppUser=${MD_SETTINGS_APP}"
        IfErrors generalPage done
    generalPage:
        ClearErrors
        ExecShell "open" "ms-settings:defaultapps"
        ${If} ${Errors}
            MessageBox MB_OK|MB_ICONINFORMATION "Откройте «Параметры» → «Приложения» → «Приложения по умолчанию», найдите .md и выберите ${APP}."
        ${EndIf}
    done:
FunctionEnd
