; Installs the background service beside the app, and takes it away again on
; uninstall with no wait. Blocking starts off; the app's switch turns it on.

!macro NSIS_HOOK_PREINSTALL
  ; A reinstall replaces the service's files, so it has to stop first.
  nsExec::Exec 'net stop FocusToolSvc'
!macroend

!macro NSIS_HOOK_POSTINSTALL
  ReadEnvStr $0 PROGRAMDATA
  CreateDirectory "$0\FocusTool"

  ; Enforce mode, but switchable and off until switched on. Browsers are not locked
  ; while the extension is missing, since loading it is a manual step.
  FileOpen $1 "$0\FocusTool\service.json" w
  FileWrite $1 '{"FocusTool":{"Enforcement":{"Mode":"Enforce","Switchable":true,"TerminateProcesses":true,"LockBrowserWithoutExtension":false}}}'
  FileClose $1

  nsExec::Exec 'sc.exe create FocusToolSvc binPath= "\"$INSTDIR\service\FocusTool.Service.exe\"" start= auto obj= LocalSystem DisplayName= "Follow-Through"'
  nsExec::Exec 'sc.exe config FocusToolSvc binPath= "\"$INSTDIR\service\FocusTool.Service.exe\"" start= auto'
  nsExec::Exec 'sc.exe description FocusToolSvc "Follow-Through: keeps your blocking rules in force. Uninstall from Settings > Apps."'
  nsExec::Exec 'sc.exe failure FocusToolSvc reset= 86400 actions= restart/1000/restart/2000/restart/5000'
  nsExec::Exec 'net start FocusToolSvc'
!macroend

!macro NSIS_HOOK_PREUNINSTALL
  nsExec::Exec 'net stop FocusToolSvc'
  nsExec::Exec 'sc.exe delete FocusToolSvc'
  ; Takes every browser policy value the service wrote back off, and nothing else.
  nsExec::Exec '"$INSTDIR\service\FocusTool.Service.exe" --revert-policy'

  ; "Delete the application data" on the uninstall page also removes the rules,
  ; tasks and history kept for the service.
  ${If} $DeleteAppDataCheckboxState = 1
    ReadEnvStr $0 PROGRAMDATA
    RMDir /r "$0\FocusTool"
  ${EndIf}
!macroend
