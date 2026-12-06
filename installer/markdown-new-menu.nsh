; Explorer resolves MenuText and ItemName as string resources. publish-ru.ps1
; builds this RT_STRING block (IDs 32000 and 32001) into both NSIS executables.
PEAddResource "${MARKDOWN_MENU_STRINGS}" "#6" "#2001" 0

!define MD_CLASSES "Software\Classes"
!define MD_EXTENSION "${MD_CLASSES}\.md"
!define MD_NEW_KEY "${MD_EXTENSION}\ShellNew"
!define MD_TYPE "Airatique.LiveMarkDownEditorRU.Markdown"
!define MD_TEMPLATE "Assets\ShellNew\Blank.md"

!macro NotifyMarkdownNew
    System::Call 'shell32::SHChangeNotify(i 0x08000000, i 0, p 0, p 0)'
!macroend

; Remove just our values, even if a different application has since edited
; the same ShellNew key. The saved path also covers an update to a new folder.
!macro ClearOwnedMarkdownNew
    ReadRegStr $0 HKCU "${UNINSTALL_KEY}" "MarkdownNewOwnerDir"
    ${If} $0 != ""
        !insertmacro RemoveMatchingMarkdownValue "${MD_NEW_KEY}" "FileName" "$0\${MD_TEMPLATE}"
        !insertmacro RemoveMatchingMarkdownValue "${MD_NEW_KEY}" "MenuText" "@$0\Uninstall.exe,-32000"
        !insertmacro RemoveMatchingMarkdownValue "${MD_NEW_KEY}" "ItemName" "@$0\Uninstall.exe,-32001"
        DeleteRegKey /ifempty HKCU64 "${MD_NEW_KEY}"
        ReadRegDWORD $1 HKCU "${UNINSTALL_KEY}" "MarkdownNewFallback"
        ${If} $1 == 1
        ${OrIf} $1 == 2
            ReadRegStr $2 HKCU64 "${MD_EXTENSION}" ""
            ${If} $2 == "${MD_TYPE}"
                ${If} $1 == 2
                    WriteRegStr HKCU64 "${MD_EXTENSION}" "" ""
                ${Else}
                    DeleteRegValue HKCU64 "${MD_EXTENSION}" ""
                ${EndIf}
            ${EndIf}
        ${EndIf}
        ReadRegDWORD $1 HKCU "${UNINSTALL_KEY}" "MarkdownNewTypeCreated"
        ${If} $1 == 1
            !insertmacro RemoveMatchingMarkdownValue "${MD_CLASSES}\${MD_TYPE}" "" "Документ Markdown"
            DeleteRegKey /ifempty HKCU64 "${MD_CLASSES}\${MD_TYPE}"
        ${EndIf}
        DeleteRegKey /ifempty HKCU64 "${MD_EXTENSION}"
        DeleteRegValue HKCU "${UNINSTALL_KEY}" "MarkdownNewOwnerDir"
        DeleteRegValue HKCU "${UNINSTALL_KEY}" "MarkdownNewFallback"
        DeleteRegValue HKCU "${UNINSTALL_KEY}" "MarkdownNewTypeCreated"
    ${EndIf}
!macroend

!macro RemoveMatchingMarkdownValue key name expected
    ReadRegStr $2 HKCU64 "${key}" "${name}"
    ${If} $2 == "${expected}"
        DeleteRegValue HKCU64 "${key}" "${name}"
    ${EndIf}
!macroend

; $0 is the path under HKCR on entry and a boolean on return. A ShellNew
; template can be binary (Data), an empty string (NullFile), or a handler.
Function MarkdownNewHasTemplate
    Push $1
    Push $2
    StrCpy $1 0
    ${Do}
        ClearErrors
        EnumRegValue $2 HKCR64 "$0" $1
        ${If} ${Errors}
            StrCpy $0 0
            ${ExitDo}
        ${EndIf}
        ${If} $2 == "NullFile"
        ${OrIf} $2 == "FileName"
        ${OrIf} $2 == "Data"
        ${OrIf} $2 == "Command"
        ${OrIf} $2 == "Handler"
            StrCpy $0 1
            ${ExitDo}
        ${EndIf}
        IntOp $1 $1 + 1
    ${Loop}
    Pop $2
    Pop $1
FunctionEnd

!macro AddMarkdownLabel name resource
    ClearErrors
    ReadRegStr $2 HKCR64 ".md\ShellNew" "${name}"
    ${If} ${Errors}
        WriteRegStr HKCU64 "${MD_NEW_KEY}" "${name}" "@$INSTDIR\Uninstall.exe,-${resource}"
    ${EndIf}
!macroend

!macro InstallMarkdownNew
    Push $0
    Push $1
    Push $2
    !insertmacro ClearOwnedMarkdownNew
    ; Explorer needs a registered file type even for a pre-existing template.
    ; Supply a description only if absent. This type defines no open command.
    ReadRegStr $1 HKCR64 ".md" ""
    ${If} $1 == ""
        WriteRegStr HKCU "${UNINSTALL_KEY}" "MarkdownNewOwnerDir" "$INSTDIR"
        ClearErrors
        ReadRegStr $2 HKCU64 "${MD_EXTENSION}" ""
        ${If} ${Errors}
            WriteRegDWORD HKCU "${UNINSTALL_KEY}" "MarkdownNewFallback" 1
        ${Else}
            WriteRegDWORD HKCU "${UNINSTALL_KEY}" "MarkdownNewFallback" 2
        ${EndIf}
        ClearErrors
        ReadRegStr $2 HKCR64 "${MD_TYPE}" ""
        ${If} ${Errors}
            WriteRegStr HKCU64 "${MD_CLASSES}\${MD_TYPE}" "" "Документ Markdown"
            WriteRegDWORD HKCU "${UNINSTALL_KEY}" "MarkdownNewTypeCreated" 1
        ${EndIf}
        StrCpy $1 "${MD_TYPE}"
        WriteRegStr HKCU64 "${MD_EXTENSION}" "" "$1"
    ${EndIf}
    ; Respect both extension-wide and ProgID-specific commands from other apps.
    StrCpy $0 ".md\ShellNew"
    Call MarkdownNewHasTemplate
    ${If} $0 == 0
        StrCpy $0 ".md\$1\ShellNew"
        Call MarkdownNewHasTemplate
        ${If} $0 == 0
            WriteRegStr HKCU "${UNINSTALL_KEY}" "MarkdownNewOwnerDir" "$INSTDIR"
            WriteRegStr HKCU64 "${MD_NEW_KEY}" "FileName" "$INSTDIR\${MD_TEMPLATE}"
            !insertmacro AddMarkdownLabel "MenuText" 32000
            !insertmacro AddMarkdownLabel "ItemName" 32001
        ${EndIf}
    ${EndIf}
    !insertmacro NotifyMarkdownNew
    Pop $2
    Pop $1
    Pop $0
!macroend

!macro RemoveMarkdownNew
    Push $0
    Push $1
    Push $2
    ReadRegStr $0 HKCU "${UNINSTALL_KEY}" "MarkdownNewOwnerDir"
    ${If} $0 != ""
        !insertmacro ClearOwnedMarkdownNew
        !insertmacro NotifyMarkdownNew
    ${EndIf}
    Pop $2
    Pop $1
    Pop $0
!macroend
