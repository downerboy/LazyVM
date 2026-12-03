<p align="center"><img src="images/logo.svg" alt="LazyVM logo" width="240"></p>

# LazyVM diagrams

One diagram per thing you do with LazyVM. Each shows the calls in order down the middle, data read on the left and data written on the right. Every diagram is followed by the same information as a numbered list.

## How to read them

- **Blue arrows** are calls, numbered in the order they run.
- **Dashed orange arrows** are data, numbered D1, D2 and so on. An arrow into a call is data read; an arrow out of it is data written.
- Host paths are relative to the LazyVM folder (`HKCU:\SOFTWARE\LazyVM` `Root`), for example `D:\DevVM`. Inside the VM, `D:` is the SQL data disk, `W:` is the Dev Drive and `U:` is the User disk.
- Every command that works on one VM runs inside `Invoke-CommandRun`: it starts with `Initialize-CommandRun`, which builds the VM context and opens the log, and ends with `Complete-CommandRun`, which closes the guest session and the log. A build, maintenance, a rebuild, a restore (`Restore-LazyVMTooling`) and a disk resize (`Resize-LazyVMDisk`) also hold the VM's run lock, `<VM>\Config\Run.lock`, from the start of the run to its end, so only one of them changes a VM at a time; the one holding it records in `Run.json` what is running, its phase and how it ended (`RunState.ps1`). `Remove-LazyVM` holds it too, until the Hyper-V VM is gone and just before the folder that holds it is deleted. A restore, resize or removal you do not confirm leaves `Run.json` as it was. `Stop-LazyVMBuild` asks a running build to stop by writing `<VM>\Config\Run.stop`, which the build checks for between phases, between steps and in `Wait-Until`. `Show-LazyVM`, `Set-LazyVMRoot`, `Convert-LazyVMInstallation`, `New-LazyVM`, `Export-LazyVMTemplate`, `Export-LazyVMRecoveryKey`, `Get-LazyVM`, `Get-LazyVMBuildPhase`, `Get-LazyVMConfigTemplate`, `Get-LazyVMDashboard`, `Get-LazyVMLog`, `Get-LazyVMRecoveryKey`, `Get-LazyVMRemovalPlan`, `Get-LazyVMSecurityFinding`, `Get-LazyVMSetting`, `Get-LazyVMCredential`, `Start-LazyVMMaintenance`, `Stop-LazyVMBuild` and `Test-LazyVM` do not.
- A call that happens only in some cases says so in its box. **Also runs** lists the functions a step calls for its work.

## Contents

- Install: [Install from the repository](#install-from-repo), [Install from a release](#install-from-release), [Uninstall](#uninstall), [Move a machine-wide install to your account](#convert-installation)
- Set up: [Show LazyVM and its commands](#show), [Choose the LazyVM folder](#set-root), [Create a VM profile without building](#new-profile), [Store the guest account](#set-credential)
- Build: [Build a VM](#build), [List the build phases](#build-phases), [Stop a running build](#stop-build)
- Maintain: [Daily maintenance](#maintenance), [Schedule maintenance again](#register-maintenance), [Run maintenance now](#start-maintenance), [Rebuild a VM](#rebuild), [Make a disk bigger](#resize-disk)
- Tooling: [Record tooling now](#tooling-record), [See installed tooling](#tooling-view), [List tooling restore points](#restore-points), [Return to an earlier tooling version](#tooling-revert)
- State: [Capture state](#capture), [Restore state](#restore)
- Templates: [List the config templates](#config-templates), [Save a VM as a config template](#export-template)
- Remove: [List what removing a VM deletes](#removal-plan), [Remove a VM](#remove)
- Check: [List VMs](#status), [See the dashboard data](#dashboard), [Read a VM's log](#log), [View settings](#settings), [Check the license](#license), [See the guest account](#credential-view), [List the recovery keys](#recovery-keys), [Export the recovery passwords](#recovery-key-export), [See the security findings](#security-finding), [Approve a security finding](#security-approve), [Revoke a security finding approval](#security-revoke), [Check a VM end to end](#test)

<a id="install-from-repo"></a>

## Install from the repository

`./Invoke-AnalyzerAndTest.ps1` `&& ./src/Install.ps1 -Path out`

Builds the module, checks it and runs the tests, then installs it for all users only if every check passes. Any failure stops before step 5. Install-FromRepository.cmd runs the same, as administrator.

Called by: `Install-FromRepository.cmd` (asks for administrator rights).

![Install from the repository: call order and data flow](diagrams/install-from-repo.svg)

1. `Invoke-Assemble` (build\Assemble.ps1): merges Public\ and Private\ into one .psm1, then imports it to check the exports
   - Reads D1, module source: src\LazyVM\ (Public\  Private\  Data\, LazyVM.psd1)
   - Writes D2, built module: out\LazyVM\ (<version>\)
2. `Install-BuildTool` (build\Tools.ps1): installs the pinned version when it is missing; other versions are left alone
   - Reads D3, pinned build tools: PowerShell Gallery (PSScriptAnalyzer 1.24.0, Pester 5.7.1)
   - Writes D4, build tools, if they were missing: CurrentUser modules (PSScriptAnalyzer, Pester)
3. `Invoke-Analyze` (build\Analyze.ps1): in a job of its own; any finding stops here
   - Reads D5, code and analyzer rules: Repo (src\  tests\, PSScriptAnalyzerSettings.psd1)
4. `Invoke-Test` (build\Test.ps1): any failure stops here
   - Reads D6, Pester tests: Repo (tests\*.Tests.ps1)
   - Reads D7, built module: out\LazyVM\ (<version>\)
   - Writes D8, test results: out\ (testResults.xml)
5. `Install.ps1 -Path out` (script): only when every check passed: copies the newest built version and unblocks it
   - Reads D9, built module: out\LazyVM\ (<version>\)
   - Writes D10, module, admin-only to change, readable by you: %ProgramFiles%\LazyVM\ (Modules\LazyVM\<version>\)
   - Writes D11, module folder on your PSModulePath: HKCU:\Environment (PSModulePath)

<a id="install-from-release"></a>

## Install from a release

`.\LazyVM\Install.ps1`

As administrator. Copies the module and the app from a downloaded release to %ProgramFiles%\LazyVM, which it locks so only administrators can change it and only you can read it, adds the module to your PSModulePath, replacing an earlier copy of the same version, and unblocks it. Adds the LazyVM Start menu shortcut, in a folder only administrators can change. Removes copies earlier LazyVM 6 builds put in your own folders. Install LazyVM.cmd runs the same, as administrator.

Called by: `Install LazyVM.cmd` (asks for administrator rights, needs PowerShell 7.6).

![Install from a release: call order and data flow](diagrams/install-from-release.svg)

1. `Copy-Item` (Install.ps1): newest version folder beside the script
   - Reads D1, module from the zip: LazyVM\LazyVM\ (<version>\)
   - Writes D2, module, admin-only to change, readable by you: %ProgramFiles%\LazyVM\ (Modules\LazyVM\, <version>\)
   - Writes D3, module folder on your PSModulePath: HKCU:\Environment (PSModulePath)
2. `Unblock-File` (Install.ps1): removes the downloaded-from-the-internet mark, which would stop PowerShell loading the module
   - Writes D4, files PowerShell will load: Modules\LazyVM\ (<version>\  (unblocked))
3. `Install-App` (Install.ps1): copied beside the old app, then swapped in; an app that is running is kept
   - Reads D5, app from the zip: LazyVM\App\ (LazyVMDashboard.exe)
   - Writes D6, app, admin-only to change, readable by you: %ProgramFiles%\LazyVM\ (App\)
4. `Install-StartMenuShortcut` (Install.ps1): only when the app is installed, and the folder is administrators' alone to change; replaces one that is there
   - Writes D7, Start menu shortcut, locked: all-users Start menu (LazyVM.lnk)

<a id="uninstall"></a>

## Uninstall

`.\LazyVM\Install.ps1` `-Uninstall`

As administrator. Lists what goes and what stays, and asks first; -Confirm:$false does not ask, and -WhatIf only lists. Unregisters LazyVM's scheduled tasks on the host, so nothing runs the VMs' nightly maintenance or security scan, and removes the Start menu shortcut, the app and the module. Keeps the Hyper-V VMs, their disks, your LazyVM folder and the stored passwords and recovery keys: run Remove-LazyVM first to remove a VM fully. Follows no junction or link, and names what it cannot remove without stopping the rest. Uninstall LazyVM.cmd runs the same, as administrator.

Called by: `Uninstall LazyVM.cmd` (asks for administrator rights, needs PowerShell 7.6).

![Uninstall: call order and data flow](diagrams/uninstall.svg)

1. `Get-UninstallPlan` (Install.ps1): what goes and what stays, shown before anything is removed; nothing goes unless you confirm
   - Reads D1, LazyVM's tasks on the host: Task Scheduler (LazyVM-Maintain-<VM>, LazyVM-ResumeAfterReboot-<VM>)
   - Reads D2, LazyVM folder, named only: HKCU:\SOFTWARE\LazyVM (Root)
   - Writes D3, the list, and the question: Console (Removes: ..., Keeps: ...)
2. `Unregister-LazyVMHostTask` (Install.ps1): each one listed; one that cannot go is named
   - Writes D4, tasks deleted: Task Scheduler (LazyVM-Maintain-<VM>, LazyVM-ResumeAfterReboot-<VM>)
3. `Remove-InstalledItem` (Install.ps1): a folder is renamed first, so an app that is running is kept whole; nothing that is or holds a link is removed
   - Writes D5, shortcut deleted: all-users Start menu (LazyVM.lnk)
   - Writes D6, app and module deleted: %ProgramFiles%\LazyVM\ (App\, Modules\, the folder itself, once empty)
   - Writes D7, module folder off your PSModulePath: HKCU:\Environment (PSModulePath)

<a id="convert-installation"></a>

## Move a machine-wide install to your account

`Convert-LazyVMInstallation` `-Path <new folder>  (optional)`

Once, after updating from LazyVM 5. Moves C:\LazyVM, its tasks, passwords and registry key to the current user. Each step skips what is already done, so running it again after an interruption carries on; nothing of the old install is removed until every step has succeeded.

![Move a machine-wide install to your account: call order and data flow](diagrams/convert-installation.svg)

1. `Get-RegisteredRoot` (Settings): nothing to move without one
   - Reads D1, machine-wide install: HKLM:\SOFTWARE\LazyVM (Root)
2. `Assert-MigrationTarget` (Migration): before asking: the new folder is not inside the old one, holds nothing else, and no LazyVM task is running
   - Also runs `Test-PathWithin`, `Assert-RootFolderUsable`, `Assert-NoRunningTask`
   - Reads D2, LazyVM tasks: Task Scheduler (LazyVM-*  state)
3. `Invoke-InstallationMigration` (Migration): runs the steps below, logging to Shared\Logs\Migration.log in the new folder
   - Also runs `Start-Log`, `Stop-Log`
   - Writes D3, migration log: <new>\Shared\Logs\ (Migration.log)
4. `Initialize-RootFolder` (Settings, called by Invoke-InstallationMigration): the new folder, open to you and SYSTEM only; again at the end, so everything moved in inherits it
   - Writes D4, folder access: <new> (you + SYSTEM, nothing inherited)
5. `Update-LegacyTask` (Migration, called by Invoke-InstallationMigration): first, so no nightly run starts mid-move: this install's tasks, still as SYSTEM, keep when they run and get an action naming the new folder and loading this module
   - Also runs `Get-HostTaskCommand`, `New-LazyVMTaskAction`, `Register-LazyVMHostTask`
   - Reads D5, tasks run as SYSTEM: Task Scheduler (LazyVM-Maintain-<VM>, LazyVM-ResumeAfterReboot-<VM>)
   - Writes D6, same tasks, as you: Task Scheduler (elevated, signed in or not)
6. `Convert-LegacyCredential` (Migration, called by Invoke-InstallationMigration): decrypts every credential first, so a wrong key changes nothing; then re-encrypts each, reads it back and replaces the file; deletes the key once all are done
   - Also runs `Get-LegacyCredentialKeyPath`, `Read-LegacyCredentialFile`, `Save-ConvertedCredential`
   - Reads D7, old key and credentials: <old> (Shared\Credentials\.lazyvm.key, <VM>\Credentials\*.cred)
   - Writes D8, credentials for you only: <old>\<VM>\Credentials\ (*.cred  (DPAPI), key deleted)
7. `Move-LegacyVMStorage` (Migration, called by Invoke-InstallationMigration): unless the folder stays, or is gone already: Hyper-V storage migration, each location to its own place, the VM keeps running; checks free space for the disks and Hyper-V's folders first
   - Also runs `ConvertTo-NewRootPath`, `Get-VMMoveSize`, `Assert-FreeSpace`
   - Reads D9, VM files: VMs in <old> (configuration, checkpoints, disks)
   - Writes D10, VM files: <new>\<VM>\ (Virtual Machines, Checkpoints, Disks)
8. `Assert-NoVMFileLeft` (Migration, called by Invoke-InstallationMigration): stops before any other file moves if a VM still uses anything in the old folder: a location, a disk, a checkpoint's parent disk
   - Reads D11, disks in use: VMs and checkpoints (attached disks, parent disks)
9. `Dismount-LegacyDvdMedia` (Migration, called by Invoke-InstallationMigration): ejects ISOs attached from the old folder, noting each first
   - Writes D12, ejected ISOs: <new>\Shared\ (Migration.EjectedMedia.json)
   - Writes D13, DVD drives: VMs (ejected)
10. `Move-LegacyFile` (Migration, called by Invoke-InstallationMigration): every other file, one at a time, to the same place; checks free space first when the new folder is on another drive
   - Writes D14, settings, logs, state, ISOs: <new> (Shared\, <VM>\)
11. `Mount-MovedDvdMedia` (Migration, called by Invoke-InstallationMigration): on any run: attaches the noted ISOs again from the new folder, then forgets them
   - Reads D15, ejected ISOs: <new>\Shared\ (Migration.EjectedMedia.json)
   - Writes D16, DVD drives: VMs (ISO from <new>)
12. `Copy-LegacyRegistry` (Migration, called by Invoke-InstallationMigration): the folder, to your registry; any interrupted build, to its VM's folder
   - Also runs `Get-LegacyResumePhase`, `Set-ResumePhase`, `Set-RegisteredRoot`
   - Writes D17, your registry: HKCU:\SOFTWARE\LazyVM (Root = <new>)
   - Writes D18, resume points: <new>\<VM>\Config\ (Resume.json)
13. `Remove-LegacyInstallation` (Migration, called by Invoke-InstallationMigration): last: the old folder once empty, the Program Files copy when you have your own, then the HKLM key
   - Also runs `Test-MachineWideModuleRemovable`
   - Writes D19, old install removed: Machine-wide (<old>  (if empty), Program Files\PowerShell\Modules\LazyVM, Program Files\LazyVM\Legacy\LazyVM, HKLM:\SOFTWARE\LazyVM)

<a id="show"></a>

## Show LazyVM and its commands

`Show-LazyVM` `or just: LazyVM`

What typing LazyVM on its own shows: the installed version, the LazyVM folder and the VMs in it, where the module is installed, and every command with its synopsis. Reads only.

![Show LazyVM and its commands: call order and data flow](diagrams/show.svg)

1. `Resolve-LazyVMRoot` (Settings): the LazyVM folder; says so when none has been chosen yet
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `Get-VMProfileName` (Settings): every VM with a profile in that folder
   - Reads D2, VM profiles: <Root>\ (*\Config\VM.json)
   - Writes D3, version, folder, VMs, module folder: Pipeline (lines of text)
3. `Get-Help` (PowerShell): the synopsis of each exported command
   - Reads D4, comment-based help: Module (each command's .SYNOPSIS)
   - Writes D5, command list: Pipeline (name and synopsis)

<a id="set-root"></a>

## Choose the LazyVM folder

`Set-LazyVMRoot` `-Path D:\DevVM`

Optional. Without it, Build-LazyVM uses %USERPROFILE%\LazyVM. The folder is open to you and SYSTEM only. Nothing in the old folder is moved.

![Choose the LazyVM folder: call order and data flow](diagrams/set-root.svg)

1. `Assert-NoLegacyInstallation` (Settings): stops while a machine-wide install is still there, naming Convert-LazyVMInstallation
   - Also runs `Get-RegisteredRoot`
   - Reads D1, machine-wide install: HKLM:\SOFTWARE\LazyVM (Root, if still there)
2. `Resolve-SettingsRoot` (Settings): checks it is a full local path
3. `Get-RegisteredRoot` (Settings): warns if a different folder was in use
   - Reads D2, previous folder: HKCU:\SOFTWARE\LazyVM (Root)
4. `Assert-RootFolderUsable` (Settings): refuses a folder that holds anything but LazyVM's own files, before asking
5. `Initialize-RootFolder` (Settings): creates the folder, or locks it again: full control for you and SYSTEM only, inherited by everything in it
   - Also runs `New-RootFolderSecurity`, `Get-CurrentUserSid`
   - Writes D3, folder access: D:\DevVM (you + SYSTEM, nothing inherited)
6. `Set-RegisteredRoot` (Settings): records it
   - Writes D4, new folder, read by every later run: HKCU:\SOFTWARE\LazyVM (Root = D:\DevVM)
7. `Initialize-ConfigFolder` (Settings): copies the schema for VS Code autocomplete; returns the folder and its settings file
   - Also runs `Get-ConfigDir`
   - Reads D5, settings schema: Module Data\ (LazyVM.Settings.schema.json)
   - Writes D6, schema copy, empty settings file: D:\DevVM\Shared\Config\ (LazyVM.Settings.schema.json, LazyVM.Settings.json (if new))

<a id="new-profile"></a>

## Create a VM profile without building

`New-LazyVM` `-Name <VM>` `-From <OtherVM> | -ConfigTemplate <Template>  (optional)`

Creates the profile only. Build-LazyVM does this by itself when the profile is missing.

![Create a VM profile without building: call order and data flow](diagrams/new-profile.svg)

1. `Resolve-LazyVMRoot` (Settings): the LazyVM folder; stops if none has been chosen yet
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `New-VMProfile` (Settings): applies -ConfigTemplate's Settings and records its name as CreatedFromTemplate, or copies -From settings except paths, computer name, maintenance time and disk identity; schedules maintenance an hour after the latest existing VM
   - Reads D2, settings and tooling, with -From: <OtherVM>\Config\ (VM.json)
   - Reads D3, config template, with -ConfigTemplate: Config templates (Data\Templates\*.json, Shared\Templates\*.json)
   - Reads D4, shared template: Shared\Config\ (LazyVM.Settings.json)
   - Reads D5, maintenance times in use: *\Config\ (VM.json)
   - Writes D6, new profile: <VM>\Config\ (VM.json, its CreatedFromTemplate  (with -ConfigTemplate))
   - Writes D7, tooling list to build with: <VM>\Config\ (VM.json, its Tooling  (with -From))
3. `Get-LazyVM` (command): returns the new VM as LazyVM.VM

<a id="set-credential"></a>

## Store the guest account

`Set-LazyVMCredential` `-Name <VM>` `-Credential  (optional)` `-Force  (optional)`

Optional before a build: Build-LazyVM generates an account if none is stored. This does not change the password inside an existing VM.

![Store the guest account: call order and data flow](diagrams/set-credential.svg)

1. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Get-GuestCredential` (Credentials): the stored account, if any: asks before replacing it unless -Force
   - Reads D3, guest credential: Credential store (<VM>\Credentials\guest.cred)
3. `Get-Credential` (PowerShell): prompt, if -Credential was not given
   - Reads D4, credential typed in: You (user name, password, (empty = generate one))
4. `Set-StoredGuestCredential` (Credentials): local accounts only; Save-StoredCredential encrypts with the key
   - Writes D5, encrypted credential: Credential store ((DPAPI, this computer; folder: you + SYSTEM), <VM>\Credentials\guest.cred)

<a id="build"></a>

## Build a VM

`Build-LazyVM` `-Name <VM>` `-ConfigTemplate <Template>  (optional)` `-FromPhase 0-8  (optional)` `-UserName <account>  (optional)` `-NoUnattend  (optional)`

Build-LazyVM schedules maintenance, then Invoke-VMBuild runs phases 0 to 8, skipping work already done. Running it again finishes an interrupted build.

![Build a VM: call order and data flow](diagrams/build.svg)

1. `Initialize-BuildTarget` (Settings): stops while a machine-wide install is still there; first run: creates %USERPROFILE%\LazyVM, open to you and SYSTEM only, and the profile, from -ConfigTemplate when given
   - Also runs `Assert-NoLegacyInstallation`, `Get-DefaultRoot`, `Assert-RootFolderUsable`, `Initialize-RootFolder`
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root, if already set)
   - Reads D2, machine-wide install: HKLM:\SOFTWARE\LazyVM (Root, if still there)
   - Reads D3, config template, with -ConfigTemplate: Config templates (Data\Templates\*.json, Shared\Templates\*.json)
   - Writes D4, LazyVM folder, first run: HKCU:\SOFTWARE\LazyVM (Root = %USERPROFILE%\LazyVM)
   - Writes D5, settings file and profile, if new: Settings files (Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json)
2. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D6, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D7, run log: <VM>\Logs\ (<VM>.log  (appended))
3. `Initialize-GuestUserName` (Credentials): with -UserName only: stores that account with a generated password when none is stored; stops, before anything changes, when another account is
   - Also runs `Get-GuestCredential`, `Set-StoredGuestCredential`
   - Writes D8, guest account, if none yet: <VM>\Credentials\ (guest.cred  (encrypted))
4. `Sync-VMProfile` (Settings): fills in any setting VM.json lacks from the shared template
   - Reads D9, shared template: Shared\Config\ (LazyVM.Settings.json)
   - Writes D10, complete profile: <VM>\Config\ (VM.json, VM.Template.json  (first time only))
5. `Register-TrustedHostPath` (Settings): run by you, not a task (Test-Unattended): allows the places outside the LazyVM folder the settings name, such as BackupDir
   - Also runs `Test-Unattended`, `Get-OutsideHostPath`, `Add-TrustedHostPath`
   - Writes D11, places outside the LazyVM folder, allowed for the tasks: HKLM:\SOFTWARE\LazyVM (<your SID>\HostPaths)
6. `Register-RebuildSchedule` (Maintenance): before the phases, so the schedule is in place even if the host restarts; a failure here is logged and the build goes on
   - Also runs `Get-HostTaskCommand`, `Register-LazyVMHostTask`
   - Writes D12, daily maintenance task: Task Scheduler (LazyVM-Maintain-<VM>, daily at MaintenanceTime, as SYSTEM, with -Root, -OwnerSid)
7. `Invoke-VMBuild` (Host): runs the phases from -FromPhase or the resume point, whichever is later; a build asked to stop (Stop-LazyVMBuild) removes the resume task
   - Also runs `Test-VMRunStoppedError`
8. `Get-ResumePhase` (Host, called by Invoke-VMBuild): picks up after a host restart
   - Reads D13, phase to resume at: <VM>\Config\ (Resume.json)
9. `Invoke-BuildPhase` (Host, called by Invoke-VMBuild): runs each phase of Get-BuildPhase in order (steps 10-20); stops before a phase when asked to (Stop-LazyVMBuild); when a phase throws or the build is stopped, deletes the answer-file disc first
   - Also runs `Get-BuildPhase`, `Remove-UnattendSeedDisk`, `Set-VMRunPhase`, `Add-VMRunProblemPhase`, `Assert-VMRunNotStopped`
   - Reads D14, stop request: <VM>\Config\ (Run.stop)
   - Writes D15, run state: <VM>\Config\ (Run.json  (each phase as it starts, and those with problems))
10. `Initialize-InstallationIso` (Host, called by Invoke-BuildPhase): the Windows ISO, before anything changes; opens the download page and stops if there is none
   - Reads D16, Windows ISO: Shared\ISO\  or  Downloads\ (Windows 11 Enterprise, Evaluation ISO)
   - Writes D17, Windows ISO in place: Shared\ISO\ (Win11Ent_Eval.iso, (moved from Downloads))
11. `Repair-HyperVService` and `Test-HostReadiness` (Host, called by Invoke-BuildPhase): phases 0 and 1: the Hyper-V services, then CPU, SLAT, memory and free space
   - Reads D18, host checks: This PC (vmms, vmcompute, CPU, SLAT, RAM, free space)
12. `Enable-HyperVFeature` (Host, called by Invoke-BuildPhase): phase 2; returns RestartPending when the host must restart
   - Writes D19, resume task, only if a restart is needed: Task Scheduler (LazyVM-ResumeAfterReboot-<VM>, as SYSTEM, with -Root)
   - Writes D20, where to resume: <VM>\Config\ (Resume.json  (Phase 3))
13. `Initialize-HostFolder` (Host, called by Invoke-BuildPhase): phase 3
   - Writes D21, folders created if missing: <Root>\ (Shared\ ISO, Installers, Credentials, <VM>\ Disks, Credentials, Backups,, Logs, Checkpoints)
14. `Initialize-SqlServerIso` (Host, called by Invoke-BuildPhase): phase 4: downloads the SQL Server ISO if it is missing
   - Reads D22, SQL Server ISO: download.microsoft.com (SQL Server 2025 ISO, only if missing)
   - Writes D23, SQL Server ISO in place: Shared\Installers\ (SQLServer2025-x64-ENU-EntDev.iso)
15. `Initialize-SqlDataVhd`, `Initialize-DevDriveVhd` and `Initialize-UserDataVhd` (Host, called by Invoke-BuildPhase): phase 5: existing disks are never overwritten
   - Writes D24, data disk, Dev Drive and User disk: <VM>\Disks\ (<VM>-SQL.vhdx  (100 GB), <VM>-DevDrive.vhdx  (250 GB), <VM>-User.vhdx  (20 GB))
16. `Initialize-GuestCredential` (Credentials, called by Invoke-BuildPhase): phase 6, for a VM that does not exist yet, without -NoUnattend: generates the account if there is none
   - Reads D25, guest credential: Credential store (<VM>\Credentials\guest.cred)
   - Writes D26, credential, if new: Credential store (<VM>\Credentials\guest.cred)
17. `New-UnattendSeedDisk` (Host, called by Invoke-BuildPhase): phase 6: the answer file for Setup, in the same cases
   - Writes D27, answer-file disc: <VM>\Disks\ (<VM>-Seed.iso)
18. `New-GuestVM` (Host, called by Invoke-BuildPhase): phase 6: Gen 2, Secure Boot, TPM, dynamic memory
   - Reads D28, install discs: Shared\ISO\  <VM>\Disks\ (Win11Ent_Eval.iso, <VM>-Seed.iso)
   - Writes D29, Windows disk, VM files: <VM>\ (Disks\<VM>-OS.vhdx, Virtual Machines\  (configuration))
   - Writes D30, new VM: VM <VM> (created, not started yet)
19. `Install-GuestSoftware` (Installation, called by Invoke-BuildPhase): phase 7: starts the VM, waits for Setup and deletes the answer-file disc; attaches and prepares D:, W: and U: and puts the personal folders on U:; extends C:; BitLocker; Enhanced Session; removes built-in apps and applies the appearance and Developer Mode; Sysmon; then the tooling list: Visual Studio Installer products, SQL Server, winget packages, official installers; Windows updates, and after their restart waits for the guest to settle (no further restart, automatic sign-in done); puts back the application and Windows settings VM.json records, such as those a config template brings; records the tooling list
   - Also runs `Test-SeedDiskAttached`, `Assert-GuestCredential`, `Start-VMFromInstallMedia`, `Wait-GuestReady`, `Remove-UnattendSeedDisk`, `Add-SqlDataDisk`, `Add-DevDriveDisk`, `Add-UserDataDisk`, `Connect-Guest`, `Expand-GuestSystemDrive`, `Unlock-GuestDataDisk`, `Initialize-GuestSqlDisk`, `Initialize-GuestDevDrive`, `Initialize-GuestUserDisk`, `Protect-GuestPersistentDisk`, `Enable-GuestEnhancedSession`, `Set-GuestCustomization`, `Set-GuestSysmon`, `Set-GuestEventLogging`, `Get-BuildTooling`, `Wait-GuestNetwork`, `Install-ToolingProduct`, `Install-SqlServerIfMissing`, `Install-WingetPackage`, `Install-OfficialInstaller`, `Update-GuestWindows`, `Wait-GuestSettled`, `Restore-GuestRecordedAppSetting`, `Initialize-VMTooling`, `Write-ToolingReinstallReport`
   - Reads D31, tooling list: <VM>\Config\ (VM.json, its Tooling,, or the shared template's)
   - Reads D32, SQL Server media: Shared\Installers\ (SQLServer2025 ISO)
   - Reads D33, updates and packages: Internet (VS bootstrappers, Marketplace,, winget, Windows Update)
   - Writes D34, installed and configured guest: Guest (D: data disk, W: Dev Drive,, U: User disk, BitLocker, Sysmon, appearance, VS + SSMS, extensions, SQL Server 2025, winget apps, Windows updates)
   - Writes D35, tooling list, what needs a manual install: <VM>\ (Config\VM.json, State\reinstall-by-hand.txt)
20. `Complete-GuestConfiguration` (Installation, called by Invoke-BuildPhase): phase 8: 8a the SQL data disk, 8b moves SQL data files onto it, 8c answers Visual Studio's first launch and imports its settings; a step that fails does not stop the others
   - Also runs `Connect-Guest`, `Assert-GuestCredential`, `Invoke-IsolatedStep`, `Add-SqlDataDisk`, `Unlock-GuestDataDisk`, `Initialize-GuestSqlDisk`, `Move-GuestSqlDataFile`, `Restore-GuestVisualStudioSetting`
   - Reads D36, VS settings backup: <VM>\Backups\ (VisualStudio.vssettings)
   - Writes D37, configured guest: Guest (user databases on D:\SQLData, VS settings imported, or pending, for nightly maintenance)
21. `Unregister-ResumeTask` (Host, called by Invoke-VMBuild): unless the host is restarting
   - Writes D38, resume entries removed: Task Scheduler (resume task deleted, Resume.json deleted)
22. `Save-GuestPersistenceBaseline` (Security, called by Build-LazyVM): unless the host is restarting or GuestSecurityScan is off: at the first build, the VM as the build leaves it, which the nightly security scan compares with; at a later one, only an area the baseline lacks, so a change is never made known-good. Approves automatic sign-in once for the VM. A failure is logged and the next scan records what is missing
   - Also runs `Get-GuestPersistenceSnapshot`, `Install-GuestSecurityFindingOpener`, `Get-GuestPersistenceFact`, `New-PersistenceBaseline`, `Update-SecurityBaseline`, `Add-PersistenceBaselineArea`, `Add-DefaultSecurityApproval`
   - Reads D39, places programs start from: Running guest (scheduled tasks, services, Run keys,, startup folders, WMI subscriptions,, local users, Administrators)
   - Writes D40, known-good baseline, under a lock: <VM>\Config\ (SecurityBaseline.json)
23. `Write-RecoveryKeyReminder` (Disks, called by Build-LazyVM): when the build is over: reminds you to export any recovery password not exported yet, with the command
   - Reads D41, stored and exported keys: <VM>\ (Credentials\bitlocker.cred, Config\RecoveryKeyExport.json)
   - Writes D42, reminder: Console and log (one line, with the command)

<a id="build-phases"></a>

## List the build phases

`Get-LazyVMBuildPhase`

Lists the phases Build-LazyVM runs, in order: the number -FromPhase takes, the name, and the goal, which the app shows as a build's progress. Only reads the module's list of phases, so it needs no VM, no LazyVM folder and no administrator rights.

![List the build phases: call order and data flow](diagrams/build-phases.svg)

1. `Get-BuildPhase` (Host): every phase, in order, the same list a build runs
   - Writes D1, phases: Pipeline (LazyVM.BuildPhase: Number, Name, Goal)

<a id="stop-build"></a>

## Stop a running build

`Stop-LazyVMBuild` `-Name <VM>  (optional with one VM)`

Asks the build running now to stop, and returns at once. The build stops at its next safe point: before the next phase or step, or while it waits for the VM or for work in the guest. It cleans up as a failed build does and records itself as Stopped. Work already started in the guest carries on by itself. Stops only a build: with maintenance or a rebuild running, it says so and changes nothing. Never takes the run lock.

![Stop a running build: call order and data flow](diagrams/stop-build.svg)

1. `Resolve-LazyVMRoot` (Settings): the LazyVM folder
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `Read-VMSetting` (Settings): read-only: where the VM's Config folder is
   - Reads D2, settings: Settings files (Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json)
3. `Get-VMRunState` (Common): the run going now; stops, saying so, when none is, or when it is maintenance or a rebuild
   - Reads D3, run: <VM>\Config\ (Run.lock (held or not), Run.json, Run.stop)
4. `Request-VMRunStop` (Common): unless -WhatIf: the stop request, naming the running build by its process and start, so it reaches no later run
   - Also runs `Get-VMRunPath`, `Assert-NoReparsePoint`, `Write-TextFileAtomic`
   - Writes D4, stop request: <VM>\Config\ (Run.stop: ProcessId, Started, Requested)
5. `Get-VMRunState` (Common): the build again, now with StopRequested
   - Writes D5, build: Pipeline (LazyVM.VMRun, StopRequested true)

<a id="maintenance"></a>

## Daily maintenance

`Invoke-LazyVMMaintenance` `-Name <VM>` `-WhatIf  (optional)`

Each night: records hardware changes made in Hyper-V, looks after the disks, records what changed in the guest, backs up the databases, keeps the guest up to date, and acts on the evaluation license only when it is within RebuildThresholdDays (10) of expiry. With -WhatIf, Get-MaintenancePreview says what a run would do and nothing else runs. A VM whose build is still in progress (a resume point is set, or the VM is not there yet) is skipped that night. Returns None, Rearmed or Rebuilt.

Called by: `LazyVM-Maintain-<VM>` (daily at MaintenanceTime, as SYSTEM, with -Root).

![Daily maintenance: call order and data flow](diagrams/maintenance.svg)

1. `Initialize-CommandRun` (Common): builds the VM context, opens the log and records any hardware change made in Hyper-V
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Reads D2, hardware: VM <VM> (processors, memory, disk sizes, switch)
   - Writes D3, run log: <VM>\Logs\ (<VM>.log  (appended))
   - Writes D4, hardware change: <VM>\Config\ (VM.json)
2. `Sync-VMProfile` (Settings): fills in any setting VM.json lacks from the shared template
   - Reads D5, shared template: Shared\Config\ (LazyVM.Settings.json)
   - Writes D6, complete profile: <VM>\Config\ (VM.json, VM.Template.json  (first time only))
3. `Invoke-Maintenance` (Maintenance): steps 4-30 are its calls; while the build is still in progress (a resume point, or no VM yet) it logs that and does nothing that night
   - Also runs `Test-BuildInProgress`, `Get-ResumePhase`
   - Reads D7, build in progress: <VM>\Config\ (Resume.json)
   - Reads D8, does the VM exist: Hyper-V (Get-VM <VM>)
4. `Open-GuestSession` (Guest, called by Invoke-Maintenance): starts the VM if it is off and waits for it, then opens the session
   - Reads D9, guest credential: Credential store (<VM>\Credentials\guest.cred)
   - Writes D10, PowerShell Direct session: VM <VM> (running, reachable)
5. `Invoke-DailyMaintenance` (Maintenance, called by Invoke-Maintenance): steps 6-29 are its calls; a step that fails is logged and the rest still run
6. `Expand-GuestSystemDrive` (Installation, called by Invoke-DailyMaintenance): only when the OS disk has new space: checkpoint, moves the recovery partition to the end and extends C:
   - Writes D11, bigger C:: Running guest (C: over the whole OS disk)
7. `Install-UserDisk` (Disks, called by Invoke-DailyMaintenance): an older VM gets its User disk; what the personal folders hold on C: is copied to it
   - Writes D12, User disk: <VM>\Disks\ (<VM>-User.vhdx  (U:, if missing))
8. `Protect-GuestPersistentDisk` (Disks, called by Invoke-DailyMaintenance): BitLocker on C:, then on each persistent disk that does not have it
   - Writes D13, encrypted disks, recovery passwords: Guest and credential store (C:, D:, W:, U: with auto-unlock, <VM>\Credentials\)
9. `Write-RecoveryKeyReminder` (Disks, called by Invoke-DailyMaintenance): logs any recovery password not exported yet, such as a new disk's, with the command to export it
   - Reads D14, stored and exported keys: <VM>\ (Credentials\bitlocker.cred, Config\RecoveryKeyExport.json)
10. `Backup-UserDisk` (Disks, called by Invoke-DailyMaintenance): one copy of the User disk, still encrypted, made only when its files changed
   - Reads D15, User disk: <VM>\Disks\ (<VM>-User.vhdx)
   - Writes D16, copy: <VM>\Backups\ (<VM>-User.vhdx  (or BackupDir))
11. `Update-ToolingRecord` (Tooling, called by Invoke-DailyMaintenance): takes a checkpoint before adopting a tooling change
   - Reads D17, what is installed: Guest tooling (vswhere + vs_installer export, winget export, Marketplace extensions)
   - Reads D18, last recorded tooling list: <VM>\Config\ (VM.json  Tooling)
   - Writes D19, checkpoint, only on a change: <VM>\Checkpoints\ (checkpoint "Tooling <stamp>", oldest pruned past ToolingCheckpointsToKeep (3))
   - Writes D20, new tooling version, only on a change: <VM>\Config\ (VM.json, History\VM-<stamp>.json)
12. `Update-GuestEnvironmentRecord` (Capture, called by Invoke-DailyMaintenance): environment variables, PATH, hosts entries and mapped drives; then the same for the other records
   - Also runs `Update-GuestFirewallRecord`, `Update-GuestScheduledTaskRecord`, `Update-GuestSqlRecord`, `Update-GuestAppSettingRecord`, `Update-GuestAppSettingFileRecord`
   - Reads D21, guest settings: Running guest (environment, firewall rules, scheduled tasks, SQL logins, settings, Agent jobs, AppSettings registry values, AppSettingFiles files)
   - Writes D22, records, only on a change: <VM>\Config\ (VM.json  GuestEnvironment, GuestFirewallRules,, GuestScheduledTasks, GuestSql, GuestAppSettings,, GuestAppSettingFiles)
   - Writes D23, secret values: Credential store (<VM>\Credentials\)
13. `Backup-GuestUserDatabase` (Capture, called by Invoke-DailyMaintenance): DBCC CHECKDB each user database and, only when it passes, backs it up: one good backup of each
   - Reads D24, databases: SQL Server (online, writable user databases)
   - Writes D25, backups: D:\SQLBackup\ (<database>.bak)
14. `Start-GuestStoreAppUpdate` (Maintenance, called by Invoke-DailyMaintenance): asks the Microsoft Store to check for app updates, as a guest task as SYSTEM
   - Writes D26, update scan: Microsoft Store (UpdateScanMethod)
15. `Set-GuestSysmon` (Installation, called by Invoke-DailyMaintenance): turns Sysmon on and installs it if it is not; applies the configuration again only when LazyVM ships a new one
   - Reads D27, configuration: Module Data\Sysmon\ (sysmonconfig.xml)
   - Writes D28, Sysmon: Running guest (Sysmon feature and service, HKLM:\SOFTWARE\LazyVM  config hash)
16. `Set-GuestEventLogging` (Installation, called by Invoke-DailyMaintenance): puts back what is missing of the event log sizes, audit policy, command-line auditing and script block logging (Microsoft security baseline)
   - Reads D29, logging state: Running guest (event log sizes and modes, auditpol /backup, policy registry values)
   - Writes D30, logging, only on a change: Running guest (event log sizes, overwrite oldest, audit subcategories, command-line auditing, script block logging)
17. `Repair-GuestAutoLogon` (Maintenance, called by Invoke-DailyMaintenance): unattended VMs only: when Windows turned automatic sign-in off or a logon count remains, turns it back on with no limit
   - Reads D31, sign-in state: Running guest (Winlogon AutoAdminLogon, AutoLogonCount, HKLM:\SOFTWARE\LazyVM  Provisioned)
   - Reads D32, guest credential: Credential store (<VM>\Credentials\guest.cred)
   - Writes D33, automatic sign-in: Running guest (LSA secret DefaultPassword, Winlogon AutoAdminLogon = 1, no count)
18. `Update-GuestVisualStudioSetting` (Maintenance, called by Invoke-DailyMaintenance): applies the captured Visual Studio settings while they are pending, once Visual Studio has been opened and is closed
   - Reads D34, settings backup: <VM>\Backups\ (VisualStudio.vssettings)
   - Writes D35, settings applied: Visual Studio (imported settings, pending flag cleared)
19. `Update-GuestWingetPackage` (Maintenance, called by Invoke-DailyMaintenance): winget upgrades, except Visual Studio, SQL Server, pinned packages and running programs
   - Writes D36, upgraded packages: Running guest (new versions; the tooling list is unchanged)
20. `Update-GuestInstallerProduct` (Maintenance, called by Invoke-DailyMaintenance): Visual Studio Installer update command, for each product (Visual Studio, SSMS) nobody is using; a restart it needs goes to Windows updates
   - Writes D37, updated products: Visual Studio Installer (new version; the tooling list is unchanged)
21. `Update-GuestGalleryModule` (Maintenance, called by Invoke-DailyMaintenance): installs the newer version of each PowerShell Gallery module, in Windows PowerShell and PowerShell 7, and removes the version it made old
   - Reads D38, modules: PowerShell Gallery (newer module versions)
   - Writes D39, updated modules: Running guest (new versions beside the old, the version made old removed)
22. `Update-GuestDotnetTool` (Maintenance, called by Invoke-DailyMaintenance): dotnet tool update for each of the guest account's global tools
   - Reads D40, tools: NuGet (newer tool versions)
   - Writes D41, updated tools: Running guest (%USERPROFILE%\.dotnet\tools)
23. `Update-GuestWindows` (Maintenance, called by Invoke-DailyMaintenance): quality and security updates; restarts only when nobody can be disturbed
   - Reads D42, updates: Windows Update (quality and security updates)
   - Writes D43, patched Windows: Running guest (updates installed, restart now or left pending)
24. `Invoke-GuestSecurityScan` (Security, called by Invoke-DailyMaintenance): unless GuestSecurityScan is off: a Defender quick scan, the security settings and the places programs start from, read as SYSTEM; the last against the baseline, recorded for any area it lacks; an item or area it cannot read, and a removed one, is a finding; a 6.6.0 baseline is upgraded by item name; approved findings left out; the rest marked New, Still open or Resolved against the last scan, put in the guest, then kept. Opens the file for new findings of a severity in GuestSecurityScanAlertSeverity. Only reports
   - Also runs `Get-GuestSecurityFact`, `Install-GuestSecurityFindingOpener`, `Get-GuestPersistenceItem`, `Read-SecurityFindingRecord`, `Read-SecurityBaseline`, `Update-LegacyPersistenceBaseline`, `Get-MissingPersistenceBaseline`, `ConvertTo-SecurityFinding`, `ConvertTo-PersistenceFinding`, `Get-UnreadablePersistenceAreaFinding`, `Select-UnapprovedSecurityFinding`, `Compare-SecurityFinding`, `Publish-GuestSecurityFinding`, `Save-SecurityFindingRecord`, `Update-SecurityBaseline`, `Add-PersistenceBaselineArea`, `Remove-EndedSecurityApproval`
   - Reads D44, security facts: Running guest (Defender status and detections, firewall, UAC, BitLocker, SMB 1, RDP, Guest,, LSA, Secure Boot, VBS, AutoRun, paused updates, scheduled tasks, services, Run keys, startup, folders, WMI subscriptions, users, Administrators)
   - Reads D45, last findings: <VM>\Logs\ (SecurityFindings.json)
   - Reads D46, baseline and approvals: <VM>\Config\ (SecurityBaseline.json)
   - Writes D47, findings: <VM>\Logs\ (SecurityFindings.json, <VM>.log  (each finding))
   - Writes D48, baseline, approvals still found: <VM>\Config\ (SecurityBaseline.json)
   - Writes D49, findings file, sign-in opener: Running guest (Public Desktop\LazyVM Findings.html, task LazyVM-SecurityFindings (sign-in, connect, unlock), HKLM:\SOFTWARE\LazyVM  SecurityFindingsAlert)
25. `Get-GuestLicenseStatus` (Maintenance, called by Invoke-DailyMaintenance): days left, rearms left
   - Reads D50, license status: Running guest (SoftwareLicensingProduct, SoftwareLicensingService)
26. `Get-MaintenanceDecision` (Maintenance, called by Invoke-DailyMaintenance): more than the threshold left, or no countdown: none; rearms left: rearm; otherwise: rebuild
   - Reads D51, threshold: VM settings (RebuildThresholdDays = 10)
27. `Test-GuestStateChanged` (Capture, called by Invoke-DailyMaintenance): decision none: has anything only a capture keeps changed since the last capture?
   - Reads D52, fingerprint now: Running guest (certificates, Visual Studio settings)
   - Reads D53, fingerprint then: <VM>\State\ (manifest.json)
28. `Save-GuestState` (Capture, called by Invoke-DailyMaintenance): on a rearm or rebuild, or when the state changed (see Capture state)
   - Reads D54, state to keep: Running guest (VS settings, SQL databases + logins, env, certs, tasks, apps)
   - Writes D55, captured state: <VM>\State\ (Captures\<stamp>\  vs\  windows\, manifest.json, D:\SQLBackup\<database>.bak)
29. `Invoke-GuestRearm` (Maintenance, called by Invoke-DailyMaintenance): decision rearm: slmgr rearm, then a restart
   - Writes D56, rearmed Windows: Running guest (evaluation reset to 90 days, one rearm used)
30. `Stop-GuestGracefully` (Maintenance, called by Invoke-Maintenance): only if the run started the VM, and not before a rebuild
   - Writes D57, VM back off: VM <VM> (off)
31. `Invoke-Rebuild -SkipCapture` (Maintenance): only when no rearms are left or the rearm failed (see Rebuild a VM); without -SkipCapture when there is no VM

<a id="register-maintenance"></a>

## Schedule maintenance again

`Register-LazyVMMaintenance` `-Name <VM>`

Build-LazyVM already does this. Use it after changing MaintenanceTime, or if scheduling failed during a build.

![Schedule maintenance again: call order and data flow](diagrams/register-maintenance.svg)

1. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Register-TrustedHostPath` (Settings): allows the places outside the LazyVM folder the settings name, such as BackupDir, for the task
   - Also runs `Get-OutsideHostPath`, `Add-TrustedHostPath`
   - Writes D3, places outside the LazyVM folder, allowed for the tasks: HKLM:\SOFTWARE\LazyVM (<your SID>\HostPaths)
3. `Register-RebuildSchedule` (Maintenance): refuses without a stored credential or a valid HH:mm MaintenanceTime; the task runs as SYSTEM and names the LazyVM folder
   - Also runs `Assert-GuestCredential`, `Register-LazyVMHostTask`
   - Reads D4, guest credential: Credential store (<VM>\Credentials\guest.cred)
   - Writes D5, daily maintenance task: Task Scheduler (LazyVM-Maintain-<VM>, daily at MaintenanceTime, as SYSTEM,, wake to run,, 6 h limit, 2 retries)

<a id="start-maintenance"></a>

## Run maintenance now

`Start-LazyVMMaintenance` `-Name <VM>  (optional with one VM)`

Starts the VM's maintenance task, so maintenance runs exactly as its nightly run does, and returns at once. Starts nothing while a build, maintenance, rebuild, restore or removal of the VM is running, or when maintenance is not scheduled. Never takes the run lock: the task's run does.

![Run maintenance now: call order and data flow](diagrams/start-maintenance.svg)

1. `Resolve-LazyVMRoot` (Settings): the LazyVM folder
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `Read-VMSetting` (Settings): read-only: the VM's Config folder and its maintenance task's name
   - Reads D2, settings: Settings files (Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json)
3. `Get-VMRunState` (Common): the run going now; stops, saying so, while a build, maintenance or rebuild is running
   - Reads D3, run: <VM>\Config\ (Run.lock (held or not), Run.json, Run.stop)
4. `Get-ScheduledTask` (Task Scheduler): the maintenance task; stops, saying so, when it is not registered or is running already
   - Reads D4, maintenance task: Task Scheduler (LazyVM-Maintain-<VM>, State)
5. `Start-ScheduledTask` (Task Scheduler): unless -WhatIf: starts the task, which runs Invoke-LazyVMMaintenance as SYSTEM
   - Writes D5, maintenance run: Task Scheduler (LazyVM-Maintain-<VM>  (started))
   - Writes D6, start: Pipeline (LazyVM.MaintenanceStart: Name, TaskName, Started)

<a id="rebuild"></a>

## Rebuild a VM

`Invoke-LazyVMRebuild` `-Name <VM>` `-SkipCapture  (optional)` `-NoUnattend  (optional)` `-Force  (optional)`

Capture, retire the old VM, build a new one, restore, verify. The old Windows disk is deleted only after the new VM builds without problems and passes verification. The data disk, Dev Drive and User disk are never touched.

Called by: `Invoke-LazyVMMaintenance` (no rearms left,, or the rearm failed).

![Rebuild a VM: call order and data flow](diagrams/rebuild.svg)

1. `Initialize-CommandRun` (Common): builds the VM context, opens the log and records any hardware change made in Hyper-V
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Sync-VMProfile` (Settings): fills in any setting VM.json lacks from the shared template
   - Reads D3, shared template: Shared\Config\ (LazyVM.Settings.json)
   - Writes D4, complete profile: <VM>\Config\ (VM.json)
3. `Invoke-Rebuild` (Maintenance): steps 4-11 are its calls
4. `Install-UserDisk` (Disks, called by Invoke-Rebuild): only if the VM exists: copies the personal folders to the User disk; nothing is retired if it cannot
   - Writes D5, personal folders: <VM>\Disks\ (<VM>-User.vhdx  (U:))
5. `Save-GuestState` (Capture, called by Invoke-Rebuild): only if the VM exists, without -SkipCapture (see Capture state)
   - Reads D6, state to keep: Running guest (VS settings, SQL databases + logins, env, certs, tasks, apps)
   - Writes D7, captured state: <VM>\State\ (Captures\<stamp>\  vs\  windows\, manifest.json, D:\SQLBackup\<database>.bak)
6. `Get-CaptureManifest` (Capture, called by Invoke-Rebuild): with -SkipCapture: the newest capture instead; stops if there is none
   - Reads D8, last capture: <VM>\State\ (manifest.json)
7. `Invoke-RetireCurrentVM` (Maintenance, called by Invoke-Rebuild): only if the VM exists: shuts down, removes checkpoints and the VM definition; keeps the disks
   - Reads D9, old VM: VM <VM> (old VM, checkpoints)
   - Writes D10, old Windows disk set aside: <VM>\ (Disks\<VM>-OS.retired-<stamp>.vhdx, Virtual Machines.retired-<stamp>\, Disks\<VM>-Seed.iso deleted)
8. `Invoke-BuildPhase -FromPhase 3` (Host, called by Invoke-Rebuild): phases 3 to 8 of Build a VM: folders, media, disks (existing ones are kept), a new VM, installs and configuration
   - Reads D11, tooling list: <VM>\Config\ (VM.json  Tooling)
   - Writes D12, new VM: VM <VM> (new Disks\<VM>-OS.vhdx, old D:, W: and U: attached)
9. `Get-RebuildPersistenceBaseline` (Security, called by Invoke-Rebuild): unless GuestSecurityScan is off: the new VM before the restore, kept in memory; nothing is written yet
   - Also runs `Get-GuestPersistenceSnapshot`, `Install-GuestSecurityFindingOpener`, `Get-GuestPersistenceFact`, `New-PersistenceBaseline`
   - Reads D13, places programs start from: New guest (scheduled tasks, services, Run keys,, startup folders, WMI subscriptions,, local users, Administrators)
10. `Restore-GuestState` (Restore, called by Invoke-Rebuild): when there is a capture: Windows, VS, SQL, app settings; a failed step does not stop the rest (see Restore state)
   - Reads D14, captured state: <VM>\State\ (manifest.json and, captured files)
   - Writes D15, restored state: New guest (state put back)
11. `Test-RebuiltVM` (Maintenance, called by Invoke-Rebuild): VM running and reachable, products, SQL, databases online, D: and W: mounted
   - Reads D16, products expected: <VM>\Config\ (VM.json)
   - Reads D17, databases expected: <VM>\State\ (manifest.json  Databases)
12. `Save-RebuildPersistenceBaseline` (Security, called by Invoke-Rebuild): only when the rebuild passed its check: the new VM's baseline joined to the old one, so a restored item is known only if it was before; a rollback keeps the old one
   - Also runs `Update-SecurityBaseline`, `Join-PersistenceBaseline`
   - Writes D18, known-good baseline, under a lock: <VM>\Config\ (SecurityBaseline.json)
13. `Remove-RetiredVM` (Maintenance, called by Invoke-Rebuild): only when the build had no problems and verification passed; otherwise the old disk is kept and the log says how to roll back
   - Writes D19, disk space reclaimed: <VM>\ (Disks\<VM>-OS.retired-<stamp>.vhdx,, Virtual Machines.retired-<stamp>\, deleted (DeleteRetiredDiskOnSuccess))

<a id="resize-disk"></a>

## Make a disk bigger

`Resize-LazyVMDisk` `-Name <VM>` `-Disk OS | SQL | DevDrive | User` `-SizeGB <GB>` `-WhatIf  (checks and lists)` `-Force  (optional)`

Grows one of the VM's disks and the volume on it. Deletes ALL the VM's checkpoints first, because Hyper-V cannot resize a disk that has them, after listing them and asking. Holds the run lock as a Resize, so maintenance cannot take a checkpoint in the middle of it.

![Make a disk bigger: call order and data flow](diagrams/resize-disk.svg)

1. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Get-DiskResizePlan` (Host): changes nothing; stops if the disk cannot grow, the host lacks room, or a failed C: expansion left its checkpoint
   - Also runs `Get-DiskChain`, `Get-ExpansionCheckpoint`, `Get-SettingsSchema`, `Assert-FreeSpace`
   - Reads D3, the disk and checkpoints: Hyper-V (<VM>'s disks and their size, its checkpoints, the host drive's free space)
3. `Write-DiskResizePlan` (Host): before you confirm: lists each checkpoint, says the VM cannot go back to any of them, and how to export it first
   - Writes D4, what will happen: Log and screen (sizes now and to be, checkpoints to delete)
4. `Remove-VMCheckpointForResize` (Host, called by Invoke-DiskResize): after you confirm; waits until no disk is an .avhdx, up to an hour
   - Also runs `Wait-Until`
   - Writes D5, checkpoints merged: <VM>\Checkpoints\ (every checkpoint deleted, merged into the disks)
5. `Resize-VHD` (Hyper-V, called by Invoke-DiskResize): online when the disk is on SCSI; if it fails, the disk is as it was
   - Writes D6, disk grown: <VM>\Disks\ (<VM>-<disk>.vhdx  (new size))
6. `Save-VMHardware` (Host, called by Invoke-DiskResize): records the new size before the guest step, so it is right even if that fails
   - Writes D7, new size recorded: <VM>\Config\ (VM.json  <disk>SizeGB, History\VM-<stamp>.json)
   - Writes D8, template follows: Shared\Templates\ (<VM>-latest.json)
7. `Open-GuestSession` (Guest, called by Invoke-DiskResize): starts the VM if it is off, and Stop-GuestGracefully shuts it down again at the end
   - Also runs `Stop-GuestGracefully`
8. `Expand-GuestDiskVolume` (Host, called by Invoke-DiskResize): OS disk: as maintenance does it, then checked; a data disk: found by its GPT disk GUID, tried twice, then says how to do it by hand
   - Also runs `Expand-GuestSystemDrive`, `Get-ExpansionCheckpoint`, `Invoke-GuestScript`, `Get-OSDiskPlanScript`, `Get-DataVolumeExpandScript`
   - Writes D9, volume extended: Guest Windows (C:, D:, W: or U: up to the end of its disk)

<a id="tooling-record"></a>

## Record tooling now

`Save-LazyVMTooling` `-Name <VM>`

Does now what maintenance does every day. Get-LazyVMTooling shows the same comparison without recording anything.

![Record tooling now: call order and data flow](diagrams/tooling-record.svg)

1. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Open-GuestSession` (Tooling): starts the VM if it is off, connects with PowerShell Direct
   - Reads D3, guest credential: Credential store (<VM>\Credentials\guest.cred)
   - Writes D4, VM started if it was off: VM <VM> (running)
3. `Update-ToolingRecord` (Tooling): takes the checkpoint before adopting a change
   - Reads D5, what is installed: Guest tooling (vswhere + vs_installer export, winget export, Marketplace extensions)
   - Reads D6, last recorded tooling list: <VM>\Config\ (VM.json)
   - Writes D7, checkpoint, only on a change: <VM>\Checkpoints\ (checkpoint "Tooling <stamp>", oldest pruned past ToolingCheckpointsToKeep (3))
   - Writes D8, new tooling version, only on a change: <VM>\Config\ (VM.json, History\VM-<stamp>.json)
4. `Stop-GuestGracefully` (Maintenance): only if this run started the VM
   - Writes D9, VM back off: VM <VM> (off)

<a id="tooling-view"></a>

## See installed tooling

`Get-LazyVMTooling` `-Name <VM>`

Lists what is installed and what the next maintenance run would record.

![See installed tooling: call order and data flow](diagrams/tooling-view.svg)

1. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Get-GuestToolingReport` (Tooling): opens the guest, takes the inventory and compares it with the recorded list; records nothing
   - Also runs `Open-GuestSession`, `Get-GuestToolingInventory`, `Write-TextFileAtomic`, `Read-VMTooling`, `ConvertTo-ToolingRecord`, `Add-ToolingSource`, `Merge-AwaitingReinstall`, `Compare-ToolingRecord`
   - Reads D3, what is installed: Guest tooling (vswhere + vs_installer export, winget export, Marketplace extensions)
   - Reads D4, last recorded tooling list: <VM>\Config\ (VM.json)
   - Writes D5, raw inventory: <VM>\State\tooling\ (inventory-<stamp>.json)
   - Writes D6, report: Pipeline (LazyVM.Tooling: products, packages,, unmatched extensions, pending changes)

<a id="restore-points"></a>

## List tooling restore points

`Get-LazyVMRestorePoint` `-Name <VM>`

Lists the recorded tooling versions you can return to.

![List tooling restore points: call order and data flow](diagrams/restore-points.svg)

1. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Get-ToolingRestorePoint` (Tooling): one per "Tooling" checkpoint, oldest first, with whether its tooling list is still kept
   - Also runs `Get-ToolingCheckpoint`, `Get-CheckpointStamp`, `Get-ProfileTooling`
   - Reads D3, checkpoints: <VM>\Checkpoints\ ("Tooling <stamp>")
   - Reads D4, tooling lists: <VM>\Config\History\ (VM-<stamp>.json)
   - Writes D5, restore points: Pipeline (LazyVM.RestorePoint: RestorePoint,, Taken, Checkpoint, HasToolingList)

<a id="tooling-revert"></a>

## Return to an earlier tooling version

`Restore-LazyVMTooling` `-Name <VM>` `-RestorePoint yyyyMMdd-HHmmss` `-Force  (optional)`

Returns ALL the VM's disks to that checkpoint, Dev Drive and data disk included. The revert itself can be undone. Holds the run lock as a Restore, so it is refused while a build, maintenance or rebuild of the VM runs.

![Return to an earlier tooling version: call order and data flow](diagrams/tooling-revert.svg)

1. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Invoke-ToolingRevert` (Tooling): steps 3-6 are its calls; stops before changing anything if the checkpoint or its list is missing
   - Also runs `Get-ToolingCheckpoint`, `Get-CheckpointStamp`, `Get-ProfileTooling`, `Get-ToolingStamp`, `Get-VMProfilePath`
   - Reads D3, chosen checkpoint: <VM>\Checkpoints\ ("Tooling <stamp>")
   - Reads D4, that version's list: <VM>\Config\History\ (VM-<stamp>.json)
3. `New-ToolingCheckpoint -SkipPrune` (Tooling, called by Invoke-ToolingRevert): the current state, so the revert can be undone
   - Writes D5, safety checkpoint: <VM>\Checkpoints\ ("Tooling <now> before revert")
4. `Save-ProfileVersion` (Settings, called by Invoke-ToolingRevert): keeps VM.json as it is now under the same date-time
   - Reads D6, current profile: <VM>\Config\ (VM.json)
   - Writes D7, current VM.json kept: <VM>\Config\History\ (VM-<now>.json)
5. `Restore-VMSnapshot` (Hyper-V, called by Invoke-ToolingRevert): after closing the guest session (Remove-GuestSession); starts the VM again if it was running
   - Also runs `Remove-GuestSession`
   - Writes D8, VM returned to that version: VM <VM> (every disk back to <stamp>)
6. `Restore-ProfileTooling` (Settings, called by Invoke-ToolingRevert): puts that version's tooling list back in VM.json
   - Writes D9, tooling list matches the VM: <VM>\Config\ (VM.json  Tooling)

<a id="capture"></a>

## Capture state

`Save-LazyVMState` `-Name <VM>`

Copies to the host what a rebuild must keep and the VM's records do not, into a capture folder of its own; the newest three are kept. Maintenance and rebuilds run the same capture. Environment, firewall rules, scheduled tasks, SQL logins and Agent jobs and application settings are recorded in VM.json every night instead (see Daily maintenance).

![Capture state: call order and data flow](diagrams/capture.svg)

1. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Save-GuestState` (Capture): steps 3-12 are its calls; each area runs isolated (Invoke-IsolatedStep): one that fails is a warning in the manifest and the rest still run
   - Also runs `Invoke-IsolatedStep`, `Get-Stamp`, `New-Folder`
   - Writes D3, capture folder: <VM>\State\Captures\ (<stamp>\)
3. `Open-GuestSession` (Guest, called by Save-GuestState): starts the VM if it is off and waits for it
   - Reads D4, guest credential: Credential store (<VM>\Credentials\guest.cred)
   - Writes D5, PowerShell Direct session: VM <VM> (running, reachable)
4. `Initialize-GuestSqlDisk` (Installation, called by Save-GuestState): finds the data disk's letter, so backups land on it
5. `Get-GuestIdentity` (Capture, called by Save-GuestState): computer name, user, OS build, install date, time zone
   - Reads D6, guest identity: Running guest (Win32_OperatingSystem)
6. `Save-GuestVisualStudioState` (Capture, called by Save-GuestState): Visual Studio settings, NuGet.Config, .gitconfig, snippets and templates; workloads and extensions are in the tooling list
   - Reads D7, Visual Studio files: Running guest (settings per instance, NuGet.Config, .gitconfig, Documents snippets, templates)
   - Writes D8, VS files: <VM>\State\Captures\<stamp>\ (vs\)
   - Writes D9, settings for phase 8 and maintenance: <VM>\Backups\ (VisualStudio.vssettings)
7. `Save-GuestSqlState` (Capture, called by Save-GuestState): backs up every user database to the data disk and checks each backup
   - Reads D10, databases: SQL Server (user databases)
   - Writes D11, backups on the data disk: D:\SQLBackup\ (<database>.bak)
8. `Save-GuestWindowsState` (Capture, called by Save-GuestState): certificates, the private keys protected with a password kept in the credential store
   - Reads D12, certificates: Running guest (certificate stores)
   - Writes D13, Windows archive: <VM>\State\Captures\<stamp>\ (windows\winstate.zip)
   - Writes D14, certificate password: <VM>\Credentials\ (certs.cred)
9. `Save-GuestAppSetting` (Capture, called by Save-GuestState): records the AppSettings keys and AppSettingFiles files in VM.json; nothing goes into the capture itself
   - Reads D15, registry values, files: AppSettings, AppSettingFiles (HKCU\Software\..., %LOCALAPPDATA%\...)
   - Writes D16, application settings: <VM>\Config\ (VM.json  GuestAppSettings,, GuestAppSettingFiles)
   - Writes D17, secret values: Credential store (<VM>\Credentials\)
10. `Get-GuestStateFingerprint` (Capture, called by Save-GuestState): certificate thumbprints and the Visual Studio settings hash, which nightly maintenance compares
   - Reads D18, fingerprint: Running guest (certificates, VS settings)
11. `Write-TextFileAtomic` (Common, called by Save-GuestState): the manifest, in the capture folder and as the newest capture, which restore reads
   - Also runs `Get-CaptureManifestPath`
   - Writes D19, manifest: <VM>\State\ (Captures\<stamp>\manifest.json, manifest.json)
12. `Remove-OldCapture` (Capture, called by Save-GuestState): keeps the newest 3 capture folders
   - Writes D20, older captures deleted: <VM>\State\Captures\ (all but the newest 3)

<a id="restore"></a>

## Restore state

`Restore-LazyVMState` `-Name <VM>`

Puts the newest capture and the VM's records back into the VM. A rebuild runs the same restore.

![Restore state: call order and data flow](diagrams/restore.svg)

1. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Restore-GuestState` (Restore): steps 3-9 are its calls; each area runs isolated (Invoke-IsolatedStep), so a failed one does not stop the rest
   - Also runs `Invoke-IsolatedStep`, `Get-CaptureManifestPath`
3. `Get-CaptureManifest` (Capture, called by Restore-GuestState): none: nothing to restore, and that is not a failure
   - Reads D3, what was captured: <VM>\State\ (manifest.json)
4. `Open-GuestSession` (Guest, called by Restore-GuestState): starts the VM if it is off and waits for it
   - Reads D4, guest credential: Credential store (<VM>\Credentials\guest.cred)
   - Writes D5, PowerShell Direct session: VM <VM> (running, reachable)
5. `Initialize-GuestSqlDisk` (Installation, called by Restore-GuestState): finds the data disk's letter
6. `Restore-GuestWindowsState` (Restore, called by Restore-GuestState): 10a: environment, firewall rules and scheduled tasks from VM.json; certificates from the archive
   - Reads D6, records: <VM>\Config\ (VM.json  GuestEnvironment,, GuestFirewallRules, GuestScheduledTasks)
   - Reads D7, Windows archive: <VM>\State\Captures\<stamp>\ (windows\winstate.zip)
   - Reads D8, secrets, certificate password: Credential store (<VM>\Credentials\)
   - Writes D9, Windows restored: New guest (environment, firewall rules, scheduled tasks, certificates)
7. `Restore-GuestVisualStudioState` (Restore, called by Restore-GuestState): 10b: Visual Studio files
   - Reads D10, VS files: <VM>\State\Captures\<stamp>\ (vs\)
   - Writes D11, VS files restored: New guest (NuGet.Config, .gitconfig, snippets, templates)
8. `Restore-GuestSqlState` (Restore, called by Restore-GuestState): 10c: instance settings, logins with their SIDs, databases (attached from D:, or from their backups), then Agent jobs
   - Reads D12, SQL records: <VM>\Config\ (VM.json  GuestSql)
   - Reads D13, database files and backups: D: data disk (D:\SQLData\, D:\SQLBackup\<database>.bak)
   - Writes D14, SQL restored: SQL Server (settings, logins, databases, Agent jobs, operators, alerts)
9. `Restore-GuestAppSetting` (Restore, called by Restore-GuestState): 10e: the application settings and files VM.json records
   - Reads D15, app settings: <VM>\Config\ (VM.json  GuestAppSettings,, GuestAppSettingFiles)
   - Reads D16, secret values: Credential store (<VM>\Credentials\)
   - Writes D17, app settings restored: New guest (registry values, files written)
10. `Restore-GuestVisualStudioSetting` (Installation): imports the Visual Studio settings; when it cannot, nightly maintenance does
   - Reads D18, VS settings backup: <VM>\Backups\ (VisualStudio.vssettings)
   - Writes D19, VS settings: Visual Studio (imported, or pending)

<a id="config-templates"></a>

## List the config templates

`Get-LazyVMConfigTemplate`

Lists the config templates a new VM can be created from: the built-in ones and your own, each name once, as a build would use it. A file that cannot be read, or a name several of yours share, is left out with a warning. Only reads, so no administrator rights are needed.

![List the config templates: call order and data flow](diagrams/config-templates.svg)

1. `Get-RegisteredRoot` (Settings): the LazyVM folder, if one is chosen yet
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `Get-VMTemplate` (Settings): every template file, built-in first; a file that cannot be read keeps its problem, which becomes a warning
   - Also runs `Read-VMTemplateFile`
   - Reads D2, config templates: Templates (<module>\Data\Templates\*.json, Shared\Templates\*.json)
3. `Select-VMTemplateName` (Settings): the names of the usable ones, sorted, each once
4. `Select-NamedVMTemplate` (Settings): for each name, yours over a built-in one; a name several of yours share becomes a warning
   - Writes D3, templates: Pipeline (LazyVM.ConfigTemplate: Name, BuiltIn, Automatic, Path)

<a id="export-template"></a>

## Save a VM as a config template

`Export-LazyVMTemplate` `-Name <VM>` `-TemplateName <Template>  (optional)`

Saves a VM's settings and tooling list as a config template that new VMs can start from with -ConfigTemplate. The template is named after the VM unless -TemplateName says otherwise, and never replaces an existing one.

![Save a VM as a config template: call order and data flow](diagrams/export-template.svg)

1. `Resolve-LazyVMRoot` (Settings): the LazyVM folder
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `Resolve-VMSelection` (Settings): the VM named, or the only one there is
   - Reads D2, VM profiles: <Root>\ (*\Config\VM.json)
3. `Assert-TemplateNameAvailable` (Settings): stops unless the name is valid and no template, built-in or yours, has it
   - Reads D3, existing templates: Config templates (Data\Templates\*.json, Shared\Templates\*.json)
4. `Use-RunRoot` (Common): the write below is checked for reparse points in the LazyVM folder
5. `Export-VMTemplate` (Settings, called by Use-RunRoot): the VM's settings and tooling list, without the ones each VM has its own of
   - Reads D4, VM configuration: <VM>\Config\ (VM.json)
   - Writes D5, config template: Shared\Templates\ (<Template>.json)
   - Writes D6, the new file: Pipeline (FileInfo)

<a id="removal-plan"></a>

## List what removing a VM deletes

`Get-LazyVMRemovalPlan` `-Name <VM>`

What Remove-LazyVM would delete, with sizes, what it would keep and why, and the disks with your own work that go too, as one object. Only reads, and writes nothing, not even the log.

![List what removing a VM deletes: call order and data flow](diagrams/removal-plan.svg)

1. `Resolve-LazyVMRoot` (Settings): the LazyVM folder
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `Read-VMSetting` (Settings): read-only: the VM's settings, and in Get-VMRemovalPreview every other VM's, so nothing they use is listed
   - Reads D2, settings: Settings files (Shared\Config\LazyVM.Settings.json, *\Config\VM.json)
3. `Get-VMRemovalPreview` (Maintenance): what Remove-LazyVM deletes and keeps, as it decides it, with each item's size
   - Also runs `Get-VMProfileName`, `Get-DiskChain`, `Get-PathSize`
   - Reads D3, disks and checkpoints: Hyper-V (disks of <VM>, disks of other VMs)
   - Reads D4, tasks: Task Scheduler (LazyVM-Maintain-<VM>, LazyVM-ResumeAfterReboot-<VM>)
   - Reads D5, files and sizes: VM folder (<VM>\ and anything a setting put elsewhere)
4. `Get-VMRemovalPlan` (Maintenance, called by Get-VMRemovalPreview): decides what goes and what is kept, and why; stops when the VM folder holds something another VM uses
   - Also runs `Assert-VMRootFolder`, `Get-VMOwnedPath`, `Get-ParentFolder`
   - Writes D6, removal plan: Pipeline (LazyVM.RemovalPlan: HyperVState,, CheckpointCount, Tasks, Items, Total,, Kept, WorkDisks)

<a id="remove"></a>

## Remove a VM

`Remove-LazyVM` `-Name <VM>` `-WhatIf  (lists everything)` `-Force  (optional)`

Deletes the VM and everything created for it, Dev Drive and User disk included. Anything another VM also uses is kept and listed with the reason. Refused while a build, maintenance, rebuild or restore of the VM runs.

![Remove a VM: call order and data flow](diagrams/remove.svg)

1. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Get-VMRemovalContext` (Maintenance): Get-VMRemovalPlan decides what to delete and keep; lists it with sizes, as Get-LazyVMRemovalPlan returns it
   - Also runs `Get-VMRemovalPreview`
   - Reads D3, other VMs' paths: *\Config\ (other VMs' VM.json)
   - Reads D4, attached disks: Hyper-V (disks of <VM>, disks of other VMs)
   - Writes D5, removal list: Log and screen (what will be deleted, what is kept, and why)
3. `Invoke-VMRemoval` (Maintenance): after you confirm; stops at the VM if it cannot be removed
   - Writes D6, tasks deleted: Task Scheduler (LazyVM-Maintain-<VM>, LazyVM-ResumeAfterReboot-<VM>)
   - Writes D7, VM deleted: Hyper-V (VM <VM> turned off, removed)
4. `Exit-VMRun` (Common, called by Invoke-VMRemoval): lets go of the run lock before the Config folder that holds it is deleted; the removal leaves no run record
   - Also runs `Undo-VMRunRecord`
   - Writes D8, run lock freed: <VM>\Config\ (Run.lock, Run.json  (as it was before))
5. `Remove-PathWithRetry` (Maintenance, called by Invoke-VMRemoval): what is outside the VM folder first, then the folder; the log goes last, after Stop-Log closes it
   - Also runs `Stop-Log`
   - Writes D9, files deleted: Files outside the VM folder (disks, state or backups that a setting put elsewhere; anything another VM uses is kept)
   - Writes D10, VM folder deleted: VM folder (<VM>\ and everything in it: Config, Disks, Checkpoints, State, Backups, Credentials, Logs, Virtual Machines; the log last)
6. `Get-UserTemplatePath` (Settings, called by Invoke-VMRemoval): the VM's <VM>-latest config template is kept; the last line says where it is
   - Also runs `Get-AutomaticTemplateName`
   - Reads D11, kept template: Shared\Templates\ (<VM>-latest.json  (kept))
   - Writes D12, where it is: Information (the template's path)

<a id="status"></a>

## List VMs

`Get-LazyVM` `-Name  (wildcards, default *)`

Lists the VMs in the LazyVM folder with their state and maintenance. No administrator rights needed.

![List VMs: call order and data flow](diagrams/status.svg)

1. `Resolve-LazyVMRoot` (Settings): the LazyVM folder
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `Get-VMProfileName` (Settings): every VM with a profile, matching -Name
   - Also runs `Get-VMProfilePath`
   - Reads D2, profiles: *\Config\ (VM.json)
3. `Read-VMSetting` (Settings): per VM
   - Reads D3, MaintenanceTime, settings errors: Settings files (Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json)
4. `Get-VM` (Hyper-V): per VM
   - Reads D4, state: Hyper-V (VM state)
5. `Get-ScheduledTask` (ScheduledTasks): per VM
   - Also runs `Get-MaintenanceTaskName`
   - Reads D5, task registered?: Task Scheduler (LazyVM-Maintain-<VM>)
   - Writes D6, VM list: Pipeline (LazyVM.VM per VM)

<a id="dashboard"></a>

## See the dashboard data

`Get-LazyVMDashboard` `-Name  (wildcards, default *)`

Lists every VM with what the dashboard shows: Get-LazyVM's list, and each VM's disks, memory, last maintenance, open findings, templates, the build, maintenance, rebuild, restore or removal going now with the latest build, and how many recovery keys are not exported yet. Only reads; never a recovery password. No administrator rights needed.

![See the dashboard data: call order and data flow](diagrams/dashboard.svg)

1. `Resolve-LazyVMRoot` (Settings): the LazyVM folder
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `Get-LazyVM` (command): every VM matching -Name, with its state and maintenance task (see List VMs)
   - Reads D2, profiles, state, task: Get-LazyVM (<VM>\Config\VM.json, Hyper-V, Task Scheduler)
3. `New-DashboardEntry` (Dashboard): per VM; a part it cannot read goes in Problems
4. `Get-VM` (Hyper-V, called by New-DashboardEntry): built VMs only: when created, memory in use and the most it can use
   - Reads D3, created, memory: Hyper-V (CreationTime, MemoryAssigned, DynamicMemoryEnabled, MemoryMaximum, MemoryStartup)
5. `Get-VMDiskUsage` (Dashboard, called by New-DashboardEntry): built VMs only: each disk, with its checkpoint files (Get-VMHardDiskDrive, Get-VHD)
   - Reads D4, disks: Hyper-V (attached disks, file and maximum sizes)
6. `Read-VMSetting` (Settings, called by New-DashboardEntry): read-only; when the settings are OK; gives the config template the profile was created from
   - Reads D5, settings: Settings files (Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, its CreatedFromTemplate)
7. `Get-MaintenanceRunSummary` (Dashboard, called by New-DashboardEntry): when the task is registered: last run and result (Get-ScheduledTaskInfo)
   - Reads D6, last run: Task Scheduler (LazyVM-Maintain-<VM>)
8. `Get-SecurityFindingSummary` (Dashboard, called by New-DashboardEntry): last scan, and findings neither approved nor resolved
   - Also runs `Read-SecurityFindingRecord`, `Read-SecurityBaseline`, `Select-UnapprovedSecurityFinding`
   - Reads D7, last findings: <VM>\Logs\ (SecurityFindings.json)
   - Reads D8, approvals: <VM>\Config\ (SecurityBaseline.json)
9. `Get-VMRunState` (Common, called by New-DashboardEntry): twice: the latest run, then the latest build; a run is Running while its lock is held, and EndedUnexpectedly when recorded as running with its lock free
   - Also runs `Get-VMRunPath`, `Test-VMRunLockHeld`, `Read-VMRunDocument`
   - Reads D9, run lock and state: <VM>\Config\ (Run.lock  (opened for a moment, never created), Run.json)
10. `Get-RecoveryKeySummary` (Dashboard, called by New-DashboardEntry): how many recovery keys are stored and not exported yet, and when they last were; counts only, never a password
   - Also runs `Get-RecoveryKeyStatus`, `Read-RecoveryKeyExportRecord`
   - Reads D10, recovery keys: <VM>\Credentials\ (bitlocker.cred  (key IDs counted))
   - Reads D11, last export: <VM>\Config\ (RecoveryKeyExport.json)
11. `Get-VMTemplateSummary` (Dashboard, called by New-DashboardEntry): the configuration first built from, and the green template
   - Also runs `Get-VMAsBuiltProfilePath`, `Get-AutomaticTemplateName`, `Get-UserTemplatePath`
   - Reads D12, templates: Templates (<VM>\Config\VM.Template.json, Shared\Templates\<VM>-latest.json)
   - Writes D13, dashboard rows: Pipeline (LazyVM.Dashboard per VM)

<a id="log"></a>

## Read a VM's log

`Get-LazyVMLog` `-Name <VM>  (optional with one VM)` `-Tail <count>  (optional)`

Reads the VM's log as entries: time, level (Info, OK, Warning, Error or Phase) and message. Only reads, without locking the log, so it works while a build is writing it. No administrator rights needed.

![Read a VM's log: call order and data flow](diagrams/log.svg)

1. `Resolve-LazyVMRoot` (Settings): the LazyVM folder
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `Read-VMSetting` (Settings): read-only: where the VM's log is
   - Reads D2, settings: Settings files (Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json)
3. `Assert-NoReparsePoint` (Common): stops if the log or a folder above it is a link, as the logger does
4. `Read-LogLine` (Logging): the lines, read without locking the file; none when there is no log yet
   - Reads D3, log: <VM>\Logs\ (<VM>.log)
5. `ConvertFrom-LogLine` (Logging): one entry per line written; a phase's two lines and a message's later lines join their entry
   - Also runs `New-LogEntry`
   - Writes D4, entries: Pipeline (LazyVM.LogEntry: Time, Level, Message, only the newest with -Tail)

<a id="settings"></a>

## View settings

`Get-LazyVMSetting` `-Name <VM>` `-Setting  (wildcards)`

Every setting as the VM uses it, where the value came from, and what it does. No administrator rights needed.

![View settings: call order and data flow](diagrams/settings.svg)

1. `Resolve-LazyVMRoot` (Settings): the LazyVM folder
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `Read-VMSetting` (Settings): defaults, then host file, then VM profile; later wins
   - Reads D2, defaults: Module Data\ (LazyVM.Settings.schema.json)
   - Reads D3, your values: Settings files (Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json)
3. `Get-SettingDescription` (Settings): per setting, from the schema
   - Also runs `Get-SettingsSchema`
   - Writes D4, effective settings: Pipeline (LazyVM.Setting: Value,, Source, Description)

<a id="license"></a>

## Check the license

`Get-LazyVMLicense` `-Name <VM>`

Evaluation days and rearms left, the last capture, and what the next maintenance run will do. Starts the VM if it is off.

![Check the license: call order and data flow](diagrams/license.svg)

1. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Get-LicenseReport` (Maintenance): steps 3-6 are its calls
3. `Open-GuestSession` (Guest, called by Get-LicenseReport): starts the VM if it is off and waits for it
   - Reads D3, guest credential: Credential store (<VM>\Credentials\guest.cred)
   - Writes D4, PowerShell Direct session: VM <VM> (running, reachable)
4. `Get-GuestLicenseStatus` (Maintenance, called by Get-LicenseReport): days left, rearms left
   - Reads D5, license status: Running guest (SoftwareLicensingProduct)
5. `Get-CaptureManifest` (Capture, called by Get-LicenseReport): when the last capture was taken, and its databases
   - Reads D6, last capture, databases: <VM>\State\ (manifest.json)
6. `Get-MaintenanceDecision` (Maintenance, called by Get-LicenseReport): none, rearm or rebuild
   - Writes D7, license report: Pipeline (LazyVM.License: days, rearms,, last capture, next action)

<a id="credential-view"></a>

## See the guest account

`Get-LazyVMCredential` `-Name <VM>` `-AsPlainText | -ToClipboard | -RecoveryPassword  (optional)`

Returns the account LazyVM uses inside the VM. -AsPlainText shows the password; -ToClipboard puts it on the clipboard, out of clipboard history; -RecoveryPassword lists the BitLocker recovery passwords instead.

![See the guest account: call order and data flow](diagrams/credential-view.svg)

1. `Read-VMSetting` (Settings): finds the key and the credential files
   - Also runs `Resolve-LazyVMRoot`
   - Reads D1, settings: Settings files (Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json)
2. `Get-StoredCredential` (Credentials): decrypts with the key
   - Reads D2, guest credential: Credential store (<VM>\Credentials\guest.cred)
   - Writes D3, credential: Pipeline (PSCredential, or user name, and password as text)
3. `Get-StoredRecoveryKey` (Disks): with -RecoveryPassword, instead: every disk's BitLocker recovery password
   - Also runs `Get-NoRecoveryKeyMessage`
   - Reads D4, recovery passwords: Credential store (<VM>\Credentials\bitlocker.cred)
   - Writes D5, recovery passwords: Pipeline (Disk, DiskGuid, KeyId,, Recorded, RecoveryPassword)
4. `Set-ClipboardSecret` (Credentials): with -ToClipboard: the password, kept out of clipboard history and sync
   - Writes D6, password: Clipboard (not in history or sync)

<a id="recovery-keys"></a>

## List the recovery keys

`Get-LazyVMRecoveryKey` `-Name <VM>  (optional while there is only one)`

Lists each BitLocker recovery key LazyVM stores for the VM: its disk, disk GUID, key ID and date, and whether the last export held it. Never the passwords. Only reads.

![List the recovery keys: call order and data flow](diagrams/recovery-keys.svg)

1. `Resolve-LazyVMRoot` (Settings): the LazyVM folder
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `Read-VMSetting` (Settings): the VM's settings, read only
   - Reads D2, settings: Settings files (Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json)
3. `Get-RecoveryKeyStatus` (Disks): each stored key, and whether the last export held it, as the reminders count it; its password is dropped
   - Also runs `ConvertTo-RecoveryKeyDate`, `Select-UnexportedRecoveryKey`, `Get-RecoveryKeyStamp`
4. `Get-StoredRecoveryKey` (Disks, called by Get-RecoveryKeyStatus): every disk's key ID and date; nothing when none is stored
   - Reads D3, recovery keys: Credential store (<VM>\Credentials\bitlocker.cred)
5. `Read-RecoveryKeyExportRecord` (Disks, called by Get-RecoveryKeyStatus): which keys the last export held; none when there is no record or it cannot be read
   - Reads D4, export record: <VM>\Config\ (RecoveryKeyExport.json)
   - Writes D5, the keys: Pipeline (LazyVM.RecoveryKey per disk, no password)

<a id="recovery-key-export"></a>

## Export the recovery passwords

`Export-LazyVMRecoveryKey` `-Name <VM, wildcards>  (optional, default *)` `-Path <file>` `-Force  (optional)`

Writes the BitLocker recovery passwords of the VM, or of every VM, to a file you keep offline, and records which keys it held so the reminders stop. Never writes over a file without -Force; warns about a file inside the LazyVM folder or in OneDrive.

![Export the recovery passwords: call order and data flow](diagrams/recovery-key-export.svg)

1. `Resolve-LazyVMRoot` (Settings): the LazyVM folder
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `Select-VMProfileName` (Settings): the VMs -Name matches, every VM by default; stops for a name without wildcards that no VM has
   - Also runs `Get-VMProfileName`
   - Reads D2, VM profiles: <Root>\ (*\Config\VM.json)
3. `Read-VMSetting` (Settings): each VM's settings, read only
   - Reads D3, settings: Settings files (Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json)
4. `Get-StoredRecoveryKey` (Disks): every disk's recovery password, key ID and date; stops when none is stored
   - Also runs `Get-NoRecoveryKeyMessage`
   - Reads D4, recovery passwords: Credential store (<VM>\Credentials\bitlocker.cred)
5. `Test-PathWithin` (Common): before asking: stops for a missing folder or an existing file without -Force; warns when -Force with -Name drops other VMs' keys, and for a file in the LazyVM folder or OneDrive
   - Also runs `Test-CloudSyncedPath`
6. `Use-RunRoot` (Common): the writes below are checked for reparse points in the LazyVM folder
7. `Write-TextFileAtomic` (Common, called by Use-RunRoot): the file, plain text, one field per line
   - Also runs `Format-RecoveryKeyExport`
   - Writes D5, recovery passwords: -Path (<file>, such as on a USB drive)
8. `Save-RecoveryKeyExportRecord` (Disks, called by Use-RunRoot): which keys each VM's export held, by disk GUID and key ID, never the passwords
   - Writes D6, export record: <VM>\Config\ (RecoveryKeyExport.json)
   - Writes D7, the file: Pipeline (FileInfo)

<a id="security-finding"></a>

## See the security findings

`Get-LazyVMSecurityFinding` `-Name <VM>` `-Approved  (optional)`

Lists what the last nightly security scan found, but the findings approved since, from what it kept; with -Approved, the approvals instead. Does not start or scan the VM, and writes nothing to its log.

![See the security findings: call order and data flow](diagrams/security-finding.svg)

1. `Resolve-LazyVMRoot` (Settings): the LazyVM folder
   - Reads D1, LazyVM folder: HKCU:\SOFTWARE\LazyVM (Root)
2. `Read-VMSetting` (Settings): the VM's settings, read only; nothing is written to the VM's log (#480)
   - Reads D2, settings: Settings files (Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json)
3. `Get-SecurityFindingList` (Security): without -Approved: each finding of the last scan not approved since, with the VM's name; a warning when no scan has run yet
   - Also runs `Read-SecurityFindingRecord`, `Read-SecurityBaseline`, `Select-UnapprovedSecurityFinding`, `ConvertTo-VMRecordView`
   - Reads D3, last findings: <VM>\Logs\ (SecurityFindings.json)
   - Reads D4, approvals: <VM>\Config\ (SecurityBaseline.json)
   - Writes D5, findings: Pipeline (LazyVM.SecurityFinding: Name, Id, Severity, Title,, WhatWeFound, WhyItMatters, HowToFix, FirstSeen, Status)
4. `Get-SecurityApprovalList` (Security): with -Approved: each approval, with the VM's name; says so when there is none
   - Also runs `Read-SecurityBaseline`
   - Reads D6, approvals: <VM>\Config\ (SecurityBaseline.json)
   - Writes D7, approvals: Pipeline (LazyVM.SecurityApproval: Name, Id, Severity,, Title, ApprovedOn, Reason)

<a id="security-approve"></a>

## Approve a security finding

`Approve-LazyVMSecurityFinding` `-Name <VM>` `-Id <finding Id>` `-Reason <text>  (optional)`

Records an open finding of the last scan as approved, with the date and reason, so the nightly scan stops reporting it until it changes. Changes nothing in the VM.

![Approve a security finding: call order and data flow](diagrams/security-approve.svg)

1. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Get-ApprovableSecurityFinding` (Security): before asking: unless the Id is an open finding of the last scan not approved yet, says why as an error, and the pipeline goes on
   - Also runs `Read-SecurityBaseline`, `Read-SecurityFindingRecord`, `Format-SecurityFindingTime`
   - Reads D3, last findings: <VM>\Logs\ (SecurityFindings.json)
   - Reads D4, approvals: <VM>\Config\ (SecurityBaseline.json)
3. `Add-SecurityApproval` (Security): asks first; unless -WhatIf, or the question is declined: adds the approval, never what was found, under a lock. A baseline that cannot be read is moved aside, and this fails
   - Also runs `Update-SecurityBaseline`
   - Writes D5, approval: Id, Severity, Title, ApprovedOn, Reason: <VM>\Config\ (SecurityBaseline.json)

<a id="security-revoke"></a>

## Revoke a security finding approval

`Revoke-LazyVMSecurityFinding` `-Name <VM>` `-Id <finding Id>`

Removes an approval, so the next nightly scan reports the finding again if it still finds it. Changes nothing in the VM.

![Revoke a security finding approval: call order and data flow](diagrams/security-revoke.svg)

1. `Initialize-CommandRun` (Common): builds the VM context and opens the log
   - Reads D1, settings, VM profile, guest user name: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, Shared\Config\LazyVM.Settings.json, <VM>\Config\VM.json, <VM>\Credentials\guest.cred)
   - Writes D2, run log: <VM>\Logs\ (<VM>.log  (appended))
2. `Get-SecurityApproval` (Security): before asking: unless the Id is approved, says so as an error, and the pipeline goes on
   - Also runs `Read-SecurityBaseline`
   - Reads D3, approvals: <VM>\Config\ (SecurityBaseline.json)
3. `Remove-SecurityApproval` (Security): unless -WhatIf, or -Confirm is declined: removes the approval
   - Also runs `Update-SecurityBaseline`
   - Writes D4, approvals without it: <VM>\Config\ (SecurityBaseline.json)

<a id="test"></a>

## Check a VM end to end

`Test-LazyVM` `-Name <VM>  (optional with one VM or none)` `-HostOnly  (optional)` `-ReportPath <file>  (optional)`

Checks the LazyVM folder and its set-up on this host first, even before the first VM (-HostOnly stops there), then the ISOs, whether the recovery passwords are exported, the VM, PowerShell Direct, the guest's set-up and the maintenance task, and says what to run to fix each. Reads only: a VM that is off is not started.

![Check a VM end to end: call order and data flow](diagrams/test.svg)

1. `Get-LazyVMDiagnostic` (Maintenance): the host checks first, then the VM's; one that cannot be made is a FAIL and the rest still run
   - Also runs `Resolve-LazyVMRoot`, `Get-VMProfileName`, `Read-VMSetting`, `Get-IsoCheck`, `Get-RecoveryKeyCheck`, `Get-StoredCredential`, `New-DiagnosticCheck`
   - Reads D1, folder and settings: VM context sources (HKCU:\SOFTWARE\LazyVM  Root, <VM>\Config\VM.json)
   - Reads D2, media: Shared\ (ISO\Win11Ent_Eval.iso, Installers\SQLServer2025 ISO)
   - Reads D3, stored and exported keys: <VM>\ (Credentials\bitlocker.cred, Config\RecoveryKeyExport.json)
   - Reads D4, VM and task: Hyper-V and Task Scheduler (VM <VM>, LazyVM-Maintain-<VM>)
   - Reads D5, guest set-up, if running: Running guest (PowerShell Direct, disks, automatic sign-in on or off)
   - Writes D6, checks: Pipeline (Status, Area, Check, Detail, Fix)
2. `Set-Content` (PowerShell): only with -ReportPath: the same checks as a text report
   - Writes D7, report: -ReportPath (<file>)

---

Drawn by `./Update-Diagram.ps1` from `docs/diagrams/source`, one source per diagram. When a command's calls change, change its source and run it: the tests fail while a diagram names a function that does not exist, leaves out a call the code it covers makes, or has not been redrawn.
