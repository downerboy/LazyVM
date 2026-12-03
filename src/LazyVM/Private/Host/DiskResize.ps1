# DiskResize.ps1 - Making one of a VM's disks bigger (Resize-LazyVMDisk, #570).
# Dot-sourced by LazyVM.psm1; not meant to be run on its own.
#
# Hyper-V refuses to resize a disk that has checkpoints, and LazyVM keeps
# checkpoints all the time (restore points, backups). So the checkpoints are
# deleted and merged into the disks first, then the disk is resized, VM.json
# records its new size, and the guest's volume is extended into the new space.

# Each disk Resize-LazyVMDisk can grow: its size setting (whose path setting
# is in $script:HardwareDiskSettings), its name in messages, and for a data
# disk the setting that finds it in the guest.
$script:ResizableDisks = [ordered]@{
    OS       = @{ SizeSetting = 'OSDiskSizeGB'; Label = 'OS disk'; GuidSetting = $null }
    SQL      = @{ SizeSetting = 'SQLDiskSizeGB'; Label = 'SQL data disk'; GuidSetting = 'SQLDiskGuid' }
    DevDrive = @{ SizeSetting = 'DevDriveSizeGB'; Label = 'Dev Drive disk'; GuidSetting = 'DevDriveGuid' }
    User     = @{ SizeSetting = 'UserDiskSizeGB'; Label = 'User disk'; GuidSetting = 'UserDiskGuid' }
}

# Room left on the host's drive beyond what the merge and the resize need.
$script:DiskResizeMarginBytes = 10GB

# How long Hyper-V is given to merge the deleted checkpoints into the disks.
$script:CheckpointMergeTimeoutMinutes = 60

function Get-DiskResizePlan {
    <#
      Checks, changing nothing, that the VM's $Disk can grow to $SizeGB, and
      returns what the resize will do: the disk, its size now and to be, the
      checkpoints that must go and the bytes of checkpoint files merged into
      the disks. Throws, saying why, when it cannot: a disk the VM does not
      have or that is not attached, a size not bigger than now or too big
      for VM.json, a disk on IDE while the VM runs, the checkpoint of a
      failed attempt to extend C:, or too little free space on the host.
    #>
    param(
        [Parameter(Mandatory)][VMContext]$VM,
        [Parameter(Mandatory)][string]$Disk,
        [Parameter(Mandatory)][int]$SizeGB
    )

    $entry = $script:ResizableDisks[$Disk]
    $label = $entry.Label
    $pathSetting = $script:HardwareDiskSettings[$entry.SizeSetting]
    $path = $VM.Settings[$pathSetting]
    if (-not $path -or -not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "'$($VM.Name)' has no $label`: there is no disk at '$path' ($pathSetting in VM.json)."
    }

    $machine = Get-VM -Name $VM.Name -ErrorAction SilentlyContinue
    if (-not $machine) { throw "'$($VM.Name)' is not a VM in Hyper-V. Build it with: Build-LazyVM -Name $($VM.Name)" }
    # After a checkpoint the VM holds a disk through an .avhdx whose chain leads back to it.
    $attached = @(Get-VMHardDiskDrive -VMName $VM.Name -ErrorAction Stop | Where-Object { $_.Path } |
            ForEach-Object { [pscustomobject]@{ Drive = $_; Chain = @(Get-DiskChain -Path $_.Path) } })
    $drive = @($attached | Where-Object { $_.Chain -contains $path } | ForEach-Object { $_.Drive }) | Select-Object -First 1
    if (-not $drive) { throw "The $label at $path is not attached to '$($VM.Name)', so it was not resized." }

    $vhd = Get-VHD -Path $path -ErrorAction Stop
    $newBytes = [long]$SizeGB * 1GB
    if ($newBytes -le $vhd.Size) {
        throw "The $label is $(Format-Size $vhd.Size) already. Resize-LazyVMDisk only makes a disk bigger: give a -SizeGB above $([math]::Floor($vhd.Size / 1GB))."
    }
    $maximum = (Get-SettingsSchema).properties[$entry.SizeSetting]['maximum']
    if ($SizeGB -gt $maximum) {
        throw "$SizeGB GB is more than $($entry.SizeSetting) in VM.json can hold ($maximum GB), so the $label was not resized."
    }

    $state = "$($machine.State)"
    if ($state -notin 'Running', 'Off') {
        throw "'$($VM.Name)' is $state. Start it or shut it down, then run Resize-LazyVMDisk again."
    }
    if ($state -eq 'Running' -and "$($drive.ControllerType)" -ne 'SCSI') {
        throw "The $label is on the VM's $($drive.ControllerType) controller, which Hyper-V can resize only while the VM is off. Shut '$($VM.Name)' down, then run Resize-LazyVMDisk again."
    }

    # Deleting it with the others would hide that C: was left half done.
    $earlier = @(Get-ExpansionCheckpoint -VM $VM)
    if ($earlier.Count -gt 0) {
        throw "An earlier attempt to extend C: failed and kept its checkpoint '$($earlier[0])'. See the log of that run, put the VM right, then delete that checkpoint in Hyper-V Manager and run Resize-LazyVMDisk again."
    }

    $checkpoints = @(Get-VMSnapshot -VMName $VM.Name -ErrorAction Stop | Sort-Object CreationTime)
    $checkpointFiles = @($attached | ForEach-Object { $_.Chain } | Where-Object { $_ -like '*.avhdx' } | Sort-Object -Unique)
    $mergeBytes = [long]($checkpointFiles | ForEach-Object { (Get-Item -LiteralPath $_).Length } | Measure-Object -Sum).Sum
    # A dynamic disk takes its new space as it fills; a fixed one takes it now.
    $growth = if ("$($vhd.VhdType)" -eq 'Fixed') { $newBytes - $vhd.Size } else { 0 }
    Assert-FreeSpace -Path $path -Bytes ($mergeBytes + $growth + $script:DiskResizeMarginBytes) -What "merging the checkpoints and resizing the $label" -Command 'Resize-LazyVMDisk'

    return [pscustomobject]@{
        Disk         = $Disk
        Label        = $label
        Path         = $path
        GuidSetting  = $entry.GuidSetting
        CurrentBytes = [long]$vhd.Size
        NewBytes     = $newBytes
        Checkpoints  = $checkpoints
        MergeBytes   = $mergeBytes
        WasOff       = $state -eq 'Off'
    }
}

function Write-DiskResizePlan {
    <#
      Says what the resize in $Plan (Get-DiskResizePlan) will do, before it
      is confirmed: the sizes and, when there are checkpoints, that every
      one of them is deleted, so the VM cannot go back to any of them, with
      how to keep a copy first.
    #>
    param(
        [Parameter(Mandatory)][VMContext]$VM,
        [Parameter(Mandatory)][object]$Plan
    )

    Write-LogEntry "$($Plan.Label) of '$($VM.Name)': $(Format-Size $Plan.CurrentBytes) now, to become $(Format-Size $Plan.NewBytes)" 'INFO'
    $checkpoints = @($Plan.Checkpoints)
    if ($checkpoints.Count -gt 0) {
        Write-LogEntry "Hyper-V cannot resize a disk that has checkpoints, so all $($checkpoints.Count) of '$($VM.Name)''s checkpoints are deleted first, on every one of its disks. After that you cannot go back to any of them:" 'WARN'
        foreach ($checkpoint in $checkpoints) {
            $taken = ([datetime]$checkpoint.CreationTime).ToString('yyyy-MM-dd HH:mm')
            $restorePoint = if ($checkpoint.Name -like "$script:ToolingCheckpointPrefix *") { ", restore point $(Get-CheckpointStamp -Name $checkpoint.Name) of Restore-LazyVMTooling" } else { '' }
            Write-LogEntry "  '$($checkpoint.Name)', taken $taken$restorePoint" 'WARN'
        }
        Write-LogEntry "  Merging them into the disks writes about $(Format-Size $Plan.MergeBytes) and can take a while." 'INFO'
        Write-LogEntry "  To keep a copy you can go back to, export the VM first: Export-VM -Name '$($VM.Name)' -Path <a folder with room for it>" 'INFO'
    }
    if ($Plan.WasOff) {
        Write-LogEntry "  '$($VM.Name)' is off: it is started to extend the volume in Windows, then shut down again." 'INFO'
    }
}

function Remove-VMCheckpointForResize {
    <#
      Deletes every checkpoint of the VM, then waits until Hyper-V has merged
      them into the disks, so that none of its disks is a checkpoint file
      (.avhdx) any more. Throws when the merge has not finished in time; it
      carries on by itself in Hyper-V.
    #>
    param([Parameter(Mandatory)][VMContext]$VM)

    $checkpoints = @(Get-VMSnapshot -VMName $VM.Name -ErrorAction Stop)
    if ($checkpoints.Count -eq 0) { return }

    Write-LogEntry "Deleting $($checkpoints.Count) checkpoint(s); Hyper-V merges them into the disks, which can take several minutes..." 'INFO'
    foreach ($tree in @($checkpoints | Where-Object { -not $_.ParentSnapshotId })) {
        Remove-VMSnapshot -VMSnapshot $tree -IncludeAllChildSnapshots -Confirm:$false -ErrorAction Stop
    }
    # One left would keep its .avhdx, and the wait below would only run out.
    $left = @(Get-VMSnapshot -VMName $VM.Name -ErrorAction Stop)
    if ($left.Count -gt 0) {
        throw "$($left.Count) checkpoint(s) of '$($VM.Name)' were still there after deleting them: $(($left | ForEach-Object { "'$($_.Name)'" }) -join ', '). Nothing was resized. Delete them in Hyper-V Manager, then run Resize-LazyVMDisk again."
    }

    $timeout = [timespan]::FromMinutes($script:CheckpointMergeTimeoutMinutes)
    $merged = Wait-Until -Activity 'Merging the checkpoints' -Timeout $timeout -Interval ([timespan]::FromSeconds(15)) -NoThrow -Condition {
        @(Get-VMHardDiskDrive -VMName $VM.Name -ErrorAction Stop | Where-Object { $_.Path -like '*.avhdx' }).Count -eq 0
    }
    if (-not $merged) {
        throw "Hyper-V was still merging the checkpoints into '$($VM.Name)''s disks after $script:CheckpointMergeTimeoutMinutes minutes. Nothing was resized. The merge carries on by itself: once Hyper-V Manager shows it has finished, run Resize-LazyVMDisk again."
    }
    Write-LogEntry 'Checkpoints deleted and merged into the disks' 'OK'
}

function Invoke-DiskResize {
    <#
      Resize-LazyVMDisk's work, once confirmed: deletes and merges the
      checkpoints, grows the disk, records its new size in VM.json, then
      extends the volume in the guest, starting the VM for that when it is
      off and shutting it down again afterwards.
    #>
    param(
        [Parameter(Mandatory)][VMContext]$VM,
        [Parameter(Mandatory)][object]$Plan
    )

    Write-LogEntry "Resize - the $($Plan.Label) of $($VM.Name) to $(Format-Size $Plan.NewBytes)" 'PHASE'
    Remove-VMCheckpointForResize -VM $VM

    try { Resize-VHD -Path $Plan.Path -SizeBytes $Plan.NewBytes -ErrorAction Stop }
    catch {
        $gone = if (@($Plan.Checkpoints).Count -gt 0) { ' Its checkpoints were already deleted.' } else { '' }
        throw "Hyper-V could not resize the $($Plan.Label): $($_.Exception.Message) The disk is as it was, $(Format-Size $Plan.CurrentBytes).$gone"
    }
    Write-LogEntry "$($Plan.Label) resized from $(Format-Size $Plan.CurrentBytes) to $(Format-Size $Plan.NewBytes)" 'OK'
    # Before the guest step, so VM.json is right even when that fails.
    $null = Save-VMHardware -VM $VM

    try { $started = Open-GuestSession -VM $VM -Purpose "extend the $($Plan.Label)'s volume" }
    catch {
        throw "The $($Plan.Label) is now $(Format-Size $Plan.NewBytes), but '$($VM.Name)' could not be reached to extend its volume: $($_.Exception.Message) For C:, the next maintenance run does it. For a data disk, in the VM open Disk Management (diskmgmt.msc), right-click its volume and choose Extend Volume."
    }
    try { Expand-GuestDiskVolume -VM $VM -Plan $Plan }
    finally {
        if ($started) { Stop-GuestGracefully -VM $VM }
    }
}

function Expand-GuestDiskVolume {
    <#
      Extends the volume on the disk in $Plan into its new space. C: is
      extended as every build and maintenance run does it
      (Expand-GuestSystemDrive), and then checked, since that never fails
      on its own. A data disk is found by its GPT disk GUID, and its volume
      is tried twice. Throws, saying how to finish by hand, when the volume
      was not extended.
    #>
    param(
        [Parameter(Mandatory)][VMContext]$VM,
        [Parameter(Mandatory)][object]$Plan
    )

    $label = $Plan.Label
    if (-not $Plan.GuidSetting) {
        Expand-GuestSystemDrive -VM $VM
        $kept = @(Get-ExpansionCheckpoint -VM $VM)
        if ($kept.Count -gt 0) {
            throw "The $label is now $(Format-Size $Plan.NewBytes), but C: could not be extended into it; the log says why. The VM was checkpointed first. To put it back as it was before that step: Restore-VMSnapshot -VMName '$($VM.Name)' -Name '$($kept[0])'"
        }
        $check = Invoke-GuestScript -VM $VM -Activity 'OS disk check' -TimeoutMinutes 5 -ScriptBlock (Get-OSDiskPlanScript)
        if ([OSDiskAction]$check.Action -ne [OSDiskAction]::None) {
            throw "The $label is now $(Format-Size $Plan.NewBytes), but C: was not extended: $($check.Reason). The log says why. Each maintenance run tries again."
        }
        Write-LogEntry 'C: uses the whole OS disk' 'OK'
        return
    }

    $byHand = "To extend it by hand, in '$($VM.Name)' open Disk Management (diskmgmt.msc), right-click the $label's volume and choose Extend Volume."
    $guid = $VM.Settings[$Plan.GuidSetting]
    if (-not $guid) {
        throw "The $label is now $(Format-Size $Plan.NewBytes), but VM.json records no GPT disk GUID ($($Plan.GuidSetting)) to find it in the guest. $byHand"
    }
    $failure = $null
    foreach ($try in 1..2) {
        try {
            $result = Invoke-GuestScript -VM $VM -Activity "Extending the $label's volume" -TimeoutMinutes 10 -ArgumentList @($guid) -ScriptBlock (Get-DataVolumeExpandScript)
            Write-LogEntry "$label`: $($result.Text)" 'OK'
            return
        }
        catch {
            $failure = $_.Exception.Message
            if ($try -eq 1) { Write-LogEntry "Extending the $label's volume failed ($failure) - trying once more" 'WARN' }
        }
    }
    throw "The $label is now $(Format-Size $Plan.NewBytes), but its volume could not be extended, twice: $failure $byHand"
}

function Get-DataVolumeExpandScript {
    <#
      Guest script that extends the volume on the data disk with GPT disk
      GUID $guid to the end of the disk. The volume must be the disk's last
      partition. Returns [pscustomobject]@{ Text } saying what it did; throws
      when it cannot.
    #>
    return {
        param([string]$guid)

        $ErrorActionPreference = 'Stop'
        Update-HostStorageCache
        $disk = @(Get-Disk | Where-Object { "$($_.Guid)" -eq $guid }) | Select-Object -First 1
        if (-not $disk) { throw "no disk in the guest has GPT disk GUID $guid" }

        $partitions = @(Get-Partition -DiskNumber $disk.Number)
        $data = $partitions | Sort-Object Size -Descending | Select-Object -First 1
        $last = $partitions | Sort-Object Offset -Descending | Select-Object -First 1
        if ($data.PartitionNumber -ne $last.PartitionNumber) {
            throw "partition $($last.PartitionNumber) is after the volume, so it cannot grow"
        }

        $before = $data.Size
        $maximum = (Get-PartitionSupportedSize -DiskNumber $disk.Number -PartitionNumber $data.PartitionNumber).SizeMax
        if ($maximum - $before -lt 16MB) {
            return [pscustomobject]@{ Text = "the volume already uses the whole disk ($([math]::Round($before / 1GB, 1)) GB)" }
        }
        Resize-Partition -DiskNumber $disk.Number -PartitionNumber $data.PartitionNumber -Size $maximum
        return [pscustomobject]@{ Text = "volume extended from $([math]::Round($before / 1GB, 1)) GB to $([math]::Round($maximum / 1GB, 1)) GB" }
    }
}
