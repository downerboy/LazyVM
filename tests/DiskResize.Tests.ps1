# DiskResize.Tests.ps1
# Growing a VM's disk (Resize-LazyVMDisk, #570): what is checked before
# anything changes, deleting and merging the checkpoints Hyper-V will not
# resize past, and extending the volume in the guest. Hyper-V and the guest
# are mocked; nothing here touches a VM.

BeforeAll {
    . (Join-Path -Path $PSScriptRoot -ChildPath 'TestHelpers.ps1')
    Import-LazyVMModule

    $module = 'LazyVM'

    function New-ResizeTestVM {
        <# A VM context whose disks are empty files in TestDrive, so they exist. #>
        param([hashtable]$Extra = @{})

        $folder = Join-Path -Path $TestDrive -ChildPath ([guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $folder -Force | Out-Null
        $settings = @{ VMName = 'Alpha'; Root = $folder }
        foreach ($disk in 'OS', 'SQL') {
            $path = Join-Path -Path $folder -ChildPath "Alpha-$disk.vhdx"
            Set-Content -LiteralPath $path -Value ''
            $settings["$($disk)DiskPath"] = $path
        }
        $settings.SQLDiskGuid = '{AAAAAAAA-0000-0000-0000-000000000001}'
        foreach ($key in $Extra.Keys) { $settings[$key] = $Extra[$key] }
        return InModuleScope $module -Parameters @{ Settings = $settings } { param($Settings) [VMContext]::new($Settings) }
    }

    function New-TestCheckpoint {
        param([string]$Name, [datetime]$Created, [object]$Parent = $null)
        return [pscustomobject]@{ Name = $Name; CreationTime = $Created; ParentSnapshotId = $Parent }
    }
}

Describe 'Get-DiskResizePlan' {
    BeforeEach {
        $vm = New-ResizeTestVM
        $osPath = $vm.Settings.OSDiskPath
        Mock -ModuleName $module Write-LogEntry { }
        Mock -ModuleName $module Get-VM { [pscustomobject]@{ Name = 'Alpha'; State = 'Running' } }
        Mock -ModuleName $module Get-VMHardDiskDrive { @([pscustomobject]@{ Path = $osPath; ControllerType = 'SCSI' }) }.GetNewClosure()
        Mock -ModuleName $module Get-DiskChain { @($Path) }
        Mock -ModuleName $module Get-VHD { [pscustomobject]@{ Size = 120GB; VhdType = 'Dynamic' } }
        Mock -ModuleName $module Get-ExpansionCheckpoint { @() }
        Mock -ModuleName $module Get-VMSnapshot { @() }
        Mock -ModuleName $module Get-FreeSpaceGB { 900 }
    }

    It 'plans growing the disk to the size asked for' {
        $plan = InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Get-DiskResizePlan -VM $VM -Disk OS -SizeGB 250 }

        $plan.Path | Should -Be $osPath
        $plan.CurrentBytes | Should -Be 120GB
        $plan.NewBytes | Should -Be 250GB
        @($plan.Checkpoints).Count | Should -Be 0
    }

    It 'refuses to shrink a disk, or to leave it the size it is' {
        { InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Get-DiskResizePlan -VM $VM -Disk OS -SizeGB 100 } } | Should -Throw -ExpectedMessage '*only makes a disk bigger*'
        { InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Get-DiskResizePlan -VM $VM -Disk OS -SizeGB 120 } } | Should -Throw -ExpectedMessage '*only makes a disk bigger*'
    }

    It 'refuses a size VM.json could not record, so the disk never ends up bigger than its setting says' {
        { InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Get-DiskResizePlan -VM $VM -Disk OS -SizeGB 5000 } } | Should -Throw -ExpectedMessage '*OSDiskSizeGB*'
    }

    It 'refuses a disk the VM does not have' {
        $noUserDisk = New-ResizeTestVM
        { InModuleScope $module -Parameters @{ VM = $noUserDisk } { param($VM) Get-DiskResizePlan -VM $VM -Disk User -SizeGB 50 } } | Should -Throw -ExpectedMessage '*has no User disk*'
    }

    It 'refuses a disk on the IDE controller while the VM is running' {
        Mock -ModuleName $module Get-VMHardDiskDrive { @([pscustomobject]@{ Path = $osPath; ControllerType = 'IDE' }) }.GetNewClosure()

        { InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Get-DiskResizePlan -VM $VM -Disk OS -SizeGB 250 } } | Should -Throw -ExpectedMessage '*only while the VM is off*'
    }

    It 'plans an offline resize of a disk on the IDE controller when the VM is off' {
        Mock -ModuleName $module Get-VM { [pscustomobject]@{ Name = 'Alpha'; State = 'Off' } }
        Mock -ModuleName $module Get-VMHardDiskDrive { @([pscustomobject]@{ Path = $osPath; ControllerType = 'IDE' }) }.GetNewClosure()

        $plan = InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Get-DiskResizePlan -VM $VM -Disk OS -SizeGB 250 }

        $plan.WasOff | Should -BeTrue
    }

    It 'refuses while the checkpoint of a failed attempt to extend C: is there, rather than delete it with the others' {
        Mock -ModuleName $module Get-ExpansionCheckpoint { @('C: expansion 20261018-180159') }

        { InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Get-DiskResizePlan -VM $VM -Disk OS -SizeGB 250 } } | Should -Throw -ExpectedMessage "*'C: expansion 20261018-180159'*"
    }

    It 'lists the checkpoints that will be deleted, and the checkpoint files merged into the disks' {
        $avhdx = Join-Path -Path (Split-Path -Path $osPath -Parent) -ChildPath 'Alpha-OS_1.avhdx'
        Set-Content -LiteralPath $avhdx -Value 'x' -NoNewline
        Mock -ModuleName $module Get-VMHardDiskDrive { @([pscustomobject]@{ Path = $avhdx; ControllerType = 'SCSI' }) }.GetNewClosure()
        Mock -ModuleName $module Get-DiskChain { @($avhdx, $osPath) }.GetNewClosure()
        Mock -ModuleName $module Get-VMSnapshot { @((New-TestCheckpoint -Name 'Tooling 20261124-020000' -Created '2026-11-24'), (New-TestCheckpoint -Name 'Tooling 20261128-020000' -Created '2026-11-28')) }

        $plan = InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Get-DiskResizePlan -VM $VM -Disk OS -SizeGB 250 }

        @($plan.Checkpoints).Count | Should -Be 2
        $plan.MergeBytes | Should -BeGreaterThan 0
    }

    It 'refuses when the host has too little free space to merge the checkpoints' {
        Mock -ModuleName $module Get-FreeSpaceGB { 0 }

        { InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Get-DiskResizePlan -VM $VM -Disk OS -SizeGB 250 } } | Should -Throw -ExpectedMessage '*Not enough free space*Resize-LazyVMDisk*'
    }
}

Describe 'Write-DiskResizePlan' {
    BeforeEach {
        Mock -ModuleName $module Write-LogEntry { }
    }

    It 'says plainly that deleting the checkpoints loses every restore point, and how to keep a copy' {
        $plan = [pscustomobject]@{
            Label = 'OS disk'; CurrentBytes = 120GB; NewBytes = 250GB; MergeBytes = 90GB; WasOff = $false
            Checkpoints = @(New-TestCheckpoint -Name 'Tooling 20261124-020000' -Created '2026-11-24')
        }
        $vm = New-ResizeTestVM

        InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Write-DiskResizePlan -VM $VM -Plan $Plan }

        Should -Invoke -ModuleName $module Write-LogEntry -ParameterFilter { $Level -eq 'WARN' -and $Message -like '*cannot go back*' }
        Should -Invoke -ModuleName $module Write-LogEntry -ParameterFilter { $Message -like '*Tooling 20261124-020000*restore point*' }
        Should -Invoke -ModuleName $module Write-LogEntry -ParameterFilter { $Message -like '*Export-VM*' }
    }

    It 'gives no warning when there are no checkpoints' {
        $plan = [pscustomobject]@{ Label = 'OS disk'; CurrentBytes = 120GB; NewBytes = 250GB; MergeBytes = 0; WasOff = $false; Checkpoints = @() }
        $vm = New-ResizeTestVM

        InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Write-DiskResizePlan -VM $VM -Plan $Plan }

        Should -Invoke -ModuleName $module Write-LogEntry -Times 0 -Exactly -ParameterFilter { $Level -eq 'WARN' }
    }
}

Describe 'Remove-VMCheckpointForResize' {
    BeforeEach {
        $vm = New-ResizeTestVM
        Mock -ModuleName $module Write-LogEntry { }
        # Hyper-V's own Remove-VMSnapshot accepts only a real VMSnapshot.
        Mock -ModuleName $module Remove-VMSnapshot { } -RemoveParameterType VMSnapshot
    }

    It 'does nothing when the VM has no checkpoints' {
        Mock -ModuleName $module Get-VMSnapshot { @() }

        InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Remove-VMCheckpointForResize -VM $VM }

        Should -Invoke -ModuleName $module Remove-VMSnapshot -Times 0 -Exactly
    }

    It 'deletes every checkpoint tree, then waits until no disk is a checkpoint file' {
        $root = New-TestCheckpoint -Name 'Tooling 20261124-020000' -Created '2026-11-24'
        $child = New-TestCheckpoint -Name 'Tooling 20261128-020000' -Created '2026-11-28' -Parent ([guid]::NewGuid())
        $script:asked = 0
        # Before the deletion, then after it.
        Mock -ModuleName $module Get-VMSnapshot { $script:asked++; if ($script:asked -eq 1) { @($root, $child) } else { @() } }.GetNewClosure()
        Mock -ModuleName $module Get-VMHardDiskDrive { @([pscustomobject]@{ Path = 'D:\VM\Alpha-OS.vhdx' }) }

        InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Remove-VMCheckpointForResize -VM $VM }

        Should -Invoke -ModuleName $module Remove-VMSnapshot -Times 1 -Exactly -ParameterFilter { $IncludeAllChildSnapshots -and $VMSnapshot.Name -eq 'Tooling 20261124-020000' }
        Should -Invoke -ModuleName $module Write-LogEntry -ParameterFilter { $Level -eq 'OK' -and $Message -like '*merged*' }
    }

    It 'stops at once, naming them, when checkpoints are still there after deleting them, rather than wait for a merge that never comes' {
        Mock -ModuleName $module Get-VMSnapshot { @(New-TestCheckpoint -Name 'Tooling 20261124-020000' -Created '2026-11-24') }
        Mock -ModuleName $module Wait-Until { $true }

        { InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Remove-VMCheckpointForResize -VM $VM } } | Should -Throw -ExpectedMessage "*'Tooling 20261124-020000'*Nothing was resized*"
        Should -Invoke -ModuleName $module Wait-Until -Times 0 -Exactly
    }

    It 'stops, resizing nothing, when the merge has not finished in time' {
        $script:asked = 0
        Mock -ModuleName $module Get-VMSnapshot { $script:asked++; if ($script:asked -eq 1) { @(New-TestCheckpoint -Name 'Tooling 20261124-020000' -Created '2026-11-24') } else { @() } }
        Mock -ModuleName $module Wait-Until { $null }

        { InModuleScope $module -Parameters @{ VM = $vm } { param($VM) Remove-VMCheckpointForResize -VM $VM } } | Should -Throw -ExpectedMessage '*still merging*Nothing was resized*'
    }
}

Describe 'Expand-GuestDiskVolume' {
    BeforeEach {
        $vm = New-ResizeTestVM
        Mock -ModuleName $module Write-LogEntry { }
        Mock -ModuleName $module Expand-GuestSystemDrive { }
        Mock -ModuleName $module Get-ExpansionCheckpoint { @() }
    }

    Context 'the OS disk' {
        BeforeEach {
            $plan = [pscustomobject]@{ Disk = 'OS'; Label = 'OS disk'; GuidSetting = $null; NewBytes = 250GB }
        }

        It 'extends C: the way every build and maintenance run does, and checks that it worked' {
            Mock -ModuleName $module Invoke-GuestScript { [pscustomobject]@{ Action = 'None'; Reason = '' } } -ParameterFilter { $Activity -eq 'OS disk check' }

            InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Expand-GuestDiskVolume -VM $VM -Plan $Plan }

            Should -Invoke -ModuleName $module Expand-GuestSystemDrive -Times 1 -Exactly
        }

        It 'fails, naming the kept checkpoint and how to go back to it, when extending C: failed' {
            Mock -ModuleName $module Get-ExpansionCheckpoint { @('C: expansion 20261202-120000') }

            { InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Expand-GuestDiskVolume -VM $VM -Plan $Plan } } |
                Should -Throw -ExpectedMessage "*Restore-VMSnapshot -VMName 'Alpha' -Name 'C: expansion 20261202-120000'*"
        }

        It 'fails when C: still has room to grow afterwards' {
            Mock -ModuleName $module Invoke-GuestScript { [pscustomobject]@{ Action = 'Expand'; Reason = '130000 MB of the OS disk is unused' } } -ParameterFilter { $Activity -eq 'OS disk check' }

            { InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Expand-GuestDiskVolume -VM $VM -Plan $Plan } } | Should -Throw -ExpectedMessage '*C: was not extended*'
        }
    }

    Context 'a data disk' {
        BeforeEach {
            $plan = [pscustomobject]@{ Disk = 'SQL'; Label = 'SQL data disk'; GuidSetting = 'SQLDiskGuid'; NewBytes = 200GB }
        }

        It 'finds the disk in the guest by its GPT disk GUID, passed as an argument, never in the script''s text' {
            Mock -ModuleName $module Invoke-GuestScript { [pscustomobject]@{ Text = 'volume extended' } }

            InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Expand-GuestDiskVolume -VM $VM -Plan $Plan }

            Should -Invoke -ModuleName $module Invoke-GuestScript -Times 1 -Exactly -ParameterFilter { $ArgumentList[0] -eq '{AAAAAAAA-0000-0000-0000-000000000001}' }
            Should -Invoke -ModuleName $module Expand-GuestSystemDrive -Times 0 -Exactly
        }

        It 'tries once more when extending the volume fails' {
            $script:tries = 0
            Mock -ModuleName $module Invoke-GuestScript { $script:tries++; if ($script:tries -eq 1) { throw 'the volume is busy' }; [pscustomobject]@{ Text = 'volume extended' } }

            InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Expand-GuestDiskVolume -VM $VM -Plan $Plan }

            Should -Invoke -ModuleName $module Invoke-GuestScript -Times 2 -Exactly
            Should -Invoke -ModuleName $module Write-LogEntry -ParameterFilter { $Level -eq 'WARN' -and $Message -like '*the volume is busy*' }
        }

        It 'fails with how to extend it by hand when the second try fails too' {
            Mock -ModuleName $module Invoke-GuestScript { throw 'the volume is busy' }

            { InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Expand-GuestDiskVolume -VM $VM -Plan $Plan } } | Should -Throw -ExpectedMessage '*Extend Volume*'
            Should -Invoke -ModuleName $module Invoke-GuestScript -Times 2 -Exactly
        }
    }
}

Describe 'Invoke-DiskResize' {
    BeforeEach {
        $vm = New-ResizeTestVM
        $plan = [pscustomobject]@{ Disk = 'OS'; Label = 'OS disk'; Path = $vm.Settings.OSDiskPath; CurrentBytes = 120GB; NewBytes = 250GB; Checkpoints = @(); WasOff = $false }
        Mock -ModuleName $module Write-LogEntry { }
        Mock -ModuleName $module Remove-VMCheckpointForResize { }
        Mock -ModuleName $module Resize-VHD { }
        Mock -ModuleName $module Save-VMHardware { $true }
        Mock -ModuleName $module Open-GuestSession { $false }
        Mock -ModuleName $module Expand-GuestDiskVolume { }
        Mock -ModuleName $module Stop-GuestGracefully { }
    }

    It 'merges the checkpoints, resizes the disk, records the new size, then extends the volume' {
        InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Invoke-DiskResize -VM $VM -Plan $Plan }

        Should -Invoke -ModuleName $module Remove-VMCheckpointForResize -Times 1 -Exactly
        Should -Invoke -ModuleName $module Resize-VHD -Times 1 -Exactly -ParameterFilter { $SizeBytes -eq 250GB }
        Should -Invoke -ModuleName $module Save-VMHardware -Times 1 -Exactly
        Should -Invoke -ModuleName $module Expand-GuestDiskVolume -Times 1 -Exactly
    }

    It 'records the new size even when extending the volume fails' {
        Mock -ModuleName $module Expand-GuestDiskVolume { throw 'C: was not extended' }

        { InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Invoke-DiskResize -VM $VM -Plan $Plan } } | Should -Throw
        Should -Invoke -ModuleName $module Save-VMHardware -Times 1 -Exactly
    }

    It 'stops, saying the disk is as it was, when Hyper-V cannot resize it' {
        Mock -ModuleName $module Resize-VHD { throw 'the disk is in use' }

        { InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Invoke-DiskResize -VM $VM -Plan $Plan } } | Should -Throw -ExpectedMessage '*is as it was*'
        Should -Invoke -ModuleName $module Save-VMHardware -Times 0 -Exactly
        Should -Invoke -ModuleName $module Expand-GuestDiskVolume -Times 0 -Exactly
    }

    It 'says the disk is bigger already, and how to finish, when the guest cannot be reached' {
        Mock -ModuleName $module Open-GuestSession { throw 'the guest was not ready' }

        { InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Invoke-DiskResize -VM $VM -Plan $Plan } } |
            Should -Throw -ExpectedMessage '*is now 250*the guest was not ready*Extend Volume*'
        Should -Invoke -ModuleName $module Save-VMHardware -Times 1 -Exactly
    }

    It 'shuts the VM down again when it started it to extend the volume' {
        Mock -ModuleName $module Open-GuestSession { $true }

        InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Invoke-DiskResize -VM $VM -Plan $Plan }

        Should -Invoke -ModuleName $module Stop-GuestGracefully -Times 1 -Exactly
    }

    It 'leaves a VM that was already running running' {
        InModuleScope $module -Parameters @{ VM = $vm; Plan = $plan } { param($VM, $Plan) Invoke-DiskResize -VM $VM -Plan $Plan }

        Should -Invoke -ModuleName $module Stop-GuestGracefully -Times 0 -Exactly
    }
}
