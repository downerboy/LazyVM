<p align="center"><img src="images/logo.svg" alt="LazyVM logo" width="240"></p>

# LazyVM guide

Automated build, maintenance and 90-day rebuild of Hyper-V development VMs, one or more per host.

Examples use `D:\DevVM` as the LazyVM folder and `DevBox` as the VM's name. Read them as your own throughout.

## Contents

1. [What LazyVM does](#1-what-lazyvm-does)
2. [Before you start](#2-before-you-start)
3. [Commands](#3-commands)
4. [Everyday use](#4-everyday-use)
5. [The 90-day cycle](#5-the-90-day-cycle)
6. [What each phase does](#6-what-each-phase-does)
7. [Files and folders](#7-files-and-folders)
8. [Settings](#8-settings)
9. [Tooling, and going back](#9-tooling-and-going-back)
10. [Several VMs on one host](#10-several-vms-on-one-host)
11. [Moving files between host and VM](#11-moving-files-between-host-and-vm)
12. [Troubleshooting](#12-troubleshooting)
13. [Habits worth keeping](#13-habits-worth-keeping)

## 1. What LazyVM does

LazyVM builds and looks after Hyper-V development VMs: Windows 11 machines with Visual Studio, SQL Server 2025 Standard Developer and whatever other tools you install. One host can run several, each with its own tools.

The VM runs Windows 11 Enterprise Evaluation, which expires after 90 days. LazyVM exists to make that expiry a non-event. It watches the license and extends it when Windows allows. When extensions run out, it captures everything you care about, rebuilds the VM from scratch and puts your state back.

### The three jobs it does

- **Build.** Create the VM and install Windows unattended. Then install everything in the VM's tooling list (Visual Studio, SSMS, SQL Server, winget packages) with no input from you.
- **Configure.** Attach and prepare the SQL data disk, the Dev Drive and the User disk, encrypt them and `C:` with BitLocker, and relocate databases onto the data disk.
- **Maintain.** Every night, record what changed in the VM (tools you added or removed, taking a checkpoint first so you can go back, and your environment, firewall rules, scheduled tasks, SQL logins and application settings), back up the databases, keep Windows, winget packages, Visual Studio, SSMS, PowerShell Gallery modules, dotnet global tools, Store apps and Sysmon up to date, keep the event logs and audit policy at the Microsoft security baseline, and scan the VM for security problems, which it reports and never changes. Then check the license. Extend it when possible, and rebuild and restore when it cannot be extended any further.

### What survives a rebuild

A rebuild destroys the VM's operating system. These are carried across it:

- **SQL Server**: user databases (their files stay on the SQL data disk and are attached to the new instance; one that cannot be attached is restored from its backup), plus logins with their original SIDs and password hashes so database users are not orphaned, their server roles, the instance settings, and SQL Agent jobs (with their steps and schedules), operators and alerts, recorded in `VM.json` whenever they change. A job step's command is copied as written, so keep secrets out of it.
- **Visual Studio**: the products you actually have installed (2026, 2022 or both, and SSMS), their workloads and components, Marketplace extensions, your settings, NuGet and Git configuration, snippets and templates.
- **Windows**: environment variables, PATH entries, hosts file entries, mapped drives, and the firewall rules and scheduled tasks you added, recorded in `VM.json` whenever they change (a variable whose name looks secret, such as `GITHUB_TOKEN`, is kept encrypted in `Credentials\environment.cred` instead), plus certificates.
- **The User disk**: a separate persistent disk holding Documents, Desktop, Downloads, `.ssh` and `source\repos`. It is never destroyed, so its contents need no capture. A rebuilt VM's new account is given its folders. [Section 11](#11-moving-files-between-host-and-vm) explains it.
- **Your tools**: every winget package you installed is reinstalled from the VM's tooling list, and application settings such as WinMerge's are carried across. [Section 9](#9-tooling-and-going-back) explains the tooling list.
- **The Dev Drive**: a separate persistent disk holding your working source. It is never destroyed, so its contents need no capture. Source control remains the backup for the code on it. [Section 11](#11-moving-files-between-host-and-vm) explains it.

> **Note**
> Source code belongs on the Dev Drive (`W:`), with source control as its backup. Commit and push regularly. Then a rebuild, or even a lost disk, costs nothing that a fresh clone cannot bring back.

### What it deliberately does not carry across

These are detected and reported by name rather than migrated. Doing them correctly is a project of its own, and a half-working migration is worse than a clear warning.

- Linked servers, SQL credentials, SQL Agent proxies and maintenance plans. A job step that runs as a proxy needs the proxy recreated first.
- The `master`, `model` and `msdb` system databases, which are rebuilt fresh.
- Programs winget cannot install, and Visual Studio extensions not found on the Visual Studio Marketplace. These are listed in a file for you to reinstall by hand ([section 9](#9-tooling-and-going-back)).

## 2. Before you start

### Requirements

- PowerShell 7.6 or later, **run as administrator**. Every command that touches Hyper-V or scheduled tasks checks for this and says so if it is missing.
- A Windows account that is an administrator on the host. LazyVM is installed for that one account ([below](#who-can-use-lazyvm)). A Windows Hello account with no password is fine: the scheduled tasks run as SYSTEM.
- Windows Pro, Enterprise or Education on the host. Hyper-V is not available on Home editions, and LazyVM stops with a clear message if it detects one.
- A genuine Windows 11 Enterprise Evaluation ISO, downloaded by hand ([see below](#the-windows-iso-must-be-supplied-by-hand)). Leaving it in Downloads is enough.

### Installing LazyVM

LazyVM is a PowerShell module, installed in `%ProgramFiles%\LazyVM\Modules`, with its app in `%ProgramFiles%\LazyVM\App`: only administrators can change them, because LazyVM's scheduled tasks run the module as SYSTEM and the app runs elevated, and only you (and administrators) can read them. A task is registered only while that holds for the module, the app and PowerShell. The installer adds that folder to your `PSModulePath`. Install it in PowerShell 7 run as administrator, signed in as the Windows user who will use LazyVM (approve the UAC prompt with your own account). The simplest way to install it is from a [release](https://github.com/downerboy/LazyVM/releases): download the zip, then, in PowerShell 7 as administrator, in the folder you saved it to:

```powershell
Unblock-File .\LazyVM-*.zip
Expand-Archive .\LazyVM-*.zip -DestinationPath .\LazyVM -Force
.\LazyVM\Install.ps1
```

`Unblock-File` matters: Windows marks downloaded files, and PowerShell will not run a marked script. To update, do the same with the newer release.

Instead of typing those, extract the zip and double-click **Install LazyVM.cmd** in it. It asks for administrator rights, checks that PowerShell 7.6 or later is installed in `%ProgramFiles%\PowerShell\7` (if not, it says to run `winget install Microsoft.PowerShell`), runs `Install.ps1` with the execution policy bypassed for that one run, and keeps its window open so you can read the result. Windows may ask whether to run a downloaded file first.

With the app installed, `Install.ps1` adds a **LazyVM** shortcut to it in the Start menu of every user, `%ProgramData%\Microsoft\Windows\Start Menu\Programs`. Only administrators can add to or change that folder, so no other program can repoint a shortcut that asks for elevation; the shortcut itself is locked as the install folder is. Windows lets you delete it, and installing again puts it back. If the folder can be changed by anyone else, `Install.ps1` adds no shortcut and says why.

Or build it from the repository, in PowerShell 7 as administrator:

```powershell
git clone https://github.com/downerboy/LazyVM S:\Source\LazyVM
cd S:\Source\LazyVM
./Invoke-AnalyzerAndTest.ps1 && ./src/Install.ps1 -Path out
```

Instead of typing those, you can double-click `Install-FromRepository.cmd` in the repository folder. It asks for administrator rights, runs the same two commands in PowerShell 7, and keeps its window open so you can read the result.

`Invoke-AnalyzerAndTest.ps1` assembles the module, checks it with PSScriptAnalyzer and runs the Pester tests; only if they all pass does `Install.ps1` install it, for you. The scheduled tasks, which run as SYSTEM, load it from that folder by its path, always the newest version installed, and only while nobody but administrators can change it, nor the app beside it, nor PowerShell itself. The first time, it also installs the versions of Pester and PSScriptAnalyzer it uses. Once installed, PowerShell loads it by itself the first time you use one of its commands.

`Install.ps1` also removes earlier copies that PowerShell would load instead, and lists each one: other versions in `C:\Program Files\LazyVM\Modules\LazyVM`, the ones an earlier LazyVM 6 put in your own folders, and LazyVM 5's, in `C:\Program Files\PowerShell\Modules\LazyVM`. While LazyVM 5's VMs are not moved to you yet, its copy is moved to `C:\Program Files\LazyVM\Legacy` instead, where PowerShell does not load it; LazyVM 5's scheduled tasks fail until you run `Convert-LazyVMInstallation`, which deletes that copy once it has moved them. Only a folder holding nothing but LazyVM version folders is removed, and none that is, holds, or is reached through a junction, link or cloud placeholder: such a copy is kept, with a warning naming it. Then `Install.ps1` warns if another copy still comes first on PSModulePath, with its path; `Test-LazyVM` checks the same.

Make sure it is PowerShell 7 (`pwsh`): Windows PowerShell 5.1 cannot see the module, and reports its commands as not recognized. To update, pull the repository and run the same commands again. The scheduled tasks pick up the new version on their next run.

### Uninstalling LazyVM

To remove LazyVM from the computer and keep your VMs, double-click **Uninstall LazyVM.cmd** in the release folder, or run, in PowerShell 7 as administrator:

```powershell
.\LazyVM\Install.ps1 -Uninstall
```

It lists what goes and what stays, then asks; `-Confirm:$false` does not ask, and `-WhatIf` only lists. It removes:

- the **LazyVM** Start menu shortcut, the app in `%ProgramFiles%\LazyVM\App` and the module in `%ProgramFiles%\LazyVM\Modules`, and that folder from your PSModulePath;
- LazyVM's scheduled tasks on the host, each VM's daily maintenance task among them, listing each. With them gone, nothing runs the VMs' nightly maintenance or security scan.

It keeps the Hyper-V VMs and their disks, your LazyVM folder (settings, logs, templates, backups), and the stored passwords and the disks' recovery keys, so installing again picks up where you left off. LazyVM 5's copy in `%ProgramFiles%\LazyVM\Legacy` is kept too, and `%ProgramFiles%\LazyVM` goes once nothing is left in it. To remove a VM fully, run `Remove-LazyVM` before you uninstall.

Like the install, it follows no junction or link. An app that is running is kept whole: close it and run the uninstall again. Anything it cannot remove is named, with its path, and the rest is still removed.

### Who can use LazyVM

LazyVM belongs to the Windows user who installed it. Other standard users on the host cannot use it or read what it stores:

- **The module** is in `%ProgramFiles%\LazyVM\Modules`, which administrators and SYSTEM can change and only you can read.
- **The LazyVM folder** ([below](#choosing-the-lazyvm-folder)) is open to you and SYSTEM only, with nothing inherited from the folder above. Hyper-V adds each VM's own access to its disks and configuration.
- **Stored passwords**, the VMs' BitLocker recovery passwords among them, are encrypted with Windows DPAPI for this computer ([Credential storage](#credential-storage)), in the locked folder: they cannot be read on another computer, and only you and SYSTEM can open the files.
- **The registry key**, `HKCU:\SOFTWARE\LazyVM`, is in your part of the registry. It records the LazyVM folder for your commands.
- **The scheduled tasks** run as SYSTEM, whether or not you are signed in, so they need no password. SYSTEM cannot read your registry, so each task's command names the LazyVM folder (`-Root`) and you, by your security identifier (`-OwnerSid`); only an administrator can change a task. LazyVM uses the folder only if it is not a reparse point and is locked to you and SYSTEM. Because SYSTEM reads your folder, a task acts only on places inside it, or outside it where you allowed them while elevated (`Build-LazyVM` and `Register-LazyVMMaintenance` ask before recording each one, under HKLM; a drive's root, the Windows, Program Files and ProgramData folders and other users' profiles are never allowed, and a path with a `.` or `..` part, other than one leading `.\`, is refused); it writes through no junction or link in those places and nowhere else; and it runs only code administrators alone can change, so the module lives in Program Files, and a task is registered only while the module, the app in `%ProgramFiles%\LazyVM\App` and PowerShell are that way.

What this does not protect against: a local administrator can take ownership of the files, the `.vhdx` disks included, or run a program as SYSTEM, and so read LazyVM's files and decrypt its stored passwords. The data inside each VM stays protected by [BitLocker](#bitlocker). Deleting your Windows profile deletes the LazyVM folder in it, and the VMs with it. Keep the LazyVM folder out of OneDrive: LazyVM refuses a folder there, and `Test-LazyVM` warns if the folder or the module is in it.

### Updating from LazyVM 5 (installed for every user)

LazyVM 5 and earlier were installed for every user: the module in Program Files, the folder at `C:\LazyVM` (or wherever you chose) recorded under `HKLM:\SOFTWARE\LazyVM`, and the passwords encrypted with a key file every administrator could read. LazyVM 6 refuses to run until that install is moved to your account, once. Install LazyVM 6 as above, then, in PowerShell 7 as administrator, signed in as the user who is to own LazyVM, with no LazyVM task running:

```powershell
Convert-LazyVMInstallation -WhatIf   # where it would go; changes nothing
Convert-LazyVMInstallation
```

Before asking, it checks the new folder is not inside the old one, holds nothing but LazyVM's own files, and that no LazyVM task is running. It then moves, in this order: the tasks, still as SYSTEM and at the same times, now naming the new folder and loading the new module; the passwords, all decrypted first so a wrong key file changes nothing, then re-encrypted with DPAPI for this computer and each read back before the old one is replaced, then the old key file is deleted; each VM's files, with Hyper-V's storage migration, so a running VM keeps running, after checking nothing a VM uses, such as a checkpoint's parent disk, was left behind; any ISO attached from the old folder, ejected (noted in `Shared\Migration.EjectedMedia.json` first) and attached again once moved; every other file; and the folder to your registry, and any interrupted build to its VM's folder. Only then are the old folder (once empty), the copy of the module in Program Files (when you have your own copy, and LazyVM is not running from it) and the HKLM key removed. Its log is `Shared\Logs\Migration.log` in the new folder.

- **Where the files go.** `%USERPROFILE%\LazyVM` by default. `Convert-LazyVMInstallation -Path D:\DevVM` moves them there instead, and `-Path C:\LazyVM`, the old folder itself, keeps them where they are and only locks the folder to you and SYSTEM.
- **Free space.** Hyper-V copies a VM's files when it moves them, even on the same drive, so the drive needs room for your largest VM a second time. The command checks before moving each VM, and stops if there is not enough.
- **If it stops part-way**, fix what it reports and run it again: each step skips what is already done. What has moved stays moved; the old registry key, the module copy and the empty old folder are removed only once everything has moved.
- **If a VM still uses a disk in the old folder** after Hyper-V moved its files, for example a checkpoint's parent disk, it stops before moving anything else and says which. Move it in Hyper-V Manager (Move > Move the virtual machine's data to different locations), then run it again.

### Choosing the LazyVM folder

Everything LazyVM creates on the host lives under one folder, the **LazyVM folder** (sometimes called the root):
- a folder for each VM, named after it, with its disks, configuration, profile, logs, encrypted passwords and captured state;
- `Shared`, with the ISO, installers and your settings.

The first `Build-LazyVM` chooses it for you: `LazyVM` in your profile folder, `%USERPROFILE%\LazyVM`. It says which folder it chose. To choose your own, for example on a larger drive, run this before the first build:

```powershell
Set-LazyVMRoot -Path D:\DevVM
```

Either way it is recorded in your part of the registry, under `HKCU:\SOFTWARE\LazyVM`, for every later command and for the scheduled tasks. The folder is created if needed, open to you and SYSTEM only. A folder that is already there must be empty or already a LazyVM folder, so nothing else is locked away; it is locked the same way, and everything in it inherits that. `Set-LazyVMRoot` asks before it locks a folder. Running `Set-LazyVMRoot` again on the same folder locks it again, and `Test-LazyVM` warns when anyone else has been let in. So are `Shared\Config\LazyVM.Settings.json`, your settings file, and a copy of the settings schema beside it ([section 8](#8-settings)).

> **Important**
> Choose the LazyVM folder before the first build. The VM disks, the encrypted passwords and the captured state all live under it, so moving it later means moving those files too.

### The Windows ISO must be supplied by hand

Microsoft's Windows 11 Enterprise evaluation download sits behind a registration form, so it cannot be fetched unattended. An automated attempt returns an HTML page, not an image.

LazyVM therefore **verifies** the ISO rather than downloading it. It reads the ISO 9660 signature at offset 0x8001, so a disguised HTML page is rejected whatever it is named. It looks in three places, in order: the configured path (`Shared\ISO\Win11Ent_Eval.iso` in the LazyVM folder), any other real image in the `Shared\ISO` folder, then a Windows 11 or Enterprise Evaluation ISO in your Downloads folder, which it moves into place. If there is none, the build stops before changing anything on the host and opens the download page in your browser.

Download from <https://www.microsoft.com/en-us/evalcenter/evaluate-windows-11-enterprise>, leave it in Downloads, and run `Build-LazyVM` again.

The SQL Server ISO is downloaded for you.

### The account LazyVM uses inside the VM

LazyVM talks to the VM over PowerShell Direct, which connects across the Hyper-V VMBus rather than the network. That is what makes it reliable: it keeps working even if the VM has no working network. But PowerShell Direct **always** needs an explicit account and password.

For a VM LazyVM builds, there is nothing to do. `Build-LazyVM` creates the administrator account (`devadmin`) with a generated password and stores both, encrypted, in the LazyVM folder. To see them, for signing in to the VM yourself:

```powershell
Get-LazyVMCredential -Name DevBox -AsPlainText
```

VMConnect does not let you paste into the Windows sign-in box. To sign in without typing the password by hand:

1. Put it on the clipboard: `Get-LazyVMCredential -Name DevBox -ToClipboard`. It is left out of clipboard history (Win+V) and never synced to your other devices.
2. In a basic session, click the password box, then choose **Clipboard > Type clipboard text** in VMConnect's menu. VMConnect types it for you, which also works with a screen reader. In an enhanced session, press Ctrl+V.
3. Once you are signed in, clear the clipboard: `Set-Clipboard -Value $null`.

To choose the account name or the password before the first build, or to tell LazyVM about a VM you set up by hand:

```powershell
Set-LazyVMCredential -Name DevBox
```

It asks for the account and password. Leave the password empty to have one generated.

> **Important**
> For a VM that already exists, type the account's **real** password. A generated one is only right for a VM LazyVM is about to build, which creates the account with it. Storing a new password never changes the password inside an existing VM.

## 3. Commands

### The app's keys

The **LazyVM** app does the same work in windows. Each window starts with a button at its top left: **Close** on the main window, which closes the app, and **Back** on the others, which returns to the window that opened it. Rest the pointer on a button or a column of the list, or move focus to it, to see its hint; Narrator reads the hint too.

In a small window, or at high zoom, the main window's list shows one column instead of four, so words are not broken. Each VM's cell then lists its name, state, open findings and last maintenance, one under the other.

In the main window:

- **Alt+F4**: close the app. Builds that are running carry on.
- **Alt+N**: Build new VM.
- **F5**: read the list again.
- **Alt+C**: check this computer.
- **F1**: open the troubleshooting help.
- **Enter**: open the chosen VM's window.
- **F8** and **Shift+F8**: go to the next and previous VM that needs attention.
- **Alt+S**: open the chosen VM's security findings.
- **Alt+L**: open the chosen VM's log.
- **Page Down** and **Page Up**: in a one-column list, scroll through a VM taller than the list a screenful at a time, then go on to the next VM. The arrow keys always go from VM to VM.

In every other window, **Escape** is the same as **Back**. In a Yes or No question it answers No, and in the reason box it cancels.

### The module's commands

Every command has full help, with examples: `Get-Help New-LazyVM -Full`. While the host has one VM, `-Name` can be left out. With several, `-Name` is needed, and LazyVM will not guess. Pressing Tab after `-Name` offers the VMs on this host.

| Command | What it does |
|---|---|
| `LazyVM` | Shows the installed version, the LazyVM folder and each VM in it, the folder the module is installed in, and every command with its synopsis. The same as `Show-LazyVM`. |
| `Show-LazyVMHelp -Topic Diagrams` | Opens the guide (the default), its troubleshooting section (`Troubleshooting`), the use cases (`UseCases`) or the diagrams (`Diagrams`) in your browser, on GitHub, for the release you have installed, so the page matches your commands. A build with a prerelease label opens the page on main. It only opens an address: nothing is downloaded or run. The app's **Help** button, and F1, open the troubleshooting section. |
| `Set-LazyVMRoot -Path D:\DevVM` | Chooses the LazyVM folder, open to you and SYSTEM only. |
| `Convert-LazyVMInstallation` | Once, after updating from LazyVM 5: moves an install made for every user to your account. See [Updating from LazyVM 5](#updating-from-lazyvm-5-installed-for-every-user). |
| `New-LazyVM -Name DevBox` | Creates the VM's profile, ready to build. `-From OtherVM` starts from another VM's settings and tooling list; `-ConfigTemplate PlainWindows` starts from a config template. |
| `Build-LazyVM` | Runs phases 0 to 8. Builds the VM if it does not exist. Otherwise it brings an existing VM up to spec: it installs anything missing from its tooling list, attaches and prepares the SQL data disk, and relocates databases. Safe to run again. |
| `Export-LazyVMTemplate -Name Clean -TemplateName Office` | Saves a VM's configuration, tooling list included, as a config template in `Shared\Templates`, for new VMs to start from. See [Making your own config template](#making-your-own-config-template). |
| `Build-LazyVM -Name Clean -ConfigTemplate PlainWindows` | Creates a new VM's profile from a config template, then builds it. Ignored, with a warning, for a VM that already has a profile. |
| `Build-LazyVM -FromPhase 7` | Starts at a phase, skipping earlier ones, after fixing what stopped a build. |
| `Build-LazyVM -Name DevBox2 -UserName sean` | Builds a new VM whose administrator account is `sean`, with a generated password, instead of `devadmin`. To change the account of a VM that has one, use `Set-LazyVMCredential`. |
| `Build-LazyVM -NoUnattend` | No answer file: Windows Setup has to be completed by hand in VMConnect. This is also the only way to have a VM without automatic sign-in: on every other VM it stays on for the VM's life, and maintenance turns it back on if it is turned off. |
| `Stop-LazyVMBuild -Name DevBox` | Asks a running build to stop. It stops at its next safe point, before the next phase or step, or while it waits for the VM or for an install in it, and cleans up as a failed build does; work already started inside the VM carries on by itself. The dashboard then shows the build as Stopped, with the phase to carry on from with `-FromPhase` once an install still running in the VM has finished. Only a build is stopped, never maintenance or a rebuild. |
| `Get-LazyVMBuildPhase` | The build's phases, in order: the number `-FromPhase` takes, the name and the goal. Read-only, and needs no VM. |
| `Get-LazyVMConfigTemplate` | The config templates `-ConfigTemplate` can use: the built-in ones and your own, each with whether it is built in and whether LazyVM keeps it up to date (`<VM>-latest`). A template file that cannot be read is left out with a warning. Read-only. |
| `Get-LazyVM` | Lists the VMs, their state in Hyper-V, and their maintenance time and task. |
| `Get-LazyVMDashboard` | Everything the dashboard shows for each VM: what `Get-LazyVM` lists, its Hyper-V Id (a GUID that, unlike the name, never changes), when it was created, the memory it is using, its disks and the space they take, its last maintenance run and result, its open security findings, the configuration it was first built from, its green template (`<VM>-latest`), and the build, maintenance, rebuild, restore, disk resize or removal running now (with its phase) or the latest one, the latest build and the phase it stopped in, and how many of its BitLocker recovery passwords are stored and not exported yet, and when they last were. Only reads; no password is put on the row. |
| `Get-LazyVMSetting` | Every setting as the VM uses it, where the value came from, and what it does. `-Setting Mem*` narrows it. |
| `Set-LazyVMCredential` | Stores the administrator account LazyVM uses inside the VM. |
| `Get-LazyVMCredential` | Gets it. `-AsPlainText` shows the password, and `-ToClipboard` puts it on the clipboard for VMConnect's sign-in box. `-RecoveryPassword` shows the BitLocker recovery password of each disk. |
| `Get-LazyVMRecoveryKey -Name DevBox` | Each BitLocker recovery key LazyVM stores for the VM: the disk, its disk GUID, the key ID BitLocker's recovery screen shows, when it was recorded, and whether the last export held it (`Exported`). Never the passwords. Read-only. |
| `Export-LazyVMRecoveryKey -Path E:\LazyVM-recovery-keys.txt` | Writes every VM's BitLocker recovery passwords (or those of the VMs `-Name` matches; wildcards work) to a file you keep offline. Never writes over a file without `-Force`, which replaces it. See [Keeping the recovery passwords offline](#keeping-the-recovery-passwords-offline). |
| `Get-LazyVMSecurityFinding` | What the last nightly security scan of the VM found: each finding with its severity, what was found, why it matters, how to fix it, and whether it is new, still open or resolved. `-Approved` lists the approved findings instead. Read-only, and writes nothing to the VM's log. See [The nightly security scan](#the-nightly-security-scan). |
| `Approve-LazyVMSecurityFinding -Id <Id>` | Accepts a finding you expect, with an optional `-Reason`, so the nightly scan stops reporting it until it changes. Takes findings from the pipeline. See [Approving a finding](#approving-a-finding). |
| `Revoke-LazyVMSecurityFinding -Id <Id>` | Undoes an approval, so the next scan reports the finding again if it still finds it. |
| `Get-LazyVMLicense` | Evaluation days left, rearms left, and what maintenance will do. Read-only. |
| `Get-LazyVMLog` | The VM's log as entries: time, level (Info, OK, Warning, Error or Phase) and message. `-Tail 50` gives only the newest. Read-only, and works while a build is still writing the log. |
| `Get-LazyVMTooling` | What is installed in the VM, and what the next maintenance run would record. Read-only. |
| `Test-LazyVM` | Checks what a build or maintenance run depends on: the LazyVM folder, the ISOs, whether the recovery passwords are exported, the VM, PowerShell Direct, the guest's set-up and the maintenance task. Read-only. Each problem comes with what to do about it (Fix). The host checks run first and need no VM, so it is useful before the first VM too; `-HostOnly` runs only those. `-ReportPath` also writes a text report. |
| `Save-LazyVMTooling` | Records tooling changes now, as the daily run does, with a checkpoint first. |
| `Get-LazyVMRestorePoint` | The recorded tooling versions that can be returned to. |
| `Restore-LazyVMTooling -RestorePoint 20261008-201746` | Returns the VM to a recorded tooling version. All its disks go back, the Dev Drive included. |
| `Save-LazyVMState` | Captures the VM's state to the host: your restore point for a rebuild. |
| `Restore-LazyVMState` | Puts a capture back into the VM. A rebuild does this by itself. |
| `Invoke-LazyVMRebuild` | The full cycle: capture, retire the old VM, build a new one, restore, verify. `-SkipCapture` reuses the last capture. |
| `Invoke-LazyVMMaintenance` | What the scheduled task runs. Not usually run by hand. |
| `Register-LazyVMMaintenance` | Schedules the VM's daily maintenance, or schedules it again. |
| `Start-LazyVMMaintenance -Name DevBox` | Runs the VM's maintenance now: starts its scheduled task, so it runs exactly as the nightly run does, and returns at once. Starts nothing while a build, maintenance, rebuild, restore, disk resize or removal of the VM is running, or when maintenance is not scheduled. |
| `Resize-LazyVMDisk -Disk OS -SizeGB 250` | Makes one of the VM's disks (`OS`, `SQL`, `DevDrive` or `User`) bigger, and its volume in Windows with it. Deletes all the VM's checkpoints first, which cannot be undone. See [Making a disk bigger](#making-a-disk-bigger). |
| `Get-LazyVMRemovalPlan -Name DevBox` | What `Remove-LazyVM` would delete, with sizes, what it would keep and why, and the disks with your own work that go too, as an object. Only reads. |
| `Remove-LazyVM` | Deletes the VM and everything created for it ([section 10](#removing-a-vm)). |

Commands that change something support `-WhatIf`, to see what would happen without doing it, and `-Confirm`. `Invoke-LazyVMMaintenance -WhatIf` reads the VM's evaluation and says whether the run would only do the daily checks, rearm, rebuild, or build the VM, without starting a VM that is off. The ones that cannot be undone (`Remove-LazyVM`, `Restore-LazyVMTooling`, `Restore-LazyVMState`, `Invoke-LazyVMRebuild`, `Resize-LazyVMDisk`) ask before acting; `-Force` skips the question.

Get commands return objects, so they work with the rest of PowerShell:

```powershell
Get-LazyVMSetting | Where-Object Source -ne 'Default'       # only what you have changed
(Get-LazyVMTooling).PendingChanges                          # what the next run would record
Get-LazyVMRestorePoint | Select-Object -Last 1 | Restore-LazyVMTooling
Get-LazyVM | Get-LazyVMLicense                              # every VM's license at once
'DevBox', 'TestBox' | Save-LazyVMState                       # VM names work too
```

Every command that works on a VM takes the VM from the pipeline: a name, or anything with a `Name` property. If one VM fails, the commands after it in the pipeline do not run.

## 4. Everyday use

### Checking where you stand

```powershell
Get-LazyVMLicense
```

It starts the VM if it is off, reads the license and returns something like:

```
Name              : DevBox
OperatingSystem   : Windows 11 Enterprise Evaluation (build 26100)
License           : Windows(R), Enterprise edition, TIMEBASED_EVAL channel
Status            : Initial grace period
DaysLeft          : 47
RearmsLeft        : 5
NextAction        : None until 10 days are left
LastCapture       : 2026-10-01 02:14:07
CapturedDatabases : 3
```

The number that matters is **RearmsLeft**. Each rearm resets the 90-day evaluation clock for the cost of one restart. While that count is above zero, no rebuild is needed.

### Taking a restore point

```powershell
Save-LazyVMState
```

Two things to do first:

1. Close Visual Studio. It writes its settings backup on exit, and that file is what the capture collects.
2. Stay signed in to the VM's desktop. Some steps run in your interactive session.

Expect it to take between five and thirty minutes, depending on database size. Watch for lines marked `[!]`: anything reported as not migrated automatically will not come back on its own.

> **Note**
> Database backups stay on the SQL data disk at `D:\SQLBackup`, not on the host: one good backup of each database, replaced only by a newer one that has passed `DBCC CHECKDB` and verified. That disk is never destroyed by a rebuild, so there is no reason to copy tens of gigabytes across the VMBus.

### The daily watch

`Build-LazyVM` schedules it before the first phase, so the schedule is in place even if the host restarts part-way. If that step fails, the build goes on and warns you; fix the cause and run `Register-LazyVMMaintenance`. Running that again at any time is harmless. Every LazyVM command warns when a built VM has no maintenance task.

This registers the VM's own task, `LazyVM-Maintain-DevBox`. It runs daily as SYSTEM at the VM's `MaintenanceTime` (02:00 for the first VM), whether or not anyone is signed in, and names the LazyVM folder in its command ([Who can use LazyVM](#who-can-use-lazyvm)). While the VM's build is still in progress, it does nothing that night. It wakes the host if needed and catches up if the host was off. [Section 5](#5-the-90-day-cycle) lists what each run does. It checks every user database with `DBCC CHECKDB` and, only when the check passes, backs it up to `D:\SQLBackup`, keeping one good, verified backup of each: a database that fails its check keeps the backup it had, and the log says so with `[X]`. It also compares the VM's certificates and Visual Studio settings with the fingerprint the newest capture recorded, and takes a full capture when either has changed, so a change is captured the night after it is made, not only when the evaluation is about to expire. On almost every day it finds plenty of time remaining on the license and finishes within a few minutes, plus the time updates take.

A daily task is used rather than a 90-day one on purpose. A task that fires exactly every 90 days drifts past the expiry date, and misses it entirely if the host happens to be off that day.

To check it:

```powershell
Get-LazyVM
Get-ScheduledTaskInfo -TaskName LazyVM-Maintain-DevBox | Select-Object LastRunTime, LastTaskResult, NextRunTime
```

`LastTaskResult` is 0 when the last run succeeded and 1 when it failed; the log says why. To test it without waiting:

```powershell
Start-ScheduledTask -TaskName LazyVM-Maintain-DevBox
Get-Content D:\DevVM\DevBox\Logs\DevBox.log -Tail 30
```

With plenty of days left, it decides no action is needed and stops.

### A first run, start to finish

```powershell
Build-LazyVM -Name DevBox
```

For a VM that already exists, which LazyVM did not build, store its account first. Then capture before the first `Build-LazyVM`: that pass can relocate your SQL databases, and a capture taken beforehand is a genuine safety net.

```powershell
New-LazyVM -Name DevBox
Set-LazyVMCredential
Get-LazyVMLicense
Save-LazyVMState
Build-LazyVM
```

## 5. The 90-day cycle

Each night the maintenance run, in this order:

1. records in `VM.json` any change made to the VM's hardware in Hyper-V (processors, memory, disk sizes, switch);
2. extends `C:` into any space added to the OS disk;
3. gives a VM built before the User disk its User disk ([section 11](#the-user-disk));
4. turns BitLocker on for `C:` and each persistent disk that does not have it yet ([BitLocker](#bitlocker));
5. copies the User disk, when its files changed (`BackupDir`, [section 8](#the-settings-most-worth-knowing));
6. records any tooling change, with a checkpoint first ([section 9](#9-tooling-and-going-back));
7. records the guest's environment, firewall rules, scheduled tasks, SQL logins, settings and Agent jobs, and application settings in `VM.json`, when they changed;
8. checks and backs up every user database to `D:\SQLBackup`;
9. asks the Microsoft Store to update its apps (a VM that is mostly off would otherwise lag behind; open apps update when they close);
10. turns Sysmon on and installs it if it is not, with any newer configuration LazyVM ships ([Sysmon](#sysmon));
11. puts back what is missing of the event log sizes, audit policy and PowerShell logging ([Event logging](#event-logging));
12. keeps automatic sign-in on: if it is off, even if you turned it off yourself, or a sign-in count or a clear-text password remains, as on a VM built before LazyVM removed the 99-sign-in limit, it turns it back on with no limit. Automatic sign-in stays on for the VM's life; the only way to have a VM without it is to build it with `-NoUnattend`, and such a VM is left as you set it. The password is stored as the LSA secret Windows' own automatic sign-in uses, never in the registry;
13. applies the Visual Studio settings if the build could not ([Visual Studio settings](#visual-studio-settings));
14. upgrades the winget packages ([winget upgrades](#winget-upgrades));
15. updates Visual Studio and SSMS, the PowerShell Gallery modules and the dotnet global tools ([Other updates](#other-updates));
16. installs Windows updates ([Windows updates](#windows-updates));
17. scans the VM for security problems, last, so it reports on the VM as the night leaves it ([The nightly security scan](#the-nightly-security-scan)).

A step that fails is logged and the rest still run. Then it reads the license and does this:

| Situation | What happens |
|---|---|
| More than 10 days left | Nothing more, except a full capture when the certificates or Visual Studio settings changed since the last one. |
| Within 10 days, rearms available | Captures the VM's state, runs the Windows rearm and restarts the VM. The evaluation clock resets to another 90 days. No rebuild, nothing to migrate. |
| Within 10 days, no rearms left | Captures the VM's state, retires the old VM, builds a new one unattended, restores the capture and verifies the result. |
| No evaluation countdown | Nothing. A fully licensed Windows is never rebuilt. |
| The VM's build is still in progress (it waits to carry on after a host restart, or the VM is not there yet) | Nothing that night: the log says "build still in progress - skipping tonight". Maintenance never starts a build beside the one in progress. |

The 10-day threshold is `RebuildThresholdDays` ([section 8](#8-settings)).

### winget upgrades

Each night's maintenance upgrades everything winget can upgrade in the VM from its own source, as `winget upgrade --all` would, including packages you installed yourself, with three exceptions, each named in the log:

- **Visual Studio and SQL Server** (and SSMS) are never upgraded by winget: their own installers service them, and a winget upgrade can break a working install. Visual Studio's installer updates Visual Studio and SSMS the same night ([Other updates](#other-updates)).
- **Packages you pin** are left alone. To keep a package at its version, pin it inside the VM: `winget pin add --id <id>`. `winget pin remove --id <id>` lets it upgrade again.
- **Programs that are running** are skipped that night, so nothing you have open is closed under you. A program whose install folder Windows does not record, or records only as a shared folder such as `Program Files`, cannot be checked this way; it is upgraded anyway, and the log says it was upgraded without a running check.

Upgrades that have not started after 45 minutes wait for the next night, so none is cut off halfway.

The upgrades run as the guest account, so packages installed for that account alone upgrade too, which needs the account signed in: automatic sign-in does that whenever the VM starts. Upgrades change versions, not which packages are installed, so they do not change the VM's tooling list or take a tooling checkpoint, and a rebuild installs the current versions anyway.

### Other updates

After the winget upgrades, each night's maintenance updates three more sources, each only when the VM has something from it, and each in a step of its own, so one that fails does not stop the others. Each item is updated on its own and logged as soon as it is done: updated from one version to another, up to date, skipped and why, or failed and why.

- **Visual Studio Installer products** (Visual Studio, and SSMS 21 and later): each is updated by the Visual Studio Installer's own update command (`setup.exe update --quiet --norestart`, never `--force`).
  - One that has any program running from its folder, such as Visual Studio, MSBuild or SSMS, is skipped that night and tried again the next, so nothing you have open is closed. So is one the installer reports as busy or in use.
  - One that is incomplete is repaired instead, and updated from the next night. An update that fails and leaves the product incomplete is repaired the same night only if the installer gave up within 10 minutes and the night's time for these updates is not spent; otherwise, as after an update that ran out of time, the next night repairs it. If the repair fails, the log says to open the Visual Studio Installer in the VM and choose Resume or Repair.
  - An update that needs a restart is finished by the restart Windows updates make, under the same rule: only when nobody can be disturbed. A VM that maintenance started itself is restarted then; nobody is at work in it. When someone is signed in, the log says the products need a restart to finish and asks you to restart the VM, as Windows does not ask for this restart and LazyVM does not make it later ([Windows updates](#windows-updates)).
- **PowerShell Gallery modules**: every module installed from the PowerShell Gallery (`Install-Module` or `Install-PSResource`), in Windows PowerShell and in PowerShell 7, in the edition it was installed in.
  - Only when the Gallery has a newer version is it installed, beside the old one and for the same users (all users, or just the guest account). Nothing is reinstalled.
  - On a night that installs a newer version, the version it made old (the one before the newest until then) is removed, so the two newest are kept. Any other version, such as one you keep side by side on purpose, is left alone. A version that cannot be removed, such as one in use, is recorded in the VM and tried again each night until it is removed.
  - PowerShellGet and PackageManagement are left alone, as updating them from themselves can break them; the log says so. Update them by hand if you need to.
  - An edition whose modules cannot be listed is named in the log, with why.
- **dotnet global tools**: each of the guest account's global tools (`dotnet tool install --global`) is updated with `dotnet tool update --global`. Local tools, which a repository's tool manifest pins, are left alone.

Visual Studio Installer product updates that have not started after 45 minutes, and module and tool updates that have not started after 20, wait for the next night. Each module and tool also has a time limit of its own, so one that hangs costs only itself. Like the winget upgrades, these updates change versions, not what is installed, so they do not change the VM's tooling list.

### Windows updates

Each build, at the end of phase 7, and each night's maintenance install Windows' quality and security updates in the VM. Feature updates (a new version of Windows) are left out, since a rebuild brings the new version, and so are driver updates: the Hyper-V drivers come with Windows. Each update and its result is in the log.

The VM is restarted for them only when nobody can be disturbed by it: during a build, when maintenance started the VM itself, or when nobody is signed in to it. If someone is signed in (at the console, in a VMConnect or Remote Desktop window, or in a disconnected session), the restart is left pending and Windows asks them when to restart. Windows' own automatic updates are set the same way: they never restart the VM while someone is signed in. Automatic sign-in signs the guest account in whenever the VM starts, so on a VM left running the restart usually waits for you; a VM that is off when maintenance runs is started, updated and restarted by it. After the restart during a build, LazyVM waits, up to `GuestWaitMinutes`, until Windows has stopped restarting and automatic sign-in has signed the guest account in, before it goes on to phase 8. If automatic sign-in is off in the VM, it does not wait for the sign-in, and phase 8 leaves the Visual Studio settings to nightly maintenance unless you sign in yourself.

### The nightly security scan

The last step of each night's maintenance checks the VM's security. It **only reports**: it changes nothing in the VM except the findings file on its desktop and the task that opens it. Every finding says how to fix it.

What it checks:

- **Microsoft Defender:** a quick scan every night, then whether Defender Antivirus, real-time protection and tamper protection are on, whether its virus definitions are more than 7 days old, and every threat it detected since the last scan.
- **Settings, measured against the Microsoft security baseline:** the firewall profiles, User Account Control, BitLocker on each disk, the old SMB 1 protocol, Network Level Authentication for Remote Desktop, the Guest account, LSA protection, Secure Boot, virtualization-based security (VBS), AutoRun, and whether Windows updates are paused.
- **Automatic sign-in** is on by design ([section 5](#5-the-90-day-cycle), step 12), so it is listed as Info.
- **What happened since the last scan** (the first scan reads back 24 hours), from the event logs and the crash folders. See [What happened since the last scan](#what-happened-since-the-last-scan).
- **The places a program can start itself again**, compared with the known-good baseline recorded after the build: scheduled tasks, services, the Run and RunOnce keys (for all users and for the guest account), the startup folders (All users and the guest account's), WMI event subscriptions, local users and the members of Administrators. See [The persistence baseline](#the-persistence-baseline).

The scan runs in the VM as SYSTEM, with up to 20 minutes for the Defender and settings checks and 15 of them for the quick scan, and up to 10 more for the places programs start from; a quick scan that takes longer is stopped and runs again the next night. A check that cannot be read is logged and the others still run; its findings from the night before stay open rather than being taken as resolved. When the findings cannot be written to the VM, the scan is not kept, so its new findings are still new the next night.

Each finding has these fields, one to a line, so a screen reader reads one at a time:

```
Id: Firewall:Public:Off
Severity: High
Title: The Windows Firewall is off for the Public profile
What we found: The firewall's Public profile is turned off.
Why it matters: Any program on the network can connect to the services running in this VM.
How to fix: Open Windows Security in the VM, choose Firewall and network protection, then Public network, and turn on Microsoft Defender Firewall.
First seen: 2026-11-02 02:40
Status: New
```

- **Severity** is High, Medium, Low or Info.
- **Id** is made from what was found, so the same thing found again has the same Id, and when it changes, so does the Id: `WindowsUpdate:PausedUntil:2026-11-20`, for one, carries the date. Treat Ids as opaque names, not something to take apart. A Defender detection's Id is `DefenderDetection:<threat id>:<detection id>`, so each detection is a finding of its own, whatever name Defender gives the threat; the name is in the title.
- **Where**, only on a finding about files, such as a Defender detection, lists them by full path. The copy on the VM's desktop, which every user of the VM can read, shows only their names.
- **Status** compares the scan with the one before: **New**, **Still open**, or **Resolved** when it is no longer found. A resolved finding is listed once, by the scan that no longer found it. A Defender detection is reported by the scan after it happened, and, for a threat Defender still lists as active, its newest detection stays open; it is resolved once Defender no longer lists the threat as active.

Where you see the findings:

- **On the host:** every finding is in the VM's log, and kept in `Logs\SecurityFindings.json` in the VM's folder. `Get-LazyVMSecurityFinding -Name DevBox` lists them. The dashboard's Security findings window, opened from the VM's window, shows the same list, with the approved findings under it, and approves or revokes the one you choose ([Approving a finding](#approving-a-finding)). While findings of a severity that alerts are open, the first command you run on the VM reminds you in one line, with how many of each severity: `3 security finding(s) on DevBox need attention (1 High, 1 Low, 1 Info).`
- **In the VM:** `LazyVM Findings.html` on the desktop, a page replaced after every scan. A navy header shows the scan time and a summary panel the counts. Each finding has a card of its own, under a heading with its number, severity and title; its stripe and badge show the severity by colour, shape and word, and its status is a chip. The page follows your light or dark setting. Each open finding shows the command that approves it on the host, with a yellow **Copy** button that says **Copied** for two seconds; paste it into PowerShell on the host, not in the VM. The page loads nothing from anywhere. When a scan finds something **new** of a severity that alerts (every severity, unless `GuestSecurityScanAlertSeverity` says otherwise), the page opens in Microsoft Edge the next time you sign in, connect (at the console, in VMConnect or by Remote Desktop) or unlock the VM, once for that scan; it does not open again until a later scan finds something new, and a scan that finds nothing new does not stop it opening. A scheduled task in the VM, `LazyVM-SecurityFindings`, does this, in your own session with your normal rights; what it runs is in the task itself, not in a file anyone could change. There is no notification.

```powershell
Get-LazyVMSecurityFinding -Name DevBox
Get-LazyVMSecurityFinding -Name DevBox | Where-Object Status -ne 'Resolved'
```

`GuestSecurityScan = false` in the VM's `VM.json` turns the scan off. The findings file and the task that opens it stay in the VM as they are.

#### What happened since the last scan

The scan also reads the events and files written since the previous scan collected. Only who, what and when leave the VM: never a script's text, a command line or a file's content.

| Id starts with | Severity | What it means |
|---|---|---|
| `LogCleared:` | High | The Security log was cleared (event 1102), or another log was (event 104 in the System log). |
| `SignIn:BruteForce:` | High | At least 5 failed sign-ins (event 4625, wrong password or unknown user) for one account from one source within 5 minutes, then a successful one (event 4624: interactive, network or remote) for that account from that source within 5 minutes of the last failure. It names the account, the source, the number of failures and the time of the success. Failures that no success follows are not reported. |
| `SignIn:Spraying:` | Medium | At least 3 accounts failing from one source within 5 minutes, then one of them signing in from there within 5 minutes. |
| `AccountChange:AdminAdded:` | High | A user was added to Administrators (event 4732). |
| `AccountChange:UserCreated:` | Medium | A user was created (event 4720). |
| `AccountChange:ServiceInstalled:` | Medium | A service was installed (events 7045 and 4697). Sysmon's, which LazyVM installs, is left out. |
| `Sysmon:LsassAccess:` | High | A program opened LSASS with the access that reads its memory (Sysmon event 10). LazyVM's Sysmon configuration records only that. |
| `Sysmon:RemoteThread:` | Medium | A program started a thread in another process (Sysmon event 8). |
| `Sysmon:StartedFromTemp:` | Low | A program ran from a Temp or Downloads folder (Sysmon event 1). One finding for each program, however often it ran. |
| `PowerShellScript:` | Medium | A script block (event 4104, in Windows PowerShell's or PowerShell 7's log) that starts PowerShell with an encoded command, decodes text and runs it, downloads text and runs it, or builds its text one character at a time. The finding names the script block, so you can read it in Event Viewer. |
| `CrashDump:` | Low | New files in `Minidump`, `LiveKernelReports` or the Windows error reporting folder. One finding for each folder. |

An event is reported by the scan after it happened, and is resolved by the scan after that: it does not stay open. Approving one covers only that occurrence. Defender's own detections (events 1116 and 1117) are not read from the log: Defender's list of detections, above, already has each one.

#### Which severities alert you

`GuestSecurityScanAlertSeverity` in the VM's `VM.json` lists the severities that alert you: a new finding of one of them opens the findings file in the VM, and an open one is in the host reminder. By default it is every severity:

```json
"GuestSecurityScanAlertSeverity": ["High", "Medium", "Low", "Info"]
```

`["High", "Medium"]` alerts only for those, and `[]` never alerts. Whatever it says, every finding is still in the log, in `Get-LazyVMSecurityFinding` and in the findings file. The config templates do not set it, so a new VM alerts for everything until you change it; `Export-LazyVMTemplate` carries your choice into a template of your own.

Automatic sign-in is always found, as Info, so the first build approves it for you, with the reason "LazyVM turns on autologon by design". It is listed by `Get-LazyVMSecurityFinding -Name DevBox -Approved`, and `Revoke-LazyVMSecurityFinding -Name DevBox -Id 'AutoLogon:Winlogon:On'` undoes it; a later build does not approve it again. A VM built before LazyVM did this gets it at its next build.

#### The persistence baseline

Malware that gets in usually makes sure it starts again: it adds a scheduled task or a service, an entry in a Run key or the startup folder, a WMI event subscription, or an account of its own. LazyVM records all of these as the **known-good baseline** and keeps it in `Config\SecurityBaseline.json` in the VM's folder:

- **The first build** records it, at the end of `Build-LazyVM`. Running `Build-LazyVM` again, with `-FromPhase` or not, never makes a change known-good: it only adds an area the baseline lacks.
- **A rebuild** reads the new VM after the build and before the restore, adds what the old baseline knew, and keeps the result only once the rebuild has passed its check. So something the restore puts back is known only if it was known before, and a rebuild that is rolled back keeps the old baseline.
- **The nightly scan** records an area the baseline lacks, such as on a VM built before LazyVM had a baseline, or one the guest could not read until then. It reports nothing for that area that night.
- Nothing ever writes an empty baseline over one that is there.
- **A baseline kept by LazyVM 6.6.0** is upgraded, never recorded again from the VM. Its fingerprints were made another way, so only the item names it knew are kept. The first scan after the update takes an item whose name it knew as known, with its new fingerprint, and logs `baseline upgraded`; an item whose name it did not know is reported as new, and a name it knew that is gone, as removed.

Every night the scan compares them with the baseline and reports each one that is **new** or **changed**:

```
Id: ScheduledTask:\Updater:3f9a1c2b7d4e8f0a6b5c4d3e2f1a0b9c8d7e6f5a4b3c2d1e0f9a8b7c6d5e4f3a
Severity: Medium
Title: New scheduled task: \Updater
What we found: The scheduled task \Updater was not there when LazyVM recorded the baseline on 2026-11-02 02:40. It starts the program under Where.
Where: C:\Tools\updater.exe
Why it matters: Malware often adds or changes a scheduled task, so it starts again after a restart.
How to fix: In the VM, open Task Scheduler, find the task by its path, and look at what it runs. If you do not know it, disable it, and run a full Defender scan. If you know it and expect it, approve it on the host with Approve-LazyVMSecurityFinding and this Id. LazyVM then stops reporting it until it changes.
First seen: 2026-11-03 02:40
Status: New
```

- **The Id** is the area, the item's name, and a fingerprint: the SHA-256 of what it runs. That is its command line and the account it runs as; for a service, its program, DLL, start type and what it does when it fails; a startup item's contents; a subscription's query and command; and, for anything that points into a folder users can write to, the program file itself. When any of that changes, such as a service's program path, the Id changes, and the change is reported. A version number in a folder name is left out of the fingerprint, so an update that moves a program to its new version's folder, as Defender and Edge do, is not a change, except in a folder users can write to. Of what the fingerprint is made from, only the program's path leaves the VM, never the arguments, which could hold a password.
- **Folders users can write to** are the user profiles, the Windows temporary folder, any network path, a path written with one of a user's own variables, such as `%APPDATA%`, and a place in `ProgramData` whose access lets a user change it. For that last, LazyVM reads the access of the file and of each folder above it below `ProgramData`: if any lets Users, Authenticated Users, Everyone, INTERACTIVE or the guest account write, append, delete, create or change permissions, it counts. `ProgramData` itself is left out, since it lets every user make a folder of their own. So Defender's protected folder there does not count, and a vendor's folder anyone can write to does. Every path on an item's command line counts, not only its program's.
- **A GUID in a scheduled task's name** is left out and shown as `{GUID}`, in the Id too. Windows re-creates some of its own tasks, such as its per-user `\SoftLanding\<SID>\...-{GUID}` tasks, under a new GUID with the same content. So a task that only got a new GUID is not new or removed; one that runs something else is reported as changed. To find it in Task Scheduler, look in its folder for the name before the GUID.
- **Severity:** a new member of Administrators and a WMI event subscription are High; so is anything that points into a folder users can write to. Everything else is Medium.
- **What cannot be read is a finding too.** An item LazyVM cannot read, perhaps because something stopped SYSTEM reading it, has the Id `<area>:<name>:unreadable` and is always reported. So is a link (reparse point) in a startup folder, which LazyVM never follows (`...:link`). A startup folder that is a link, or is inside one, cannot be read at all. An area the guest cannot read two scans running, such as the guest account's Run keys while it is not signed in, is a Medium finding, `UnreadableArea:<area>`, until it can be read again.
- Text from the VM, such as an item's name, is shown with its control and format characters written out as `\u{XXXX}`, so a name cannot break a line of the log or of the findings file, or change what a screen reader says.
- What was **removed** is reported too, as `<area>:<name>:removed`: Low, or High when it is one of Defender's or Sysmon's own scheduled tasks or services (for Sysmon, any service whose name begins with `Sysmon`, as LazyVM's Sysmon set-up finds them), which malware turns off. Approve one you removed yourself.
- LazyVM's own tasks are part of the baseline, `LazyVM-SecurityFindings` included, except the one the scan runs as.
- **When the baseline file cannot be read**, LazyVM never writes over it. The scan counts every persistence area as not read and leaves the file alone, and the log says so each night. Approving or revoking a finding, or the next build, moves the file aside to `SecurityBaseline.json.bad` and stops, saying so; after that, the next build or scan records a new baseline. Every change to the file is made under a lock, so a scan and an approval at the same time do not undo each other.

Installing software adds services and tasks, so expect findings after you install something. Approve the ones you expect.

#### Approving a finding

`Approve-LazyVMSecurityFinding` accepts a finding you expect. It records the Id, the severity, the title, the date and your reason in `Config\SecurityBaseline.json`, and nothing of what was found. Do not put a password in the reason. It asks first, naming the finding (`-Confirm:$false` does not), and `-WhatIf` shows what it would do. Only an open finding of the last scan can be approved. One that cannot, in a pipeline, is reported as an error, and the rest are still approved; `Revoke-LazyVMSecurityFinding` does the same. Choose findings by their Id, not their title: a title is made from names that whatever is in the VM chose.

```powershell
Approve-LazyVMSecurityFinding -Name DevBox -Id 'Service:MySvc:3f9a1c2b7d4e8f0a6b5c4d3e2f1a0b9c8d7e6f5a4b3c2d1e0f9a8b7c6d5e4f3a' -Reason 'my own service'
Get-LazyVMSecurityFinding -Name DevBox | Where-Object Id -like 'Service:MySvc:*' | Approve-LazyVMSecurityFinding
Get-LazyVMSecurityFinding -Name DevBox -Approved
Revoke-LazyVMSecurityFinding -Name DevBox -Id 'Service:MySvc:3f9a1c2b7d4e8f0a6b5c4d3e2f1a0b9c8d7e6f5a4b3c2d1e0f9a8b7c6d5e4f3a'
```

- An approved **setting or persistence item** is not reported while the scan finds it with the same Id. When it changes, its Id changes, so the change is reported, and the approval ends.
- An approved **event**, such as a Defender detection, covers that one occurrence. Another one has an Id of its own and is reported.
- Once a scan no longer finds an approved finding, because it changed, was fixed or is over, its approval ends; the log says so. An approval of an area the guest could not read that night is kept.
- The finding leaves `Get-LazyVMSecurityFinding` and the reminder at once. `LazyVM Findings.html` in the VM still lists it until the next scan replaces the page. The log of each scan says how many approved findings it left out.
- A rebuild keeps the approvals. An approved persistence item the rebuilt VM still has keeps its approval.
- `Revoke-LazyVMSecurityFinding` undoes an approval. The next scan reports the finding again, as new, if it still finds it.
- In the dashboard, choose the finding in the VM's Security findings window and press **Approve...**: it asks for the reason, then asks first, naming the finding's Id and severity. **Revoke...** under the approved findings undoes one, after asking. A resolved finding cannot be approved.

### Why rearm first

Windows allows an evaluation period to be reset a limited number of times. Each reset buys another full 90 days for the price of a restart, with no rebuild and nothing to migrate. With five rearms available, that is roughly 450 days before a rebuild is needed at all. Checking this first is the difference between a restart and a multi-hour rebuild.

### What a rebuild does

1. Captures the VM's state to `D:\DevVM\DevBox\State` on the host.
2. Shuts the VM down gracefully.
3. Renames the old Windows disk aside. It is never deleted at this stage.
4. Builds a new VM and installs Windows unattended from a generated answer file.
5. Unlocks the SQL data disk, the Dev Drive and the User disk with their stored BitLocker recovery passwords, and turns on auto-unlock for the new `C:`. If a disk stays locked, the rebuild stops here, before anything is restored onto it, and the old disk is kept.
6. Installs everything in the VM's tooling list, and lists anything that has to be installed by hand.
7. Runs post-configuration: the data disk, SQL data files and Visual Studio settings.
8. Restores the capture, databases included.
9. Verifies the result against the capture.
10. Deletes the retired disk only if every build step succeeded and verification passed.

> **Important**
> If verification fails, the old disk is kept, and the log gives the exact commands to roll back to it. A failed rebuild is recoverable. The old disk's `C:` is BitLocker-encrypted for the old VM's TPM, so on the first start after rolling back it asks for its recovery password: the `OS disk` one recorded before the rebuild, from `Get-LazyVMCredential -Name DevBox -RecoveryPassword`.

Verification checks that:
- the VM exists, is running and can be reached;
- every Visual Studio Installer product in the tooling list, and SQL Server, is installed;
- every captured database is back online;
- the data disk and the Dev Drive are mounted.

### Running a rebuild by hand

```powershell
Invoke-LazyVMRebuild -Name DevBox
```

It asks for confirmation first. Budget a couple of hours: the Windows install and Visual Studio are the bulk of it.

## 6. What each phase does

`Build-LazyVM` runs phases 0 to 8 in order, skipping work that is already done. Use `-FromPhase` to start partway through.

| # | Phase | What it does |
|---|---|---|
| 0 | Service check | Verifies the Hyper-V host services. Fixes only `vmms` and `vmcompute`. The guest-side integration services are reported, not reconfigured, because Manual is correct for them on a host. |
| 1 | Readiness | CPU, SLAT, memory and free space. Space is measured on the volumes actually used, and sized from the settings. |
| 2 | Hyper-V | Turns Hyper-V on if needed. If the host must restart, a startup task resumes the build at phase 3 by itself. |
| 3 | Folders | Creates the folders under the LazyVM folder. |
| 4 | Installation media | Verifies the Windows ISO by its file signature. Downloads the SQL Server ISO if it is missing, checking it before replacing any existing copy. Visual Studio and SSMS are downloaded inside the VM in phase 7, from their channel's bootstrapper. |
| 5 | Disks | Creates the SQL data disk, the Dev Drive and the User disk, each if missing. An existing disk is never overwritten. |
| 6 | VM | A Generation 2 VM with Secure Boot, a TPM, `vCPU` processors (4 by default) and dynamic memory, plus, for a new VM, a disc carrying the unattended Setup answer file and a generated guest account. The answer file also switches Windows 11 24H2 to the previous version of Windows Setup, because the new Setup does not reliably follow answer files. |
| 7 | Installs | In this order: <ol><li>Waits for Windows to finish installing, then deletes the answer-file disc, which holds the guest password.</li><li>Makes `C:` use the whole OS disk: moves the recovery partition to the end of the disk and extends `C:` up to it, after taking a checkpoint. This works with BitLocker on.</li><li>Attaches and prepares the data disk, the Dev Drive and the User disk, marks the Dev Drive as trusted again, and puts the personal folders on the User disk. A disk BitLocker has locked, as after a rebuild, is unlocked first with its stored recovery password.</li><li>Turns BitLocker on for `C:`, then for the data disk, the Dev Drive and the User disk, with auto-unlock ([BitLocker](#bitlocker)).</li><li>Turns on Enhanced Session Mode, removes the built-in apps in `GuestRemoveApps`, and applies the appearance and Developer Mode settings.</li><li>Turns on Sysmon ([Sysmon](#sysmon)), and sets the event logs, audit policy and PowerShell logging ([Event logging](#event-logging)).</li><li>Installs the VM's tooling list: Visual Studio Installer products with their workloads, components and extensions, then SQL Server, then winget packages, then official installers ([section 9](#what-a-build-installs-and-what-it-cannot)).</li><li>Installs Windows updates, restarting the VM if they need it ([Windows updates](#windows-updates)).</li><li>Records what is installed as the VM's tooling list, if it has none yet.</li></ol>Anything already present is skipped, and anything that must be installed by hand is listed. SQL Server is installed from its ISO, placed in the VM's DVD drive for the install. |
| 8 | Configuration | 8a prepares the SQL data disk, 8b moves existing databases from `C:` onto it (`MoveSqlDataToDataDisk`), and 8c answers Visual Studio's first launch and imports its settings ([Visual Studio settings](#visual-studio-settings)). A step that fails does not stop the others. Databases come back with the restore that follows, in a rebuild or `Restore-LazyVMState`. |

Capture (`Save-LazyVMState`) and restore (`Restore-LazyVMState`) run on their own, and as part of a rebuild.

## 7. Files and folders

On the host, everything lives under the LazyVM folder: one folder for each VM, named after it, and `Shared` for what every VM uses. The table shows the default layout under `D:\DevVM`. An item you have moved by giving its setting a full path is wherever you put it.

```
D:\DevVM\
  Shared\
    Config\         LazyVM.Settings.json and the schema
    ISO\            Win11Ent_Eval.iso
    Installers\     the SQL Server ISO
    Templates\      your config templates, and DevBox-latest.json
  DevBox\
    Config\         VM.json, VM.Template.json, History\, SecurityBaseline.json
    Virtual Machines\
    Checkpoints\
    Disks\          DevBox-OS.vhdx, DevBox-SQL.vhdx, DevBox-DevDrive.vhdx, DevBox-User.vhdx, DevBox-Seed.iso
    State\          manifest.json, Captures\<stamp>\ (the newest three)
    Backups\        VisualStudio.vssettings, DevBox-User.vhdx
    Credentials\    guest.cred, certs.cred, environment.cred, appsettings.cred, bitlocker.cred
    Logs\           DevBox.log, SecurityFindings.json
```

| Path | Purpose |
|---|---|
| `D:\DevVM\Shared\Config` | The shared template `LazyVM.Settings.json`, used to create new VMs, and the schema beside it. |
| `D:\DevVM\Shared\ISO` | The Windows installation ISO. |
| `D:\DevVM\Shared\Installers` | The SQL Server ISO. |
| `D:\DevVM\Shared\Templates` | Your own config templates, and the one LazyVM keeps for each VM, `<VM>-latest.json` ([The template that follows each VM](#the-template-that-follows-each-vm)). |
| `D:\DevVM\DevBox` | Everything that belongs to the VM DevBox. Removing the VM deletes this folder. |
| `D:\DevVM\DevBox\Config` | The VM's configuration (`VM.json`), which includes its tooling list, the one it was first built from (`VM.Template.json`), and `History`: the three latest versions of `VM.json`, plus any older one a tooling restore point still needs. `SecurityBaseline.json`: the security scan's known-good baseline and the findings you approved ([The persistence baseline](#the-persistence-baseline)). |
| `D:\DevVM\DevBox\Virtual Machines` | The VM's Hyper-V configuration. |
| `D:\DevVM\DevBox\Checkpoints` | The VM's checkpoints: the tooling restore points and any you take by hand. Automatic checkpoints are off. |
| `D:\DevVM\DevBox\Disks` | The Windows disk, the 100 GB SQL data disk, the Dev Drive, the 20 GB User disk and the answer-file disc, with the checkpoint disks (`.avhdx`) Hyper-V keeps beside them. The SQL data disk, the Dev Drive and the User disk persist across rebuilds: they carry the databases and their backups, your working source, and your personal folders. |
| `D:\DevVM\DevBox\State` | Captured state: each capture in a folder of its own, `Captures\<stamp>`, with its own manifest, and the newest three kept. `manifest.json` is a copy of the newest capture's manifest, the one a restore reads. Also `reinstall-by-hand.txt`, and the inventories `Get-LazyVMTooling` saves. Never touched by a rebuild. |
| `D:\DevVM\DevBox\Backups` | The Visual Studio settings backup, and the nightly copy of the User disk unless `BackupDir` puts it elsewhere. |
| `D:\DevVM\DevBox\Credentials` | The VM's encrypted account and certificate credentials, and its disks' BitLocker recovery passwords. |
| `D:\DevVM\DevBox\Logs` | `DevBox.log`: every run for that VM appends here. Set aside at 5 MB. `SecurityFindings.json`: the last security scan's findings ([The nightly security scan](#the-nightly-security-scan)). |

`Shared` cannot be used as a VM name.

The module itself is installed in `%ProgramFiles%\LazyVM\Modules\LazyVM`. Nothing of yours is kept there.

### Inside the VM

| Path | Purpose |
|---|---|
| `C:` | Windows, Visual Studio, SQL Server binaries. |
| `D:` | The SQL data disk: `SQLData`, `SQLLog` and `SQLBackup`. `tempdb` stays on C:, since SQL Server recreates it at every start. |
| `W:` | The Dev Drive: working repositories, package caches, build output. |
| `U:` | The User disk: `Documents`, `Desktop` and `Downloads` are redirected here, and `%USERPROFILE%\.ssh` and `%USERPROFILE%\source\repos` are links to folders here. |
| `C:\Program Files\LazyVM\Staging` | Where LazyVM stages the files it copies in and out of the VM: installers, setup files, capture and restore archives. Only administrators and SYSTEM can change or read it. |
| `C:\Program Files\LazyVM\Tasks` | A folder for each of LazyVM's scheduled tasks, with the script it runs and the files it is given, and an `Output` folder with its result and transcript (`<task>.log`). Only administrators and SYSTEM can change them. A task that runs as the guest account, not elevated, lets that account read its folder and change only its `Output`. |
| `C:\Users\Public\Desktop\LazyVM Findings.html` | The last security scan's findings, on every user's desktop ([The nightly security scan](#the-nightly-security-scan)). |

LazyVM checks that `C:\Program Files\LazyVM` and its `Tasks` folder can be changed only by administrators, SYSTEM and TrustedInstaller, and stops, changing nothing, when they can be changed by anyone else. A staging or task folder that is not as LazyVM made it is moved aside, never deleted, and made again; the log says so.

Earlier versions used `C:\LazyVMSetup` (the `GuestSetupDir` setting), which any user of the VM could change. LazyVM no longer uses it or the setting, and leaves the folder alone. You can delete it in the VM.

### Credential storage

Account and certificate passwords, the secrets recorded from the guest and the BitLocker recovery passwords are encrypted with Windows DPAPI for this computer, with LazyVM's own entropy, in each VM's `Credentials` folder. Both you, in an elevated PowerShell, and the scheduled tasks, running as SYSTEM, can decrypt them; copied to another computer they are useless.

What keeps other accounts out is the LazyVM folder: it is open to you and SYSTEM only, so another standard user cannot open the files. A local administrator can, by taking ownership or running as SYSTEM, and could then decrypt them. Keep a copy of the BitLocker recovery passwords offline too: see [Keeping the recovery passwords offline](#keeping-the-recovery-passwords-offline).

### BitLocker

Every persistent disk is encrypted with BitLocker, so each VM's data stays its own, except when it is handed to the VM that replaces it in a rebuild.

- `C:` is encrypted with the VM's virtual TPM, so it unlocks itself when the VM starts. It has to be: a data disk can unlock itself only once `C:` is encrypted. BitLocker will not use the TPM while a DVD drive holds bootable media, so LazyVM first ejects the Windows ISO the build attached, and the log says so. The drive itself stays.
- The SQL data disk, the Dev Drive and the User disk are each protected by a recovery password and unlock themselves once `C:` is unlocked (auto-unlock).
- Windows 11 may have encrypted the disks already, with its protection left off ("waiting for activation"). LazyVM then gives each disk its recovery password, adds the TPM to `C:`, and turns protection on, and the log says so for each disk. A `C:` that Windows Update has suspended until the next restart is left for Windows to resume.
- A disk formatted in the same run, such as a new VM's, has only its used space encrypted. A disk that already holds data, such as an older VM's on its first maintenance run after LazyVM gained BitLocker, is encrypted whole. Either way, encryption runs in the background in the VM, and nothing needs editing in `VM.json`.
- Auto-unlock belongs to the `C:` that turned it on, so a rebuilt VM cannot unlock the disks by itself. It unlocks each one with its stored recovery password, then turns auto-unlock on for its own `C:`. If a disk stays locked, the rebuild stops before restoring anything onto it.
- If BitLocker cannot be turned on for a disk, the disk is left as it was, the log says why, and the next run tries again. Nothing else stops. While `C:` cannot be encrypted, for example in a VM without a TPM, the data disks are left unencrypted.

Each recovery password is made on the host and stored, encrypted, in `Credentials\bitlocker.cred` before the disk is encrypted with it, keyed by the disk's GPT disk GUID. The passwords of earlier OS disks are kept too, so a retired disk can still be opened. They are never written to `VM.json` or the log. To read them, as an administrator:

```powershell
Get-LazyVMCredential -Name DevBox -RecoveryPassword
```

Windows keeps its recovery tools (Windows RE) on a partition of their own after `C:`, because it refuses them on a BitLocker-encrypted volume. Extending `C:` keeps it that way.

### Keeping the recovery passwords offline

LazyVM's copy of the recovery passwords is only in its credential store. If that is lost (your Windows profile is deleted, the host's disk fails, or the DPAPI keys are lost), the VMs' encrypted disks cannot be unlocked, and everything on them is gone. Keep a copy somewhere else, offline, such as on a USB drive kept somewhere safe:

```powershell
Export-LazyVMRecoveryKey -Path E:\LazyVM-recovery-keys.txt
```

This writes every VM's recovery passwords to that file; `-Name DevBox` writes only that VM's, and `-Name Dev*` those of every VM whose name starts with `Dev`. A recovery key, in the command's name and its reminders, is a disk's 48-digit recovery password. The file is plain text, one field per line, so a screen reader reads it one field at a time:

```
VM: DevBox

  Disk: OS disk
  Disk GUID: {6F1C...}
  Key ID: {3A7B2C1D-...}
  Recorded: 2026-10-01
  Recovery password: 123456-...
```

When BitLocker asks for a recovery key, it shows the start of a key ID: type the recovery password listed under the same key ID. A key ID shows as "not known yet" until the next maintenance run has read it from the VM; the password is right either way.

- Anyone with the file can unlock the disks. Keep it offline, not on the host or in the cloud. LazyVM warns, and still writes, when the file is inside the LazyVM folder or in OneDrive, since a copy there is lost with the folder or copied off the computer.
- An existing file is never written over unless you add `-Force`, and `-Force` replaces it rather than adding to it. So with `-Name`, any other VM's keys in that file are gone, and LazyVM warns you; keep one file for every VM by leaving `-Name` out. `-WhatIf` shows what would be written, without writing.
- LazyVM records in `Config\RecoveryKeyExport.json`, in the VM's folder, which keys the file held: their disk GUIDs and key IDs, never the passwords. `Get-LazyVMRecoveryKey -Name DevBox` lists each of the VM's keys with `Exported`, true when that file held it, and no password; the dashboard's Recovery keys window shows the same list, and exports from it.
- A key not in that record, such as a new disk's after a build or a rebuild, or one BitLocker gave a new key ID, is reminded of until you export again: at the end of `Build-LazyVM`, in the maintenance log, in one line at the start of the next command you run on the VM, and by `Test-LazyVM`. Each reminder is one line, shown once per command (again only if more keys need exporting), and gives the command that exports every VM: `Export-LazyVMRecoveryKey -Path <a file on a USB drive>`. Export to the same file with `-Force`, or to a new one, and keep the newest. A key exported before its key ID was known is reminded of once more, so the file can show it.

### Sysmon

Each VM runs the [Sysmon built into Windows 11](https://learn.microsoft.com/windows/security/operating-system-security/sysmon/overview). It records what happens in the VM, such as programs started, network connections from unusual places, and files and registry keys that malware uses to stay, so you can look back if something odd happened. It only records: it blocks nothing and raises no alerts.

- **Where the events are:** Event Viewer, under **Applications and Services Logs > Microsoft > Windows > Sysmon > Operational**. They stay in the VM; nothing is sent anywhere. The log holds at least 256 MB, then overwrites the oldest events: the same rule as the other logs ([Event logging](#event-logging)), so a log you made bigger keeps its size.
- **The configuration:** [SwiftOnSecurity's sysmon-config](https://github.com/SwiftOnSecurity/sysmon-config) (Creative Commons Attribution 4.0), copied into LazyVM at a fixed commit as `Data\Sysmon\sysmonconfig.xml`, never downloaded. LazyVM's additions, marked `LazyVM:` in the file, leave out the build noise of Visual Studio, MSBuild, the .NET SDK, NuGet and SQL Server, and record a program opening LSASS with the access that reads its memory, which the [security scan](#what-happened-since-the-last-scan) looks for. What those programs start elsewhere, such as a build event's `cmd.exe` or a SQL Agent job step, is still recorded.
- **Checked every night:** every build and every night, LazyVM turns the Sysmon feature on if it is off, installs Sysmon if it is missing, applies the configuration if LazyVM ships a newer one than the VM last got, and sets the log size if it changed. Nothing restarts. If you change Sysmon's configuration by hand with `sysmon -c`, LazyVM does not notice and leaves it until it next ships a new configuration.
- **When it cannot:** Windows ISOs from before February 2026 have no built-in Sysmon; LazyVM logs that and tries again each night, so Sysmon starts once Windows Update brings it. A standalone Sysmon from Sysinternals cannot run beside the built-in one, so LazyVM leaves it alone and says so in the log. Nothing here ever stops a build or a maintenance run.

### Event logging

Each VM keeps the event logs, the audit policy and PowerShell logging at the [Microsoft security baseline for Windows 11](https://learn.microsoft.com/windows/security/operating-system-security/device-management/windows-security-configuration-framework/windows-security-baselines) (version 25H2), so Windows records what you would want to look back at if something odd happened. Everything stays in the VM; nothing is sent anywhere.

- **Log sizes:** Application and System hold 32 MB, Security 192 MB, as the baseline sets. Windows PowerShell holds 32 MB, and the Operational logs of Windows PowerShell and of PowerShell 7 (`PowerShellCore/Operational`, only where PowerShell 7 is installed) 256 MB each, as Sysmon's does, because script block logging fills them. Each overwrites its oldest events when full, so logging never stops and old logs never fill `C:`.
- **Audit policy:** the baseline's advanced audit policy, such as logons, account and group changes, process creation (event 4688), changes to the audit policy itself and firewall rule changes. The command line of each process started is recorded with it.
- **PowerShell:** script block logging (event 4104 in the Operational log of Windows PowerShell, and of PowerShell 7 where it is installed, which has policy keys of its own) records the code each script runs. Module logging stays off, as in the baseline: it records the values every command is given, which would put the passwords LazyVM passes inside the VM, such as BitLocker recovery passwords, in the log in clear text.
- **Checked every night:** every build and every night, LazyVM puts back only what is missing. A log you made bigger keeps its size, and auditing you turned on is never turned off. Nothing restarts. `GuestEventLogging` set to `false` leaves all of it as it is.
- **When it cannot:** a failure is logged and the next night tries again. Nothing here ever stops a build or a maintenance run.

### Visual Studio settings

A build applies your captured Visual Studio settings (`Backups\VisualStudio.vssettings`) in step 8c. On a new VM, Visual Studio has never been opened, and its first-launch dialog (sign-in and theme) would block the import. So the build first opens Visual Studio once in the guest account's desktop session and answers that dialog with Windows UI Automation: **Skip and add accounts later**, the default theme, then **Start Visual Studio**. Visual Studio then closes itself and the settings are imported straight away. This takes up to 10 minutes.

If any of that does not go as expected (a control is not found, or it takes too long), the build stops Visual Studio and everything it started, says why in the log, and carries on; it never fails because of this. The settings import is then retried automatically, as below, and you do not have to import anything by hand.

- **What to do then:** open Visual Studio once in the VM, answer its first-launch dialog, and close it.
- **What happens next:** each night, maintenance applies the settings once Visual Studio has been opened and closed, the guest account is signed in, and Visual Studio is not open, so an IDE you have open is never touched. The log says each night which of these it is waiting for, or that the settings were applied.
- **If it cannot within 7 nights:** counted from the first night maintenance finds Visual Studio has been opened, it tries for 7 nights. After that it stops, keeps the settings Visual Studio has, records them as applied, and logs one warning saying why; the next capture saves them as the settings backup. Import the backup yourself (Tools -> Import and Export Settings) if you still want it. Until Visual Studio has been opened, maintenance just waits, however long that takes.
- **After that:** the VM records, per Visual Studio installation and guest account (under `HKCU\SOFTWARE\LazyVM\VisualStudioSettings`), that the settings are applied, so maintenance does not apply them again; a rebuild or `Restore-LazyVMState` does, and starts a new 7 nights if it cannot. While the import is still waiting, captures keep the settings backup rather than replacing it with a new install's defaults.
- **VMs built before LazyVM recorded this:** they record nothing yet. If there is a settings backup, maintenance treats their settings as waiting too and applies the backup once, the same way and with the same 7-night limit; until then, captures keep the backup. With no backup, maintenance leaves their settings alone (applying would reset them to the defaults) and says so in the log, and the next capture saves them as the backup.
- `InstallVisualStudio = false` turns all of this off.

#### Checking the first-launch controls

The build finds the dialog's buttons by their UI Automation id (`AutomationId`), which does not change with Visual Studio's language. The ids LazyVM uses are in one table, `$script:VisualStudioFirstLaunchControl` in `src\LazyVM\Private\Installation\VisualStudioFirstLaunch.ps1`, and have not yet been confirmed on a real VM. To see the real ones:

1. In the VM, open Visual Studio for the first time and leave its first-launch dialog showing.
2. Open **Windows PowerShell** (not PowerShell 7) and run:

   ```powershell
   powershell.exe -ExecutionPolicy Bypass -File "C:\Program Files\LazyVM\Tasks\LazyVM-VSFirstLaunch\VisualStudioFirstLaunch.ps1" -TreePath "$env:USERPROFILE\Desktop\VSFirstLaunch.txt"
   ```

3. Answer that screen, and run the same command again on each later screen.

Each run adds every Visual Studio window's tree to the file, one line per element with its control type, name, `AutomationId` and class name, and changes nothing. The build copies the script to its task's folder, `C:\Program Files\LazyVM\Tasks\LazyVM-VSFirstLaunch`, when it first tries the first launch. When the build's own attempt does not match, it writes the same description of the windows Visual Studio had open to `Output\VisualStudioFirstLaunch.txt` in that folder.

## 8. Settings

Settings live in three kinds of JSON file:

- **The shared template**, `Shared\Config\LazyVM.Settings.json`. Every setting has a default; list here only the ones you want to change. It is used only to create a VM: changing it never affects a VM that already exists.
- **Config templates**: the built-in ones in the module's `Data\Templates` folder, and your own in `Shared\Templates`. `New-LazyVM -ConfigTemplate <Name>` or `Build-LazyVM -ConfigTemplate <Name>` applies one over the shared template when it creates a VM. See [Starting from a config template](#starting-from-a-config-template).
- **Each VM's configuration**, `<Name>\Config\VM.json`. It holds every setting for that one VM, filled in from the shared template when the VM is created, and is the VM's one source of truth from then on. A rebuild uses it, and `New-LazyVM -From` copies it. To change a setting for an existing VM, change it here.

A shared template changing two settings looks like this:

```json
{
  "$schema": "./LazyVM.Settings.schema.json",
  "MemMaxGB": 24,
  "DevDriveSizeGB": 300
}
```

In a VM's `VM.json`, the first line is `"$schema": "../../Shared/Config/LazyVM.Settings.schema.json"`. Leave the `$schema` line as it is: it points your editor at the schema.

### A VM's configuration is kept up to date

LazyVM keeps `VM.json` describing the VM as it is, so you never have to:

- Before every build, maintenance run and rebuild, any setting `VM.json` lacks is filled in from the shared template. That covers a VM created before `VM.json` held every setting, and a setting added by a newer LazyVM. The log says which.
- Every time LazyVM changes `VM.json`, the version it writes is kept in `<Name>\Config\History\VM-<date>-<time>.json`, so you can see what changed and go back. The three latest versions are kept, and any older one a tooling restore point still needs ([section 9](#9-tooling-and-going-back)). The original configuration is never pruned from anywhere: it is `VM.Template.json` ([What the VM was built from](#what-the-vm-was-built-from)), written at the first build and never changed.
- A `VM.json` that cannot be read is never written over. The run uses the last copy that loaded cleanly and logs the problem.
- It records which disk inside the VM is the SQL data disk, which is the Dev Drive and which is the User disk (see below).

### How LazyVM finds the SQL data disk, the Dev Drive and the User disk

Preparing these disks can initialise and format them, so LazyVM finds each one by what `VM.json` records about it, never by its size:

1. **Its GPT disk GUID** (`SQLDiskGuid`, `DevDriveGuid`, `UserDiskGuid`), recorded the first time the VM prepares the disk.
2. **Its SCSI location** (`SQLDiskScsiLocation`, `DevDriveScsiLocation`, `UserDiskScsiLocation`), recorded when LazyVM attaches the disk to the VM. This is how a new, empty disk is found. Windows in the VM reports it as the disk's LUN.
3. **Only as a last resort, its `.vhdx` file**: where Hyper-V shows that file attached right now. This is how a VM built before LazyVM recorded disks finds them once; from then on it has a GPT disk GUID.

If no disk matches, or the disk at the recorded location has a different GPT disk GUID, the run stops and says so. It initialises or formats nothing. Check in Hyper-V Manager that the disk is attached to the VM's SCSI controller.

Leave these six settings as they are. `New-LazyVM -From` never copies them, because the new VM's disks are its own.

### What the VM was built from

The first time a VM is built (or, for a VM made before this existed, its next build, maintenance or rebuild), its `VM.json` is copied to `VM.Template.json` beside it. That copy is never changed, so you can compare it with the living file to see everything that has changed since:

```powershell
code --diff D:\DevVM\DevBox\Config\VM.Template.json D:\DevVM\DevBox\Config\VM.json
```

### Editing settings

Open the files in VS Code (or any editor that understands JSON Schema). The schema, `Shared\Config\LazyVM.Settings.schema.json`, holds every setting, its default and a description:

- **Autocomplete.** Start typing inside the braces and the setting names are offered.
- **Descriptions.** Hover over a setting's name to see what it does and its default.
- **Checking.** A misspelled name, a value of the wrong kind or out of range, is underlined as you type.

LazyVM keeps that schema up to date whenever it runs. It never changes the shared template; it changes a VM's `VM.json` only as described below, keeping the earlier version.

To see every setting as a VM uses it, with where each value came from:

```powershell
Get-LazyVMSetting -Name DevBox
Get-LazyVMSetting -Name DevBox -Setting Dev*
Get-LazyVMSetting -Name DevBox | Where-Object Source -ne 'DevBox\Config\VM.json'
```

### Forgiving by design

- Setting names are matched whatever their case: `memmaxgb` works.
- A single value where a list belongs counts as a one-item list.
- Every problem in a file is reported together, with the file and the setting, and nothing from a file with problems is used.
- Each time a file loads cleanly, a copy is kept beside it (`LazyVM.Settings.lastgood.json`, `VM.lastgood.json`). If the scheduled maintenance finds a file broken, it uses that copy and writes the problem to the log, so a typo never stops maintenance. When you run a command yourself, the problem is reported straight away so you can fix it.

### Settings that change after a VM is built

Most settings are applied when a VM is built: changing `vCPU` or `MemMaxGB` in its `VM.json` does nothing to the running VM until it is rebuilt. The other way round, a change made in Hyper-V Manager to the processors, memory, disk sizes or switch is recorded in `VM.json` by the next maintenance run or rebuild, so a rebuild keeps it. Changes you make inside the VM to its tooling, environment, firewall rules, scheduled tasks, SQL logins and application settings are recorded every night too ([section 5](#5-the-90-day-cycle)).

### Making a disk bigger

When C: or a data disk runs low on space, grow the disk with `Resize-LazyVMDisk`. Try it with `-WhatIf` first: it checks everything and lists what would happen, and changes nothing.

```powershell
Resize-LazyVMDisk -Name DevBox -Disk OS -SizeGB 250 -WhatIf
Resize-LazyVMDisk -Name DevBox -Disk OS -SizeGB 250
```

`-Disk` is `OS`, `SQL`, `DevDrive` or `User`. A disk only grows: a size not bigger than it is now is refused. Here is what happens:

1. **Checks.** The VM has that disk and it is attached; the new size is bigger and fits its setting in `VM.json`; the host's drive has room to merge the checkpoints; and while the VM is running, the disk is on its SCSI controller, as on every VM LazyVM builds. Otherwise shut the VM down first.
2. **Checkpoints go.** Hyper-V cannot resize a disk that has checkpoints, and maintenance keeps some all the time. So all the VM's checkpoints are deleted, on every one of its disks, and Hyper-V merges them into the disks. **After that the VM cannot go back to any of them**: `Restore-LazyVMTooling` loses its restore points. They are listed, with their dates, before you are asked to confirm. To keep a copy you can go back to, export the VM first: `Export-VM -Name DevBox -Path E:\Exports`.
3. **The disk grows**, and `VM.json` and the `<VM>-latest` config template record its new size straight away.
4. **Windows uses the new space.** On the OS disk, the recovery partition is moved to the end of the disk and C: is extended, as every build and maintenance run does. A data disk is found by its GPT disk GUID and its volume is extended; if that fails it is tried once more. A VM that is off is started for this, then shut down again.

The run holds the VM's run lock, so it is refused while a build, maintenance, rebuild, restore or removal of the VM runs, and maintenance cannot start in the middle of it. Everything it does goes in the VM's log.

If C: cannot be extended, the safety checkpoint taken just before is kept and the error gives the `Restore-VMSnapshot` command that goes back to it. While that checkpoint is there, `Resize-LazyVMDisk` and maintenance leave C: alone: put the VM right, then delete the checkpoint. If a data disk's volume cannot be extended, the disk keeps its new size and the error says how to extend the volume by hand: in the VM, open Disk Management, right-click the volume and choose **Extend Volume**.

### The settings most worth knowing

`Get-LazyVMSetting` lists them all, with descriptions. These are the ones that most often need changing.

| Setting | Default | Meaning |
|---|---|---|
| `DiskDir`, `StateDir` and the other folder settings | in the VM's folder or `Shared` | Where each item goes on the host. A relative path such as `{VM}\Disks` sits under the LazyVM folder; a full path such as `F:\Hyper-V` puts that one item anywhere. |
| `RebuildThresholdDays` | 10 | How many days before expiry maintenance acts. |
| `MoveSqlDataToDataDisk` | true | Whether phase 8 relocates existing databases from `C:` onto the data disk. |
| `DeleteRetiredDiskOnSuccess` | true | Whether the old Windows disk is deleted after a verified rebuild. `false` keeps every generation, which uses disk quickly. |
| `MaintenanceTime` | 02:00 | When the VM's daily maintenance runs. Run `Register-LazyVMMaintenance` after changing it. |
| `ToolingCheckpointsToKeep` | 3 | How many tooling checkpoints to keep. |
| `ToolingWingetExclude` | Windows built-ins | winget packages never recorded. Your list replaces the default, so copy it and add to it. |
| `AppSettings` | WinMerge, 7-Zip, Windows look and feel | Registry keys whose values are recorded in `VM.json` each night and written back by a rebuild, or by a build from a template, so settings survive ([Application settings](#application-settings)). |
| `AppSettingFiles` | Start menu pins | Files kept the same way, for settings an application keeps in a file rather than the registry ([Application settings](#application-settings)). |
| `InstallerBootstrappers` | 5 channels | The bootstrapper for each Visual Studio Installer channel. Add one if a tooling list uses a channel not listed. |
| `UnsignedExtensions` | none | Marketplace extensions, by item name (`Publisher.Name`), that may be installed even though they are not signed. Any other unsigned extension is refused by the installer and named in the log; Visual Studio and its other extensions install anyway. |
| `vCPU`, `MemStartGB`, `MemMaxGB` | 4, 8, 16 | VM sizing, applied when the VM is built. 8 GB to start is the Dev Drive minimum. |
| `OSDiskSizeGB`, `SQLDiskSizeGB`, `DevDriveSizeGB`, `UserDiskSizeGB` | 120, 100, 250, 20 | Disk sizes, applied when each disk is created. All grow as needed up to this size. To give `C:` more room later, make the VM's OS disk bigger in Hyper-V Manager or with `Resize-VHD`; the next maintenance run extends `C:` into the new space, after taking a checkpoint it removes once all went well. If it fails, the checkpoint is kept, the log says how to go back to it, and `C:` is not extended again until you delete that checkpoint. |
| `InstallVisualStudio` | true | Whether the VM gets Visual Studio and its settings. `false` installs no Visual Studio from the tooling list (SSMS still installs), applies no Visual Studio settings and leaves them out of captures. Set it in the VM's `VM.json`. |
| `UseDevDrive` | true | Whether to create, attach and designate the Dev Drive. |
| `DevDriveLetter` | W | Where the Dev Drive appears in the VM. |
| `UserDiskLetter` | U | Where the User disk appears in the VM. |
| `BackupDir` | none | Where the daily maintenance keeps its one copy of the User disk, such as a folder on an external disk. Unset, the copy is `<VM>\Backups\<VM>-User.vhdx`. The copy is made from a checkpoint while the VM runs, only when the files on the disk changed and once BitLocker has encrypted all of it, so it is still encrypted. When the folder is not there, the copy is skipped with a warning. To restore, swap the copy for the User disk's VHDX while the VM is off. |
| `SwitchName` | Default Switch | The virtual switch. See the note below. |
| `GuestRemoveApps` | News, Microsoft 365, Xbox | Built-in apps removed at every build, so they stay gone after a rebuild. Your list replaces the default, so copy it and add to it. |
| `GuestRemoveOneDrive` | true | Removes OneDrive and stops it installing for new users. |
| `GuestDarkMode`, `GuestShowFileExtensions`, `GuestTaskbarLeft`, `GuestHideWidgets`, `GuestHideTaskbarSearch` | true | Windows appearance in the VM, applied for every user at every build. |
| `GuestDeveloperMode` | true | Turns on Developer Mode in the VM at every build. Visual Studio needs it to build and run WinUI and other packaged apps. |
| `GuestSecurityScan` | true | Scans the VM every night and reports what it finds. See [The nightly security scan](#the-nightly-security-scan). `false` leaves the VM unscanned. |
| `GuestSecurityScanAlertSeverity` | every severity | The severities of security finding that open the findings file in the VM and are in the host reminder. Every finding is logged and in the file anyway. See [Which severities alert you](#which-severities-alert-you). |
| `GuestSysmon` | true | Turns on the Sysmon built into Windows 11 with LazyVM's configuration, checked at every build and every night. See [Sysmon](#sysmon). `false` leaves Sysmon as it is. |
| `GuestEventLogging` | true | Keeps the event log sizes, the audit policy, command-line auditing and PowerShell script block logging at the Microsoft security baseline, checked at every build and every night. See [Event logging](#event-logging). `false` leaves them as they are. |

### Adding tools to a VM

Install it inside the VM, the way you normally would: winget, an installer, or Manage Extensions in Visual Studio. The next daily maintenance run finds it and adds it to the VM's tooling list, and every later build of that VM installs it.

A VM with no tooling list of its own is built from the default list that ships with LazyVM:

- Visual Studio Community 2026, with the ASP.NET and web, .NET desktop, .NET MAUI, Azure, data storage and processing, data science, Python and Windows application workloads.
- SQL Server Management Studio 22.
- Visual Studio extensions: EF Core Power Tools, SQLite and SQL Server Compact Toolbox, Template Studio for WinUI and the Visual Studio Theme Pack. All are signed, so the Visual Studio Installer takes them without `UnsignedExtensions`.
- Tools from winget: Git, GitHub CLI, GitHub Desktop, Visual Studio Code, Windows Terminal, PowerShell 7, WSL, LINQPad 9, Notepad++, WinMerge and 7-Zip.
- SDKs and runtimes from winget: the Windows SDK, the SQL Server ODBC and OLE DB drivers, System CLR Types, the Visual C++ redistributables and Web Deploy.

To give a VM less, before its first build, remove what you don't need from the `Tooling` section of its `<Name>\Config\VM.json`. For every new VM, copy the default list from the module's `Data\Tooling.Default.json` into `LazyVM.Settings.json` as `"Tooling"` and trim it there. To build a new VM with another VM's tools instead, create it with `New-LazyVM -From` ([section 10](#10-several-vms-on-one-host)).

### A note on networking

The Default Switch is managed by Windows. Its address range **cannot** be set; Windows assigns it. The `NatSubnet` and `NatHostIP` settings are a fallback, used only if the configured switch does not exist. In that case LazyVM creates its own internal switch and NAT network at those addresses.

## 9. Tooling, and going back

Each VM has a tooling list, the `Tooling` section of `DevBox\Config\VM.json`: what is installed in it, without version numbers. It is what a build installs, so a rebuilt VM comes back with the tools the old one had, not the ones it started with.

### What the list holds

- **Visual Studio Installer products.** Each Visual Studio and SSMS installation, by product, edition and channel, with its workloads and components. Replace Visual Studio 2022 with 2026 and the list follows.
- **Visual Studio extensions**, including per-user ones installed from Manage Extensions. Each is matched to its Visual Studio Marketplace entry by exact name and publisher, so a build can install it.
- **winget packages**, by identifier. Packages that come with Windows are left out (`ToolingWingetExclude`).
- **Other programs**: everything else in the Windows list of installed programs, by name. Each one is looked up once in winget's own source. When exactly one package has the program's exact name, and winget names the same publisher, the list records it as the program's `WingetId`, and a build installs the program with winget.
- **Official installers** (`Installers`), which you add by hand, for a program winget has no package for, or a per-user extension the Marketplace does not have. Maintenance keeps them when it records the list.

### How changes are picked up

Every day the VM's maintenance takes an inventory of the VM and compares it with the list. When nothing has changed, it does nothing more. When something has, it:

- takes a Hyper-V checkpoint of the VM, named `Tooling <date-time>`;
- saves the new list in `VM.json`, and keeps that version of `VM.json` in `History` under the same date and time;
- logs each addition and removal.

If the checkpoint cannot be taken, nothing is recorded and the next run tries again: a change is never adopted without a way back.

Only additions and removals count. Updating Visual Studio, an SDK or a runtime never takes a checkpoint.

To see what is installed without recording anything, or to record a change straight away instead of waiting for the night's run:

```powershell
Get-LazyVMTooling
Save-LazyVMTooling
```

### What a build installs, and what it cannot

Phase 7 installs the whole list, in this order:
1. Each Visual Studio Installer product from its channel's bootstrapper (`InstallerBootstrappers`), with its workloads and components. Then its Marketplace extensions are added, as a separate step, so an extension the installer refuses never stops the product itself from installing.
2. SQL Server.
3. Every winget package, and the winget match of every other program. A package refused because another installation is still in progress is tried again every 30 seconds, up to 10 times; one that hit a network error, once.
4. The official installer of each program or extension that is still missing and has one.

Anything already present is skipped.

An official installer names the publisher's own download, its silent-install arguments, and who signed it:

```json
"Installers": [
  {
    "Name": "JetBrains ReSharper",
    "Url": "https://download.jetbrains.com/resharper/dotUltimate.2026.2/JetBrains.dotUltimate.2026.2.exe",
    "Arguments": [ "/SpecificProductNames=ReSharper", "/Silent=True", "/PerMachine=True" ],
    "Publisher": "JetBrains s.r.o.",
    "Sha256": "<optional: the download's SHA-256>"
  }
]
```

`Name` is the program's name, or the extension's id, as the list has it. The download must be HTTPS, and an `.exe` or `.msi` installer. It runs only when it has a valid Authenticode signature whose certificate names `Publisher` exactly, and the `Sha256` hash when you set one. Anything else is refused, never run, and left on the list below. Installers run as SYSTEM, so choose a per-machine install where the installer offers one.

`DevBox\Config\VM.Template.json` keeps the list the first build installed. See [What the VM started with](#what-the-vm-started-with).

The Visual Studio Installer refuses an unsigned extension unless its item name is in `UnsignedExtensions`. When it refuses some of a product's extensions, the rest are still added, one at a time, and the log names each refused one.

Programs winget does not provide, and extensions with no Marketplace match, cannot be installed automatically unless they have an official installer that passes its checks. After a build they are logged and written to `DevBox\State\reinstall-by-hand.txt`. The list marks them as awaiting reinstall, so they are not mistaken for removals. Each one leaves that list once you install it.

### What the VM started with

The `Tooling` section of `VM.json` changes as you work: maintenance adds what you install and drops what you remove. `VM.Template.json`, beside it, is `VM.json` as the VM was first built, tooling list included. It is written once and never changed:

- maintenance, `Save-LazyVMTooling` and `Restore-LazyVMTooling` change only `VM.json`;
- running `Build-LazyVM` again, or a rebuild of a replacement VM, keeps the copy that is there;
- `Remove-LazyVM` deletes it with the rest of the VM's folder.

Both files are written the same way, so a diff lines up entry by entry and shows what has changed since the build, along with when the list was recorded (`RecordedAt`). With Visual Studio Code or Git:

```powershell
code --diff D:\DevVM\DevBox\Config\VM.Template.json D:\DevVM\DevBox\Config\VM.json
git diff --no-index D:\DevVM\DevBox\Config\VM.Template.json D:\DevVM\DevBox\Config\VM.json
```

WinMerge, from the default list, compares them too.

A VM set up before LazyVM kept the list in `VM.json` has it in `Tooling.json`, `Tooling.Template.json` and `History\Tooling-<date>-<time>.json`. The first command run on it folds each into `VM.json`, `VM.Template.json` and `History\VM-<date>-<time>.json`, and deletes the old file once the new one reads back with the same list. One that cannot be folded in stays, and the log says why.

### Application settings

Reinstalling Windows or an application does not bring back its settings. For one that keeps them in the registry, add its key to `AppSettings`: the key's values, subkeys included, are recorded in `VM.json` as `GuestAppSettings` whenever they change, and a rebuild writes them back after the application is back. A value whose name looks secret, such as `SyncPassword`, is kept encrypted in `Credentials\appsettings.cred` instead.

By default this covers WinMerge, 7-Zip and how Windows looks and behaves: light or dark mode, transparency, the accent color, the desktop, the taskbar (alignment, search box, auto-hide), the Start menu's options and File Explorer's options.

For settings kept in a file, add the file to `AppSettingFiles`, starting `%LOCALAPPDATA%\`, `%APPDATA%\` or `%USERPROFILE%\`. Each file, up to 1 MB, is recorded in `VM.json` as `GuestAppSettingFiles` and written back the same way. `StopProcess` names a process to stop first, so it reads the file again when it restarts. The apps pinned to the Start menu are included by default. A file is kept as it is, so list none that holds a password or token. The files are read and written as you, never as an administrator, so you need to be signed in, as automatic sign-in does after each start; when you are not, the last recorded copy is kept.

The recorded settings also go into the VM's config templates, its automatic `<VM>-latest` one included, and to a VM copied from it with `-From`, without the secret values. A VM built from one gets them once its applications are installed, so you do not have to set things up again. Windows applies most of them the next time you sign in.

A VM made before LazyVM recorded the Windows settings has only WinMerge in its `AppSettings`; it is given the new default the next time a command runs on it. A list you changed yourself is left as it is.

### Going back to an earlier version

List the versions that still have their checkpoint, then return to one by its date and time:

```powershell
Get-LazyVMRestorePoint
Restore-LazyVMTooling -RestorePoint 20261008-201746
```

This applies the checkpoint and puts the matching tooling list back into `VM.json`; every other setting stays as it is now. A checkpoint of the current state is taken first, and the log gives the command that undoes the revert.

> **Important**
> A checkpoint covers all of the VM's disks, including the Dev Drive and the SQL data disk. Reverting loses code you have not pushed and database changes made since. Push your work first.

The three most recent tooling checkpoints are kept (`ToolingCheckpointsToKeep`); older ones are merged away.

## 10. Several VMs on one host

Each VM has its own profile, `<Name>\Config\VM.json`, in its own folder. With it come its own disks, captured state, log, credentials, tooling list, checkpoints and maintenance task. A new VM's `VM.json` starts from the shared template (the defaults, then `LazyVM.Settings.json`); from then on it holds all of that VM's settings.

### Adding a VM

```powershell
New-LazyVM -Name WebDev -From DevBox
Build-LazyVM -Name WebDev
```

`-From` copies the existing VM's `VM.json` and its tooling list, so the new VM is built the same way with the same tools. The settings each VM has its own of (file locations, the computer name, the maintenance time, the recorded identity of its disks, and what LazyVM recorded inside the VM: its environment, firewall rules, scheduled tasks, SQL logins and app settings) come from the shared template instead. From then on, each list follows its own VM. Leave out `New-LazyVM` and just run `Build-LazyVM -Name WebDev` to start from the defaults and the default tooling list.

### Starting from a config template

```powershell
Build-LazyVM -Name Clean -ConfigTemplate PlainWindows
```

or, to create the profile first and build later:

```powershell
New-LazyVM -Name Clean -ConfigTemplate PlainWindows
Build-LazyVM -Name Clean
```

A config template is a named starting point for a new VM. The new VM starts from the defaults, then `LazyVM.Settings.json`, then the template, so the template wins where they differ. Press Tab after `-ConfigTemplate` to list the templates. `-ConfigTemplate` and `-From` cannot be used together. `Build-LazyVM` uses the template only when the VM has no profile yet; for a VM that already has one it warns and builds from its `VM.json`.

LazyVM looks for templates in two places:
- the module's `Data\Templates` folder, for the built-in ones;
- `Shared\Templates` in the LazyVM folder, for your own and the `<VM>-latest` one LazyVM keeps for each VM ([The template that follows each VM](#the-template-that-follows-each-vm)).

Each template is a JSON file with a `Name`, which is what `-ConfigTemplate` takes (not the file name), and `Settings`, which lists only the settings it changes, like `LazyVM.Settings.json`:

```json
{
  "$schema": "../Config/LazyVM.Template.schema.json",
  "Name": "WebDev",
  "Settings": {
    "InstallSqlServer": false,
    "vCPU": 6
  }
}
```

The `$schema` line points VS Code at the copy of the template schema LazyVM keeps in `Shared\Config`, so it completes and checks the settings as it does in `LazyVM.Settings.json`.

`Name` belongs to the template: it is never one of the VM's settings. LazyVM records it in the new VM's `VM.json` as `CreatedFromTemplate`, so `Get-LazyVMDashboard` and the app can say which template the VM was created from. Changing it changes nothing about the VM. It is empty for a VM made without a template, one copied with `-From`, and one made before LazyVM recorded it. A template cannot hold the settings each VM has its own of: file locations, the computer name, the maintenance time, the recorded identity of its disks, and what LazyVM recorded inside a VM (`GuestEnvironment`, `GuestFirewallRules`, `GuestScheduledTasks`, `GuestSql`). A template that lists one is refused, with the setting named. The recorded application settings (`GuestAppSettings`, `GuestAppSettingFiles`) are the exception: they go into a template, without their secret values, so new VMs start with them ([Application settings](#application-settings)).

One of your own templates with the same `Name` as a built-in one replaces it, as `LazyVM.Settings.json` replaces the defaults; Tab lists the name once. If two of your own have the same `Name`, LazyVM refuses to choose between them and names both files. A template file that cannot be read is left out of the list, and the error for a template that is not found says why.

| Template | What the VM gets |
|---|---|
| `Developer` | The full developer set-up: `InstallVisualStudio`, `InstallSqlServer` (with its SQL data disk), `UseDevDrive`, `GuestDeveloperMode` and `GuestSecurityScan` are `true`, whatever `LazyVM.Settings.json` says. The tooling list is the shared template's: the default one unless `LazyVM.Settings.json` has its own. |
| `PlainWindows` | Plain Windows with no developer tools: `InstallVisualStudio`, `InstallSqlServer` (so no SQL data disk), `UseDevDrive` and `GuestDeveloperMode` are `false`, and the tooling list is empty. `GuestSecurityScan` is `true`, as on every VM. Build it, then install and set up the apps you want by hand. |

### Making your own config template

```powershell
Build-LazyVM -Name Clean -ConfigTemplate PlainWindows
# install and set up the apps you want in Clean, then:
Export-LazyVMTemplate -Name Clean -TemplateName Office
Build-LazyVM -Name Office2 -ConfigTemplate Office
```

`Export-LazyVMTemplate` writes the VM's `VM.json`, tooling list included, to `Shared\Templates\<TemplateName>.json`, with `Name` set to `-TemplateName` (the VM's name if you leave it out). Like `New-LazyVM -From`, it leaves out the settings that must differ between VMs. Press Tab after `-Name` to list the VMs. A name another template already has, built-in or your own, is refused, and an existing file is never written over.

The difference from `-From`: `-From` copies a VM once and saves nothing, while the template stays and appears after `-ConfigTemplate` for as many VMs as you like. It does not follow the VM afterwards; export again under a new name to save a newer version. To change or remove a template, edit or delete its file.

### The template that follows each VM

You do not have to export a VM to build from its latest configuration. Whenever LazyVM changes a VM's `VM.json` (a build or rebuild, a setting command, or maintenance recording what changed in the VM), it brings the config template `<VM>-latest`, in `Shared\Templates\<VM>-latest.json`, up to date with it straight away:

```powershell
Build-LazyVM -Name DevBox2 -ConfigTemplate DevBox-latest
```

- It is written only when the configuration changed: the first time once it differs from the one the VM was first built from (`VM.Template.json`), then whenever it differs from the template. A VM that has not been built yet has none. A change you make to `VM.json` by hand is picked up the next time LazyVM changes it.
- Like `Export-LazyVMTemplate`, it leaves out the settings that must differ between VMs and what LazyVM recorded inside the VM. Its tooling list, though, is the one maintenance recorded inside the VM, so a VM built from it installs what was installed there; look through it before building from it.
- It has `"Automatic": true`, which marks it as the one LazyVM keeps up to date: LazyVM rewrites it to match the VM, so a change you make to it is replaced unless you remove the `"Automatic"` line, and LazyVM then leaves that file alone. To keep a version as it is, you can also export it under another name.
- A template of yours is never written over. LazyVM leaves `<VM>-latest.json` as it is, and the log says why, when the file has no `"Automatic": true`, when it cannot be read (fix or delete it), or when another file in `Shared\Templates`, such as a copy of it, is also named `<VM>-latest` (rename or delete that one, since two templates of one name cannot be used).
- Removing a VM keeps its `<VM>-latest` template, and `Remove-LazyVM` says where it is, so you can still build a matching VM from it; delete the file by hand when you no longer want it. A new VM with the same name never replaces it: the template carries the `ProfileId` of the VM it follows, and each VM gets its own `ProfileId` when its profile is created. Until you rename or delete the old template, the log says so whenever the new VM's configuration changes.
- If saving it fails, the log has a warning saying why; the change to `VM.json` and the command that made it carry on.

Whichever way a VM starts, anything you install in it afterwards is added to its own tooling list by maintenance.

Once there is more than one VM, every command needs `-Name`. LazyVM will not guess, because a wrong guess would maintain or rebuild the wrong machine.

### Maintenance times

Each VM has its own task, `LazyVM-Maintain-<Name>`. `New-LazyVM` sets each new VM's `MaintenanceTime` an hour after the latest one in use, so two VMs are never maintained at once. To change it, set `MaintenanceTime` in the VM's `VM.json` and run `Register-LazyVMMaintenance` for that VM.

> **Note**
> Every VM needs its own memory and disk space on the host. Check the host can run the VMs you plan to use at the same time: each one takes `MemStartGB` when it starts.

### Removing a VM

```powershell
Remove-LazyVM -Name WebDev -WhatIf     # see exactly what would be deleted
Remove-LazyVM -Name WebDev
```

This deletes the VM and everything created for it:
- the Hyper-V VM with its checkpoints;
- its folder, `D:\DevVM\WebDev`, with everything in it: its disks and checkpoint disks, configuration, profile and tooling history, credentials, Visual Studio settings backup, captured state and logs;
- anything you moved out of that folder with a full path in a setting, such as a Dev Drive on another drive;
- its scheduled tasks.

Before anything is deleted, it lists everything with sizes and asks you to confirm. `-Force` skips the question. Nothing is removed while a build, maintenance, rebuild or restore of the VM is running; wait for it to end.

`Get-LazyVMRemovalPlan -Name WebDev` gives the same list as an object, for a script or the dashboard: `Items` with each file and folder and its size, `Total`, `Tasks`, `HyperVState` and `CheckpointCount`, what is `Kept` and why, and `WorkDisks`, the Dev Drive and User disk that go too, each with advice. It only reads, and writes nothing to the VM's log.

The Dev Drive goes too, and with it any source code not yet pushed, and so does the User disk, with Documents, Desktop, Downloads, `.ssh` and `source\repos`. Push or copy your work first.

What every VM uses is never touched: the LazyVM folder and `Shared`, with the ISOs, your settings file and the config templates in `Shared\Templates`. The VM's own `<VM>-latest` template is kept too, and a new VM with the same name will not replace it. The last line `Remove-LazyVM` writes says where it is, so you can build a matching VM from it later or delete it by hand ([The template that follows each VM](#the-template-that-follows-each-vm)). Anything another VM also uses is kept as well, such as the credential key, and the list says why. If the VM's folder holds something another VM uses, nothing is removed and you are told what to move out first.

## 11. Moving files between host and VM

There are two mechanisms, each with its own job, and neither depends on the VM's network.

| Mechanism | Path | Use it for |
|---|---|---|
| Dev Drive | Local disk | Working repositories, package caches, build output. Fastest by a wide margin, and nothing in the path can break. |
| User disk | Local disk | Documents, Desktop, Downloads, `.ssh` and `source\repos`, kept across rebuilds. |
| Enhanced Session Mode | VMBus (RDP) | Ad-hoc copying in either direction, drag and drop, clipboard. Works while you are connected in VMConnect. |

### The Dev Drive

A Dev Drive is a ReFS volume carrying a per-machine *trusted* designation, which tells Windows to detach every file system filter except antivirus. That is where the build speed comes from, along with ReFS block cloning, which turns file copies into metadata operations.

Its disk lives on the host, beside the SQL data disk, and is attached to the VM as a second disk. A rebuild never touches it.

> **Important**
> Do not create a Dev Drive from inside the VM with Settings > Create Dev Drive > "Create new VHD". That puts the disk on the VM's `C:`, which is the disk a rebuild deletes. The disk must live on the host.

Trust is stored per machine and does not travel with the disk, so after a rebuild the volume comes back as plain ReFS. Phase 7 designates it again automatically. That is a metadata change, not a reformat: your files are not touched. If the designation is ever refused, LazyVM formats the volume as NTFS instead and says so in the log. The drive still works and still persists across rebuilds; only the ReFS speed-ups are missing.

To check its state from inside the VM:

```powershell
fsutil devdrv query W:
```

### The User disk

Your personal folders live on the User disk, `U:`, so that nothing of yours is on the Windows disk a rebuild replaces. Like the Dev Drive, its disk lives on the host and a rebuild never touches it. It is a plain NTFS volume, not a Dev Drive: Defender's performance mode suits source and builds, not Downloads.

- **Documents, Desktop and Downloads** are redirected to `U:\Documents`, `U:\Desktop` and `U:\Downloads`. File Explorer shows the new place after you next sign in.
- **`%USERPROFILE%\.ssh` and `%USERPROFILE%\source\repos`** are links to `U:\.ssh` and `U:\repos`, so programs that look for them there still find them. Visual Studio's default projects folder is `source\repos`.
- **A VM built before the User disk** gets it at the next maintenance run. What its folders hold on `C:` is copied to the User disk, never moved, and copied again each night until you next sign in: the copies on `C:` go only when a rebuild replaces that disk. A link you made yourself, say from `source\repos` to the Dev Drive, is left as it is.
- **A rebuild** first copies the folders onto the User disk once more, and stops before retiring anything if it cannot. The rebuilt VM's account is then given the folders: its account is new to Windows, so only it, SYSTEM and Administrators can open them.

### Enhanced Session Mode

Enhanced Session Mode carries clipboard and drive redirection over the VMBus using RDP, not over the VM's network. It has no IP address, no account and no firewall rule to go wrong.

To share host drives into the VM: in VMConnect, choose Show Options, then Local Resources, then More, and tick the drives you want. They appear in the VM under This PC as redirected drives. Files copy and paste in both directions.

LazyVM sets this up: it turns on the host setting, sets the VM's transport to VMBus, and turns on Remote Desktop Services in the VM.

For scripted copies, `Copy-VMFile` copies files from the host into the VM, and `Copy-Item -FromSession` copies them out over PowerShell Direct. Both travel over the VMBus, which is how LazyVM itself moves files.

## 12. Troubleshooting

The log is the first place to look: `D:\DevVM\DevBox\Logs\DevBox.log`. Every line is prefixed: `[+]` success, `[!]` warning, `[X]` error, `[ ]` information. The start of each run records the module version, the VM, the LazyVM folder and which settings you have changed.

| Symptom | Cause and fix |
|---|---|
| "LazyVM does not know which folder to keep its VMs in yet" | Run `Build-LazyVM -Name DevBox`, which chooses one, or `Set-LazyVMRoot -Path D:\DevVM`. |
| "The term 'Build-LazyVM' is not recognized" | You are in Windows PowerShell 5.1, or the module is not installed. Open PowerShell 7 (`pwsh`) as administrator; if it persists, run `./Invoke-AnalyzerAndTest.ps1 && ./src/Install.ps1 -Path out` again. |
| "The token '&&' is not a valid statement separator in this version" | You are in Windows PowerShell 5.1, which has no `&&`. The title bar says "Windows PowerShell" and `$PSVersionTable.PSVersion` shows 5.1. Open PowerShell 7 (`pwsh`) as administrator and run the command there. |
| A path like `S:SourceLazyVM` appears, or "No such file or directory", after cloning or running commands in Git Bash | Git Bash (MINGW) treats `\` as an escape character, so `S:\Source\LazyVM` loses its backslashes. Run the commands in PowerShell 7 instead, or in Git Bash write the path as `/s/Source/LazyVM`. |
| "LazyVM needs an elevated PowerShell" | Start PowerShell 7 with Run as administrator. |
| "LazyVM was installed for every user of this computer" | An install from LazyVM 5 or earlier is still there. Move it to your account with `Convert-LazyVMInstallation` ([Updating from LazyVM 5](#updating-from-lazyvm-5-installed-for-every-user)). |
| "...was stored by an older LazyVM, with a key every administrator could read" | The same: run `Convert-LazyVMInstallation`. |
| "...is not locked to its owner and SYSTEM, so LazyVM will not use it" | A scheduled task was handed a LazyVM folder whose access was changed. As the user it belongs to, run `Set-LazyVMRoot -Path <folder>` to lock it again. |
| "...is in OneDrive" | LazyVM's folder must stay on this computer: choose one outside OneDrive. If `Test-LazyVM` says the module is in OneDrive, install it again with `Install.ps1`. |
| "No stored guest credential" | Store one with `Set-LazyVMCredential`, for an account that is a local administrator inside the VM. |
| `Import-Module LazyVM` loads an older version, or `Test-LazyVM` warns about module copies | An earlier copy comes before the installed one on PSModulePath. Run `Install.ps1` again, as administrator: it removes LazyVM's earlier copies and names any it kept. Delete any other copy it names yourself. |
| Not sure what is wrong | Run `Test-LazyVM -Name DevBox`. It checks the folder, the ISOs, the VM, PowerShell Direct, the guest's set-up and the maintenance task, and says which one failed. |
| The VM never becomes reachable | Open the VM's console. Windows Setup may be waiting on something, or the stored password may not match the account. Check by signing in at the console with the password `Get-LazyVMCredential -AsPlainText` shows. |
| The build stops with "The guest was not ready within 90 minutes" | Open the VM's console. If it shows the Hyper-V boot summary, or Windows Setup asking about an upgrade or where to install, Setup did not follow the answer file. Use LazyVM 6.7.5 or later, run `Remove-LazyVM -Name <name>`, then build again. |
| The password cannot be pasted into the VM's sign-in box | A basic VMConnect session has no clipboard. Copy the password on the host, then in VMConnect choose Clipboard > Type clipboard text: it types the text as keystrokes, so the VM's keyboard layout must match the host's. Or connect with an [enhanced session](#enhanced-session-mode), whose sign-in dialog accepts a paste. |
| "No valid Windows installation ISO" | The file at the configured path is not a real ISO, most often the registration page saved with an `.iso` name. Download the image by hand and save it in the `Shared\ISO` folder. |
| "SQL Server ISO - download failed" | The download address may have changed. Download the SQL Server 2025 Enterprise Developer ISO by hand and save it as the path the message gives. |
| "This settings file has N problem(s), so none of it was used" | The message lists every problem, with the file and the setting. Open the file in VS Code: the same problems are underlined. |
| A warning that a last good copy of a settings file was used | The scheduled maintenance found the file broken and used the copy from the last time it loaded cleanly. Fix the file; the next run uses it. |
| A rebuild failed verification | The old Windows disk was kept, and the log gives the exact rollback commands. Nothing is lost. |
| Databases did not come back | The log says, for each database, whether it was attached or restored from its backup, and why not. `VM.json` records each database's files under `GuestSql`; the files and backups live on the SQL data disk (`D:\SQLData`, `D:\SQLLog`, `D:\SQLBackup`). `Get-LazyVMLicense` shows how many backups the last capture made. |
| SSMS says "The certificate chain was issued by an authority that is not trusted" | SSMS 21 and later encrypt the connection by default, and SQL Server in the VM uses a self-signed certificate. In the connection dialog, tick **Trust server certificate**. The VM's administrator is a sysadmin, so SSMS run normally (not as administrator) signs in with Windows authentication. |
| The scheduled task never runs, or `LastTaskResult` is 1 | Check `Get-LazyVM` shows it registered, and read the log. It runs as SYSTEM and loads the module from `%ProgramFiles%\LazyVM\Modules`; it needs a stored credential, and the LazyVM folder locked to you and SYSTEM (`Set-LazyVMRoot -Path <folder>` locks it again). |
| The Dev Drive is not trusted | Run `fsutil devdrv enable` then `fsutil devdrv trust W:` in the VM as administrator. Trust does not survive a rebuild by design, and phase 7 normally reapplies it. |
| "The SQL data disk was not found in the guest" (or the Dev Drive disk) | No disk in the VM matches what `VM.json` records for it, so nothing was formatted. Check in Hyper-V Manager that the `.vhdx` file is attached to the VM's SCSI controller 0. If you replaced the disk on purpose, clear its `...Guid` and `...ScsiLocation` settings in `VM.json` and run the build again. |
| Windows in the VM warns that C: or another drive is low on space | Grow the disk with `Resize-LazyVMDisk`, which also deletes the checkpoints that stop Hyper-V resizing it ([Making a disk bigger](#making-a-disk-bigger)). |
| The Dev Drive came back as NTFS | The designation was refused on this disk. The volume still works and still persists; only the ReFS speed-ups are missing. The log records the exact refusal. |
| "This host has several VMs" | Add `-Name` and the VM's name. |
| "Could not take the checkpoint, so the changes were NOT recorded" | Hyper-V refused the checkpoint, most often over access to a disk's folder. The log carries Hyper-V's own message. Run `Save-LazyVMTooling` to try again; nothing is lost. |
| "extension(s) refused by the Visual Studio Installer" | The extension is not signed. To let LazyVM install it, add its item name (shown in the log, `Publisher.Name`) to `UnsignedExtensions` in the VM's `VM.json`; otherwise install it by hand from Extensions > Manage Extensions. The installer's own logs are in the VM's `C:\Windows\SystemTemp\dd_*.log` (`C:\Windows\Temp` before Windows 11 24H2). |
| An extension is listed in `reinstall-by-hand.txt` | No Visual Studio Marketplace entry matched its name and publisher exactly, usually because the vendor distributes it elsewhere. Install it from the vendor; the next daily run takes it off the list. |

### Useful checks

On the host:

```powershell
Get-LazyVM
Get-VMHardDiskDrive -VMName DevBox | Select-Object Path, ControllerLocation
Get-VMSnapshot -VMName DevBox | Select-Object Name, CreationTime
Get-Content D:\DevVM\DevBox\Logs\DevBox.log -Tail 40
```

Inside the VM:

```powershell
Get-PSDrive -PSProvider FileSystem | Select-Object Name, Root
Get-Service MSSQLSERVER | Select-Object Name, Status
```

## 13. Habits worth keeping

- **Keep source on the Dev Drive (`W:`), and in source control.** The Dev Drive is fast, persists across rebuilds, and nothing in its path can break. Commit and push regularly, so that a clone, not a capture, is the backup for your code. This is the single most useful habit.
- **Capture after meaningful changes**: new databases, settings you care about, certificates. The daily run captures new certificates and Visual Studio settings the night after they change, and maintenance captures before it acts, but a capture of your own costs nothing.
- **Close Visual Studio before a capture**, so its settings backup is current.
- **Read the `[!]` lines after a capture.** Anything reported as not migrated has to be recreated by hand after a rebuild.
- **Check `Get-LazyVMLicense` occasionally**, so the rearm count is never a surprise.
- **Export the recovery passwords when LazyVM reminds you**, to a USB drive kept offline: `Export-LazyVMRecoveryKey -Path E:\LazyVM-recovery-keys.txt -Force`. Without them, a lost credential store means lost disks.
- **Install tools inside the VM, the normal way.** The daily run records them, so they come back after a rebuild. `Save-LazyVMTooling` records them at once.
- **Read the security findings when LazyVM reminds you**, with `Get-LazyVMSecurityFinding`, or in `LazyVM Findings.html` on the VM's desktop. Each one says how to fix it. Approve the ones you expect, such as a service you installed, with `Approve-LazyVMSecurityFinding`, so the next real change stands out.
- **Push before you revert.** A revert takes every disk back, the Dev Drive included.
- **Take a checkpoint before risky work.** Tooling changes get one automatically; take your own before anything else risky.

Everything LazyVM does is written to the VM's log. When something is unclear, that file is the record of what actually happened.
