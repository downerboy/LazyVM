@{
    Id         = 'resize-disk'
    Title      = 'Make a disk bigger'
    Command    = 'Resize-LazyVMDisk'
    Parameters = @('-Name <VM>', '-Disk OS | SQL | DevDrive | User', '-SizeGB <GB>', '-WhatIf  (checks and lists)', '-Force  (optional)')
    Summary    = 'Grows one of the VM''s disks and the volume on it. Deletes ALL the VM''s checkpoints first, because Hyper-V cannot resize a disk that has them, after listing them and asking. Holds the run lock as a Resize, so maintenance cannot take a checkpoint in the middle of it.'
    Covers     = @('Resize-LazyVMDisk', 'Invoke-DiskResize', 'Expand-GuestDiskVolume')
    Omits      = @{
        'Undo-VMRunRecord' = 'a resize you do not confirm leaves Run.json as it was'
        'Format-Size'      = 'formats sizes for the log'
    }
    Steps      = @(
        @{
            Function = 'Initialize-CommandRun'
            Area     = 'Common'
            Note     = 'builds the VM context and opens the log'
            Reads    = @(
                @{ Label = 'settings, VM profile, guest user name'; Kind = 'settings'; Store = 'VM context sources'; Items = @('HKCU:\SOFTWARE\LazyVM  Root', 'Shared\Config\LazyVM.Settings.json', '<VM>\Config\VM.json', '<VM>\Credentials\guest.cred') }
            )
            Writes   = @(
                @{ Label = 'run log'; Kind = 'file'; Store = '<VM>\Logs\'; Items = @('<VM>.log  (appended)') }
            )
        }
        @{
            Function = 'Get-DiskResizePlan'
            Area     = 'Host'
            Note     = 'changes nothing; stops if the disk cannot grow, the host lacks room, or a failed C: expansion left its checkpoint'
            Includes = @('Get-DiskChain', 'Get-ExpansionCheckpoint', 'Get-SettingsSchema', 'Assert-FreeSpace')
            Reads    = @(
                @{ Label = 'the disk and checkpoints'; Kind = 'Hyper-V'; Store = 'Hyper-V'; Items = @('<VM>''s disks and their size', 'its checkpoints', 'the host drive''s free space') }
            )
        }
        @{
            Function = 'Write-DiskResizePlan'
            Area     = 'Host'
            Note     = 'before you confirm: lists each checkpoint, says the VM cannot go back to any of them, and how to export it first'
            Writes   = @(
                @{ Label = 'what will happen'; Kind = 'output'; Store = 'Log and screen'; Items = @('sizes now and to be', 'checkpoints to delete') }
            )
        }
        @{
            Function = 'Remove-VMCheckpointForResize'
            Area     = 'Host'
            Caller   = 'Invoke-DiskResize'
            Note     = 'after you confirm; waits until no disk is an .avhdx, up to an hour'
            Includes = @('Wait-Until')
            Writes   = @(
                @{ Label = 'checkpoints merged'; Kind = 'Hyper-V'; Store = '<VM>\Checkpoints\'; Items = @('every checkpoint deleted', 'merged into the disks') }
            )
        }
        @{
            Function = 'Resize-VHD'
            External = $true
            Area     = 'Hyper-V'
            Caller   = 'Invoke-DiskResize'
            Note     = 'online when the disk is on SCSI; if it fails, the disk is as it was'
            Writes   = @(@{ Label = 'disk grown'; Kind = 'Hyper-V'; Store = '<VM>\Disks\'; Items = @('<VM>-<disk>.vhdx  (new size)') })
        }
        @{
            Function = 'Save-VMHardware'
            Area     = 'Host'
            Caller   = 'Invoke-DiskResize'
            Note     = 'records the new size before the guest step, so it is right even if that fails'
            Writes   = @(
                @{ Label = 'new size recorded'; Kind = 'file'; Store = '<VM>\Config\'; Items = @('VM.json  <disk>SizeGB', 'History\VM-<stamp>.json') }
                @{ Label = 'template follows'; Kind = 'file'; Store = 'Shared\Templates\'; Items = @('<VM>-latest.json') }
            )
        }
        @{
            Function = 'Open-GuestSession'
            Area     = 'Guest'
            Caller   = 'Invoke-DiskResize'
            Note     = 'starts the VM if it is off, and Stop-GuestGracefully shuts it down again at the end'
            Includes = @('Stop-GuestGracefully')
        }
        @{
            Function = 'Expand-GuestDiskVolume'
            Area     = 'Host'
            Caller   = 'Invoke-DiskResize'
            Note     = 'OS disk: as maintenance does it, then checked; a data disk: found by its GPT disk GUID, tried twice, then says how to do it by hand'
            Includes = @('Expand-GuestSystemDrive', 'Get-ExpansionCheckpoint', 'Invoke-GuestScript', 'Get-OSDiskPlanScript', 'Get-DataVolumeExpandScript')
            Writes   = @(@{ Label = 'volume extended'; Kind = 'guest'; Store = 'Guest Windows'; Items = @('C:, D:, W: or U: up to the end of its disk') })
        }
    )
}
