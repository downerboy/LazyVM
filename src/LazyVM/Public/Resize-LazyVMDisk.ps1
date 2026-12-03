function Resize-LazyVMDisk {
    <#
    .SYNOPSIS
    Makes one of a VM's disks bigger, and its volume in Windows with it.

    .DESCRIPTION
    Grows the VM's OS disk, SQL data disk, Dev Drive or User disk to
    -SizeGB, then extends the volume on it in Windows to use the new space.
    On the OS disk, the recovery partition is moved to the end of the disk
    so C: can grow, as every build and maintenance run does. VM.json and
    the VM's config template record the new size straight away.

    Hyper-V cannot resize a disk that has checkpoints, and LazyVM keeps
    some all the time. So ALL the VM's checkpoints are deleted first, on
    every one of its disks, and merged into them. After that the VM cannot
    go back to any of them: Restore-LazyVMTooling loses its restore points.
    They are listed, with their dates, before you are asked to confirm. To
    keep a copy you can go back to, export the VM first with Export-VM.

    A disk only grows: a size not bigger than now is refused. While the VM
    is running, the disk must be on its SCSI controller, as on every VM
    LazyVM builds; otherwise shut the VM down first. A VM that is off is
    started to extend the volume, then shut down again.

    If the volume cannot be extended, the disk keeps its new size and the
    command fails, saying how to finish by hand. Nothing is changed while a
    build, maintenance, rebuild or restore of the VM is running: wait for
    it to end.

    .PARAMETER Name
    The VM.

    .PARAMETER Disk
    The disk to grow: OS, SQL, DevDrive or User.

    .PARAMETER SizeGB
    The disk's new size in GB. Must be bigger than it is now.

    .PARAMETER Force
    Do not ask for confirmation.

    .EXAMPLE
    Resize-LazyVMDisk -Name DevBox -Disk OS -SizeGB 250 -WhatIf

    Checks that the OS disk can grow to 250 GB and lists the checkpoints
    that would be deleted, changing nothing.

    .EXAMPLE
    Resize-LazyVMDisk -Name DevBox -Disk OS -SizeGB 250
    #>
    [CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
    [OutputType([void])]
    param(
        [Parameter(Mandatory, Position = 0, ValueFromPipelineByPropertyName)]
        [string]$Name,

        [Parameter(Mandatory, Position = 1)]
        [ValidateSet('OS', 'SQL', 'DevDrive', 'User')]
        [string]$Disk,

        [Parameter(Mandatory, Position = 2)]
        [ValidateRange(1, 65536)]
        [int]$SizeGB,

        [switch]$Force
    )

    process {
        Set-ForceConfirmation -Force:$Force -BoundParameters $PSBoundParameters
        # Holds the run lock as Resize, so maintenance cannot take a new
        # checkpoint between the merge and the resize.
        Invoke-CommandRun -Title 'Resize' -Name $Name -FailureMessage 'The disk resize stopped' -Cmdlet $PSCmdlet -Exclusive:(-not $WhatIfPreference) -ScriptBlock {
            param($VM)
            $plan = Get-DiskResizePlan -VM $VM -Disk $Disk -SizeGB $SizeGB
            Write-DiskResizePlan -VM $VM -Plan $plan
            $checkpoints = @($plan.Checkpoints).Count
            $action = "Grow the $($plan.Label) to $SizeGB GB"
            if ($checkpoints -gt 0) { $action += ", first deleting all $checkpoints checkpoint(s), which cannot be undone" }
            if (-not $PSCmdlet.ShouldProcess($VM.Name, $action)) {
                Write-LogEntry 'Resize cancelled - nothing has been changed.' 'INFO'
                Undo-VMRunRecord
                return
            }
            Invoke-DiskResize -VM $VM -Plan $plan
        }
    }
}
