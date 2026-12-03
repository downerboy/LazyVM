<p align="center"><img src="images/logo.svg" alt="LazyVM logo" width="240"></p>

# LazyVM use cases

UML use case diagrams for the LazyVM module, drawn from the code in `src/`, not from the plans. Each diagram is followed by the same information as text.

[Diagrams.md](Diagrams.md) shows how each use case works inside: the calls in order and the data each one reads and writes.

## How to read them

- A **stick figure** is an actor. The ones on the left start a use case. The ones marked «system» on the right are what LazyVM works with: Hyper-V, Windows inside the VM, Task Scheduler and download sites.
- An **oval** is a use case. Where one is a command, its name is underneath.
- **«include»** points to a use case that always runs as part of another.
- **«extend»** points from a use case that runs only sometimes. The condition is in square brackets.
- **Administrator** is a Host user with an elevated PowerShell (the hollow arrow). Every command needs one except `Show-LazyVM`, `Get-LazyVM`, `Get-LazyVMDashboard`, `Get-LazyVMSetting`, `New-LazyVM` and `Export-LazyVMTemplate`.

## Contents

1. [All use cases](#1-all-use-cases)
2. [Build a VM](#2-build-a-vm)
3. [Run daily maintenance](#3-run-daily-maintenance)
4. [Rebuild the VM](#4-rebuild-the-vm)
5. [Tooling](#5-tooling)
6. [State](#6-state)
7. [Set up](#7-set-up)
8. [Look up and remove](#8-look-up-and-remove)
9. [Install the module](#9-install-the-module)

## 1. All use cases

![All LazyVM use cases by actor](use-cases/01-overview.svg)

Actors: Host user, Administrator (a Host user), Task Scheduler running as SYSTEM.

- Host user: Show LazyVM and its commands (`Show-LazyVM`, or just `LazyVM`), List VMs (`Get-LazyVM`), See the dashboard data (`Get-LazyVMDashboard`), View settings (`Get-LazyVMSetting`), Create a VM profile (`New-LazyVM`), Save a VM as a config template (`Export-LazyVMTemplate`).
- Administrator, also:
  - Look up: Check the license (`Get-LazyVMLicense`), View the guest account (`Get-LazyVMCredential`), List the recovery keys (`Get-LazyVMRecoveryKey`), Check a VM end to end (`Test-LazyVM`).
  - Set up: Choose the LazyVM folder (`Set-LazyVMRoot`), Store the guest account (`Set-LazyVMCredential`), Move an install made for every user to your account (`Convert-LazyVMInstallation`).
  - Build and maintain: Build a VM (`Build-LazyVM`), Schedule daily maintenance (`Register-LazyVMMaintenance`), Run daily maintenance (`Invoke-LazyVMMaintenance`), Run maintenance now (`Start-LazyVMMaintenance`), Rebuild the VM (`Invoke-LazyVMRebuild`), Grow a disk (`Resize-LazyVMDisk`).
  - Tooling: View installed tooling (`Get-LazyVMTooling`), Record tooling changes (`Save-LazyVMTooling`), List tooling restore points (`Get-LazyVMRestorePoint`), Return to a tooling version (`Restore-LazyVMTooling`).
  - State: Capture state (`Save-LazyVMState`), Restore state (`Restore-LazyVMState`).
  - Remove a VM (`Remove-LazyVM`), and list what it would delete first (`Get-LazyVMRemovalPlan`).
- Task Scheduler: Run daily maintenance (task `LazyVM-Maintain-<VM>`), and Build a VM again after the host restarts to turn on Hyper-V (task `LazyVM-ResumeAfterReboot-<VM>`).

## 2. Build a VM

![Build a VM use cases](use-cases/02-build.svg)

Actors: Administrator; Task Scheduler (resumes the build after a restart). Systems: Hyper-V, Guest Windows, Microsoft downloads.

Build a VM includes:

- Check and prepare the host (phases 0-3). Extended by **Turn on Hyper-V and restart the host** when Hyper-V is off; the build then resumes at phase 3 by itself.
- Get the installation media (phase 4). Extended by **Open the evaluation download page** when no Windows ISO is found, and by **Download the SQL Server ISO** when it is missing.
- Create the data disk, the Dev Drive and the User disk (phase 5). Existing disks are never overwritten.
- Create the VM and install Windows unattended (phase 6). Extended by **Generate the guest account** when no credential is stored.
- Install the tooling list (phase 7), which includes **Extend C: to the whole disk**, **Turn on BitLocker**, **Set up Windows and Sysmon** (built-in apps removed, appearance, Developer Mode) and **Install Windows updates**. Tooling comes from the `Tooling` section of the VM's `VM.json`, which a new VM gets from the shared template (by default the module's `Tooling.Default.json`).
- Configure the guest (phase 8): SQL data files to D:, Visual Studio settings. Extended by **Answer Visual Studio's first launch** when Visual Studio has never been opened. A rebuild puts the databases back afterwards, when it restores state.
- Schedule daily maintenance.

Build a VM is extended by:

- **Choose the LazyVM folder automatically** when no folder is registered: `%USERPROFILE%\LazyVM`, open to the user and SYSTEM only.
- **Create the VM profile** when there is none for `-Name`.

## 3. Run daily maintenance

![Run daily maintenance use cases](use-cases/03-maintenance.svg)

Actors: Task Scheduler (daily at `MaintenanceTime`, as SYSTEM), Administrator. Systems: Hyper-V, Guest Windows.

Run daily maintenance includes, every day:

- Extend C: to the whole disk. It takes a checkpoint first and moves the recovery partition to the end of the disk, so it works with BitLocker on.
- Look after the User disk and BitLocker: a VM built before the User disk gets one, and BitLocker is turned on for any disk without it.
- Record tooling changes. Extended by **Take a tooling checkpoint** when the tooling changed.
- Record the guest's settings: environment, firewall rules, scheduled tasks, SQL logins, settings and Agent jobs, and application settings, in `VM.json`.
- Check and back up the databases.
- Keep the guest up to date: Store apps, Sysmon, winget packages and Windows updates.
- Check the evaluation license.
- Scan the guest's security, last: Defender, the security settings, and the places a program can start itself again against the baseline recorded after the build. It only reports, and leaves out the findings the owner approved.

It is extended by:

- **Start the VM** when the VM is off.
- **Copy the User disk** when its files changed.
- **Apply Visual Studio settings** while a build or restore could not apply them.
- **Capture state** when the evaluation is within `RebuildThresholdDays` (10) of expiry, or the certificates or Visual Studio settings changed since the last capture.
- **Rearm the evaluation** when rearms are left.
- **Rebuild the VM** when no rearms are left or the rearm failed.

It does nothing that night while the VM's build is still in progress: a build waits to carry on after a host restart, or the VM is not there yet.

Schedule daily maintenance (`Register-LazyVMMaintenance`) registers the task with Task Scheduler. Build a VM does this too. Run maintenance now (`Start-LazyVMMaintenance`, or the button in the app's VM window) starts that task, so the run is the same as the nightly one. It starts nothing while a build, maintenance, rebuild, restore, disk resize or removal of the VM is running.

Grow a disk (`Resize-LazyVMDisk`), by the Administrator, makes the OS disk, SQL data disk, Dev Drive or User disk bigger. It includes **Delete and merge all the VM's checkpoints**, because Hyper-V cannot resize a disk that has them, after listing them and asking first, and **Extend the volume into the new space**: on the OS disk that is **Extend C: to the whole disk**, as maintenance does it. It is extended by **Start the VM** when the VM is off, which is shut down again afterwards. It holds the run lock, so maintenance cannot take a checkpoint in the middle of it; `-WhatIf` only checks and lists.

## 4. Rebuild the VM

![Rebuild the VM use cases](use-cases/04-rebuild.svg)

Actors: Administrator (`Invoke-LazyVMRebuild`), Task Scheduler (through daily maintenance). Systems: Hyper-V, Guest Windows.

Rebuild the VM includes:

- Put the personal folders on the User disk, so nothing personal is left on the Windows disk. Nothing is retired if this fails.
- Retire the old VM: removes its checkpoints and definition and renames its Windows disk aside. The data disk, the Dev Drive and the User disk are not touched.
- Create the VM and install Windows unattended.
- Install the tooling list, which includes **Extend C: to the whole disk**.
- Configure the guest.
- Restore state.
- Record the security baseline of the new VM, which the nightly scan compares with.
- Verify the rebuilt VM: running and reachable, tooling-list products and SQL Server installed, captured databases online, D: and W: mounted. Extended by **Delete the retired disk** when the build had no problems, verification passed and `DeleteRetiredDiskOnSuccess` is on. If it failed, the retired disk is kept and the log gives the rollback commands.

It is extended by **Capture state** unless `-SkipCapture` is given. Maintenance passes `-SkipCapture` because it has just captured.

## 5. Tooling

![Tooling use cases](use-cases/05-tooling.svg)

Actor: Administrator. Systems: Guest Windows, Hyper-V.

- View installed tooling (`Get-LazyVMTooling`) includes **Take an inventory of the guest**. Nothing is recorded.
- Record tooling changes (`Save-LazyVMTooling`) includes **Take an inventory of the guest**, and is extended by **Take a tooling checkpoint** when the tooling changed.
- Take an inventory of the guest is extended by **Start the VM** when the VM is off.
- List tooling restore points (`Get-LazyVMRestorePoint`) reads the "Tooling" checkpoints from Hyper-V.
- Return to a tooling version (`Restore-LazyVMTooling`) includes **Take a tooling checkpoint**, a safety checkpoint so the revert can be undone. It returns all the VM's disks to that checkpoint, Dev Drive and data disk included.

## 6. State

![State use cases](use-cases/06-state.svg)

Actor: Administrator. Systems: Guest Windows, Hyper-V.

- Capture state (`Save-LazyVMState`) copies Visual Studio settings and files, and certificates, to a folder of its own, `<VM>\State\Captures\<stamp>\`, on the host, keeping the newest three. It backs up the databases to the SQL data disk and records application settings in `VM.json`.
- Restore state (`Restore-LazyVMState`) puts the newest capture back, with what `VM.json` records: the environment, firewall rules, scheduled tasks, SQL settings, logins and Agent jobs, and application settings. Databases are attached from the SQL data disk, or restored from their backups there.
- Both include **Bring the SQL data disk online**, and both are extended by **Start the VM** when the VM is off.

## 7. Set up

![Set up use cases](use-cases/07-setup.svg)

Actors: Host user, Administrator.

- Create a VM profile (`New-LazyVM`), by any Host user. Extended by **Copy another VM's settings and tooling** with `-From`. Extended by **Start from a config template** with `-ConfigTemplate`, which `Build-LazyVM` also takes for a VM with no profile yet.
- Save a VM's configuration as a config template (`Export-LazyVMTemplate`), by any Host user.
- Choose the LazyVM folder (`Set-LazyVMRoot`).
- Store the guest account (`Set-LazyVMCredential`). Extended by **Generate a password** when the password is left empty.

## 8. Look up and remove

![Look up and remove use cases](use-cases/08-lookup-remove.svg)

Actors: Host user, Administrator. Systems: Hyper-V, Task Scheduler, Guest Windows.

- List VMs (`Get-LazyVM`), See the dashboard data (`Get-LazyVMDashboard`) and View settings (`Get-LazyVMSetting`), by any Host user. List VMs reads VM state from Hyper-V and the task from Task Scheduler. See the dashboard data includes List VMs, and also reads each VM's disks and memory from Hyper-V, its last maintenance run from Task Scheduler, its findings and templates from its files, and its recovery key IDs and last export record, never the passwords.
- View the guest account (`Get-LazyVMCredential`).
- List the recovery keys (`Get-LazyVMRecoveryKey`): each disk's key ID, when it was recorded and whether it is exported, from the credential store and `Config\RecoveryKeyExport.json`. Never the passwords. Read-only.
- Check the license (`Get-LazyVMLicense`) reads the license inside the guest. Extended by **Start the VM** when the VM is off.
- See the security findings (`Get-LazyVMSecurityFinding`), or the approved ones (`-Approved`). Read-only, and writes nothing to the VM's log.
- Approve a security finding you expect (`Approve-LazyVMSecurityFinding`), and revoke an approval (`Revoke-LazyVMSecurityFinding`). Both change only `Config\SecurityBaseline.json` and support `-WhatIf`.
- Check a VM end to end (`Test-LazyVM`) checks the folder, the ISOs, the VM, PowerShell Direct, the guest's set-up and the maintenance task. Read-only: a VM that is off is not started.
- Remove a VM (`Remove-LazyVM`) includes **List what will be deleted and kept**, then deletes the VM, its tasks, its disks (Dev Drive and User disk included), checkpoints, state, profile and log. Anything another VM also uses is kept. It asks first unless `-Force`; `-WhatIf` only lists.

## 9. Install the module

![Install the module use cases](use-cases/09-install.svg)

Actor: Administrator. System: PowerShell Gallery. These are the repository's scripts, not module commands.

- Install from the repository (`./Invoke-AnalyzerAndTest.ps1 && ./src/Install.ps1 -Path out`) includes **Build the module**, **Analyze with PSScriptAnalyzer** and **Run the Pester tests**, and installs only if they pass. Extended by **Install the build tools** when the pinned Pester or PSScriptAnalyzer is missing.
- Install from a release (double-click `Install LazyVM.cmd`, or `.\LazyVM\Install.ps1`) copies the module and the app from the release zip, unblocks them, and adds the **LazyVM** Start menu shortcut, in a folder only administrators can change.
- Uninstall (double-click `Uninstall LazyVM.cmd`, or `.\LazyVM\Install.ps1 -Uninstall`) lists what goes and what stays and asks first, then removes the shortcut, the app, the module and LazyVM's scheduled tasks on the host. The VMs, their disks and the LazyVM folder are kept.

## Changing the diagrams

The sources are the `.puml` files in [use-cases](use-cases), with shared styling in `_style.iuml`. After changing one, render the SVGs again with [PlantUML](https://plantuml.com) and Graphviz:

```powershell
java -jar plantuml.jar -tsvg docs/use-cases/*.puml
```
